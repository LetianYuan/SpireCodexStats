using Godot;
using MegaCrit.Sts2.Core.Localization.Fonts;
using SpireCodexStats.Data;

namespace SpireCodexStats.UI;

internal sealed class StatsOverlayHandle
{
    public required Panel Panel { get; init; }
    public required VBoxContainer Column { get; init; }
    public required Label ScoreValue { get; init; }
    public required Label WinRateValue { get; init; }
    public required Label PickRateValue { get; init; }
    public required Label EloValue { get; init; }
}

internal static class StatsOverlay
{
    public const string NodeName = "SpireCodexStatsOverlay";
    public const float PanelWidth = 66f;
    public const float PanelGap = 6f;
    public const float RowHeight = 40f;
    public const float RowCount = 4f;
    private const float PaddingX = 2f;
    private const float PaddingY = 4f;
    public const float PanelHeight = RowHeight * RowCount + PaddingY * 2f;

    private const string ColumnName = "StatsColumn";
    private const string ScoreCellName = "ScoreCell";
    private const string WinRateCellName = "WinRateCell";
    private const string PickRateCellName = "PickRateCell";
    private const string EloCellName = "EloCell";
    private const string ScoreValueName = "ScoreValue";
    private const string WinRateValueName = "WinRateValue";
    private const string PickRateValueName = "PickRateValue";
    private const string EloValueName = "EloValue";

    private static readonly Color ValueColor = new(1f, 0.92f, 0.72f, 1f);
    private static readonly Color WinRateColor = new(0.58f, 0.92f, 0.58f, 1f);
    private static readonly Color PickRateColor = new(0.58f, 0.82f, 1f, 1f);
    private static readonly Color EloColor = new(0.82f, 0.72f, 1f, 1f);
    private static readonly Color HeaderColor = new(0.78f, 0.73f, 0.62f, 1f);
    private static readonly Color MissingColor = new(0.62f, 0.64f, 0.68f, 1f);
    private static readonly Color OutlineColor = new(0f, 0f, 0f, 0.92f);

    public static StatsOverlayHandle Create(Control card)
    {
        var panel = new Panel
        {
            Name = NodeName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = new Vector2(PanelWidth, PanelHeight)
        };
        panel.AddThemeStyleboxOverride("panel", CreatePanelStyle());

        var column = new VBoxContainer
        {
            Name = ColumnName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(PaddingX, PaddingY),
            Size = new Vector2(PanelWidth - PaddingX * 2f, PanelHeight - PaddingY * 2f)
        };
        column.AddThemeConstantOverride("separation", 0);
        panel.AddChild(column);

        Label score = AddCell(column, ScoreCellName, ScoreValueName, "评分", ValueColor);
        Label winRate = AddCell(column, WinRateCellName, WinRateValueName, "胜率", WinRateColor);
        Label pickRate = AddCell(column, PickRateCellName, PickRateValueName, "选取率", PickRateColor);
        Label elo = AddCell(column, EloCellName, EloValueName, "ELO", EloColor);

        card.AddChild(panel);
        return new StatsOverlayHandle
        {
            Panel = panel,
            Column = column,
            ScoreValue = score,
            WinRateValue = winRate,
            PickRateValue = pickRate,
            EloValue = elo
        };
    }

    public static bool TryAdopt(Control card, out StatsOverlayHandle? handle)
    {
        handle = null;
        Panel? panel = FindOverlay(card);
        if (panel == null)
        {
            return false;
        }

        VBoxContainer? column = panel.GetNodeOrNull<VBoxContainer>(ColumnName);
        Label? score = column?.GetNodeOrNull<Label>($"{ScoreCellName}/{ScoreValueName}");
        Label? winRate = column?.GetNodeOrNull<Label>($"{WinRateCellName}/{WinRateValueName}");
        Label? pickRate = column?.GetNodeOrNull<Label>($"{PickRateCellName}/{PickRateValueName}");
        Label? elo = column?.GetNodeOrNull<Label>($"{EloCellName}/{EloValueName}");
        if (column == null || score == null || winRate == null || pickRate == null || elo == null)
        {
            return false;
        }

        handle = new StatsOverlayHandle
        {
            Panel = panel,
            Column = column,
            ScoreValue = score,
            WinRateValue = winRate,
            PickRateValue = pickRate,
            EloValue = elo
        };
        return true;
    }

    public static void HideExisting(Control card)
    {
        foreach (Node child in card.GetChildren())
        {
            if (IsOverlayNode(child) && child is Control control)
            {
                control.Visible = false;
            }
        }
    }

