using Polly;
using Polly.CircuitBreaker;

namespace MessagingService.Messaging;

/// <summary>
/// A wrapper around the real RabbitMQ message client that adds reliability.
/// Instead of calling RabbitMQ directly, this class uses Polly policies
/// to handle failures gracefully:
///
/// 1. TIMEOUT: If RabbitMQ does not respond within 5 seconds, give up
///    instead of hanging forever and blocking the HTTP request.
///
/// 2. RETRY: If publish fails, try again up to 3 times with increasing
///    wait times (1s, 2s, 4s). This handles short network glitches.
///
/// 3. CIRCUIT BREAKER: If 5 publishes fail in a row within 30 seconds,
///    stop trying for 30 seconds. This prevents flooding a downed
///    RabbitMQ server with requests and lets it recover.
///
/// If all retries fail, the exception is caught and logged.
/// The message is still saved in the database - only the event is lost.
/// This is a tradeoff: we prefer saving the message over failing the
/// entire request just because RabbitMQ is temporarily down.
/// </summary>
public class ResilientMessageClient : IMessageClient
{
    private readonly IMessageClient _inner;
    private readonly ILogger<ResilientMessageClient> _logger;
    private readonly IAsyncPolicy _policy;

    public ResilientMessageClient(
        RabbitMqMessageClient inner,
        ILogger<ResilientMessageClient> logger)
    {
        _inner = inner;
        _logger = logger;

        // Timeout policy: give up after 5 seconds
        var timeout = Policy.TimeoutAsync(
            TimeSpan.FromSeconds(5));

        // Retry policy: try up to 3 times with exponential backoff
        // 1st retry after 1 second, 2nd after 2 seconds, 3rd after 4 seconds
        var retry = Policy
            .Handle<Exception>()
            .WaitAndRetryAsync(
                retryCount: 3,
                sleepDurationProvider: attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt - 1)),
                onRetry: (exception, delay, attempt, _) =>
                {
                    _logger.LogWarning(
                        "RabbitMQ publish attempt {Attempt} failed, retrying in {Delay}s: {Message}",
                        attempt, delay.TotalSeconds, exception.Message);
                });

        // Circuit breaker: after 5 failures in 30 seconds, stop trying for 30 seconds
        var circuitBreaker = Policy
            .Handle<Exception>()
            .CircuitBreakerAsync(
                exceptionsAllowedBeforeBreaking: 5,
                durationOfBreak: TimeSpan.FromSeconds(30),
                onBreak: (exception, duration) =>
                {
                    _logger.LogError(
                        "Circuit breaker OPEN - RabbitMQ is down. Pausing publishes for {Duration}s",
                        duration.TotalSeconds);
                },
                onReset: () =>
                {
                    _logger.LogInformation("Circuit breaker CLOSED - RabbitMQ connection restored");
                });

        // Combine policies: timeout wraps retry wraps circuit breaker
        // Order matters: circuit breaker is checked first, then retry, then timeout per attempt
        _policy = Policy.WrapAsync(retry, circuitBreaker, timeout);
    }

    public async Task PublishAsync<T>(T message) where T : class
    {
        try
        {
            await _policy.ExecuteAsync(() => _inner.PublishAsync(message));
        }
        catch (BrokenCircuitException)
        {
            // Circuit breaker is open - RabbitMQ has been down for a while.
            // Log it but do not crash the request. The message is already
            // saved in the database, we just cannot notify other services.
            _logger.LogError(
                "Circuit breaker is open - skipping publish of {EventType}. " +
                "Message is saved but other services will not be notified.",
                typeof(T).Name);
        }
        catch (Exception ex)
        {
            // All retries failed. Log the error but do not crash the request.
            // The message is saved in the database, only the event is lost.
            _logger.LogError(ex,
                "Failed to publish {EventType} after all retries. " +
                "Message is saved but other services will not be notified.",
                typeof(T).Name);
        }
    }

    public async Task SubscribeAsync<T>(string subscriptionId, Func<T, Task> onMessage) where T : class
    {
        // Subscribe does not need retry - it runs once at startup
        await _inner.SubscribeAsync(subscriptionId, onMessage);
    }

    public void Dispose()
    {
        _inner.Dispose();
    }
}
