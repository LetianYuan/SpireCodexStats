using System.Security.Cryptography;
using System.Text;
using SpireCodexStats.Net;

namespace SpireCodexStats.Upload;

/// <summary>
/// 监视本机对局历史目录，把新结束的对局实时上传到 Spire Codex。
/// 每次上传前先查本地上传记录（RunUploadLedger）：已经记录过的对局不会再提交，
/// 服务器判定为重复（duplicate）的对局也会记入记录，避免反复尝试。
/// </summary>
public sealed class RunUploader : IDisposable
{
    private const int MaxRetryDelaySeconds = 30 * 60;

    private static readonly TimeSpan FileSettleDelay = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan RescanInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan UploadPacing = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan IdleWait = TimeSpan.FromMilliseconds(300);

    private readonly RunUploadLedger _ledger;
    private readonly SpireCodexRunClient _client;
    private readonly string _gameVersion;
    private readonly string? _steamId;
    private readonly Action<string> _logInfo;
    private readonly Action<string> _logWarn;

    private readonly object _gate = new();
    private readonly Dictionary<string, DateTime> _due = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _attempts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _retryAt = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<string> _roots = new();
    private readonly List<FileSystemWatcher> _watchers = new();
    private CancellationTokenSource? _cts;
    private Task? _worker;
    private DateTime _lastScan = DateTime.MinValue;

    private int _busy;
    private int _uploaded;
    private int _duplicates;
    private int _skipped;
    private int _failed;

    public RunUploader(string ledgerPath, string gameVersion, string? steamId, Action<string> logInfo, Action<string> logWarn)
    {
        _logInfo = logInfo;
        _logWarn = logWarn;
        _gameVersion = string.IsNullOrWhiteSpace(gameVersion) ? "v0.0.0" : gameVersion;
        _steamId = string.IsNullOrWhiteSpace(steamId) ? null : steamId;
        _ledger = new RunUploadLedger(ledgerPath, logWarn);
        _client = new SpireCodexRunClient("SpireCodexStats (Slay the Spire 2 mod)");
    }

    public int UploadedCount => Volatile.Read(ref _uploaded);

    public int DuplicateCount => Volatile.Read(ref _duplicates);

    public int SkippedCount => Volatile.Read(ref _skipped);

    public int FailedCount => Volatile.Read(ref _failed);

