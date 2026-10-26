public sealed class TidalSessionMatcher
{
    private readonly HashSet<string> _acceptedAppIds;
    private readonly HashSet<string> _rejectedAppIds;

    public TidalSessionMatcher(AppOptions options)
    {
        _acceptedAppIds = new HashSet<string>(options.AcceptedTidalAppIds, StringComparer.Ordinal);
        _rejectedAppIds = new HashSet<string>(options.RejectedAppIds, StringComparer.Ordinal);
        IsDiscoveryMode = options.IsDiscoveryMode;
    }

    public bool IsDiscoveryMode { get; }

    public SessionMatchDecision Match(SessionObservation observation)
    {
        var sourceAppId = NormalizeAppId(observation.SourceAppId);

        if (_rejectedAppIds.Contains(sourceAppId))
        {
            return new SessionMatchDecision(SessionMatchKind.Rejected, "Source app ID is explicitly rejected.");
        }

        if (_acceptedAppIds.Contains(sourceAppId))
        {
            return new SessionMatchDecision(SessionMatchKind.Accepted, "Source app ID matches configured native TIDAL app ID.");
        }

        if (IsDiscoveryMode)
        {
            return new SessionMatchDecision(SessionMatchKind.Candidate, "Discovery mode is active because no accepted TIDAL app IDs are configured.");
        }

        return new SessionMatchDecision(SessionMatchKind.Rejected, "Source app ID is not in AcceptedTidalAppIds.");
    }

    public static string NormalizeAppId(string sourceAppId)
        => (sourceAppId ?? string.Empty).Trim().ToLowerInvariant();
}
