using System.Text.Json;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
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

    /// <summary>
    /// 返回当前对局的模式 slug（standard / blitz / dread）。
    /// 每日、自定义等没有单独统计数据的模式按 standard 处理；不在对局中时同样回退到 standard。
    /// </summary>
    public static string GetGameModeSlug()
    {
        try
        {
            RunState? state = RunManager.Instance?.DebugOnlyGetState();
            if (state != null)
            {
                string mode = state.GameMode.ToString();
                if (string.Equals(mode, "Blitz", StringComparison.OrdinalIgnoreCase))
                {
                    return "blitz";
                }

                if (string.Equals(mode, "Dread", StringComparison.OrdinalIgnoreCase))
                {
                    return "dread";
                }
            }
        }
        catch
        {
            // Fall through to standard.
        }

        return "standard";
    }

    /// <summary>
    /// 返回本机玩家当前角色的站点 slug（ironclad / silent / defect / necrobinder / regent / fool）。
    /// 多人对局按本机网络 ID 匹配；不在对局中或无法判定时返回空字符串。
    /// </summary>
    public static string GetCharacterSlug()
    {
        try
        {
            RunState? state = RunManager.Instance?.DebugOnlyGetState();
            if (state == null || state.Players.Count == 0)
            {
                return "";
            }

            Player? localPlayer = null;
            try
            {
                localPlayer = LocalContext.GetMe(state);
            }
            catch
            {
                // LocalContext may not know the local net id yet; fall back below.
            }

            if (localPlayer == null)
            {
                localPlayer = FindPlayerByNetServiceId(state);
            }

            if (localPlayer == null && state.Players.Count == 1)
            {
                localPlayer = state.Players[0];
            }

            return localPlayer == null ? "" : ToCharacterSlug(localPlayer.Character);
        }
        catch
        {
            return "";
        }
    }

    private static Player? FindPlayerByNetServiceId(RunState state)
    {
        try
        {
            ulong netId = RunManager.Instance?.NetService?.NetId ?? 0;
            if (netId == 0)
            {
                return null;
            }

            foreach (Player player in state.Players)
            {
                if (player.NetId == netId)
                {
                    return player;
                }
            }
        }
        catch
        {
            // NetService.NetId throws when not connected; ignore.
        }

        return null;
    }

    private static string ToCharacterSlug(CharacterModel? character)
    {
        if (character == null)
        {
            return "";
        }

        string entry = character.Id.Entry ?? "";
        int dot = entry.LastIndexOf('.');
        if (dot >= 0)
        {
            entry = entry.Substring(dot + 1);
        }

        return entry.Trim().ToLowerInvariant();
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
