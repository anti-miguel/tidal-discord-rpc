public static class TimelinePositionProjector
{
    public static TimeSpan? Project(
        SessionPlaybackState playbackState,
        TimeSpan? rawPosition,
        TimeSpan? duration,
        DateTimeOffset lastUpdatedTime,
        double playbackRate,
        DateTimeOffset observedAtUtc)
    {
        if (!rawPosition.HasValue)
        {
            return null;
        }

        var projected = rawPosition.Value;
        if (playbackState == SessionPlaybackState.Playing && playbackRate > 0)
        {
            var elapsed = observedAtUtc - lastUpdatedTime;
            if (elapsed > TimeSpan.Zero)
            {
                projected += TimeSpan.FromTicks((long)(elapsed.Ticks * playbackRate));
            }
        }

        if (projected < TimeSpan.Zero)
        {
            projected = TimeSpan.Zero;
        }

        if (duration.HasValue && projected > duration.Value)
        {
            projected = duration.Value;
        }

        return projected;
    }
}
