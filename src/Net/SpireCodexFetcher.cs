using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SpireCodexStats.Data;

namespace SpireCodexStats.Net;

public static class SpireCodexFetcher
{
    public const string BaseUrl = "https://spire-codex.com";

    private sealed record PlayerBracket(int Players, string Key);

    private static readonly PlayerBracket[] PlayerBrackets =
    [
        new(1, "solo"),
        new(2, "2p"),
        new(3, "3p"),
        new(4, "4p")
    ];

    public static async Task<StatsCache> FetchAsync(
        string gameVersion,
        Func<bool> shouldAbort,
        Action<string> logInfo,
        Action<string> logWarn,
        CancellationToken cancellationToken = default)
    {
        string normalizedGameVersion = NormalizeVersion(gameVersion);
        using HttpClientHandler handler = new()
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true
        };
        using HttpClient http = new(handler)
        {
            Timeout = TimeSpan.FromSeconds(35)
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SpireCodexStats/1.0 (Slay the Spire 2 local mod)");
        http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9");
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

        string? latestSiteVersion = await GetLatestSiteVersionAsync(http, logWarn, cancellationToken).ConfigureAwait(false);
        string primaryVersion = latestSiteVersion ?? normalizedGameVersion;
        logInfo($"站点最新统计版本：{primaryVersion}；当前游戏版本：{normalizedGameVersion}");

        StatsCache cache;
        try
        {
            cache = await FetchForSiteVersionAsync(http, primaryVersion, normalizedGameVersion, shouldAbort, logInfo, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (primaryVersion != normalizedGameVersion && !cancellationToken.IsCancellationRequested)
        {
            logWarn($"抓取站点最新版本 {primaryVersion} 失败，回退到当前游戏版本 {normalizedGameVersion}：{ex.Message}");
            cache = await FetchForSiteVersionAsync(http, normalizedGameVersion, normalizedGameVersion, shouldAbort, logInfo, cancellationToken)
                .ConfigureAwait(false);
        }

        return cache;
    }

    private static async Task<StatsCache> FetchForSiteVersionAsync(
        HttpClient http,
        string siteVersion,
        string gameVersion,
        Func<bool> shouldAbort,
        Action<string> logInfo,
        CancellationToken cancellationToken)
    {
        Task<PlayerDataset>[] tasks = PlayerBrackets
            .Select(bracket => FetchDatasetAsync(http, siteVersion, bracket, shouldAbort, logInfo, cancellationToken))
            .ToArray();

        PlayerDataset[] datasets = await Task.WhenAll(tasks).ConfigureAwait(false);
        var cache = new StatsCache
        {
            SchemaVersion = 1,
            GameVersion = gameVersion,
            SiteVersion = siteVersion,
            FetchedAtUtc = DateTimeOffset.UtcNow,
            DataThrough = datasets.Select(d => d.DataThrough).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d)) ?? "",
            Datasets = new Dictionary<string, PlayerDataset>(StringComparer.Ordinal)
        };

        foreach (PlayerDataset dataset in datasets)
        {
            int players = PlayerBrackets.First(b => dataset.Bracket.StartsWith(b.Key + ":", StringComparison.Ordinal)).Players;
            cache.Datasets[players.ToString(CultureInfo.InvariantCulture)] = dataset;
        }

        return cache;
    }

    private static async Task<PlayerDataset> FetchDatasetAsync(
        HttpClient http,
        string siteVersion,
        PlayerBracket bracket,
        Func<bool> shouldAbort,
        Action<string> logInfo,
        CancellationToken cancellationToken)
    {
        string bracketValue = BuildBracket(bracket.Key, siteVersion);
        string url = BuildCardsUrl(bracketValue);
        Exception? lastError = null;

        for (int attempt = 1; attempt <= 2; attempt++)
        {
            if (shouldAbort())
            {
                throw new OperationCanceledException("游戏已进入对局，取消启动阶段的数据抓取。");
            }

            try
            {
                using HttpResponseMessage response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}：{url}");
                }

                string html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                SiteCardsPage page = SpireCodexParser.ParseCardsPage(html);
                if (!string.Equals(page.Bracket, bracketValue, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"返回分档不匹配：期望 {bracketValue}，实际 {page.Bracket}");
                }

                logInfo($"已抓取 {bracketValue}：{page.Cards.Count} 行，{page.TotalRuns} 局，数据截至 {page.DataThrough}");
                return new PlayerDataset
                {
                    Bracket = page.Bracket,
                    TotalRuns = page.TotalRuns,
                    BaselineWinRate = page.BaselineWinRate,
                    DataThrough = page.DataThrough,
                    Cards = page.Cards
                };
            }
            catch (Exception ex) when (attempt < 2 && !cancellationToken.IsCancellationRequested)
            {
                lastError = ex;
                await Task.Delay(1200, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                lastError = ex;
                break;
            }
        }

        throw new InvalidDataException($"抓取 {bracketValue} 失败：{lastError?.Message}", lastError);
    }

    private static async Task<string?> GetLatestSiteVersionAsync(
        HttpClient http,
        Action<string> logWarn,
        CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(BaseUrl + "/api/runs/versions", cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                logWarn($"读取站点版本列表失败：HTTP {(int)response.StatusCode}");
                return null;
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("stat_versions", out JsonElement versions) &&
                versions.ValueKind == JsonValueKind.Array &&
                versions.GetArrayLength() > 0 &&
                versions[0].ValueKind == JsonValueKind.String)
            {
                string? version = versions[0].GetString();
                return string.IsNullOrWhiteSpace(version) ? null : NormalizeVersion(version);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logWarn($"读取站点版本列表失败：{ex.Message}");
        }

        return null;
    }

    public static string BuildBracket(string playerKey, string siteVersion)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{playerKey}:a10:standard:{NormalizeVersion(siteVersion)}");
    }

    public static string BuildCardsUrl(string bracket)
    {
        return $"{BaseUrl}/zhs/stats/cards?bracket={Uri.EscapeDataString(bracket)}";
    }

    public static string NormalizeVersion(string version)
    {
        string trimmed = version.Trim();
        if (trimmed.Length == 0)
        {
            return "v0.0.0";
        }

        return trimmed[0] is 'v' or 'V' ? "v" + trimmed.Substring(1) : "v" + trimmed;
    }
}
