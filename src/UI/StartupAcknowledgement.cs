using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using SpireCodexStats.Game;

namespace SpireCodexStats.UI;

/// <summary>
/// 只在游戏启动、首次进入主菜单时安排一次鸣谢弹窗。
/// 说明：本工程没有 Godot 的 C# 源生成器，自建的 Node 子类不会收到 _Process 回调，
/// 因此这里改用 SceneTree.ProcessFrame 事件轮询。
/// </summary>
public static class StartupAcknowledgement
{
    private const double GiveUpSeconds = 180.0;
    private const double MainMenuSettleSeconds = 1.5;

    private static SceneTree? _tree;
    private static bool _scheduled;
    private static double _startedAt = -1.0;
    private static double _mainMenuSeenAt = -1.0;

    public static void Schedule()
    {
        try
        {
            if (_scheduled)
            {
                return;
            }

            _scheduled = true;
            ModSettings.Load();
            if (ModSettings.HideAcknowledgement)
            {
                MainFile.Logger.Info("[鸣谢] 已勾选“以后不再显示”，本次启动不弹出鸣谢。");
                return;
            }

            if (Engine.GetMainLoop() is not SceneTree tree)
            {
                MainFile.Logger.Warn("[鸣谢] 无法取得场景树，跳过鸣谢弹窗。");
                return;
            }

            _tree = tree;
            _startedAt = NowSeconds();
            tree.ProcessFrame += OnProcessFrame;
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[鸣谢] 调度鸣谢弹窗失败：{ex.Message}");
        }
    }

    private static double NowSeconds()
    {
        return Time.GetTicksMsec() / 1000.0;
    }

    private static void OnProcessFrame()
    {
        try
        {
            double now = NowSeconds();
            if (now - _startedAt > GiveUpSeconds || GameInfo.IsRunInProgress())
            {
                Finish("已离开启动菜单阶段，本次启动不再显示鸣谢。");
                return;
            }

            NGame? game = NGame.Instance;
            NModalContainer? modalContainer = NModalContainer.Instance;
            if (game == null || modalContainer == null || game.MainMenu == null)
            {
                return;
            }

            if (_mainMenuSeenAt < 0.0)
            {
                _mainMenuSeenAt = now;
            }

            // 稍等片刻，让游戏自身的启动弹窗（存档损坏、Mod 存档提示等）先出现，避免争抢弹窗槽位。
            if (now - _mainMenuSeenAt < MainMenuSettleSeconds || modalContainer.OpenModal != null)
            {
                return;
            }

            AcknowledgementPopup popup = AcknowledgementPopup.Create();
            modalContainer.Add(popup);
            popup.FocusConfirm();
            Finish("已在启动界面显示鸣谢弹窗。");
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[鸣谢] 显示鸣谢弹窗失败：{ex.Message}");
            Finish(null);
        }
    }

    private static void Finish(string? logMessage)
    {
        if (!string.IsNullOrEmpty(logMessage))
        {
            MainFile.Logger.Info($"[鸣谢] {logMessage}");
        }

        if (_tree != null)
        {
            _tree.ProcessFrame -= OnProcessFrame;
            _tree = null;
        }
    }
}
