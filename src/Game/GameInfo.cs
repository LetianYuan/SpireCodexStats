using System.Text.Json;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Runs;

namespace SpireCodexStats.Game;

public static class GameInfo
{
    public static string GetGameVersion()
    {
        try
        {
            string? version = ModHelper.GetGameVersion();
            if (!string.IsNullOrWhiteSpace(version))
            {
                return NormalizeVersion(version);
            }
        }
        catch
        {
            // Fall through to release_info.json.
        }

        try
        {
            string gameRoot = Path.GetDirectoryName(Godot.OS.GetExecutablePath()) ?? "";
            string[] candidates =
            [
                Path.Combine(gameRoot, "release_info.json"),
                Path.Combine(gameRoot, "..", "release_info.json")
            ];

            foreach (string candidate in candidates)
            {
                if (!File.Exists(candidate))
                {
                    continue;
                }

                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(candidate));
                if (doc.RootElement.TryGetProperty("version", out JsonElement versionElement) &&
                    versionElement.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(versionElement.GetString()))
                {
                    return NormalizeVersion(versionElement.GetString()!);
                }
            }
        }
        catch
        {
            // Use the conservative fallback below.
        }

        return "v0.0.0";
    }

    public static int GetPlayerCount()
    {
        try
        {
            RunState? state = RunManager.Instance?.DebugOnlyGetState();
            int count = state?.Players.Count ?? 0;
            if (count > 0)
            {
                return Math.Clamp(count, 1, 4);
            }
        }
        catch
        {
            // Outside an active run, fall back to single-player data.
        }

        return 1;
    }

    public static bool IsRunInProgress()
    {
        try
        {
            return RunManager.Instance?.IsInProgress ?? false;
        }
        catch
        {
            return false;
        }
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
