using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using SpireCodexStats.Game;

namespace SpireCodexStats.UI;

/// <summary>
/// 启动时显示的鸣谢弹窗：感谢 Spire Codex 提供数据，并提供“以后不再显示”选项。
/// 注意：本工程没有 Godot 的 C# 源生成器，Node/Control 的虚方法（_Ready/_Process 等）不会被调用，
/// 所以界面全部在构造时搭好，交互只依赖 C# 事件（Button.Pressed）。
/// </summary>
public partial class AcknowledgementPopup : Control, IScreenContext
{
    private const float PanelWidth = 720f;
    private const string TitleText = "鸣谢 · Spire Codex";
    private const string BodyText =
        "本 Mod（Spire Codex 卡牌统计）的卡牌统计数据均来自 Spire Codex（spire-codex.com）。谨向 Spire Codex 团队致以诚挚的谢意。\n\n" +
        "他们在创意工坊也有 Mod「Spire Codex - Ultimate Companion & Stats Aggregator」。\n\n" +
        "本 Mod 也会在每局结束后自动匿名上传你的对战数据到 spire-codex.com。";

    private static readonly Color TitleColor = new(0.96f, 0.84f, 0.52f, 1f);
    private static readonly Color BodyColor = new(0.92f, 0.91f, 0.87f, 1f);
    private static readonly Color AccentColor = new(0.76f, 0.62f, 0.33f, 1f);
    private static readonly Color OutlineColor = new(0f, 0f, 0f, 0.92f);

    private readonly CheckBox _dontShowAgain;
    private readonly Button _confirmButton;

    public Control? DefaultFocusedControl => _confirmButton;

