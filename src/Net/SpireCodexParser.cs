using System.Globalization;
using System.Text;
using System.Text.Json;
using SpireCodexStats.Data;

namespace SpireCodexStats.Net;

public sealed class SiteCardsPage
{
    public string Bracket { get; set; } = "";
    public string Character { get; set; } = "";
    public long TotalRuns { get; set; }
    public long CharacterRuns { get; set; }
    public double? BaselineWinRate { get; set; }
    public string DataThrough { get; set; } = "";
    public Dictionary<string, CardMetrics> Cards { get; set; } = new(StringComparer.Ordinal);
}

public static class SpireCodexParser
{
    private const string CardsDataMarker = "{\"kind\":\"cards\"";

    public static SiteCardsPage ParseCardsPage(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            throw new InvalidDataException("Spire Codex 返回了空页面。");
        }

        string payload = ExtractFlightPayload(html);
        int dataStart = payload.IndexOf(CardsDataMarker, StringComparison.Ordinal);
        if (dataStart < 0)
        {
            throw new InvalidDataException("页面中未找到卡牌统计 RSC 数据。");
        }

        string dataJson = ExtractJsonObject(payload, dataStart);
        using JsonDocument doc = JsonDocument.Parse(dataJson);
        JsonElement root = doc.RootElement;

        if (!TryGetPropertyIgnoreCase(root, "available", out JsonElement availableElement) ||
            availableElement.ValueKind != JsonValueKind.True)
        {
            throw new InvalidDataException("站点未提供该版本/分档的统计数据（available=false）。");
        }

        if (!root.TryGetProperty("rows", out JsonElement rowsObject))
        {
            throw new InvalidDataException("卡牌统计对象缺少 rows 字段。");
        }

        string bracket = GetString(root, "bracket");
        string character = GetString(root, "character");
        string dataThrough = "";
        long totalRuns = 0;
        long characterRuns = 0;
        double? baselineWinRate = null;
        if (TryGetPropertyIgnoreCase(root, "totals", out JsonElement totals) && totals.ValueKind == JsonValueKind.Object)
        {
            totalRuns = GetLong(totals, "totalRuns");
            characterRuns = GetLong(totals, "characterRuns");
            baselineWinRate = GetNullableDouble(totals, "baselineWinRate");
            dataThrough = GetString(totals, "dataThrough");
        }

        if (!rowsObject.TryGetProperty("cols", out JsonElement colsElement) ||
            colsElement.ValueKind != JsonValueKind.Array ||
            !rowsObject.TryGetProperty("rows", out JsonElement rowsElement) ||
            rowsElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("卡牌统计 rows 结构不完整。");
        }

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int columnIndex = 0;
        foreach (JsonElement col in colsElement.EnumerateArray())
        {
            if (col.ValueKind == JsonValueKind.String)
            {
                columns[col.GetString() ?? ""] = columnIndex;
            }

            columnIndex++;
        }

        string[] requiredColumns = ["id", "name"];
        foreach (string required in requiredColumns)
        {
            if (!columns.ContainsKey(required))
            {
                throw new InvalidDataException($"卡牌统计缺少列：{required}");
            }
        }

        // 站点会省略没有数据的可选列（例如某个切片里没有测试卡时没有 beta 列），缺失时按空处理。
        int idColumn = columns["id"];
        int nameColumn = columns["name"];
        int betaColumn = ColumnIndex(columns, "beta");
        int scoreColumn = ColumnIndex(columns, "score");
        int eloColumn = ColumnIndex(columns, "elo");
        int winRateColumn = ColumnIndex(columns, "winRate");
        int pickRateColumn = ColumnIndex(columns, "pickRate");
        int sampleColumn = ColumnIndex(columns, "n");

        var page = new SiteCardsPage
        {
            Bracket = bracket,
            Character = character,
            TotalRuns = totalRuns,
            CharacterRuns = characterRuns,
            BaselineWinRate = baselineWinRate,
            DataThrough = dataThrough
        };

