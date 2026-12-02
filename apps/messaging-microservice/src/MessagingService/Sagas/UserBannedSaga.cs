namespace MessagingService.Sagas;

/// <summary>
/// NOTE: This file contains the original saga analysis from Task 01.
/// The full implementation using messages, state and orchestration
/// is in BanSagaOrchestrator.cs, BanSagaState.cs and
/// Shared.Contracts/Events/BanSagaMessages.cs.
///
/// SAGA DESIGN: "A user gets banned mid-conversation"
///
/// HAPPY PATH:
///   Step 1: Hide messages (Messaging Service - local)
///     Started by:    InitiateBanUser
///     Success:       MessagesHidden
///     Failure:       HideMessagesFailed (saga ends, nothing external to compensate)
///     Compensation:  RestoreHiddenMessages (undo soft-deletes, remove system messages)
///
///   Step 2: Invalidate sessions (User Service - external)
///     Started by:    MessagesHidden
///     Success:       UserSessionsInvalidated
///     Failure:       SessionInvalidationFailed (must compensate step 1)
///     Compensation:  RestoreUserAccess (unban user, restore sessions)
///
///   Step 3: Terminate VOIP calls (VOIP Service - external)
///     Started by:    UserSessionsInvalidated
///     Success:       VoipSessionsTerminated (saga complete!)
///     Failure:       VoipTerminationFailed (must compensate step 1 and 2)
///     Compensation:  None possible - the call is already disrupted
///
/// THE HARD QUESTION:
///   If the ban succeeds (messages hidden, sessions killed) but VOIP
///   termination fails, the user is effectively banned from text but
///   still in a voice call. We compensate by restoring everything
///   (messages + sessions) so the system is consistent, and the
///   moderator can retry the ban when VOIP is available.
///
///   System messages that were already seen by other users cannot be
///   "unseen" - deleting them is the best we can do.
///
/// APPROACH: Orchestration
///   All saga logic lives in BanSagaOrchestrator in the Messaging Service.
///   See BanSagaOrchestrator.cs for the justification.
/// </summary>
public static class UserBannedSagaDesign
{
    // This class is intentionally empty.
    // It documents the saga design for reference.
    // See BanSagaOrchestrator.cs for the implementation.
}
