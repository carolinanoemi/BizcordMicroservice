namespace Shared.Contracts.Events;

// =====================================================
// SAGA MESSAGES for "User gets banned mid-conversation"
// =====================================================
// Every message carries a SagaId so we can track which
// ban process each message belongs to.

// --- COMMANDS: tell a service to do something ---

/// <summary>
/// Starts the ban saga. Sent by a moderator action.
/// The messaging service orchestrates the rest.
/// </summary>
public class InitiateBanUser
{
    public Guid SagaId { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid ModeratorId { get; set; }
    public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// Command: tell User Service to restore the user's access.
/// Compensating action for when a later step fails.
/// </summary>
public class RestoreUserAccess
{
    public Guid SagaId { get; set; }
    public Guid UserId { get; set; }
}

// --- EVENTS: something happened ---

/// <summary>
/// Messaging service finished hiding the banned user's messages
/// and posting system messages in the affected channels.
/// </summary>
public class MessagesHidden
{
    public Guid SagaId { get; set; }
    public Guid UserId { get; set; }
    public int HiddenCount { get; set; }
    public List<Guid> AffectedChannels { get; set; } = new();
}

/// <summary>
/// Something went wrong while hiding messages.
/// No compensation needed yet since this is step 1.
/// </summary>
public class HideMessagesFailed
{
    public Guid SagaId { get; set; }
    public Guid UserId { get; set; }
    public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// User Service confirmed: user is banned and sessions are invalidated.
/// </summary>
public class UserSessionsInvalidated
{
    public Guid SagaId { get; set; }
    public Guid UserId { get; set; }
}

/// <summary>
/// User Service failed to invalidate sessions.
/// Must compensate step 1 (restore hidden messages).
/// </summary>
public class SessionInvalidationFailed
{
    public Guid SagaId { get; set; }
    public Guid UserId { get; set; }
    public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// VOIP Service confirmed: active calls terminated.
/// Saga is complete.
/// </summary>
public class VoipSessionsTerminated
{
    public Guid SagaId { get; set; }
    public Guid UserId { get; set; }
}

/// <summary>
/// VOIP Service failed to terminate calls.
/// Must compensate step 1 and 2.
/// </summary>
public class VoipTerminationFailed
{
    public Guid SagaId { get; set; }
    public Guid UserId { get; set; }
    public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// Compensation command: tell Messaging Service to restore
/// the hidden messages and delete system messages.
/// </summary>
public class RestoreHiddenMessages
{
    public Guid SagaId { get; set; }
    public Guid UserId { get; set; }
}
