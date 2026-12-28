using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using MegaCrit.Sts2.Core.Logging;
using SpireCodexStats.Game;
using SpireCodexStats.Net;

namespace SpireCodexStats.Data;

public readonly record struct CardStatDisplay(
    string Score,
    string WinRate,
    string PickRate,
    string Elo,
    bool HasData,
    bool Upgraded,
    int PlayerCount);

public static class StatsManager
{
    private static readonly TimeSpan CacheMaxAge = TimeSpan.FromHours(24);

    private static readonly JsonSerializerOptions CacheJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly object SaveGate = new();
    private static volatile StatsCache? _cache;
    private static string _cachePath = "";
    private static string _seedPath = "";
    private static string _gameVersion = "v0.0.0";
    private static int _refreshAttempted;

    public static event Action? DataChanged;

    public static StatsCache? CurrentCache => _cache;
    public static string CachePath => _cachePath;
    public static string GameVersion => _gameVersion;

    public static void Initialize()
    {
        _gameVersion = GameInfo.GetGameVersion();
        string modDirectory = Path.GetDirectoryName(typeof(StatsManager).Assembly.Location) ?? AppContext.BaseDirectory;
        _seedPath = Path.Combine(modDirectory, "seed.json");
        _cachePath = Path.Combine(Godot.OS.GetUserDataDir(), "SpireCodexStats", "cards-cache.json");

        StatsCache? diskCache = TryLoadFile(_cachePath, "本地缓存", logErrors: true);
        bool diskCacheMatches = IsUsableCache(diskCache, _gameVersion);

        StatsCache? seed = null;
        bool seedUsed = false;

        if (diskCacheMatches)
        {
            _cache = diskCache;
        }
        else
        {
            seed = TryLoadFile(_seedPath, "随 Mod 附带种子数据", logErrors: false);
            if (IsUsableCache(seed, _gameVersion))
            {
                _cache = seed;
                seedUsed = true;
            }
            else
            {
                _cache = null;
            }
        }

        bool stale = diskCacheMatches && diskCache!.Age > CacheMaxAge;
        bool needsRefresh = !diskCacheMatches || stale;

        string source;
        if (diskCacheMatches)
        {
            source = stale ? "缓存（已过期，继续使用直到刷新完成）" : "缓存";
        }
        else if (seedUsed)
        {
            source = diskCache == null ? "内置 seed.json（无可用缓存）" : "内置 seed.json（缓存不可用）";
        }
        else
        {
            source = "无可用数据（界面先显示 '-'）";
        }

        MainFile.Logger.Info(
            $"[数据] 游戏版本 {_gameVersion}，加载来源：{source}" +
            (_cache != null ? $"，版本范围 {DescribeVersionScope(_cache.SiteVersion)}，抓取时间 {_cache.FetchedAtUtc:O}，{DescribeCache(_cache)}" : ""));

        if (needsRefresh)
        {
            string reason = diskCacheMatches
                ? $"缓存已超过 {CacheMaxAge.TotalHours:0} 小时"
                : DescribeUnusableCache(diskCache);
            MainFile.Logger.Info($"[数据] 启动时自动刷新：{reason}");
            StartRefreshInBackground();
        }
        else
        {
            MainFile.Logger.Info("[数据] 缓存可用且仍在有效期内，本次启动不访问网络。");
        }
    }

    private static string DescribeUnusableCache(StatsCache? cache)
    {
        if (cache == null)
        {
            return "首次运行/无缓存";
        }

        if (cache.SchemaVersion != StatsScopes.SchemaVersion)
        {
            return $"缓存结构版本不匹配（缓存 {cache.SchemaVersion}，当前 {StatsScopes.SchemaVersion}）";
        }

        if (!string.Equals(cache.SiteVersion, SpireCodexFetcher.AllVersionsTag, StringComparison.OrdinalIgnoreCase))
        {
            return $"缓存不是所有版本数据（缓存版本范围 {cache.SiteVersion}）";
        }

        return $"缓存游戏版本不匹配（缓存 {cache.GameVersion}，当前 {_gameVersion}）";
    }

    private static string DescribeVersionScope(string siteVersion)
    {
        return string.Equals(siteVersion, SpireCodexFetcher.AllVersionsTag, StringComparison.OrdinalIgnoreCase)
            ? "所有版本"
            : siteVersion;
    }

