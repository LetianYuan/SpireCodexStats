using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SpireCodexStats.Net;

public sealed record RunUploadOutcome(
    bool Success,
    int StatusCode,
    bool Duplicate,
    string? RunHash,
    string? Url,
    string? Message)
{
    public bool Transient => StatusCode == 0 || StatusCode == 408 || StatusCode == 429 || StatusCode >= 500;
}

/// <summary>
/// Spire Codex 对局上传接口：POST https://spire-codex.com/api/runs
/// 请求体为游戏 .run 文件的原始 JSON（与官方 Mod 的提交方式一致），
/// 可选查询参数 sts2_version、steam_id（仅作提示，不带登录令牌时服务器按匿名对局入库）。
/// </summary>
public sealed class SpireCodexRunClient : IDisposable
{
    public const string RunsEndpoint = "https://spire-codex.com/api/runs";

    private readonly HttpClient _http;

    public SpireCodexRunClient(string? userAgent = null)
    {
        HttpClientHandler handler = new()
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true
        };
        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent ?? "SpireCodexStats/1.0 (Slay the Spire 2 local mod)");
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public async Task<RunUploadOutcome> UploadAsync(
        string runJson,
        string gameVersion,
        string? steamId,
        CancellationToken cancellationToken = default)
    {
        string url = BuildUrl(gameVersion, steamId);
        try
        {
            using StringContent content = new(runJson, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await _http.PostAsync(url, content, cancellationToken).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return Parse(body, (int)response.StatusCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new RunUploadOutcome(false, 0, false, null, null, ex.Message);
        }
    }

    public static string BuildUrl(string gameVersion, string? steamId)
    {
        string url = RunsEndpoint + "?sts2_version=" + Uri.EscapeDataString(gameVersion);
        if (!string.IsNullOrEmpty(steamId))
        {
            url += "&steam_id=" + Uri.EscapeDataString(steamId);
        }

        return url;
    }

    private static RunUploadOutcome Parse(string body, int statusCode)
    {
        bool success = statusCode is >= 200 and < 300;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new RunUploadOutcome(success, statusCode, false, null, null, Truncate(body, 200));
            }

            if (root.TryGetProperty("success", out JsonElement successElement) && successElement.ValueKind == JsonValueKind.False)
            {
                success = false;
            }

            bool duplicate = root.TryGetProperty("duplicate", out JsonElement duplicateElement) &&
                             duplicateElement.ValueKind == JsonValueKind.True;
            string? runHash = ReadText(root, "run_hash") ?? ReadText(root, "run_id");
            string? url = ReadText(root, "url");
            string? message = ReadText(root, "detail") ?? ReadText(root, "error") ?? ReadText(root, "message");
            return new RunUploadOutcome(success, statusCode, duplicate, runHash, url, message);
        }
        catch (JsonException)
        {
            return new RunUploadOutcome(success, statusCode, false, null, null, Truncate(body, 200));
        }
    }

    private static string? ReadText(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out JsonElement element))
        {
            return null;
        }

        string? text = element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => element.GetRawText()
        };

        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static string Truncate(string text, int max)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        string singleLine = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return singleLine.Length <= max ? singleLine : singleLine.Substring(0, max) + "…";
    }

    public void Dispose()
    {
        _http.Dispose();
    }
}