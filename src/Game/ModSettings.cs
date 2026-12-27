using System.Text.Encodings.Web;
using System.Text.Json;

namespace SpireCodexStats.Game;

public sealed class ModSettingsData
{
    public bool HideAcknowledgement { get; set; }
}

/// <summary>
/// Mod 自身的小型设置文件，保存在与统计数据缓存相同的用户目录下：
/// %APPDATA%/SlayTheSpire2/SpireCodexStats/settings.json
/// </summary>
public static class ModSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    private static string _path = "";
    private static ModSettingsData _data = new();

    public static string SettingsPath => _path;

    public static void Load()
    {
        try
        {
            _path = Path.Combine(Godot.OS.GetUserDataDir(), "SpireCodexStats", "settings.json");
            if (!File.Exists(_path))
            {
                _data = new ModSettingsData();
                return;
            }

            string json = File.ReadAllText(_path);
            _data = JsonSerializer.Deserialize<ModSettingsData>(json, JsonOptions) ?? new ModSettingsData();
        }
        catch (Exception ex)
        {
            _data = new ModSettingsData();
            MainFile.Logger.Warn($"[设置] 读取设置失败，将使用默认值：{ex.Message}");
        }
    }

    public static bool HideAcknowledgement => _data.HideAcknowledgement;

    public static void SetHideAcknowledgement(bool value)
    {
        if (_data.HideAcknowledgement == value)
        {
            return;
        }

        _data.HideAcknowledgement = value;
        Save();
    }

    private static void Save()
    {
        try
        {
            string? directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(_path, JsonSerializer.Serialize(_data, JsonOptions));
            MainFile.Logger.Info($"[设置] 已保存设置：{_path}（以后不再显示鸣谢：{_data.HideAcknowledgement}）");
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[设置] 保存设置失败：{ex.Message}");
        }
    }
}
