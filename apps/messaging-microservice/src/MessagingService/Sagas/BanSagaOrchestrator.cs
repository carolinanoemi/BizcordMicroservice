using MessagingService.Domain.Entities;
using MessagingService.Messaging;
using MessagingService.Repositories;
using Shared.Contracts.Events;

namespace MessagingService.Sagas;

/// <summary>
/// ORCHESTRATOR for the "User gets banned" saga.
///
/// I chose orchestration (not choreography) because the ban workflow
/// has a clear sequence where each step depends on the previous one,
/// and compensation logic needs to know exactly which steps completed.
/// With an orchestrator, all the saga logic lives in one place, making
/// it easy to understand the full flow and debug failures.
///
/// With choreography, each service would react to events independently.
/// That would be harder here because:
/// - Compensation requires knowing which steps completed (state tracking)
/// - The order matters: we must hide messages BEFORE invalidating sessions
/// - Debugging a failed ban would mean checking logs across 3+ services
///
/// The saga state lives in the messaging service because this service
/// is the one that starts the ban process and owns the most complex
/// step (hiding messages and posting system messages).
///
/// SAGA FLOW:
///   InitiateBanUser
///     -> Step 1: Hide messages + post system messages (local)
///     -> Publish MessagesHidden
///     -> Step 2: User Service invalidates sessions (external)
///     -> Receive UserSessionsInvalidated
///     -> Step 3: VOIP Service terminates calls (external)
///     -> Receive VoipSessionsTerminated
///     -> Saga complete!
///
/// FAILURE AT ANY STEP -> compensate all previous steps in reverse
/// </summary>
public class BanSagaOrchestrator
{
    private readonly IMessageClient _messageClient;
    private readonly ISagaStateRepository _sagaRepo;
    private readonly IMessageRepository _messageRepo;
    private readonly ILogger<BanSagaOrchestrator> _logger;

    public BanSagaOrchestrator(
        IMessageClient messageClient,
        ISagaStateRepository sagaRepo,
        IMessageRepository messageRepo,
        ILogger<BanSagaOrchestrator> logger)
    {
        _messageClient = messageClient;
        _sagaRepo = sagaRepo;
        _messageRepo = messageRepo;
        _logger = logger;
    }