    private static bool IsUsableCache(StatsCache? cache, string gameVersion)
    {
        return cache != null &&
               cache.SchemaVersion == StatsScopes.SchemaVersion &&
               string.Equals(cache.SiteVersion, SpireCodexFetcher.AllVersionsTag, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(cache.GameVersion, gameVersion, StringComparison.OrdinalIgnoreCase) &&
               cache.HasCompleteDatasets();
    }

    private static void StartRefreshInBackground()
    {
        if (Interlocked.CompareExchange(ref _refreshAttempted, 1, 0) != 0)
        {
            return;
        }

        Task.Run(async () =>
        {
            try
            {
                MainFile.Logger.Info(
                    $"[数据] 开始并行抓取 Spire Codex（单人/2人/3人/4人 × A10 × 标准/极速/恐惧 × {StatsScopes.Characters.Length} 名角色，共 {StatsScopes.DatasetCount} 份，所有版本）…");
                StatsCache fresh = await SpireCodexFetcher.FetchAsync(
                    _gameVersion,
                    message => MainFile.Logger.Info("[抓取] " + message)).ConfigureAwait(false);

                WriteCacheAtomic(fresh);
                _cache = fresh;
                MainFile.Logger.Info($"[数据] 启动刷新完成：版本范围 {DescribeVersionScope(fresh.SiteVersion)}，{DescribeCache(fresh)}");
                DataChanged?.Invoke();
            }
            catch (OperationCanceledException ex)
            {
                MainFile.Logger.Warn($"[数据] 刷新已取消：{ex.Message}");
            }
            catch (Exception ex)
            {
                MainFile.Logger.Error($"[数据] 刷新失败，继续使用现有离线数据：{ex}");
            }
        });
    }

    private static StatsCache? TryLoadFile(string path, string label, bool logErrors)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            string json = File.ReadAllText(path);
            StatsCache? cache = JsonSerializer.Deserialize<StatsCache>(json, CacheJsonOptions);
            if (cache == null || cache.SchemaVersion != StatsScopes.SchemaVersion)
            {
                if (logErrors)
                {
                    MainFile.Logger.Warn($"[数据] {label}格式或版本不受支持：{path}");
                }

                return null;
            }

            return cache;
        }
        catch (Exception ex)
        {
            if (logErrors)
            {
                MainFile.Logger.Warn($"[数据] 读取{label}失败：{ex.Message}");
            }

            return null;
        }
    }

    private static void WriteCacheAtomic(StatsCache cache)
    {
        try
        {
            lock (SaveGate)
            {
                string? directory = Path.GetDirectoryName(_cachePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string tempPath = _cachePath + ".tmp";
                string json = JsonSerializer.Serialize(cache, CacheJsonOptions);
                File.WriteAllText(tempPath, json, new System.Text.UTF8Encoding(false));
                File.Move(tempPath, _cachePath, overwrite: true);
            }
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"[数据] 写入本地缓存失败：{ex}");
        }
    }

    public static CardStatDisplay GetDisplay(
        string cardId,
        string? cardTitle,
        bool upgraded,
        int playerCount,
        string mode,
        string character)
    {
        playerCount = Math.Clamp(playerCount, 1, 4);
        StatsCache? cache = _cache;
        CardMetrics? metric = null;

        if (cache != null && !string.IsNullOrEmpty(mode))
        {
            if (!string.IsNullOrEmpty(character) &&
                cache.Datasets.TryGetValue(StatsScopes.DatasetKey(playerCount, mode, character), out PlayerDataset? dataset))
            {
                metric = dataset.Find(cardId, cardTitle, upgraded);
            }

            if (metric == null &&
                upgraded &&
                cache.Datasets.TryGetValue(StatsScopes.DatasetKey(playerCount, mode, StatsScopes.AllCharacters), out PlayerDataset? allDataset))
            {
                // 站点按角色切片只提供未升级的基础行，升级（+）行只有“全部角色”的聚合数据。
                metric = allDataset.Find(cardId, cardTitle, upgraded);
            }
        }

        if (metric == null)
        {
            return new CardStatDisplay("-", "-", "-", "-", false, upgraded, playerCount);
        }

        return new CardStatDisplay(
            FormatInteger(metric.Score),
            FormatPercent(metric.WinRate),
            FormatPercent(metric.PickRate),
            FormatInteger(metric.Elo),
            true,
            upgraded,
            playerCount);
    }

    private static string FormatInteger(double? value)
    {
        return value.HasValue
            ? Math.Round(value.Value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture)
            : "-";
    }

    private static string FormatPercent(double? value)
    {
        return value.HasValue
            ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) + "%"
            : "-";
    }

    private static string DescribeCache(StatsCache cache)
    {
        int expectedPerPlayer = StatsScopes.Modes.Length * (StatsScopes.Characters.Length + 1);
        var parts = new List<string>(StatsScopes.PlayerCounts.Length);
        foreach (int players in StatsScopes.PlayerCounts)
        {
            int datasets = 0;
            int rows = 0;
            foreach (string mode in StatsScopes.Modes)
            {
                foreach (string character in StatsScopes.Characters)
                {
                    CountDataset(cache, players, mode, character, ref datasets, ref rows);
                }

                CountDataset(cache, players, mode, StatsScopes.AllCharacters, ref datasets, ref rows);
            }

            parts.Add($"{players}人 {datasets}/{expectedPerPlayer} 份 {rows} 行");
        }

        return string.Join("；", parts);
    }

    private static void CountDataset(StatsCache cache, int players, string mode, string character, ref int datasets, ref int rows)
    {
        if (cache.Datasets.TryGetValue(StatsScopes.DatasetKey(players, mode, character), out PlayerDataset? dataset))
        {
            datasets++;
            rows += dataset.Cards.Count;
        }
    }
}
