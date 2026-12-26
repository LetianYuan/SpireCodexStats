using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace SpireCodexStats.Data;

public sealed class StatsCache
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("gameVersion")]
    public string GameVersion { get; set; } = "";

    [JsonPropertyName("siteVersion")]
    public string SiteVersion { get; set; } = "";

    [JsonPropertyName("fetchedAtUtc")]
    public DateTimeOffset FetchedAtUtc { get; set; }

    [JsonPropertyName("dataThrough")]
    public string DataThrough { get; set; } = "";

    [JsonPropertyName("datasets")]
    public Dictionary<string, PlayerDataset> Datasets { get; set; } = new();

    [JsonIgnore]
    public TimeSpan Age => DateTimeOffset.UtcNow - FetchedAtUtc;

    public bool HasCompleteDatasets()
    {
        for (int players = 1; players <= 4; players++)
        {
            if (!Datasets.TryGetValue(players.ToString(CultureInfo.InvariantCulture), out var dataset) ||
                dataset.Cards.Count == 0)
            {
                return false;
            }
        }

        return true;
    }
}

public sealed class PlayerDataset
{
    [JsonPropertyName("bracket")]
    public string Bracket { get; set; } = "";

    [JsonPropertyName("totalRuns")]
    public long TotalRuns { get; set; }

    [JsonPropertyName("baselineWinRate")]
    public double? BaselineWinRate { get; set; }

    [JsonPropertyName("dataThrough")]
    public string DataThrough { get; set; } = "";

    [JsonPropertyName("cards")]
    public Dictionary<string, CardMetrics> Cards { get; set; } = new();

    private Dictionary<string, CardMetrics>? _looseIdLookup;
    private Dictionary<string, CardMetrics>? _titleLookup;
    private readonly object _lookupGate = new();

    public CardMetrics? Find(string cardId, string? cardTitle, bool upgraded)
    {
        string exactKey = StatsKeys.ForCard(cardId, upgraded);
        if (Cards.TryGetValue(exactKey, out var exact))
        {
            return exact;
        }

        EnsureLookups();

        string suffix = upgraded ? "|1" : "|0";
        string looseId = StatsKeys.LooseId(cardId) + suffix;
        if (_looseIdLookup!.TryGetValue(looseId, out var byLooseId))
        {
            return byLooseId;
        }

        if (!string.IsNullOrWhiteSpace(cardTitle))
        {
            string titleKey = StatsKeys.NormalizeTitle(cardTitle) + suffix;
            if (_titleLookup!.TryGetValue(titleKey, out var byTitle))
            {
                return byTitle;
            }
        }

        return null;
    }

    private void EnsureLookups()
    {
        if (_looseIdLookup != null && _titleLookup != null)
        {
            return;
        }

        lock (_lookupGate)
        {
            if (_looseIdLookup != null && _titleLookup != null)
            {
                return;
            }

            var loose = new Dictionary<string, CardMetrics>(StringComparer.Ordinal);
            var titles = new Dictionary<string, CardMetrics>(StringComparer.Ordinal);
            foreach (var metric in Cards.Values)
            {
                string suffix = metric.Upgraded ? "|1" : "|0";
                loose.TryAdd(StatsKeys.LooseId(metric.Id) + suffix, metric);

                string title = StatsKeys.NormalizeTitle(metric.Name);
                if (title.Length > 0)
                {
                    titles.TryAdd(title + suffix, metric);
                }
            }

            _looseIdLookup = loose;
            _titleLookup = titles;
        }
    }
}

public sealed class CardMetrics
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("upgraded")]
    public bool Upgraded { get; set; }

    [JsonPropertyName("beta")]
    public bool Beta { get; set; }

    [JsonPropertyName("score")]
    public double? Score { get; set; }

    [JsonPropertyName("elo")]
    public double? Elo { get; set; }

    [JsonPropertyName("winRate")]
    public double? WinRate { get; set; }

    [JsonPropertyName("pickRate")]
    public double? PickRate { get; set; }

    [JsonPropertyName("n")]
    public int? SampleSize { get; set; }
}

public static class StatsKeys
{
    public static string ForCard(string cardId, bool upgraded)
    {
        return NormalizeId(cardId) + (upgraded ? "|1" : "|0");
    }

    public static string NormalizeId(string cardId)
    {
        string id = cardId.Trim();
        if (id.StartsWith("CARD.", StringComparison.OrdinalIgnoreCase))
        {
            id = id.Substring(5);
        }

        return id.ToUpperInvariant();
    }

    public static string LooseId(string cardId)
    {
        string normalized = NormalizeId(cardId);
        var builder = new StringBuilder(normalized.Length);
        foreach (char ch in normalized)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    public static string NormalizeTitle(string title)
    {
        var builder = new StringBuilder(title.Length);
        foreach (char ch in title)
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
            }
        }

        return builder.ToString();
    }
}
