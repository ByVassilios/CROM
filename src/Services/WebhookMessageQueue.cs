using System.Collections.Concurrent;
using Crom.Common;
using Crom.Domain;

namespace Crom.Services;

/// <summary>
/// A queued message item with the time it entered the queue.
/// </summary>
public sealed record QueueEntry(ChatMessage Message, DateTimeOffset EnqueuedAt);

/// <summary>
/// Single-consumer background queue that sends chat messages through DiscordWebhookClient.
/// Responsibilities:
/// 1) Buffer incoming messages.
/// 2) Process messages in order.
/// 3) Expose queue snapshot with rough ETA for UI display.
/// </summary>
public sealed class WebhookMessageQueue : IDisposable
{
    private readonly ConcurrentQueue<QueueEntry> _queue = new();
    private readonly DiscordWebhookClient _client;
    private readonly SemaphoreSlim _signal = new(0);

    // Protects processing-state fields used for ETA calculations.
    private readonly object _stateLock = new();

    private CancellationTokenSource _cts = new();
    private Task? _processingTask;
    private bool _disposed;

    // State used by GetSnapshot() ETA estimation.
    private bool _isProcessing;
    private DateTimeOffset _currentMessageStartedAt = DateTimeOffset.MinValue;
    private DateTimeOffset _rateLimitDelayUntil = DateTimeOffset.MinValue;

    // Approximate average processing time per message for queue ETA display.
    private const double SecondsPerMessage = 0.4;

    public WebhookMessageQueue(DiscordWebhookClient client)
    {
        _client = client;
        _client.RateLimitWaitScheduled += OnRateLimitWaitScheduled;
    }

    /// <summary>
    /// Current queued item count (approximate under concurrency).
    /// </summary>
    public int Count => _queue.Count;

    /// <summary>
    /// Enqueues a message for background processing.
    /// </summary>
    public void Enqueue(ChatMessage message)
    {
        _queue.Enqueue(new QueueEntry(message, DateTimeOffset.UtcNow));
        _signal.Release(); // Wake processing loop if waiting.
        Logger.Log($"Queued message from '{message.Sender}'. Queue depth: {_queue.Count}.");
    }

    /// <summary>
    /// Returns a stable snapshot of queued items and a rough wait estimate for each item.
    /// </summary>
    public IReadOnlyList<(QueueEntry Entry, TimeSpan EstimatedWait)> GetSnapshot()
    {
        QueueEntry[] items = _queue.ToArray();
        var result = new List<(QueueEntry, TimeSpan)>(items.Length);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        TimeSpan currentProcessingWait = GetCurrentProcessingWait(now);

        for (int i = 0; i < items.Length; i++)
        {
            double estimatedSeconds = currentProcessingWait.TotalSeconds + (i * SecondsPerMessage);
            result.Add((items[i], TimeSpan.FromSeconds(Math.Max(0, estimatedSeconds))));
        }

        return result;
    }

    /// <summary>
    /// Starts background processing if not already running.
    /// </summary>
    public void Start()
    {
        ThrowIfDisposed();

        if (_processingTask is not null && !_processingTask.IsCompleted)
        {
            return;
        }

        // Recreate CTS if Stop() was called previously.
        if (_cts.IsCancellationRequested)
        {
            _cts.Dispose();
            _cts = new CancellationTokenSource();
        }

        _processingTask = Task.Run(() => ProcessLoopAsync(_cts.Token));
        Logger.Log("Webhook message queue started.");
    }

    /// <summary>
    /// Stops background processing and waits briefly for it to exit.
    /// </summary>
    public void Stop()
    {
        if (_disposed)
        {
            return;
        }

        _cts.Cancel();
        _signal.Release(); // Ensure WaitAsync unblocks quickly.

        try
        {
            _processingTask?.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // Expected if task exits through cancellation.
        }

        Logger.Log($"Webhook message queue stopped. {_queue.Count} message(s) remaining in queue.");
    }

    /// <summary>
    /// Main background loop: wait for work, dequeue one item, send it, repeat.
    /// </summary>
    private async Task ProcessLoopAsync(CancellationToken cancellationToken)
    {
        Logger.Log("Webhook message queue processing loop started.");

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await _signal.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (!_queue.TryDequeue(out QueueEntry? entry))
            {
                continue;
            }

            try
            {
                MarkProcessingStart();
                await _client.PostMessageAsync(entry.Message, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Logger.Log($"Failed to send queued message from '{entry.Message.Sender}': {ex}");
            }
            finally
            {
                MarkProcessingEnd();
            }
        }

        Logger.Log("Webhook message queue processing loop exited.");
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Stop();
        _disposed = true;

        _client.RateLimitWaitScheduled -= OnRateLimitWaitScheduled;
        _cts.Dispose();
        _signal.Dispose();
    }

    /// <summary>
    /// Called by DiscordWebhookClient when it schedules a local rate-limit delay.
    /// We keep the furthest delay end so UI ETA stays realistic.
    /// </summary>
    private void OnRateLimitWaitScheduled(TimeSpan wait)
    {
        if (wait <= TimeSpan.Zero)
        {
            return;
        }

        DateTimeOffset delayUntil = DateTimeOffset.UtcNow + wait;

        lock (_stateLock)
        {
            if (delayUntil > _rateLimitDelayUntil)
            {
                _rateLimitDelayUntil = delayUntil;
            }
        }
    }

    private void MarkProcessingStart()
    {
        lock (_stateLock)
        {
            _isProcessing = true;
            _currentMessageStartedAt = DateTimeOffset.UtcNow;
            _rateLimitDelayUntil = DateTimeOffset.MinValue;
        }
    }

    private void MarkProcessingEnd()
    {
        lock (_stateLock)
        {
            _isProcessing = false;
            _currentMessageStartedAt = DateTimeOffset.MinValue;
            _rateLimitDelayUntil = DateTimeOffset.MinValue;
        }
    }

    /// <summary>
    /// Computes remaining time for currently processing work:
    /// max(estimated processing time left, known rate-limit delay left).
    /// </summary>
    private TimeSpan GetCurrentProcessingWait(DateTimeOffset now)
    {
        lock (_stateLock)
        {
            if (!_isProcessing)
            {
                return TimeSpan.Zero;
            }

            TimeSpan processingRemaining =
                TimeSpan.FromSeconds(SecondsPerMessage) - (now - _currentMessageStartedAt);
            if (processingRemaining < TimeSpan.Zero)
            {
                processingRemaining = TimeSpan.Zero;
            }

            TimeSpan rateLimitRemaining =
                _rateLimitDelayUntil > now ? _rateLimitDelayUntil - now : TimeSpan.Zero;

            return processingRemaining > rateLimitRemaining
                ? processingRemaining
                : rateLimitRemaining;
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(WebhookMessageQueue));
        }
    }
}
