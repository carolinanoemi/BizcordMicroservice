using MessagingService.Messaging;
using MessagingService.Repositories;

namespace MessagingService.Sagas;

/// <summary>
/// Saga: A user gets banned mid-conversation.
///
/// When a moderator bans a user, the system must do several things
/// across multiple services. This saga coordinates those steps and
/// knows how to undo (compensate) each one if a later step fails.
///
/// TRANSACTION STEPS (what happens when a user is banned):
///   Step 1: Soft-delete all messages from the banned user
///   Step 2: Post a system message in each affected channel
///   Step 3: Publish a UserBannedEvent so other services can react
///           (e.g. User Service invalidates sessions, VOIP terminates calls)
///
/// COMPENSATING TRANSACTIONS (undo if something fails):
///   Undo Step 2: Delete the system messages we posted
///   Undo Step 1: Restore the soft-deleted messages (set IsDeleted = false)
///
/// THE HARD QUESTION:
///   If the ban succeeds and system messages are posted, but the
///   UserBannedEvent fails to publish (RabbitMQ is down), the user's
///   messages are hidden and channels show "user was banned" - but
///   the User Service never invalidated their sessions, so the user
///   can still log in and see they are "banned" in channels but
///   still have access. We choose to: roll back the messaging changes
///   and log an error, so the system stays consistent until the ban
///   can be retried when RabbitMQ is back up.
///
///   Also: system messages that were already seen by other users
///   cannot be "unseen" - deleting them is the best we can do,
///   but some users may have already read "User X was banned."
/// </summary>
public class UserBannedSaga
{
    private readonly ILogger<UserBannedSaga> _logger;

    // Track which steps completed so we know what to compensate
    private readonly List<string> _completedSteps = new();

    // Track IDs of system messages we posted, so we can delete them
    private readonly List<Guid> _systemMessageIds = new();

    // Track IDs of messages we soft-deleted, so we can restore them
    private readonly List<Guid> _deletedMessageIds = new();

    public UserBannedSaga(ILogger<UserBannedSaga> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Execute the full ban saga. Returns true if all steps succeeded,
    /// false if something failed and compensation was triggered.
    /// </summary>
    public async Task<BanSagaResult> ExecuteAsync(
        Guid userId,
        Guid moderatorId,
        IMessageRepository repository,
        IMessageClient messageClient)
    {
        try
        {
            // === STEP 1: Soft-delete all messages from the banned user ===
            _logger.LogInformation(
                "Saga Step 1: Soft-deleting messages for banned user {UserId}", userId);

            var userMessages = await repository.GetByAuthorIdAsync(userId);
            foreach (var message in userMessages.Where(m => !m.IsDeleted))
            {
                message.IsDeleted = true;
                await repository.UpdateAsync(message);
                _deletedMessageIds.Add(message.Id);
            }
            _completedSteps.Add("SoftDeleteMessages");

            _logger.LogInformation(
                "Saga Step 1 complete: Soft-deleted {Count} messages", _deletedMessageIds.Count);

            // === STEP 2: Post system message in each affected channel ===
            _logger.LogInformation(
                "Saga Step 2: Posting system messages in affected channels");

            var affectedChannels = userMessages
                .Select(m => m.ChannelId)
                .Distinct();

            foreach (var channelId in affectedChannels)
            {
                var systemMessage = Domain.Entities.Message.Create(
                    channelId,
                    moderatorId,
                    $"A user has been removed from this channel by a moderator.");
                await repository.AddAsync(systemMessage);
                _systemMessageIds.Add(systemMessage.Id);
            }
            _completedSteps.Add("PostSystemMessages");

            _logger.LogInformation(
                "Saga Step 2 complete: Posted {Count} system messages", _systemMessageIds.Count);

            // === STEP 3: Publish event so other services can react ===
            _logger.LogInformation(
                "Saga Step 3: Publishing UserBannedEvent to RabbitMQ");

            await messageClient.PublishAsync(new UserBannedEvent
            {
                UserId = userId,
                BannedBy = moderatorId,
                BannedAt = DateTime.UtcNow,
                AffectedChannels = affectedChannels.ToList(),
                DeletedMessageCount = _deletedMessageIds.Count
            });
            _completedSteps.Add("PublishEvent");

            _logger.LogInformation("Saga completed successfully - user {UserId} banned", userId);

            return new BanSagaResult
            {
                Success = true,
                DeletedMessageCount = _deletedMessageIds.Count,
                AffectedChannelCount = _systemMessageIds.Count
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Saga failed at step after [{Steps}] - starting compensation",
                string.Join(", ", _completedSteps));

            await CompensateAsync(repository);

            return new BanSagaResult
            {
                Success = false,
                FailedAtStep = _completedSteps.Count + 1,
                Error = ex.Message
            };
        }
    }

    /// <summary>
    /// Compensating transactions - undo completed steps in reverse order.
    /// Each compensation is wrapped in its own try/catch because a failed
    /// compensation should not prevent other compensations from running.
    /// </summary>
    private async Task CompensateAsync(IMessageRepository repository)
    {
        _logger.LogWarning("Starting compensation for {Count} completed steps", _completedSteps.Count);

        // Compensate in REVERSE order (last completed step first)

        // --- Undo Step 2: Delete the system messages we posted ---
        if (_completedSteps.Contains("PostSystemMessages"))
        {
            try
            {
                _logger.LogWarning(
                    "Compensating Step 2: Deleting {Count} system messages", _systemMessageIds.Count);

                foreach (var messageId in _systemMessageIds)
                {
                    await repository.DeleteAsync(messageId);
                }

                // NOTE: Some users may have already seen "user was banned"
                // messages before we deleted them. We cannot unsee that.
                // This is an accepted inconsistency we log for operators.
                _logger.LogWarning(
                    "Compensation note: {Count} system messages deleted, " +
                    "but some users may have already seen them",
                    _systemMessageIds.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "COMPENSATION FAILED for Step 2 - system messages may remain in channels");
            }
        }

        // --- Undo Step 1: Restore soft-deleted messages ---
        if (_completedSteps.Contains("SoftDeleteMessages"))
        {
            try
            {
                _logger.LogWarning(
                    "Compensating Step 1: Restoring {Count} soft-deleted messages",
                    _deletedMessageIds.Count);

                foreach (var messageId in _deletedMessageIds)
                {
                    var message = await repository.GetByIdAsync(messageId);
                    if (message != null)
                    {
                        message.IsDeleted = false;
                        await repository.UpdateAsync(message);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "COMPENSATION FAILED for Step 1 - some messages may remain deleted");
            }
        }

        _logger.LogWarning("Compensation complete");
    }
}

/// <summary>
/// Event published to RabbitMQ so other services know a user was banned.
/// User Service listens: invalidates sessions, marks user as banned.
/// VOIP Service listens: terminates active calls for this user.
/// </summary>
public class UserBannedEvent
{
    public Guid UserId { get; set; }
    public Guid BannedBy { get; set; }
    public DateTime BannedAt { get; set; }
    public List<Guid> AffectedChannels { get; set; } = new();
    public int DeletedMessageCount { get; set; }
}

/// <summary>
/// Result of running the ban saga.
/// </summary>
public class BanSagaResult
{
    public bool Success { get; set; }
    public int DeletedMessageCount { get; set; }
    public int AffectedChannelCount { get; set; }
    public int? FailedAtStep { get; set; }
    public string? Error { get; set; }
}