    public static void DiscardExisting(Control card)
    {
        foreach (Node child in card.GetChildren())
        {
            if (!IsOverlayNode(child))
            {
                continue;
            }

            card.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static Panel? FindOverlay(Control card)
    {
        foreach (Node child in card.GetChildren())
        {
            if (IsOverlayNode(child) && child is Panel panel)
            {
                return panel;
            }
        }

        return null;
    }

    private static bool IsOverlayNode(Node node)
    {
        return node.Name == NodeName;
    }

    public static void Update(StatsOverlayHandle handle, CardStatDisplay data)
    {
        SetValue(handle.ScoreValue, data.Score, ValueColor);
        SetValue(handle.WinRateValue, data.WinRate, WinRateColor);
        SetValue(handle.PickRateValue, data.PickRate, PickRateColor);
        SetValue(handle.EloValue, data.Elo, EloColor);
        handle.Panel.Visible = true;
    }

    public static void SetGeometry(StatsOverlayHandle handle, Vector2 framePosition, Vector2 frameSize, Rect2 avoidRect = default)
    {
        var panelSize = new Vector2(PanelWidth, PanelHeight);
        var panelPosition = new Vector2(framePosition.X + frameSize.X + PanelGap, framePosition.Y);

        // 商店打折标签等装饰物与面板重叠时，先把面板挪到其下方，仍重叠则再挪到其右侧。
        if (avoidRect.HasArea() && new Rect2(panelPosition, panelSize).Intersects(avoidRect))
        {
            panelPosition.Y = avoidRect.End.Y + PanelGap;
            if (new Rect2(panelPosition, panelSize).Intersects(avoidRect))
            {
                panelPosition.X = avoidRect.End.X + PanelGap;
            }
        }

        handle.Panel.Position = panelPosition;
        handle.Panel.Size = panelSize;
        handle.Column.Position = new Vector2(PaddingX, PaddingY);
        handle.Column.Size = new Vector2(PanelWidth - PaddingX * 2f, PanelHeight - PaddingY * 2f);
    }

    private static Label AddCell(VBoxContainer column, string cellName, string valueName, string header, Color valueColor)
    {
        var cell = new VBoxContainer
        {
            Name = cellName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        cell.AddThemeConstantOverride("separation", -2);

        var headerLabel = new Label
        {
            Text = header,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        headerLabel.AddThemeFontSizeOverride("font_size", 10);
        headerLabel.AddThemeColorOverride("font_color", HeaderColor);
        headerLabel.AddThemeColorOverride("font_outline_color", OutlineColor);
        headerLabel.AddThemeConstantOverride("outline_size", 2);
        ApplyLocaleFont(headerLabel);

        var valueLabel = new Label
        {
            Name = valueName,
            Text = "-",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        valueLabel.AddThemeFontSizeOverride("font_size", 15);
        valueLabel.AddThemeColorOverride("font_color", MissingColor);
        valueLabel.AddThemeColorOverride("font_outline_color", OutlineColor);
        valueLabel.AddThemeConstantOverride("outline_size", 3);
        valueLabel.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.8f));
        valueLabel.AddThemeConstantOverride("shadow_offset_x", 1);
        valueLabel.AddThemeConstantOverride("shadow_offset_y", 1);
        ApplyLocaleFont(valueLabel);

        cell.AddChild(headerLabel);
        cell.AddChild(valueLabel);
        column.AddChild(cell);
        return valueLabel;
    }

    private static void SetValue(Label label, string value, Color color)
    {
        label.Text = value;
        label.AddThemeColorOverride("font_color", value == "-" ? MissingColor : color);
    }

    private static void ApplyLocaleFont(Control control)
    {
        try
        {
            control.ApplyLocaleFontSubstitution(FontType.Regular, "font");
        }
        catch
        {
            // Keep the inherited theme font if locale font substitution is unavailable.
        }
    }

    private static StyleBoxFlat CreatePanelStyle()
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(0.055f, 0.063f, 0.082f, 0.94f),
            BorderColor = new Color(0.76f, 0.62f, 0.33f, 0.95f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 7,
            CornerRadiusTopRight = 7,
            CornerRadiusBottomLeft = 7,
            CornerRadiusBottomRight = 7,
            ShadowColor = new Color(0f, 0f, 0f, 0.55f),
            ShadowSize = 6,
            ShadowOffset = new Vector2(0f, 2f),
            AntiAliasing = true
        };
    }
}