        foreach (JsonElement row in rowsElement.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            JsonElement idElement = GetCell(row, idColumn);
            JsonElement nameElement = GetCell(row, nameColumn);
            if (idElement.ValueKind != JsonValueKind.String || nameElement.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            string id = idElement.GetString() ?? "";
            string rawName = nameElement.GetString() ?? "";
            if (id.Length == 0 || rawName.Length == 0)
            {
                continue;
            }

            bool upgraded = rawName.EndsWith("+", StringComparison.Ordinal);
            string name = upgraded ? rawName.Substring(0, rawName.Length - 1) : rawName;

            JsonElement betaElement = GetCell(row, betaColumn);
            var metric = new CardMetrics
            {
                Id = StatsKeys.NormalizeId(id),
                Name = name,
                Upgraded = upgraded,
                Beta = betaElement.ValueKind == JsonValueKind.True,
                Score = GetNullableDouble(GetCell(row, scoreColumn)),
                Elo = GetNullableDouble(GetCell(row, eloColumn)),
                WinRate = GetNullableDouble(GetCell(row, winRateColumn)),
                PickRate = GetNullableDouble(GetCell(row, pickRateColumn)),
                SampleSize = GetNullableInt(GetCell(row, sampleColumn))
            };

            string key = StatsKeys.ForCard(metric.Id, metric.Upgraded);
            if (page.Cards.TryGetValue(key, out CardMetrics? existing) && !existing.Beta && metric.Beta)
            {
                continue;
            }

            page.Cards[key] = metric;
        }

        if (page.Cards.Count == 0)
        {
            throw new InvalidDataException("卡牌统计行数为 0。");
        }

        return page;
    }

    private static string ExtractFlightPayload(string html)
    {
        const string pushPrefix = "self.__next_f.push(";
        var payload = new StringBuilder(html.Length);
        int searchIndex = 0;
        int found = 0;

        while (true)
        {
            int pushIndex = html.IndexOf(pushPrefix, searchIndex, StringComparison.Ordinal);
            if (pushIndex < 0)
            {
                break;
            }

            int arrayStart = html.IndexOf('[', pushIndex + pushPrefix.Length);
            if (arrayStart < 0)
            {
                break;
            }

            int arrayEnd = FindMatchingPair(html, arrayStart, '[', ']');
            if (arrayEnd < 0)
            {
                break;
            }

            string arrayJson = html.Substring(arrayStart, arrayEnd - arrayStart + 1);
            searchIndex = arrayEnd + 1;

            try
            {
                using JsonDocument pushDoc = JsonDocument.Parse(arrayJson);
                JsonElement push = pushDoc.RootElement;
                if (push.ValueKind == JsonValueKind.Array &&
                    push.GetArrayLength() >= 2 &&
                    push[0].ValueKind == JsonValueKind.Number &&
                    push[0].TryGetInt32(out int kind) && kind == 1 &&
                    push[1].ValueKind == JsonValueKind.String)
                {
                    payload.Append(push[1].GetString());
                    found++;
                }
            }
            catch (JsonException)
            {
                // Ignore non-RSC scripts.
            }
        }

        if (found == 0)
        {
            throw new InvalidDataException("页面中未找到 Next.js RSC 数据。");
        }

        return payload.ToString();
    }

    private static string ExtractJsonObject(string text, int start)
    {
        int end = FindMatchingPair(text, start, '{', '}');
        if (end < 0)
        {
            throw new InvalidDataException("RSC 卡牌 JSON 对象不完整。");
        }

        return text.Substring(start, end - start + 1);
    }

    private static int FindMatchingPair(string text, int start, char open, char close)
    {
        int depth = 0;
        bool inString = false;
        bool escaped = false;

        for (int i = start; i < text.Length; i++)
        {
            char ch = text[i];
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (ch == '\\')
                {
                    escaped = true;
                }
                else if (ch == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (ch == '"')
            {
                inString = true;
            }
            else if (ch == open)
            {
                depth++;
            }
            else if (ch == close)
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private static int ColumnIndex(Dictionary<string, int> columns, string name)
    {
        return columns.TryGetValue(name, out int index) ? index : -1;
    }

    private static JsonElement GetCell(JsonElement row, int index)
    {
        return index >= 0 && index < row.GetArrayLength() ? row[index] : default;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            if (obj.TryGetProperty(name, out value))
            {
                return true;
            }

            foreach (JsonProperty property in obj.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string GetString(JsonElement obj, string name)
    {
        return TryGetPropertyIgnoreCase(obj, name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    private static long GetLong(JsonElement obj, string name)
    {
        if (!TryGetPropertyIgnoreCase(obj, name, out JsonElement value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long integer))
        {
            return integer;
        }

        return value.ValueKind == JsonValueKind.Number ? (long)value.GetDouble() : 0;
    }

    private static double? GetNullableDouble(JsonElement obj, string name)
    {
        return TryGetPropertyIgnoreCase(obj, name, out JsonElement value) ? GetNullableDouble(value) : null;
    }

    private static double? GetNullableDouble(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        return value.TryGetDouble(out double number) && !double.IsNaN(number) && !double.IsInfinity(number)
            ? number
            : null;
    }

    private static int? GetNullableInt(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        if (value.TryGetInt32(out int integer))
        {
            return integer;
        }

        return value.TryGetDouble(out double number) ? (int)Math.Round(number, MidpointRounding.AwayFromZero) : null;
    }
}
