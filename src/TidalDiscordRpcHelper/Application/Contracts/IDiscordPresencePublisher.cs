public interface IDiscordPresencePublisher
{
    Task PublishAsync(PresencePayload payload, CancellationToken cancellationToken);

    Task ClearAsync(CancellationToken cancellationToken);
}
