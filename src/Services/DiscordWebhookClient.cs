using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Crom.Common;
using Crom.Domain;

namespace Crom.Services;

/// <summary>
/// Sends relay messages to Discord webhooks with local per-webhook throttling.
/// Throttling is preventive: it smooths outgoing traffic before Discord rejects requests.
/// </summary>
public sealed class DiscordWebhookClient
{
    private const int BurstLimit = 5;
    private static readonly TimeSpan BurstWindow = TimeSpan.FromSeconds(2);

    private const int SustainedLimit = 30;
    private static readonly TimeSpan SustainedWindow = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan RateLimitPadding = TimeSpan.FromMilliseconds(50);
    private const int FailedResponsePreviewLength = 240;

    // Per-webhook send history used for local throttling.
    private readonly ConcurrentDictionary<string, List<DateTimeOffset>> _sendHistoryByWebhook =
        new();

    private readonly HttpClient _httpClient;
    private readonly IReadOnlyList<string> _defaultWebhooks;
    private readonly IReadOnlyDictionary<string, int> _nameColors;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _senderWebhooks;

    /// <summary>
    /// Raised right before a delay is applied by local throttling.
    /// </summary>
    public event Action<TimeSpan>? RateLimitWaitScheduled;

    public DiscordWebhookClient(
        HttpClient httpClient,
        IReadOnlyList<string> defaultWebhooks,
        IReadOnlyDictionary<string, int> nameColors,
        IReadOnlyDictionary<string, IReadOnlyList<string>> senderWebhooks
    )
    {
        _httpClient = httpClient;
        _defaultWebhooks = defaultWebhooks;
        _nameColors = nameColors;
        _senderWebhooks = senderWebhooks;
    }

    /// <summary>
    /// Sends a message to all matching webhook targets.
    /// Returns one success flag per target, in the same order as target resolution.
    /// </summary>
    public async Task<bool[]> PostMessageAsync(
        ChatMessage message,
        CancellationToken cancellationToken
    )
    {
        string payload = BuildPayload(message);
        IReadOnlyList<string> targets = ResolveTargetWebhooks(message.Sender);

        Task<bool>[] publishTasks = targets
            .Select(url => PostSingleAsync(url, payload, cancellationToken))
            .ToArray();

        return await Task.WhenAll(publishTasks);
    }

    private string BuildPayload(ChatMessage message)
    {
        string sender = string.IsNullOrWhiteSpace(message.Sender) ? "Unknown" : message.Sender;
        string description = string.IsNullOrWhiteSpace(message.Message)
            ? string.Empty
            : $"```\n{message.Message}\n```";

        DateTime utcNow = DateTime.UtcNow;

        var payload = new
        {
            embeds = new[]
            {
                new
                {
                    title = sender,
                    description,
                    color = ColorHelper.ColorFromSender(message.Sender, _nameColors),
                    footer = new
                    {
                        text = $"Relayed on {utcNow:dd/MMM/yyyy} at {utcNow:HH:mm} UTC.",
                    },
                },
            },
        };

        return JsonSerializer.Serialize(payload);
    }

    /// <summary>
    /// Combines default webhooks with optional sender-specific overrides.
    /// Duplicates and blank values are removed.
    /// </summary>
    private IReadOnlyList<string> ResolveTargetWebhooks(string sender)
    {
        var uniqueTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string url in _defaultWebhooks)
        {
            if (!string.IsNullOrWhiteSpace(url))
            {
                uniqueTargets.Add(url);
            }
        }

        if (
            !string.IsNullOrWhiteSpace(sender)
            && _senderWebhooks.TryGetValue(sender, out IReadOnlyList<string>? senderTargets)
        )
        {
            foreach (string url in senderTargets)
            {
                if (!string.IsNullOrWhiteSpace(url))
                {
                    uniqueTargets.Add(url);
                }
            }
        }

