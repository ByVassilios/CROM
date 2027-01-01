using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Crom.Common;
using Crom.Domain;

namespace Crom.Services;

/// <summary>
/// Hosts an HTTP listener, parses inbound chat payloads, and enqueues messages for Discord delivery.
/// </summary>
public sealed class WebhookRelayService : IDisposable
{
    private readonly WebhookMessageQueue _messageQueue;
    private readonly string _listenUrl;
    private bool _disposed;

    private CancellationTokenSource? _cts;
    private HttpListener? _listener;

    public WebhookMessageQueue MessageQueue => _messageQueue;

    public WebhookRelayService(
        string listenUrl,
        IReadOnlyList<string> webhooks,
        IReadOnlyDictionary<string, int> nameColors,
        IReadOnlyDictionary<string, IReadOnlyList<string>> senderWebhooks,
        HttpClient httpClient
    )
    {
        _listenUrl = listenUrl;

        var discordClient = new DiscordWebhookClient(
            httpClient,
            webhooks,
            nameColors,
            senderWebhooks
        );

        _messageQueue = new WebhookMessageQueue(discordClient);
    }

    /// <summary>
    /// Starts listening for incoming requests and starts the message queue worker.
    /// </summary>
    public bool Start()
    {
        if (_disposed)
        {
            Logger.Log("Relay start skipped because service is disposed.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(_listenUrl))
        {
            Logger.Log("Relay start skipped because listen URL is empty.");
            return false;
        }

        if (_listener is not null)
        {
            Logger.Log("Relay start skipped because listener is already running.");
            return true;
        }

        try
        {
            _cts = new CancellationTokenSource();

            _listener = new HttpListener();
            _listener.Prefixes.Add(_listenUrl);
            _listener.Start();

            _messageQueue.Start();
            _ = Task.Run(() => ListenLoopAsync(_cts.Token));

            Logger.Log($"Listening for chat messages on {_listenUrl}.");
            return true;
        }
        catch (Exception ex)
        {
            Logger.Log($"Relay failed to start: {ex}");
            Stop();
            return false;
        }
    }

    /// <summary>
    /// Stops listener and worker safely. Multiple calls are allowed.
    /// </summary>
    public void Stop()
    {
        if (_disposed)
        {
            return;
        }

        Logger.Log("Stopping relay listener.");

        try
        {
            _messageQueue.Stop();

            _cts?.Cancel();
            _listener?.Stop();
            _listener?.Close();
            _cts?.Dispose();
        }
        catch (Exception ex)
        {
            Logger.Log($"Relay shutdown raised an exception: {ex}");
        }
        finally
        {
            _cts = null;
            _listener = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Stop();
        _messageQueue.Dispose();
        _disposed = true;
    }

    /// <summary>
    /// Accepts requests, validates/parses payloads, and enqueues chat messages.
    /// Status codes:
    /// 202 accepted, 400 invalid payload, 405 unsupported method, 500 server error.
    /// </summary>
    private async Task ListenLoopAsync(CancellationToken cancellationToken)
    {
        Logger.Log("Relay listener loop started.");

        while (!cancellationToken.IsCancellationRequested && _listener is not null)
        {
            HttpListenerContext? context = null;

            try
            {
                context = await _listener.GetContextAsync();

                string? body = await ReadRequestBodyAsync(context.Request);
                if (body is null)
                {
                    await WriteStatusAsync(context.Response, 405);
                    continue;
                }

                if (!TryParseIncomingMessage(body, out ChatMessage message))
                {
                    await WriteStatusAsync(context.Response, 400);
                    continue;
                }

                _messageQueue.Enqueue(message);
                await WriteStatusAsync(context.Response, 202);
            }
            catch (HttpListenerException ex)
            {
                Logger.Log($"Relay listener stopped with HttpListenerException: {ex}");
                break;
            }
            catch (ObjectDisposedException ex)
            {
                Logger.Log($"Relay listener stopped with ObjectDisposedException: {ex}");
                break;
            }
            catch (Exception ex)
            {
                Logger.Log($"Relay listener failed while handling request: {ex}");

                if (context is not null)
                {
                    try
                    {
                        await WriteStatusAsync(context.Response, 500);
                    }
                    catch (Exception responseEx)
                    {
                        Logger.Log($"Failed to write error response: {responseEx}");
                    }
                }
            }
        }

        Logger.Log("Relay listener loop exited.");
    }

    /// <summary>
    /// Supports:
    /// - GET: sender/message via query string (manual browser testing)
    /// - POST: JSON body from request stream
    /// Returns null for unsupported HTTP methods.
    /// </summary>
    private static async Task<string?> ReadRequestBodyAsync(HttpListenerRequest request)
    {
        if (string.Equals(request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase))
        {
            string sender = request.QueryString["sender"] ?? "Unknown";
            string message = request.QueryString["message"] ?? string.Empty;

            return JsonSerializer.Serialize(new { sender, message });
        }

        if (string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
        {
            using var reader = new StreamReader(request.InputStream, request.ContentEncoding);
            return await reader.ReadToEndAsync();
        }

        Logger.Log($"Rejected unsupported HTTP method '{request.HttpMethod}'.");
        return null;
    }

    /// <summary>
    /// Parses incoming JSON payload into ChatMessage.
    /// Enhanced (ToT!Chat V2) sends charname/content, with an ID in sender.
    /// The older format sends the name in sender and the text in message.
    /// Missing sender/message defaults to safe values.
    /// </summary>
    private static bool TryParseIncomingMessage(string body, out ChatMessage message)
    {
        message = new ChatMessage("Unknown", string.Empty);

        try
        {
            using JsonDocument document = JsonDocument.Parse(EscapeRawControlCharacters(body));
            JsonElement root = document.RootElement;

            string? sender = ReadFirstText(root, "charname", "sender");
            string? text = ReadFirstText(root, "content", "message");

            if (sender is null || text is null)
            {
                string fields = string.Join(", ", root.EnumerateObject().Select(p => p.Name));
                Logger.Log($"Incoming message has no name or text. Fields received: {fields}");
            }

            message = new ChatMessage(sender ?? "Unknown", text ?? string.Empty);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Log(
                $"Failed to parse incoming body (length={body.Length}): {ex.GetType().Name}"
            );
            return false;
        }
    }

    /// <summary>
    /// Multi-line chat can arrive with raw line breaks inside JSON strings, which is invalid JSON.
    /// Escapes control characters inside quoted strings only; valid JSON is unchanged.
    /// </summary>
    private static string EscapeRawControlCharacters(string body)
    {
        return Regex.Replace(
            body,
            @"""(?:[^""\\]|\\.)*""",
            text => Regex.Replace(text.Value, @"[\x00-\x1F]", c => $"\\u{(int)c.Value[0]:x4}")
        );
    }

    private static string? ReadFirstText(JsonElement root, params string[] names)
    {
        foreach (string name in names)
        {
            if (
                root.TryGetProperty(name, out JsonElement element)
                && element.ValueKind == JsonValueKind.String
                && element.GetString() is string value
                && !string.IsNullOrWhiteSpace(value)
            )
            {
                return value;
            }
        }

        return null;
    }

    private static Task WriteStatusAsync(HttpListenerResponse response, int statusCode)
    {
        response.StatusCode = statusCode;
        response.Close();
        return Task.CompletedTask;
    }
}
