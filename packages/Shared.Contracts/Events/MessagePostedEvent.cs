namespace Shared.Contracts.Events;

/// <summary>
/// The shared event that gets published to RabbitMQ when someone sends a message.
/// Every other team's microservice listens for this event.
/// This is the "contract" — if you change it, other teams' code breaks.
/// </summary>
public class MessagePostedEvent
{
    public Guid MessageId { get; set; }
    public Guid ChannelId { get; set; }
    public Guid AuthorId { get; set; }
    public required string Content { get; set; }
    public DateTime PostedAt { get; set; }
}