using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using SpireCodexStats.Data;
using SpireCodexStats.Game;
using SpireCodexStats.UI;

namespace SpireCodexStats.Patches;

internal static class CardUiPatch
{
    private static readonly ConditionalWeakTable<NCard, StatsOverlayHandle> Handles = new();
    private static readonly bool ShowEverywhereForDebug =
        string.Equals(System.Environment.GetEnvironmentVariable("SPIRE_CODEX_STATS_SHOW_ALL"), "1", StringComparison.Ordinal);

    public static void TryPatch(Harmony harmony)
    {
        var reload = AccessTools.Method(typeof(NCard), "Reload");
        if (reload == null)
        {
            MainFile.Logger.Error("[界面] 未找到 NCard.Reload，无法挂接卡牌统计面板。");
            return;
        }

        try
        {
            harmony.Patch(reload, postfix: new HarmonyMethod(AccessTools.Method(typeof(CardUiPatch), nameof(Postfix))));
            MainFile.Logger.Info("[界面] 已挂接 NCard.Reload，奖励/事件选牌/商店卡牌将显示统计面板。");
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"[界面] 挂接 NCard.Reload 失败：{ex}");
        }
    }

    private static void Postfix(NCard __instance)
    {
        try
        {
            if (__instance == null || __instance.Model == null)
            {
                Hide(__instance);
                return;
            }

            Callable.From(() => AttachOrUpdate(__instance)).CallDeferred();
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"[界面] NCard.Reload 后处理失败：{ex}");
        }
    }

    public static void RefreshAll()
    {
        try
        {
            var staleCards = new List<NCard>();
            foreach (KeyValuePair<NCard, StatsOverlayHandle> pair in Handles)
            {
                NCard card = pair.Key;
                StatsOverlayHandle handle = pair.Value;
                if (!GodotObject.IsInstanceValid(card) ||
                    !card.IsInsideTree() ||
                    !GodotObject.IsInstanceValid(handle.Panel))
                {
                    staleCards.Add(card);
                    continue;
                }

                UpdateCard(card, handle);
            }

            foreach (NCard card in staleCards)
            {
                Handles.Remove(card);
            }
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"[界面] 刷新统计面板失败：{ex}");
        }
    }

    private static void AttachOrUpdate(NCard card)
    {
        try
        {
            if (!GodotObject.IsInstanceValid(card) || !card.IsInsideTree())
            {
                return;
            }

            if (card.Model == null)
            {
                Hide(card);
                return;
            }

            Handles.TryGetValue(card, out StatsOverlayHandle? handle);
            if (handle != null &&
                (!GodotObject.IsInstanceValid(handle.Panel) || handle.Panel.GetParent() != card))
            {
                Handles.Remove(card);
                handle = null;
            }

            if (!ShowEverywhereForDebug && !IsInRewardOrShopContext(card))
            {
                if (handle != null)
                {
                    handle.Panel.Visible = false;
                }

                return;
            }

            handle ??= StatsOverlay.Create(card);
            Handles.AddOrUpdate(card, handle);
            UpdateCard(card, handle);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"[界面] 添加/更新卡牌统计面板失败：{ex}");
        }
    }

    private static void UpdateCard(NCard card, StatsOverlayHandle handle)
    {
        CardModel? model = card.Model;
        if (model == null)
        {
            handle.Panel.Visible = false;
            return;
        }

        if (!ShowEverywhereForDebug && !IsInRewardOrShopContext(card))
        {
            handle.Panel.Visible = false;
            return;
        }

        (Vector2 framePosition, Vector2 frameSize) = GetCardRect(card);
        StatsOverlay.SetGeometry(handle, framePosition, frameSize);

        int playerCount = GameInfo.GetPlayerCount();
        bool upgraded = model.IsUpgraded;
        string cardId = model.Id.Entry;
        string title = model.Title;
        CardStatDisplay display = StatsManager.GetDisplay(cardId, title, upgraded, playerCount);
        StatsOverlay.Update(handle, display);
    }

    private static void Hide(NCard? card)
    {
        if (card == null || !GodotObject.IsInstanceValid(card))
        {
            return;
        }

        if (Handles.TryGetValue(card, out StatsOverlayHandle? handle) && GodotObject.IsInstanceValid(handle.Panel))
        {
            handle.Panel.Visible = false;
        }
    }

    private static (Vector2 Position, Vector2 Size) GetCardRect(NCard card)
    {
        Control? frame = null;
        try
        {
            frame = card.GetNodeOrNull<Control>("%Frame");
        }
        catch
        {
            // Fall back to searching descendants, then to the known 0.115.0 card rect.
        }

        if (frame == null || frame.Size.X <= 1f || frame.Size.Y <= 1f)
        {
            frame = FindFrame(card);
        }

        if (frame != null && frame.Size.X > 1f && frame.Size.Y > 1f)
        {
            return (frame.Position, frame.Size);
        }

        return (new Vector2(-150f, -211f), new Vector2(300f, 422f));
    }

    private static Control? FindFrame(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is Control control && child.Name == "Frame")
            {
                return control;
            }

            Control? nested = FindFrame(child);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }

    private static readonly string[] StatScreenTypeNames =
    [
        "NCardRewardSelectionScreen",
        "NCardGridSelectionScreen",
        "NChooseACardSelectionScreen",
        "NMerchantCard",
        "NMerchantInventory",
        "NFakeMerchantInventory"
    ];

    private static bool IsInRewardOrShopContext(Node card)
    {
        Node? current = card.GetParent();
        int depth = 0;
        while (current != null && depth < 24)
        {
            if (TypeOrBaseTypeMatches(current.GetType(), StatScreenTypeNames))
            {
                return true;
            }

            current = current.GetParent();
            depth++;
        }

        return false;
    }

    private static bool TypeOrBaseTypeMatches(Type? type, string[] names)
    {
        for (Type? current = type; current != null; current = current.BaseType)
        {
            string typeName = current.Name;
            foreach (string name in names)
            {
                if (string.Equals(typeName, name, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
