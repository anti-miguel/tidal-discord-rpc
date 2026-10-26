using DiscordRPC;

public static class DiscordRichPresenceFactory
{
    public static RichPresence Build(PresencePayload payload)
        => Build(payload, new AppOptions());

    public static RichPresence Build(PresencePayload payload, AppOptions options)
    {
        var usesExternalArtwork = ExternalArtworkUrlPolicy.ShouldUseExternalArtworkUrl(payload, options);
        var usesStaticLogo = options.ArtworkMode == ArtworkMode.StaticLogo;
        var largeImageKey = usesExternalArtwork
            ? payload.ArtworkUrl!
            : usesStaticLogo
                ? options.StaticLargeImageKey
                : null;
        var largeImageText = BuildLargeImageText(payload, options, usesExternalArtwork, usesStaticLogo, largeImageKey is not null);

        var presence = new RichPresence
        {
            Type = ActivityType.Listening,
            StatusDisplay = StatusDisplayType.State,
            Details = payload.TrackTitle,
            State = BuildState(payload, options),
            DetailsUrl = NormalizePublicHttpsUrl(payload.TrackUrl),
            StateUrl = NormalizePublicHttpsUrl(payload.ArtistUrl),
            Assets = new Assets
            {
                LargeImageKey = largeImageKey,
                LargeImageText = largeImageText
            }
        };

        if (payload.UsesTimestamps)
        {
            presence.Timestamps = new Timestamps(
                payload.StartedAtUtc!.Value.UtcDateTime,
                payload.EndsAtUtc!.Value.UtcDateTime);
        }

        return presence;
    }

    private static string BuildState(PresencePayload payload, AppOptions options)
    {
        var baseState = payload.ArtistName;

        return payload.PlaybackState == SessionPlaybackState.Paused
            ? $"Paused · {baseState}"
            : baseState;
    }

    private static string? BuildLargeImageText(
        PresencePayload payload,
        AppOptions options,
        bool usesExternalArtwork,
        bool usesStaticLogo,
        bool hasLargeImage)
    {
        if (!hasLargeImage)
        {
            return null;
        }

        if (ShouldDisplayExactStreamInDiscord(options)
            && !string.IsNullOrWhiteSpace(payload.ExactStreamDisplayText))
        {
            return payload.ExactStreamDisplayText;
        }

        if (usesStaticLogo)
        {
            return options.StaticLargeImageText;
        }

        var albumText = string.IsNullOrWhiteSpace(payload.AlbumTitle) ? null : payload.AlbumTitle;

        return options.AlbumDisplayMode switch
        {
            AlbumDisplayMode.Hidden => null,
            AlbumDisplayMode.VisibleLine => usesExternalArtwork ? albumText : null,
            AlbumDisplayMode.AssetHoverHint => usesExternalArtwork ? albumText : null,
            _ => usesExternalArtwork ? albumText : null
        };
    }

    private static bool ShouldDisplayExactStreamInDiscord(AppOptions options)
    {
        return options.ExactStreamDisplayMode == ExactStreamDisplayMode.DiscordOnly
            || options.ExactStreamDisplayMode == ExactStreamDisplayMode.Both;
    }

    private static string? NormalizePublicHttpsUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        return uri.ToString();
    }
}
