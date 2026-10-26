public sealed record StabilizerResult(StabilizerActionKind Kind, PresencePayload? Payload, string Reason)
{
    public static StabilizerResult None(string reason) => new(StabilizerActionKind.None, null, reason);
    public static StabilizerResult Publish(PresencePayload payload, string reason) => new(StabilizerActionKind.Publish, payload, reason);
    public static StabilizerResult Clear(string reason) => new(StabilizerActionKind.Clear, null, reason);
}