    private AcknowledgementPopup()
    {
        Name = "SpireCodexStatsAcknowledgement";
        MouseFilter = MouseFilterEnum.Stop;
        FillParent(this);

        var center = new CenterContainer
        {
            Name = "Center",
            MouseFilter = MouseFilterEnum.Ignore
        };
        FillParent(center);
        AddChild(center);

        var panel = new PanelContainer
        {
            Name = "Panel",
            CustomMinimumSize = new Vector2(PanelWidth, 0f)
        };
        panel.AddThemeStyleboxOverride("panel", CreatePanelStyle());
        center.AddChild(panel);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 40);
        margin.AddThemeConstantOverride("margin_right", 40);
        margin.AddThemeConstantOverride("margin_top", 30);
        margin.AddThemeConstantOverride("margin_bottom", 30);
        panel.AddChild(margin);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 16);
        margin.AddChild(column);

        var title = new Label
        {
            Text = TitleText,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 30);
        title.AddThemeColorOverride("font_color", TitleColor);
        title.AddThemeColorOverride("font_outline_color", OutlineColor);
        title.AddThemeConstantOverride("outline_size", 4);
        ApplyChineseFont(title, FontType.Bold);
        column.AddChild(title);

        var divider = new ColorRect
        {
            Color = new Color(0.76f, 0.62f, 0.33f, 0.45f),
            CustomMinimumSize = new Vector2(0f, 1f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        column.AddChild(divider);

        var body = new Label
        {
            Text = BodyText,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        body.AddThemeFontSizeOverride("font_size", 20);
        body.AddThemeColorOverride("font_color", BodyColor);
        body.AddThemeConstantOverride("line_spacing", 6);
        ApplyChineseFont(body, FontType.Regular);
        column.AddChild(body);

        var checkRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        _dontShowAgain = new CheckBox
        {
            Text = "以后不再显示"
        };
        _dontShowAgain.AddThemeFontSizeOverride("font_size", 20);
        _dontShowAgain.AddThemeColorOverride("font_color", BodyColor);
        _dontShowAgain.AddThemeColorOverride("font_hover_color", TitleColor);
        _dontShowAgain.AddThemeColorOverride("font_pressed_color", TitleColor);
        _dontShowAgain.AddThemeColorOverride("font_focus_color", TitleColor);
        _dontShowAgain.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        _dontShowAgain.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        _dontShowAgain.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
        _dontShowAgain.AddThemeStyleboxOverride("hover_pressed", new StyleBoxEmpty());
        _dontShowAgain.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        ApplyCheckBoxIcons(_dontShowAgain);
        ApplyChineseFont(_dontShowAgain, FontType.Regular);
        checkRow.AddChild(_dontShowAgain);
        column.AddChild(checkRow);

        var buttonRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        _confirmButton = new Button
        {
            Text = "我知道了",
            CustomMinimumSize = new Vector2(220f, 56f)
        };
        _confirmButton.AddThemeFontSizeOverride("font_size", 22);
        _confirmButton.AddThemeColorOverride("font_color", TitleColor);
        _confirmButton.AddThemeColorOverride("font_hover_color", Colors.White);
        _confirmButton.AddThemeColorOverride("font_pressed_color", TitleColor);
        _confirmButton.AddThemeColorOverride("font_focus_color", Colors.White);
        _confirmButton.AddThemeStyleboxOverride("normal", CreateButtonStyle(new Color(0.14f, 0.13f, 0.11f, 1f), AccentColor));
        _confirmButton.AddThemeStyleboxOverride("hover", CreateButtonStyle(new Color(0.27f, 0.22f, 0.14f, 1f), TitleColor));
        _confirmButton.AddThemeStyleboxOverride("pressed", CreateButtonStyle(new Color(0.09f, 0.08f, 0.07f, 1f), AccentColor));
        _confirmButton.AddThemeStyleboxOverride("focus", CreateFocusStyle());
        ApplyChineseFont(_confirmButton, FontType.Regular);
        _confirmButton.Pressed += OnConfirmPressed;
        buttonRow.AddChild(_confirmButton);
        column.AddChild(buttonRow);
    }

    public static AcknowledgementPopup Create()
    {
        return new AcknowledgementPopup();
    }

    public void FocusConfirm()
    {
        try
        {
            _confirmButton.GrabFocus();
        }
        catch
        {
            // Focus is best-effort only.
        }
    }

    private void OnConfirmPressed()
    {
        try
        {
            ModSettings.SetHideAcknowledgement(_dontShowAgain.ButtonPressed);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[鸣谢] 保存鸣谢设置失败：{ex.Message}");
        }

        Close();
    }

    private void Close()
    {
        try
        {
            if (NModalContainer.Instance != null)
            {
                NModalContainer.Instance.ClearIfOpen(this);
                return;
            }
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[鸣谢] 关闭鸣谢弹窗失败：{ex.Message}");
        }

        QueueFree();
    }

    private static void FillParent(Control control)
    {
        control.AnchorLeft = 0f;
        control.AnchorTop = 0f;
        control.AnchorRight = 1f;
        control.AnchorBottom = 1f;
        control.OffsetLeft = 0f;
        control.OffsetTop = 0f;
        control.OffsetRight = 0f;
        control.OffsetBottom = 0f;
    }

    private static void ApplyChineseFont(Control control, FontType fontType)
    {
        try
        {
            control.ApplyLocaleFontSubstitution(fontType, "font");

            string language = LocManager.Instance?.Language ?? string.Empty;
            if (language.Length != 0 && FontManager.NeedsFontSubstitution(language))
            {
                return;
            }

            // 当前语言不需要字体替换时（例如英文），界面文字仍是中文，改用中文字体以免缺字。
            Font? font = FontManager.GetSubstituteFont("zhs", fontType);
            if (font != null)
            {
                control.AddThemeFontOverride("font", font);
            }
        }
        catch
        {
            // Keep the inherited theme font if font substitution is unavailable.
        }
    }

    /// <summary>
    /// 默认主题的勾选框图标在深色弹窗上看不清，这里换成自绘的浅色方框与对勾。
    /// </summary>
    private static void ApplyCheckBoxIcons(CheckBox checkBox)
    {
        try
        {
            Texture2D uncheckedTexture = CreateCheckTexture(false);
            Texture2D checkedTexture = CreateCheckTexture(true);
            checkBox.AddThemeIconOverride("unchecked", uncheckedTexture);
            checkBox.AddThemeIconOverride("unchecked_disabled", uncheckedTexture);
            checkBox.AddThemeIconOverride("checked", checkedTexture);
            checkBox.AddThemeIconOverride("checked_disabled", checkedTexture);
        }
        catch
        {
            // Keep the theme icons if custom textures cannot be created.
        }
    }

    private static Texture2D CreateCheckTexture(bool isChecked)
    {
        const int size = 24;
        const int borderWidth = 2;

        var borderColor = new Color(0.96f, 0.84f, 0.52f, 1f);
        var fillColor = new Color(0.16f, 0.15f, 0.13f, 1f);
        var checkColor = new Color(0.96f, 0.84f, 0.52f, 1f);

        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool corner = (x < borderWidth && y < borderWidth)
                    || (x >= size - borderWidth && y < borderWidth)
                    || (x < borderWidth && y >= size - borderWidth)
                    || (x >= size - borderWidth && y >= size - borderWidth);
                bool onBorder = x < borderWidth || y < borderWidth || x >= size - borderWidth || y >= size - borderWidth;

                Color color;
                if (corner)
                {
                    color = Colors.Transparent;
                }
                else if (onBorder)
                {
                    color = borderColor;
                }
                else if (isChecked && IsOnCheckMark(x, y))
                {
                    color = checkColor;
                }
                else
                {
                    color = fillColor;
                }

                image.SetPixel(x, y, color);
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    private static bool IsOnCheckMark(int x, int y)
    {
        return IsNearSegment(x, y, new Vector2(5.5f, 12.5f), new Vector2(10f, 17f), 1.6f)
            || IsNearSegment(x, y, new Vector2(10f, 17f), new Vector2(18.5f, 7f), 1.6f);
    }

    private static bool IsNearSegment(int x, int y, Vector2 a, Vector2 b, float halfWidth)
    {
        var point = new Vector2(x + 0.5f, y + 0.5f);
        Vector2 ab = b - a;
        float lengthSquared = ab.LengthSquared();
        if (lengthSquared <= 0.0001f)
        {
            return point.DistanceTo(a) <= halfWidth;
        }

        float t = Mathf.Clamp((point - a).Dot(ab) / lengthSquared, 0f, 1f);
        Vector2 closest = a + ab * t;
        return point.DistanceTo(closest) <= halfWidth;
    }

    private static StyleBoxFlat CreatePanelStyle()
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(0.055f, 0.063f, 0.082f, 0.98f),
            BorderColor = AccentColor,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 12,
            CornerRadiusTopRight = 12,
            CornerRadiusBottomLeft = 12,
            CornerRadiusBottomRight = 12,
            ShadowColor = new Color(0f, 0f, 0f, 0.6f),
            ShadowSize = 12,
            ShadowOffset = new Vector2(0f, 4f),
            AntiAliasing = true
        };
    }

    private static StyleBoxFlat CreateButtonStyle(Color background, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = background,
            BorderColor = border,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 24f,
            ContentMarginRight = 24f,
            ContentMarginTop = 10f,
            ContentMarginBottom = 10f,
            AntiAliasing = true
        };
    }

    private static StyleBoxFlat CreateFocusStyle()
    {
        return new StyleBoxFlat
        {
            BgColor = new Color(0f, 0f, 0f, 0f),
            BorderColor = TitleColor,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            AntiAliasing = true
        };
    }
}
