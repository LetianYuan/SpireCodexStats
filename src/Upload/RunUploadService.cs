using SpireCodexStats.Game;

namespace SpireCodexStats.Upload;

/// <summary>
/// 对局上传的启动入口：定位存档目录（%APPDATA%/SlayTheSpire2/steam/&lt;SteamID64&gt;/.../saves/history/*.run）
/// 并启动 RunUploader。功能始终开启，不提供关闭开关。
/// </summary>
public static class RunUploadService
{
    private const string ModFolderName = "SpireCodexStats";
    private const string LedgerFileName = "uploaded-runs.json";

    private static bool _started;
    private static RunUploader? _uploader;

    public static void Start()
    {
        try
        {
            if (_started)
            {
                return;
            }

            _started = true;
            string userDataDir = Godot.OS.GetUserDataDir();
            string ledgerPath = Path.Combine(userDataDir, ModFolderName, LedgerFileName);

            List<string> roots = FindSaveRoots(userDataDir, out string? steamId);
            if (roots.Count > 0)
            {
                Launch(roots, ledgerPath, steamId);
                return;
            }

            // 首次启动时存档目录可能还没建好，稍后再找。
            MainFile.Logger.Info("[上传] 暂未找到对局存档目录，稍后重试。");
            _ = Task.Run(() => RetryFindRootsAsync(userDataDir, ledgerPath));
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[上传] 启动对局上传失败：{ex.Message}");
        }
    }

    private static async Task RetryFindRootsAsync(string userDataDir, string ledgerPath)
    {
        for (int attempt = 1; attempt <= 30 && _uploader == null; attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            try
            {
                List<string> roots = FindSaveRoots(userDataDir, out string? steamId);
                if (roots.Count > 0)
                {
                    Launch(roots, ledgerPath, steamId);
                    return;
                }
            }
            catch (Exception ex)
            {
                MainFile.Logger.Warn($"[上传] 重试查找存档目录失败：{ex.Message}");
            }
        }

        if (_uploader == null && Directory.Exists(userDataDir))
        {
            MainFile.Logger.Info("[上传] 未找到 steam 存档目录，改为监视整个用户数据目录。");
            Launch([userDataDir], ledgerPath, null);
        }
    }

    private static void Launch(List<string> roots, string ledgerPath, string? steamId)
    {
        RunUploader uploader = new(
            ledgerPath,
            GameInfo.GetGameVersion(),
            steamId,
            message => MainFile.Logger.Info(message),
            message => MainFile.Logger.Warn(message));
        _uploader = uploader;
        uploader.Start(roots);
    }

    private static List<string> FindSaveRoots(string userDataDir, out string? steamId)
    {
        steamId = null;
        List<string> roots = new();

        try
        {
            string steamDir = Path.Combine(userDataDir, "steam");
            if (!Directory.Exists(steamDir))
            {
                return roots;
            }

            foreach (string dir in Directory.GetDirectories(steamDir))
            {
                string name = Path.GetFileName(dir);
                if (name.Length >= 17 && name.All(char.IsDigit))
                {
                    roots.Add(dir);
                    steamId ??= name;
                }
            }
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[上传] 枚举存档目录失败：{ex.Message}");
        }

        return roots;
    }
}