using System.Text.Json;

public sealed class AnimatedArtworkManifestStore
{
    private readonly string _manifestPath;
    private readonly object _sync = new();
    private Dictionary<string, AnimatedArtworkManifestEntry>? _entries;

    public AnimatedArtworkManifestStore(string manifestPath)
    {
        _manifestPath = manifestPath;
    }

    public AnimatedArtworkManifestEntry? TryGet(string artworkId, string variantKey)
    {
        if (string.IsNullOrWhiteSpace(artworkId) || string.IsNullOrWhiteSpace(variantKey))
        {
            return null;
        }

        lock (_sync)
        {
            var entries = LoadEntriesUnsafe();
            if (!entries.TryGetValue(artworkId, out var entry))
            {
                return null;
            }

            if (!string.Equals(entry.VariantKey, variantKey, StringComparison.Ordinal))
            {
                return null;
            }

            return entry;
        }
    }

    public void Save(AnimatedArtworkManifestEntry entry)
    {
        lock (_sync)
        {
            var entries = LoadEntriesUnsafe();
            entries[entry.ArtworkId] = entry;
            PersistUnsafe(entries);
        }
    }

    private Dictionary<string, AnimatedArtworkManifestEntry> LoadEntriesUnsafe()
    {
        if (_entries is not null)
        {
            return _entries;
        }

        if (!File.Exists(_manifestPath))
        {
            _entries = new Dictionary<string, AnimatedArtworkManifestEntry>(StringComparer.Ordinal);
            return _entries;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(_manifestPath));
            var result = new Dictionary<string, AnimatedArtworkManifestEntry>(StringComparer.Ordinal);

            if (document.RootElement.TryGetProperty("entries", out var entriesElement)
                && entriesElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in entriesElement.EnumerateObject())
                {
                    var artworkId = property.Name;
                    var entryElement = property.Value;
                    var variantKey = entryElement.GetProperty("variantKey").GetString() ?? string.Empty;
                    var objectKey = entryElement.GetProperty("objectKey").GetString() ?? string.Empty;
                    var publicUrl = entryElement.GetProperty("publicUrl").GetString() ?? string.Empty;
                    var updatedAtUtc = entryElement.GetProperty("updatedAtUtc").GetDateTimeOffset();

                    result[artworkId] = new AnimatedArtworkManifestEntry(
                        artworkId,
                        variantKey,
                        objectKey,
                        publicUrl,
                        updatedAtUtc);
                }
            }

            _entries = result;
            return _entries;
        }
        catch
        {
            _entries = new Dictionary<string, AnimatedArtworkManifestEntry>(StringComparer.Ordinal);
            return _entries;
        }
    }

    private void PersistUnsafe(Dictionary<string, AnimatedArtworkManifestEntry> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_manifestPath)!);

        var payload = new
        {
            entries = entries.ToDictionary(
                pair => pair.Key,
                pair => new
                {
                    variantKey = pair.Value.VariantKey,
                    objectKey = pair.Value.ObjectKey,
                    publicUrl = pair.Value.PublicUrl,
                    updatedAtUtc = pair.Value.UpdatedAtUtc
                },
                StringComparer.Ordinal)
        };

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true
        });

        File.WriteAllText(_manifestPath, json);
    }
}
