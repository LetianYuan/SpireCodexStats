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
    public const float PanelWidth = 80f;
    public const float PanelGap = 6f;
    public const float RowHeight = 40f;
    public const float RowCount = 4f;
    private const float PaddingX = 4f;
    private const float PaddingY = 4f;
    public const float PanelHeight = RowHeight * RowCount + PaddingY * 2f;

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
            ZIndex = 80,
            Size = new Vector2(PanelWidth, PanelHeight)
        };
        panel.AddThemeStyleboxOverride("panel", CreatePanelStyle());

        var column = new VBoxContainer
        {
            Name = "StatsColumn",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(PaddingX, PaddingY),
            Size = new Vector2(PanelWidth - PaddingX * 2f, PanelHeight - PaddingY * 2f)
        };
        column.AddThemeConstantOverride("separation", 0);
        panel.AddChild(column);

        Label score = AddCell(column, "评分", ValueColor);
        Label winRate = AddCell(column, "胜率", WinRateColor);
        Label pickRate = AddCell(column, "选取率", PickRateColor);
        Label elo = AddCell(column, "ELO", EloColor);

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

    public static void Update(StatsOverlayHandle handle, CardStatDisplay data)
    {
        SetValue(handle.ScoreValue, data.Score, ValueColor);
        SetValue(handle.WinRateValue, data.WinRate, WinRateColor);
        SetValue(handle.PickRateValue, data.PickRate, PickRateColor);
        SetValue(handle.EloValue, data.Elo, EloColor);
        handle.Panel.Visible = true;
    }

    public static void SetGeometry(StatsOverlayHandle handle, Vector2 framePosition)
    {
        handle.Panel.Position = new Vector2(framePosition.X - PanelWidth - PanelGap, framePosition.Y);
        handle.Panel.Size = new Vector2(PanelWidth, PanelHeight);
        handle.Column.Position = new Vector2(PaddingX, PaddingY);
        handle.Column.Size = new Vector2(PanelWidth - PaddingX * 2f, PanelHeight - PaddingY * 2f);
    }

    private static Label AddCell(VBoxContainer column, string header, Color valueColor)
    {
        var cell = new VBoxContainer
        {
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
