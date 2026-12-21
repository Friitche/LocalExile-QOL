// Reviewed Simplified Chinese display helper for qolhub.
// The data comes from the generated, self-contained QolHubZhData.cs next to this file.
// Only display names and stat wording are localized; internal ids and gameplay stay upstream.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

internal static class QolHubZh
{
    public sealed record Variant(IReadOnlyList<string> Conditions, string Text, IReadOnlyList<(string Name, int Stat)> Handlers);
    public sealed record Description(IReadOnlyList<string> Stats, IReadOnlyList<Variant> Variants);

    sealed class Payload
    {
        public Dictionary<string, string> Classes { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> Bases { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, Description> Descriptions { get; } = new(StringComparer.Ordinal);
    }

    static readonly Lazy<Payload> Loaded = new(Load, isThreadSafe: true);

    public static string ClassName(string id, string fallback) =>
        Loaded.Value.Classes.TryGetValue(id, out string? name) ? name : fallback;

    public static string BaseName(string id, string fallback) =>
        Loaded.Value.Bases.TryGetValue(id, out string? name) ? name : fallback;

    public static Description? DescriptionFor(string stat) =>
        Loaded.Value.Descriptions.TryGetValue(stat, out Description? description) ? description : null;

    static Payload Load()
    {
        var payload = new Payload();
        using var compressed = new MemoryStream(Convert.FromBase64String(QolHubZhData.Payload));
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        using var document = JsonDocument.Parse(gzip);
        JsonElement root = document.RootElement;
        foreach (JsonProperty property in root.GetProperty("classes").EnumerateObject())
            payload.Classes[property.Name] = property.Value.GetString() ?? property.Name;
        foreach (JsonProperty property in root.GetProperty("bases").EnumerateObject())
            payload.Bases[property.Name] = property.Value.GetString() ?? property.Name;
        foreach (JsonElement row in root.GetProperty("descriptions").EnumerateArray())
        {
            string[] stats = [.. row.GetProperty("stats").EnumerateArray().Select(s => s.GetString() ?? "")];
            var variants = new List<Variant>();
            foreach (JsonElement variant in row.GetProperty("variants").EnumerateArray())
            {
                string[] conditions = [.. variant.GetProperty("when").EnumerateArray().Select(c => c.GetString() ?? "#")];
                string text = variant.GetProperty("text").GetString() ?? "";
                var handlers = new List<(string Name, int Stat)>();
                foreach (JsonElement handler in variant.GetProperty("handlers").EnumerateArray())
                    handlers.Add((handler[0].GetString() ?? "", handler[1].GetInt32()));
                variants.Add(new Variant(conditions, text, handlers));
            }
            var description = new Description(stats, variants);
            foreach (string stat in stats) payload.Descriptions.TryAdd(stat, description);
        }
        return payload;
    }
}
