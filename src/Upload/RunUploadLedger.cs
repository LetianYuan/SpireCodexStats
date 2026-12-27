using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpireCodexStats.Upload;

public sealed class RunUploadRecord
{
    public string? RunHash { get; set; }

    public string? Sha256 { get; set; }

    public string? File { get; set; }

    public string Status { get; set; } = "uploaded";

    public string? Detail { get; set; }

    public DateTimeOffset? UploadedAtUtc { get; set; }
}

public sealed class RunUploadLedgerData
{
    public int SchemaVersion { get; set; } = 1;

    public Dictionary<string, RunUploadRecord> Runs { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// 已上传对局的本地记录，保存在与统计数据缓存相同的用户目录下：
/// %APPDATA%/SlayTheSpire2/SpireCodexStats/uploaded-runs.json
/// 以“开始时间:种子”作为对局主键，同时记录内容 SHA-256，避免同一局被重复提交。
/// </summary>
public sealed class RunUploadLedger
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly object _gate = new();
    private readonly string _path;
    private readonly Action<string> _logWarn;
    private readonly Dictionary<string, RunUploadRecord> _runs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _hashes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);

    public RunUploadLedger(string path, Action<string> logWarn)
    {
        _path = path;
        _logWarn = logWarn;
        Load();
    }

    public string LedgerPath => _path;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _runs.Count;
            }
        }
    }

    public bool ContainsFile(string fileName)
    {
        lock (_gate)
        {
            return _files.Contains(fileName);
        }
    }

    public void RememberFile(string fileName)
    {
        lock (_gate)
        {
            _files.Add(fileName);
        }
    }

    public bool Contains(string key, string sha256)
    {
        lock (_gate)
        {
            return _runs.ContainsKey(key) || _hashes.Contains(sha256);
        }
    }

    public void Record(string key, RunUploadRecord record)
    {
        if (string.IsNullOrEmpty(key))
        {
            return;
        }

        lock (_gate)
        {
            _runs[key] = record;
            if (!string.IsNullOrEmpty(record.Sha256))
            {
                _hashes.Add(record.Sha256!);
            }

            if (!string.IsNullOrEmpty(record.File))
            {
                _files.Add(record.File!);
            }

            SaveLocked();
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            string json = File.ReadAllText(_path);
            RunUploadLedgerData? data = JsonSerializer.Deserialize<RunUploadLedgerData>(json, JsonOptions);
            if (data?.Runs == null)
            {
                return;
            }

            foreach (KeyValuePair<string, RunUploadRecord> pair in data.Runs)
            {
                _runs[pair.Key] = pair.Value;
                if (!string.IsNullOrEmpty(pair.Value.Sha256))
                {
                    _hashes.Add(pair.Value.Sha256!);
                }

                if (!string.IsNullOrEmpty(pair.Value.File))
                {
                    _files.Add(pair.Value.File!);
                }
            }
        }
        catch (Exception ex)
        {
            _logWarn($"[上传] 读取本地上传记录失败，将重新建立：{ex.Message}");
        }
    }

    private void SaveLocked()
    {
        try
        {
            string? directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            RunUploadLedgerData data = new()
            {
                SchemaVersion = 1,
                Runs = new Dictionary<string, RunUploadRecord>(_runs, StringComparer.Ordinal)
            };

            string tempPath = _path + ".tmp";
            string json = JsonSerializer.Serialize(data, JsonOptions);
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));
            File.Move(tempPath, _path, overwrite: true);
        }
        catch (Exception ex)
        {
            _logWarn($"[上传] 保存本地上传记录失败：{ex.Message}");
        }
    }
}