using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Runs;
using SpireCodexStats.Data;
using SpireCodexStats.Patches;
using SpireCodexStats.UI;
using SpireCodexStats.Upload;
using Logger = MegaCrit.Sts2.Core.Logging.Logger;

namespace SpireCodexStats;

[ModInitializer(nameof(Initialize))]
public partial class MainFile : Node
{
    public const string ModId = "SpireCodexStats";

    public static Logger Logger { get; } = new(ModId, LogType.Generic);

    public static void Initialize()
    {
        try
        {
            StatsManager.Initialize();
            StatsManager.DataChanged += OnDataChanged;
            TrySubscribeRunStarted();
            StartupAcknowledgement.Schedule();
            RunUploadService.Start();

            Harmony harmony = new(ModId);
            CardUiPatch.TryPatch(harmony);
            Logger.Info("[初始化] Spire Codex 卡牌统计 Mod 已加载。");
        }
        catch (Exception ex)
        {
            Logger.Error($"[初始化] Spire Codex 卡牌统计 Mod 初始化失败：{ex}");
        }
    }

    private static void OnDataChanged()
    {
        try
        {
            Callable.From(CardUiPatch.RefreshAll).CallDeferred();
        }
        catch (Exception ex)
        {
            Logger.Warn($"[界面] 数据刷新后调度界面更新失败：{ex.Message}");
        }
    }

    private static void TrySubscribeRunStarted()
    {
        try
        {
            RunManager.Instance.RunStarted += _ => Callable.From(CardUiPatch.RefreshAll).CallDeferred();
        }
        catch (Exception ex)
        {
            Logger.Warn($"[界面] 订阅 RunStarted 失败：{ex.Message}");
        }
    }
}
