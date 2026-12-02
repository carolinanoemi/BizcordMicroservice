using MessagingService.Domain.Entities;
using MessagingService.Services;

namespace MessagingService.GraphQL;

/// <summary>
/// GraphQL queries for messages.
/// This is the "presentation layer" - it takes requests from frontend
/// clients and forwards them to our existing IMessageService.
/// 
/// HotChocolate (the GraphQL library) uses the [QueryType] attribute
/// to automatically register these methods as GraphQL queries.
/// 
/// The frontend can now ask for EXACTLY the fields it needs, e.g.:
///   query { messagesByChannel(channelId: "...") { content authorId } }
/// Instead of REST where the API always returns ALL fields.
/// </summary>
[QueryType]
public static class MessageQuery
{
    /// <summary>
    /// Get a single message by its ID.
    /// GraphQL query example:
    ///   query { messageById(id: "some-guid") { id content authorId postedAt } }
    /// </summary>
    public static async Task<Message?> GetMessageById(
        Guid id,
        [Service] IMessageService messageService)
    {
        return await messageService.GetByIdAsync(id);
    }

    /// <summary>
    /// Get all messages in a specific channel.
    /// This is probably the most-used query - the frontend calls this
    /// when a user opens a channel to load the conversation.
    /// 
    /// GraphQL query example:
    ///   query { messagesByChannel(channelId: "some-guid") { id content authorId postedAt } }
    /// </summary>
    public static async Task<List<Message>> GetMessagesByChannel(
        Guid channelId,
        [Service] IMessageService messageService)
    {
        return await messageService.GetByChannelIdAsync(channelId);
    }
}
