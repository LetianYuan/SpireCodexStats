using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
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
        if (!TryPatchPostfix(harmony, "Reload", nameof(Postfix), required: true))
        {
            return;
        }

        TryPatchPostfix(harmony, "OnReturnedFromPool", nameof(PoolLifecyclePostfix), required: false);
        TryPatchPostfix(harmony, "OnFreedToPool", nameof(PoolLifecyclePostfix), required: false);
        TryPatchPostfix(harmony, "_EnterTree", nameof(EnterTreePostfix), required: false);
        MainFile.Logger.Info("[界面] 已挂接 NCard.Reload 与对象池生命周期：卡牌奖励、升级/变换/附魔预览与商店卡牌显示统计面板；战斗手牌、牌库网格浏览与删牌界面保持隐藏。");
    }

    private static bool TryPatchPostfix(Harmony harmony, string methodName, string postfixName, bool required)
    {
        try
        {
            var target = AccessTools.Method(typeof(NCard), methodName);
            if (target == null)
            {
                string message = $"[界面] 未找到 NCard.{methodName}，无法挂接对应生命周期。";
                if (required)
                {
                    MainFile.Logger.Error(message);
                }
                else
                {
                    MainFile.Logger.Warn(message);
                }

                return false;
            }

            var postfix = AccessTools.Method(typeof(CardUiPatch), postfixName);
            if (postfix == null)
            {
                MainFile.Logger.Error($"[界面] 未找到后处理函数 CardUiPatch.{postfixName}。");
                return false;
            }

            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            return true;
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"[界面] 挂接 NCard.{methodName} 失败：{ex}");
            return false;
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

    private static void PoolLifecyclePostfix(NCard __instance)
    {
        try
        {
            Hide(__instance);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"[界面] NCard 对象池生命周期后处理失败：{ex}");
        }
    }

    private static void EnterTreePostfix(NCard __instance)
    {
        try
        {
            if (__instance != null && __instance.Model != null)
            {
                Callable.From(() => AttachOrUpdate(__instance)).CallDeferred();
            }
            else
            {
                Hide(__instance);
            }
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"[界面] NCard._EnterTree 后处理失败：{ex}");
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
                if (!GodotObject.IsInstanceValid(card))
                {
                    staleCards.Add(card);
                    continue;
                }

                if (!GodotObject.IsInstanceValid(handle.Panel) || handle.Panel.GetParent() != card)
                {
                    Hide(card);
                    staleCards.Add(card);
                    continue;
                }

                if (!card.IsInsideTree())
                {
                    Hide(card);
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
            if (!GodotObject.IsInstanceValid(card))
            {
                return;
            }

            if (card.Model == null || !card.IsInsideTree())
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

            if (handle == null &&
                StatsOverlay.TryAdopt(card, out StatsOverlayHandle? existing) &&
                existing != null)
            {
                handle = existing;
                Handles.AddOrUpdate(card, handle);
            }

            if (!ShowEverywhereForDebug && !IsInRewardOrShopContext(card))
            {
                Hide(card);
                return;
            }

            if (handle == null)
            {
                StatsOverlay.DiscardExisting(card);
                handle = StatsOverlay.Create(card);
                Handles.AddOrUpdate(card, handle);
            }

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
        if (model == null ||
            (!ShowEverywhereForDebug && !IsInRewardOrShopContext(card)))
        {
            Hide(card);
            return;
        }

        (Vector2 framePosition, Vector2 frameSize) = GetCardRect(card);
        StatsOverlay.SetGeometry(handle, framePosition, frameSize, GetOverlayAvoidRect(card));

        int playerCount = GameInfo.GetPlayerCount();
        string mode = GameInfo.GetGameModeSlug();
        string character = GameInfo.GetCharacterSlug();
        bool upgraded = model.IsUpgraded;
        string cardId = model.Id.Entry;
        string title = model.Title;
        CardStatDisplay display = StatsManager.GetDisplay(cardId, title, upgraded, playerCount, mode, character);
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

        StatsOverlay.HideExisting(card);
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

    /// <summary>
    /// 商店里正在打折的卡牌会在右上角挂一个打折标签（Sprite2D），把它的范围换算到卡牌本地坐标，
    /// 供面板避让。其它场景返回空矩形（表示无需避让）。
    /// </summary>
    private static Rect2 GetOverlayAvoidRect(NCard card)
    {
        try
        {
            Control? merchantCard = null;
            Node? current = card.GetParent();
            int depth = 0;
            while (current != null && depth < 8)
            {
                if (current is Control control && MatchTypeName(current.GetType(), MerchantCardTypeNames) != null)
                {
                    merchantCard = control;
                    break;
                }

                current = current.GetParent();
                depth++;
            }

            if (merchantCard == null)
            {
                return default;
            }

            Node? saleVisual = merchantCard.GetNodeOrNull("%SaleVisual") ?? merchantCard.FindChild("SaleVisual", recursive: true, owned: false);
            if (saleVisual is not Sprite2D sprite || sprite.Texture == null || !sprite.IsVisibleInTree())
            {
                return default;
            }

            Rect2 local = sprite.GetRect();
            Transform2D toCard = card.GetGlobalTransform().AffineInverse();
            Transform2D spriteToGlobal = sprite.GetGlobalTransform();

            Vector2 corner0 = toCard * (spriteToGlobal * local.Position);
            Vector2 corner1 = toCard * (spriteToGlobal * new Vector2(local.End.X, local.Position.Y));
            Vector2 corner2 = toCard * (spriteToGlobal * local.End);
            Vector2 corner3 = toCard * (spriteToGlobal * new Vector2(local.Position.X, local.End.Y));

            float minX = Math.Min(Math.Min(corner0.X, corner1.X), Math.Min(corner2.X, corner3.X));
            float minY = Math.Min(Math.Min(corner0.Y, corner1.Y), Math.Min(corner2.Y, corner3.Y));
            float maxX = Math.Max(Math.Max(corner0.X, corner1.X), Math.Max(corner2.X, corner3.X));
            float maxY = Math.Max(Math.Max(corner0.Y, corner1.Y), Math.Max(corner2.Y, corner3.Y));
            return new Rect2(minX, minY, maxX - minX, maxY - minY);
        }
        catch
        {
            return default;
        }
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
        "NChooseACardSelectionScreen",
        "NSimpleCardSelectScreen",
        "NDeckUpgradeSelectScreen",
        "NDeckTransformSelectScreen",
        "NDeckEnchantSelectScreen",
        "NMerchantCard",
        "NMerchantInventory",
        "NFakeMerchantInventory"
    ];

    // 这些界面用网格列出玩家牌库供浏览，只有点选后生成的预览牌（升级/变换/附魔前后）才值得显示面板。
    private static readonly string[] DeckGridScreenTypeNames =
    [
        "NDeckUpgradeSelectScreen",
        "NDeckTransformSelectScreen",
        "NDeckEnchantSelectScreen"
    ];

    private static readonly string[] MerchantCardTypeNames =
    [
        "NMerchantCard"
    ];

    private static bool IsInRewardOrShopContext(Node card)
    {
        string? screenTypeName = null;
        bool insideCardGrid = false;
        Node? current = card.GetParent();
        int depth = 0;
        while (current != null && depth < 24)
        {
            if (current is NPlayerHand)
            {
                return false;
            }

            if (current is NCardGrid)
            {
                insideCardGrid = true;
            }

            screenTypeName ??= MatchTypeName(current.GetType(), StatScreenTypeNames);
            current = current.GetParent();
            depth++;
        }

        if (screenTypeName == null)
        {
            return false;
        }

        if (insideCardGrid && DeckGridScreenTypeNames.Contains(screenTypeName, StringComparer.Ordinal))
        {
            return false;
        }

        return true;
    }

    private static string? MatchTypeName(Type? type, string[] names)
    {
        for (Type? current = type; current != null; current = current.BaseType)
        {
            string typeName = current.Name;
            foreach (string name in names)
            {
                if (string.Equals(typeName, name, StringComparison.Ordinal))
                {
                    return typeName;
                }
            }
        }

        return null;
    }
}
