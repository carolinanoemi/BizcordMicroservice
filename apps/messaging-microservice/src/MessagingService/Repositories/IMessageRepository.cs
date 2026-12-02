using MessagingService.Domain.Entities;

namespace MessagingService.Repositories;

public interface IMessageRepository
{
    Task<Message?> GetByIdAsync(Guid id);
    Task<List<Message>> GetByChannelIdAsync(Guid channelId);

    /// <summary>
    /// Get all messages by a specific author. Used by the ban saga
    /// to find and soft-delete all messages from a banned user.
    /// </summary>
    Task<List<Message>> GetByAuthorIdAsync(Guid authorId);

    Task AddAsync(Message message);
    Task UpdateAsync(Message message);
    Task DeleteAsync(Guid id);
}
