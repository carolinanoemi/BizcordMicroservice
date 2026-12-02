namespace MessagingService.Sagas;

/// <summary>
/// Persists saga state between messages.
/// When a message arrives, the orchestrator loads the state by SagaId,
/// updates it, and saves it again. Without this, the orchestrator
/// would not know which steps already completed.
/// </summary>
public interface ISagaStateRepository
{
    Task<BanSagaState?> GetByIdAsync(Guid sagaId);
    Task SaveAsync(BanSagaState state);
}
