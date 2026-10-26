using System.Globalization;

public static class ExactStreamFormatter
{
    public static string? Format(ExactStreamInfo? info, ExactStreamFormatMode mode)
    {
        if (info is null)
        {
            return null;
        }

        return mode switch
        {
            ExactStreamFormatMode.Compact => FormatCompact(info),
            ExactStreamFormatMode.Detailed => FormatDetailed(info),
            _ => FormatCompact(info)
        };
    }

    private static string? FormatCompact(ExactStreamInfo info)
    {
        var parts = new List<string>();

        if (!string.IsNullOrWhiteSpace(info.CodecOrContainer))
        {
            parts.Add(info.CodecOrContainer);
        }

        if (info.BitDepth.HasValue)
        {
            parts.Add($"{info.BitDepth.Value}-bit");
        }

        if (info.SampleRateHz.HasValue)
        {
            parts.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{info.SampleRateHz.Value / 1000d:F1} kHz"));
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private static string? FormatDetailed(ExactStreamInfo info)
    {
        var parts = new List<string>();

        if (!string.IsNullOrWhiteSpace(info.CodecOrContainer))
        {
            parts.Add($"Codec: {info.CodecOrContainer}");
        }

        if (info.BitDepth.HasValue)
        {
            parts.Add($"Depth: {info.BitDepth.Value}-bit");
        }

        if (info.SampleRateHz.HasValue)
        {
            parts.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Rate: {info.SampleRateHz.Value:N0} Hz"));
        }

        if (info.Channels.HasValue)
        {
            parts.Add($"Channels: {info.Channels.Value}");
        }

        return parts.Count == 0 ? null : string.Join(" | ", parts);
    }
}
