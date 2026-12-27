using System.Text.Json;

namespace SpireCodexStats.Upload;

public readonly record struct RunFileIdentity(string Key, string Seed, long StartTime, int PlayerCount);

/// <summary>
/// 从 .run 文件内容里读取对局身份信息。
/// 对局身份键为 “开始时间:种子”，同一局无论文件路径、文件名如何变化都只对应一条记录。
/// </summary>
public static class RunFileInspector
{
    /// <summary>
    /// 返回 false 表示 JSON 暂时无法解析（可能文件还没写完，稍后重试）；
    /// 返回 true 且 skipReason 非空表示这是一局没有实际内容（没有楼层记录）的对局，不需要上传。
    /// </summary>
    public static bool TryRead(string json, out RunFileIdentity identity, out string? skipReason)
    {
        identity = default;
        skipReason = null;

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return false;
        }

        using (doc)
        {
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            long startTime = ReadStartTime(root);
            if (startTime <= 0)
            {
                skipReason = "缺少开始时间（start_time）";
                return true;
            }

            string seed = root.TryGetProperty("seed", out JsonElement seedElement) && seedElement.ValueKind == JsonValueKind.String
                ? seedElement.GetString() ?? ""
                : "";
            int players = root.TryGetProperty("players", out JsonElement playersElement) && playersElement.ValueKind == JsonValueKind.Array
                ? playersElement.GetArrayLength()
                : 0;

            string key = seed.Length > 0 ? $"{startTime}:{seed}" : $"t:{startTime}";
            identity = new RunFileIdentity(key, seed, startTime, players);

            bool hasHistory = root.TryGetProperty("map_point_history", out JsonElement history) &&
                              history.ValueKind == JsonValueKind.Array &&
                              history.GetArrayLength() > 0;
            if (!hasHistory)
            {
                skipReason = "没有楼层记录（未真正开始就结束的对局）";
            }

            return true;
        }
    }

    private static long ReadStartTime(JsonElement root)
    {
        if (!root.TryGetProperty("start_time", out JsonElement element))
        {
            return 0;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out long number))
        {
            return number;
        }

        if (element.ValueKind == JsonValueKind.String && long.TryParse(element.GetString(), out long parsed))
        {
            return parsed;
        }

        return 0;
    }
}