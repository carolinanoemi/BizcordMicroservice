using System.Collections.Concurrent;

namespace MessagingService.Sagas;

/// <summary>
/// In-memory implementation of saga state storage.
/// In a real system this would be a database, so saga state
/// survives service restarts. For this exercise, in-memory is fine.
/// </summary>
public class InMemorySagaStateRepository : ISagaStateRepository
{
    private readonly ConcurrentDictionary<Guid, BanSagaState> _states = new();

    public Task<BanSagaState?> GetByIdAsync(Guid sagaId)
    {
        _states.TryGetValue(sagaId, out var state);
        return Task.FromResult(state);
    }

    public Task SaveAsync(BanSagaState state)
    {
        _states[state.SagaId] = state;
        return Task.CompletedTask;
    }
}
