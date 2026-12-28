using System.Net;
using System.Net.Http.Headers;
using SpireCodexStats.Data;

namespace SpireCodexStats.Net;

public static class SpireCodexFetcher
{
    public const string BaseUrl = "https://spire-codex.com";
    public const string AllVersionsTag = "all";
    public const int MaxConcurrentRequests = 8;
    private const int MaxAttempts = 3;

    private sealed record PlayerBracket(int Players, string Key);

    private sealed record FetchJob(PlayerBracket Bracket, string Mode, string Character)
    {
        public bool IsAllCharacters => string.Equals(Character, StatsScopes.AllCharacters, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record FetchedDataset(FetchJob Job, PlayerDataset Dataset);

    private static readonly PlayerBracket[] PlayerBrackets =
    [
        new(1, "solo"),
        new(2, "2p"),
        new(3, "3p"),
        new(4, "4p")
    ];

    public static async Task<StatsCache> FetchAsync(
        string gameVersion,
        Action<string> logInfo,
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

        var jobs = new List<FetchJob>(StatsScopes.DatasetCount);
        foreach (PlayerBracket bracket in PlayerBrackets)
        {
            foreach (string mode in StatsScopes.Modes)
            {
                foreach (string character in StatsScopes.Characters)
                {
                    jobs.Add(new FetchJob(bracket, mode, character));
                }

                jobs.Add(new FetchJob(bracket, mode, StatsScopes.AllCharacters));
            }
        }

        logInfo(
            $"统计范围：A10 / 所有版本 / 单人·2人·3人·4人 × 标准·极速·恐惧 × {StatsScopes.Characters.Length} 名角色" +
            $"（{StatsScopes.CharacterDatasetCount} 份角色切片 + {StatsScopes.AllCharacterDatasetCount} 份全角色切片，共 {jobs.Count} 份）；当前游戏版本：{normalizedGameVersion}");

        using var gate = new SemaphoreSlim(MaxConcurrentRequests, MaxConcurrentRequests);
        Task<FetchedDataset>[] tasks = jobs
            .Select(job => FetchWithGateAsync(http, gate, job, logInfo, cancellationToken))
            .ToArray();

        FetchedDataset[] fetched = await Task.WhenAll(tasks).ConfigureAwait(false);
        var cache = new StatsCache
        {
            SchemaVersion = StatsScopes.SchemaVersion,
            GameVersion = normalizedGameVersion,
            SiteVersion = AllVersionsTag,
            FetchedAtUtc = DateTimeOffset.UtcNow,
            DataThrough = fetched
                .Select(item => item.Dataset.DataThrough)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .DefaultIfEmpty("")
                .Max(StringComparer.Ordinal) ?? "",
            Datasets = new Dictionary<string, PlayerDataset>(StringComparer.Ordinal)
        };

        foreach (FetchedDataset item in fetched)
        {
            string key = StatsScopes.DatasetKey(item.Job.Bracket.Players, item.Job.Mode, item.Job.Character);
            cache.Datasets[key] = item.Dataset;
        }

        return cache;
    }

    private static async Task<FetchedDataset> FetchWithGateAsync(
        HttpClient http,
        SemaphoreSlim gate,
        FetchJob job,
        Action<string> logInfo,
        CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            PlayerDataset dataset = await FetchDatasetAsync(http, job, logInfo, cancellationToken).ConfigureAwait(false);
            return new FetchedDataset(job, dataset);
        }
        finally
        {
            gate.Release();
        }
    }

    private static async Task<PlayerDataset> FetchDatasetAsync(
        HttpClient http,
        FetchJob job,
        Action<string> logInfo,
        CancellationToken cancellationToken)
    {
        string bracketValue = BuildBracket(job.Bracket.Key, job.Mode);
        string url = BuildCardsUrl(bracketValue, job.Character);
        string label = $"{bracketValue}/{job.Character}";
        Exception? lastError = null;

        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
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

                if (job.IsAllCharacters)
                {
                    if (!string.IsNullOrEmpty(page.Character))
                    {
                        throw new InvalidDataException($"返回角色不匹配：期望全部角色，实际 {page.Character}");
                    }
                }
                else if (!string.Equals(page.Character, job.Character, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"返回角色不匹配：期望 {job.Character}，实际 {page.Character}");
                }

                long runs = page.CharacterRuns > 0 ? page.CharacterRuns : page.TotalRuns;
                logInfo($"已抓取 {label}：{page.Cards.Count} 行，{runs} 局，数据截至 {page.DataThrough}");
                return new PlayerDataset
                {
                    Bracket = page.Bracket,
                    Mode = job.Mode,
                    Character = job.Character,
                    TotalRuns = page.TotalRuns,
                    CharacterRuns = page.CharacterRuns,
                    BaselineWinRate = page.BaselineWinRate,
                    DataThrough = page.DataThrough,
                    Cards = page.Cards
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (attempt < MaxAttempts)
            {
                lastError = ex;
                await Task.Delay(1200 * attempt, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                lastError = ex;
                break;
            }
        }

        throw new InvalidDataException($"抓取 {label} 失败：{lastError?.Message}", lastError);
    }

    public static string BuildBracket(string playerKey, string mode)
    {
        return $"{playerKey}:a10:{mode}";
    }

    public static string BuildCardsUrl(string bracket, string character)
    {
        string url = $"{BaseUrl}/zhs/stats/cards?bracket={Uri.EscapeDataString(bracket)}";
        if (!string.Equals(character, StatsScopes.AllCharacters, StringComparison.OrdinalIgnoreCase))
        {
            url += $"&character={Uri.EscapeDataString(character)}";
        }

        return url;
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
