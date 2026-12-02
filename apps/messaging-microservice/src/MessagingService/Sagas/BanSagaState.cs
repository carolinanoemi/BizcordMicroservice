namespace MessagingService.Sagas;

/// <summary>
/// Tracks the state of a single ban saga instance.
/// Each ban gets its own SagaId, so if two moderators ban
/// two users at the same time, each ban has its own state.
///
/// The orchestrator loads this state when a message arrives,
/// updates it, saves it, and decides what to do next.
/// </summary>
public class BanSagaState
{
    public Guid SagaId { get; set; }
    public Guid UserId { get; set; }
    public Guid ModeratorId { get; set; }
    public string Reason { get; set; } = string.Empty;

    // Track which steps have completed
    public bool MessagesHidden { get; set; }
    public bool SessionsInvalidated { get; set; }
    public bool VoipTerminated { get; set; }

    // Track data needed for compensation
    public List<Guid> HiddenMessageIds { get; set; } = new();
    public List<Guid> SystemMessageIds { get; set; } = new();
    public List<Guid> AffectedChannels { get; set; } = new();

    // Saga outcome
    public bool IsCompleted { get; set; }
    public bool IsFailed { get; set; }

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
}
