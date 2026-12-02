using MessagingService.Domain.Entities;
using MessagingService.DTOs;
using MessagingService.Services;

namespace MessagingService.GraphQL;

/// <summary>
/// GraphQL mutations for messages.
/// Mutations are for operations that CHANGE data (create, update, delete).
/// Queries are for READ-ONLY operations.
/// 
/// This is the BFF (Backend-For-Frontend) pattern:
/// The GraphQL layer sits between the frontend and the REST microservice,
/// shaping data to exactly what the UI needs.
/// 
/// HotChocolate (the GraphQL library) uses the [MutationType] attribute
/// to automatically register these methods as GraphQL mutations.
/// </summary>
[MutationType]
public static class MessageMutation
{
    /// <summary>
    /// Create a new message.
    /// GraphQL mutation example:
    ///   mutation {
    ///     sendMessage(input: { content: "Hello!", channelId: "...", authorId: "..." }) {
    ///       id content postedAt
    ///     }
    ///   }
    /// </summary>
    public static async Task<Message> SendMessage(
        CreateMessageRequest input,
        [Service] IMessageService messageService)
    {
        return await messageService.CreateAsync(input);
    }

    /// <summary>
    /// Edit an existing message.
    /// GraphQL mutation example:
    ///   mutation {
    ///     editMessage(id: "...", input: { content: "Updated text" }) {
    ///       id content editedAt
    ///     }
    ///   }
    /// </summary>
    public static async Task<Message?> EditMessage(
        Guid id,
        UpdateMessageRequest input,
        [Service] IMessageService messageService)
    {
        return await messageService.UpdateAsync(id, input);
    }

    /// <summary>
    /// Delete a message (soft delete).
    /// Returns true if the message was found and deleted, false otherwise.
    /// GraphQL mutation example:
    ///   mutation { deleteMessage(id: "...") }
    /// </summary>
    public static async Task<bool> DeleteMessage(
        Guid id,
        [Service] IMessageService messageService)
    {
        return await messageService.DeleteAsync(id);
    }
}