        return uniqueTargets.ToList();
    }

    /// <summary>
    /// Waits until the next send is allowed for a webhook under local limits.
    /// Limits:
    /// - Burst: max 5 sends in 2 seconds
    /// - Sustained: max 30 sends in 1 minute
    /// </summary>
    private async Task WaitForRateLimitAsync(string url, CancellationToken cancellationToken)
    {
        List<DateTimeOffset> history = _sendHistoryByWebhook.GetOrAdd(
            url,
            _ => new List<DateTimeOffset>()
        );
        string safeUrl = MaskWebhookUrl(url);

        while (!cancellationToken.IsCancellationRequested)
        {
            (TimeSpan wait, string? reason) decision;

            lock (history)
            {
                decision = EvaluateAndReserveSend(history, DateTimeOffset.UtcNow);
            }

            if (decision.wait <= TimeSpan.Zero)
            {
                return;
            }

            Logger.Log(
                $"Rate limit ({decision.reason}): waiting {decision.wait.TotalSeconds:F1}s for '{safeUrl}'."
            );

            RateLimitWaitScheduled?.Invoke(decision.wait);
            await Task.Delay(decision.wait, cancellationToken);
        }
    }

    /// <summary>
    /// Evaluates the current history and either:
    /// - reserves a slot immediately (wait = zero), or
    /// - returns required wait time with a reason.
    /// Must be called under lock(history).
    /// </summary>
    private static (TimeSpan wait, string? reason) EvaluateAndReserveSend(
        List<DateTimeOffset> history,
        DateTimeOffset now
    )
    {
        // Keep only events in the sustained window.
        history.RemoveAll(t => now - t > SustainedWindow);

        if (history.Count >= SustainedLimit)
        {
            TimeSpan wait = history[0] + SustainedWindow - now + RateLimitPadding;
            return (NormalizeWait(wait), $"sustained {SustainedLimit}/min");
        }

        DateTimeOffset burstCutoff = now - BurstWindow;
        List<DateTimeOffset> burstEvents = history.Where(t => t > burstCutoff).ToList();

        if (burstEvents.Count >= BurstLimit)
        {
            DateTimeOffset oldestBurstEvent = burstEvents.Min();
            TimeSpan wait = oldestBurstEvent + BurstWindow - now + RateLimitPadding;
            return (NormalizeWait(wait), $"burst {BurstLimit}/2s");
        }

        // Reserve this send immediately.
        history.Add(now);
        return (TimeSpan.Zero, null);
    }

    private static TimeSpan NormalizeWait(TimeSpan wait)
    {
        return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
    }

    private async Task<bool> PostSingleAsync(
        string url,
        string payload,
        CancellationToken cancellationToken
    )
    {
        string safeUrl = MaskWebhookUrl(url);

        try
        {
            await WaitForRateLimitAsync(url, cancellationToken);

            using var body = new StringContent(payload, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await _httpClient.PostAsync(
                url,
                body,
                cancellationToken
            );

            string responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            Logger.Log(
                $"Discord webhook '{safeUrl}' returned {(int)response.StatusCode} {response.ReasonPhrase}."
            );

            if (!response.IsSuccessStatusCode)
            {
                Logger.Log(
                    $"Discord webhook '{safeUrl}' response preview: {SanitizeForLog(responseBody, FailedResponsePreviewLength)}"
                );
            }

            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Logger.Log($"Discord webhook '{safeUrl}' failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static string MaskWebhookUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return "<invalid-url>";
        }

        string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (
            segments.Length >= 3
            && string.Equals(segments[0], "api", StringComparison.OrdinalIgnoreCase)
            && string.Equals(segments[1], "webhooks", StringComparison.OrdinalIgnoreCase)
        )
        {
            return $"{uri.Scheme}://{uri.Host}/api/webhooks/{segments[2]}/***";
        }

        return uri.GetLeftPart(UriPartial.Authority);
    }

    private static string SanitizeForLog(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        string singleLine = value.ReplaceLineEndings(" ");
        return singleLine.Length <= maxLength ? singleLine : singleLine[..(maxLength - 1)] + "...";
    }
}