    /// <summary>
    /// STEP 1: A moderator initiates the ban.
    /// Hide the user's messages and post system messages in affected channels.
    /// This step is LOCAL (runs in our own service).
    /// </summary>
    public async Task Handle(InitiateBanUser message)
    {
        _logger.LogInformation(
            "Saga {SagaId}: Starting ban for user {UserId}", message.SagaId, message.UserId);

        // Create saga state to track this ban process
        var state = new BanSagaState
        {
            SagaId = message.SagaId,
            UserId = message.UserId,
            ModeratorId = message.ModeratorId,
            Reason = message.Reason
        };

        try
        {
            // Hide all messages from the banned user
            var userMessages = await _messageRepo.GetByAuthorIdAsync(message.UserId);
            foreach (var msg in userMessages.Where(m => !m.IsDeleted))
            {
                msg.IsDeleted = true;
                await _messageRepo.UpdateAsync(msg);
                state.HiddenMessageIds.Add(msg.Id);
            }

            // Post system message in each affected channel
            var channels = userMessages.Select(m => m.ChannelId).Distinct().ToList();
            state.AffectedChannels = channels;

            foreach (var channelId in channels)
            {
                var sysMsg = Message.Create(
                    channelId,
                    message.ModeratorId,
                    "A user has been removed from this channel by a moderator.");
                await _messageRepo.AddAsync(sysMsg);
                state.SystemMessageIds.Add(sysMsg.Id);
            }

            state.MessagesHidden = true;
            await _sagaRepo.SaveAsync(state);

            _logger.LogInformation(
                "Saga {SagaId}: Step 1 complete - hid {Count} messages in {Channels} channels",
                state.SagaId, state.HiddenMessageIds.Count, channels.Count);

            // Tell the next service to do its part
            await _messageClient.PublishAsync(new MessagesHidden
            {
                SagaId = state.SagaId,
                UserId = state.UserId,
                HiddenCount = state.HiddenMessageIds.Count,
                AffectedChannels = channels
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Saga {SagaId}: Step 1 failed", state.SagaId);

            state.IsFailed = true;
            await _sagaRepo.SaveAsync(state);

            // Step 1 failed - nothing external happened yet, just restore locally
            await CompensateMessagesAsync(state);
        }
    }

    /// <summary>
    /// STEP 2 RESULT: User Service reports that sessions were invalidated.
    /// Now ask VOIP to terminate active calls.
    /// </summary>
    public async Task Handle(UserSessionsInvalidated message)
    {
        var state = await _sagaRepo.GetByIdAsync(message.SagaId);
        if (state is null) return;

        state.SessionsInvalidated = true;
        await _sagaRepo.SaveAsync(state);

        _logger.LogInformation(
            "Saga {SagaId}: Step 2 complete - sessions invalidated", state.SagaId);

        // Step 3: Tell VOIP to terminate calls
        // In a real system, this would publish a TerminateVoipSessions command.
        // The VOIP service would respond with VoipSessionsTerminated or VoipTerminationFailed.
        // For this exercise, we simulate it completing:
        await Handle(new VoipSessionsTerminated
        {
            SagaId = state.SagaId,
            UserId = state.UserId
        });
    }

    /// <summary>
    /// STEP 2 FAILURE: User Service could not invalidate sessions.
    /// Must compensate Step 1 (restore hidden messages).
    /// </summary>
    public async Task Handle(SessionInvalidationFailed message)
    {
        var state = await _sagaRepo.GetByIdAsync(message.SagaId);
        if (state is null) return;

        _logger.LogError(
            "Saga {SagaId}: Step 2 failed - {Reason}. Compensating step 1.",
            state.SagaId, message.Reason);

        state.IsFailed = true;
        await _sagaRepo.SaveAsync(state);

        // Compensate step 1: restore messages
        await CompensateMessagesAsync(state);
    }

    /// <summary>
    /// STEP 3 RESULT: VOIP confirmed calls are terminated.
    /// Saga is complete!
    /// </summary>
    public async Task Handle(VoipSessionsTerminated message)
    {
        var state = await _sagaRepo.GetByIdAsync(message.SagaId);
        if (state is null) return;

        state.VoipTerminated = true;
        state.IsCompleted = true;
        state.CompletedAt = DateTime.UtcNow;
        await _sagaRepo.SaveAsync(state);

        _logger.LogInformation(
            "Saga {SagaId}: COMPLETE - user {UserId} fully banned. " +
            "{MsgCount} messages hidden, {ChCount} channels notified.",
            state.SagaId, state.UserId,
            state.HiddenMessageIds.Count, state.AffectedChannels.Count);
    }

    /// <summary>
    /// STEP 3 FAILURE: VOIP could not terminate calls.
    /// Must compensate Step 1 (restore messages) and Step 2 (restore user access).
    /// Note: the call the user was in is probably already disrupted.
    /// We cannot restore the call, only restore their access.
    /// </summary>
    public async Task Handle(VoipTerminationFailed message)
    {
        var state = await _sagaRepo.GetByIdAsync(message.SagaId);
        if (state is null) return;

        _logger.LogError(
            "Saga {SagaId}: Step 3 failed - {Reason}. Compensating steps 1 and 2.",
            state.SagaId, message.Reason);

        state.IsFailed = true;
        await _sagaRepo.SaveAsync(state);

        // Compensate step 2: tell User Service to restore access
        await _messageClient.PublishAsync(new RestoreUserAccess
        {
            SagaId = state.SagaId,
            UserId = state.UserId
        });

        // Compensate step 1: restore messages
        await CompensateMessagesAsync(state);
    }

    /// <summary>
    /// COMPENSATION: Restore hidden messages and delete system messages.
    /// This undoes Step 1. Each sub-step has its own try/catch so one
    /// failed compensation does not block the others.
    /// </summary>
    private async Task CompensateMessagesAsync(BanSagaState state)
    {
        _logger.LogWarning(
            "Saga {SagaId}: Compensating - restoring messages and removing system messages",
            state.SagaId);

        // Undo: delete system messages we posted
        foreach (var msgId in state.SystemMessageIds)
        {
            try
            {
                await _messageRepo.DeleteAsync(msgId);
            }
            catch (Exception ex)
            {
                // Some users may have already seen "user was banned" -
                // we cannot unsee that. Log it and continue.
                _logger.LogError(ex,
                    "Saga {SagaId}: Could not delete system message {MsgId}",
                    state.SagaId, msgId);
            }
        }

        // Undo: restore soft-deleted messages
        foreach (var msgId in state.HiddenMessageIds)
        {
            try
            {
                var msg = await _messageRepo.GetByIdAsync(msgId);
                if (msg != null)
                {
                    msg.IsDeleted = false;
                    await _messageRepo.UpdateAsync(msg);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Saga {SagaId}: Could not restore message {MsgId}",
                    state.SagaId, msgId);
            }
        }

        _logger.LogWarning("Saga {SagaId}: Compensation complete", state.SagaId);
    }
}