    public bool IsBusy => Volatile.Read(ref _busy) != 0;

    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _due.Count;
            }
        }
    }

    public void Start(IEnumerable<string> roots)
    {
        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root) || _roots.Contains(root, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            _roots.Add(root);
            TryWatch(root);
        }

        _cts = new CancellationTokenSource();
        _worker = Task.Run(() => WorkerLoopAsync(_cts.Token));
        _logInfo($"[上传] 已启动对局上传：监视 {_roots.Count} 个存档目录，本地已记录 {_ledger.Count} 局" +
                 (_steamId != null ? $"，steam_id={_steamId}" : "") + "。");
    }

    private void TryWatch(string root)
    {
        try
        {
            FileSystemWatcher watcher = new(root, "*.run")
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024,
                EnableRaisingEvents = true
            };
            watcher.Created += (_, e) => OnRunFileAppeared(e.FullPath);
            watcher.Changed += (_, e) => OnRunFileAppeared(e.FullPath);
            watcher.Renamed += (_, e) => OnRunFileAppeared(e.FullPath);
            watcher.Error += (_, e) => _logWarn($"[上传] 监视存档目录出错（{root}）：{e.GetException().Message}");
            _watchers.Add(watcher);
        }
        catch (Exception ex)
        {
            _logWarn($"[上传] 无法监视存档目录（{root}）：{ex.Message}");
        }
    }

    private void OnRunFileAppeared(string path)
    {
        try
        {
            string full = Path.GetFullPath(path);
            if (_ledger.ContainsFile(Path.GetFileName(full)))
            {
                return;
            }

            DateTime due = DateTime.UtcNow + FileSettleDelay;
            lock (_gate)
            {
                if (!_due.TryGetValue(full, out DateTime existing) || existing > due)
                {
                    _due[full] = due;
                }
            }
        }
        catch
        {
            // 事件线程上的异常不能外抛。
        }
    }

    private async Task WorkerLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                DateTime now = DateTime.UtcNow;
                if (now - _lastScan >= RescanInterval)
                {
                    _lastScan = now;
                    ScanRoots(now);
                }

                if (!TryTakeDue(now, out string path))
                {
                    await Task.Delay(IdleWait, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                Volatile.Write(ref _busy, 1);
                try
                {
                    await ProcessAsync(path, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    Volatile.Write(ref _busy, 0);
                }

                await Task.Delay(UploadPacing, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logWarn($"[上传] 上传循环出错：{ex.Message}");
                try
                {
                    await Task.Delay(2000, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private void ScanRoots(DateTime now)
    {
        foreach (string root in _roots)
        {
            try
            {
                foreach (string file in Directory.EnumerateFiles(root, "*.run", SearchOption.AllDirectories))
                {
                    string full = Path.GetFullPath(file);
                    if (_ledger.ContainsFile(Path.GetFileName(full)))
                    {
                        continue;
                    }

                    lock (_gate)
                    {
                        if (_due.ContainsKey(full))
                        {
                            continue;
                        }

                        if (_retryAt.TryGetValue(full, out DateTime retryAt) && retryAt > now)
                        {
                            continue;
                        }

                        _due[full] = now;
                    }
                }
            }
            catch (Exception ex)
            {
                _logWarn($"[上传] 扫描存档目录失败（{root}）：{ex.Message}");
            }
        }
    }

    private bool TryTakeDue(DateTime now, out string path)
    {
        lock (_gate)
        {
            string? best = null;
            DateTime bestDue = DateTime.MaxValue;
            foreach (KeyValuePair<string, DateTime> pair in _due)
            {
                if (pair.Value > now || pair.Value >= bestDue)
                {
                    continue;
                }

                best = pair.Key;
                bestDue = pair.Value;
            }

            if (best == null)
            {
                path = "";
                return false;
            }

            _due.Remove(best);
            path = best;
            return true;
        }
    }

    private async Task ProcessAsync(string path, CancellationToken cancellationToken)
    {
        string fileName = Path.GetFileName(path);
        if (!File.Exists(path) || _ledger.ContainsFile(fileName))
        {
            return;
        }

        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            ScheduleRetry(path, TimeSpan.FromSeconds(10));
            return;
        }
        catch (Exception ex)
        {
            _logWarn($"[上传] 读取 {fileName} 失败：{ex.Message}");
            return;
        }

        string sha256 = Convert.ToHexString(SHA256.HashData(bytes));
        string json = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');

        if (!RunFileInspector.TryRead(json, out RunFileIdentity identity, out string? skipReason))
        {
            // JSON 还不完整（文件可能仍在写入），过一会儿再试。
            ScheduleRetry(path, TimeSpan.FromSeconds(10));
            return;
        }

        if (skipReason != null)
        {
            string skipKey = string.IsNullOrEmpty(identity.Key) ? "skip:" + fileName : identity.Key;
            _ledger.Record(skipKey, new RunUploadRecord
            {
                Sha256 = sha256,
                File = fileName,
                Status = "skipped",
                Detail = skipReason,
                UploadedAtUtc = DateTimeOffset.UtcNow
            });
            Interlocked.Increment(ref _skipped);
            _logInfo($"[上传] 跳过 {fileName}：{skipReason}");
            return;
        }

        if (_ledger.Contains(identity.Key, sha256))
        {
            _ledger.RememberFile(fileName);
            return;
        }

        RunUploadOutcome outcome = await _client.UploadAsync(json, _gameVersion, _steamId, cancellationToken).ConfigureAwait(false);

        if (outcome.Success)
        {
            ClearRetry(path);
            _ledger.Record(identity.Key, new RunUploadRecord
            {
                RunHash = outcome.RunHash,
                Sha256 = sha256,
                File = fileName,
                Status = outcome.Duplicate ? "duplicate" : "uploaded",
                UploadedAtUtc = DateTimeOffset.UtcNow
            });

            if (outcome.Duplicate)
            {
                Interlocked.Increment(ref _duplicates);
                _logInfo($"[上传] {fileName} 服务器已有该对局记录，不重复计入：run_hash={outcome.RunHash ?? "?"}");
            }
            else
            {
                Interlocked.Increment(ref _uploaded);
                _logInfo($"[上传] 已上传 {fileName}：run_hash={outcome.RunHash ?? "?"} {outcome.Url ?? ""}".TrimEnd());
            }

            return;
        }

        if (outcome.Transient)
        {
            int attempt = BumpAttempt(path);
            TimeSpan delay = RetryDelay(attempt);
            ScheduleRetry(path, delay);
            Interlocked.Increment(ref _failed);
            _logWarn($"[上传] {fileName} 上传失败（HTTP {outcome.StatusCode}，{delay.TotalSeconds:0} 秒后重试）：{outcome.Message}");
            return;
        }

        _ledger.Record(identity.Key, new RunUploadRecord
        {
            Sha256 = sha256,
            File = fileName,
            Status = "rejected",
            Detail = $"HTTP {outcome.StatusCode} {outcome.Message}",
            UploadedAtUtc = DateTimeOffset.UtcNow
        });
        Interlocked.Increment(ref _failed);
        _logWarn($"[上传] 服务器拒绝 {fileName}（HTTP {outcome.StatusCode}）：{outcome.Message}");
    }

    private int BumpAttempt(string path)
    {
        lock (_gate)
        {
            _attempts.TryGetValue(path, out int attempt);
            attempt++;
            _attempts[path] = attempt;
            return attempt;
        }
    }

    private static TimeSpan RetryDelay(int attempt)
    {
        double seconds = Math.Min(MaxRetryDelaySeconds, 15 * Math.Pow(2, Math.Min(attempt - 1, 10)));
        return TimeSpan.FromSeconds(seconds);
    }

    private void ScheduleRetry(string path, TimeSpan delay)
    {
        DateTime retryAt = DateTime.UtcNow + delay;
        lock (_gate)
        {
            _retryAt[path] = retryAt;
            _due[path] = retryAt;
        }
    }

    private void ClearRetry(string path)
    {
        lock (_gate)
        {
            _attempts.Remove(path);
            _retryAt.Remove(path);
        }
    }

    public void Dispose()
    {
        try
        {
            _cts?.Cancel();
        }
        catch
        {
            // ignore
        }

        foreach (FileSystemWatcher watcher in _watchers)
        {
            try
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }
            catch
            {
                // ignore
            }
        }

        _watchers.Clear();
        _client.Dispose();
        _cts?.Dispose();
    }
}