using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;

namespace Ayumu_Yumeji.GUI;

internal static class Theme
{
    public static readonly ThemeColor Title = ThemeColor.Ink(56, 139, 217);
    public static readonly ThemeColor Mark = ThemeColor.Ink(96, 178, 255);
    public static readonly ThemeColor Faint = ThemeColor.Ink(108, 114, 126);
    public static readonly ThemeColor Focus = ThemeColor.Hue(255, 170, 60);
    public static readonly ThemeColor Beyond = ThemeColor.Hue(178, 164, 236);
    public static readonly ThemeColor Added = ThemeColor.Hue(80, 220, 120);
    public static readonly ThemeColor Removed = ThemeColor.Hue(255, 96, 96);
    public static readonly ThemeColor Changed = ThemeColor.Hue(245, 210, 90);
    public static readonly ThemeColor Moved = ThemeColor.Hue(90, 205, 235);
    public static readonly ThemeColor Conflict = ThemeColor.Hue(238, 112, 232);
    public static readonly ThemeColor ScriptText = ThemeColor.Hue(206, 157, 125);
    public static readonly ThemeColor ScriptNumber = ThemeColor.Hue(181, 206, 168);
    public static readonly ThemeColor ScriptSign = ThemeColor.Ink(139, 147, 160);
    public static readonly ThemeColor ScriptGenerator = ThemeColor.Hue(86, 182, 194);
    public static readonly ThemeColor ScriptCode = ThemeColor.Ink(160, 160, 160);

    private static readonly ThemeColor Accent = ThemeColor.Surface(56, 139, 217);
    private static readonly ThemeColor AccentHover = ThemeColor.Surface(74, 158, 236);
    private static readonly ThemeColor AccentActive = ThemeColor.Surface(96, 178, 255);

    private static readonly Vector4 Danger = Rgb(178, 60, 60);
    private static readonly Vector4 DangerHover = Rgb(206, 74, 74);
    private static readonly Vector4 DangerActive = Rgb(228, 92, 92);

    public static ThemePalette Palette { get; private set; } = ThemePalette.Dark;

    private static ImGuiStyle? _defaults;

    public static unsafe void Apply(ImGuiStylePtr style, ThemeColors colors, float scale, bool rounded)
    {
        Palette = ThemePalette.Of(colors);
        if (_defaults is { } defaults) *style.Handle = defaults;
        else _defaults = *style.Handle;

        ImGui.StyleColorsDark();

        style.WindowPadding = new Vector2(12f, 10f);
        style.FramePadding = new Vector2(8f, 4f);
        style.CellPadding = new Vector2(6f, 4f);
        style.ItemSpacing = new Vector2(9f, 6f);
        style.ItemInnerSpacing = new Vector2(6f, 4f);
        style.ScrollbarSize = 13f;
        style.GrabMinSize = 11f;

        style.TabBorderSize = 0f;
        style.TabBarOverlineSize = 2f;

        style.WindowRounding = rounded ? 7f : 0f;
        style.ChildRounding = rounded ? 6f : 0f;
        style.FrameRounding = rounded ? 5f : 0f;
        style.PopupRounding = rounded ? 6f : 0f;
        style.ScrollbarRounding = rounded ? 9f : 0f;
        style.GrabRounding = rounded ? 5f : 0f;
        style.TabRounding = rounded ? 6f : 0f;

        style.DisabledAlpha = 0.45f;

        var c = style.Colors;
        foreach (ref var color in c) color = Mixed(color);

        c[(int)ImGuiCol.Text] = Mixed(Rgb(223, 226, 232));
        c[(int)ImGuiCol.TextDisabled] = Faint;
        c[(int)ImGuiCol.TextLink] = Mark;
        c[(int)ImGuiCol.TextSelectedBg] = Mixed(Rgba(56, 139, 217, 0.35f));

        c[(int)ImGuiCol.WindowBg] = Mixed(Rgb(21, 23, 29));
        c[(int)ImGuiCol.ChildBg] = Vector4.Zero;
        c[(int)ImGuiCol.PopupBg] = Mixed(Rgb(26, 29, 36));
        c[(int)ImGuiCol.Border] = Mixed(Rgb(46, 51, 62));
        c[(int)ImGuiCol.BorderShadow] = Vector4.Zero;

        c[(int)ImGuiCol.FrameBg] = Mixed(Rgb(14, 16, 21));
        c[(int)ImGuiCol.FrameBgHovered] = Mixed(Rgb(26, 40, 56));
        c[(int)ImGuiCol.FrameBgActive] = Mixed(Rgb(32, 52, 74));

        c[(int)ImGuiCol.TitleBg] = Mixed(Rgb(16, 18, 23));
        c[(int)ImGuiCol.TitleBgActive] = Mixed(Rgb(22, 26, 33));
        c[(int)ImGuiCol.TitleBgCollapsed] = Mixed(Rgba(16, 18, 23, 0.75f));
        c[(int)ImGuiCol.MenuBarBg] = Mixed(Rgb(22, 25, 32));

        c[(int)ImGuiCol.ScrollbarBg] = Vector4.Zero;
        c[(int)ImGuiCol.ScrollbarGrab] = Mixed(Rgb(52, 58, 71));
        c[(int)ImGuiCol.ScrollbarGrabHovered] = Mixed(Rgb(66, 74, 89));
        c[(int)ImGuiCol.ScrollbarGrabActive] = Mixed(Rgb(78, 120, 164));

        c[(int)ImGuiCol.CheckboxSelectedBg] = c[(int)ImGuiCol.FrameBg];
        c[(int)ImGuiCol.CheckMark] = Mark;
        c[(int)ImGuiCol.SliderGrab] = Accent;
        c[(int)ImGuiCol.SliderGrabActive] = AccentActive;

        c[(int)ImGuiCol.Button] = Mixed(Rgb(38, 43, 53));
        c[(int)ImGuiCol.ButtonHovered] = Mixed(Rgb(52, 74, 100));
        c[(int)ImGuiCol.ButtonActive] = Mixed(Rgb(62, 92, 126));

        c[(int)ImGuiCol.Header] = Mixed(Rgb(30, 45, 62));
        c[(int)ImGuiCol.HeaderHovered] = Mixed(Rgb(40, 64, 90));
        c[(int)ImGuiCol.HeaderActive] = Mixed(Rgb(48, 78, 110));

        c[(int)ImGuiCol.Separator] = Mixed(Rgb(46, 51, 62));
        c[(int)ImGuiCol.SeparatorHovered] = Accent;
        c[(int)ImGuiCol.SeparatorActive] = AccentActive;

        c[(int)ImGuiCol.ResizeGrip] = Mixed(Rgba(56, 66, 82, 0.6f));
        c[(int)ImGuiCol.ResizeGripHovered] = Accent;
        c[(int)ImGuiCol.ResizeGripActive] = AccentActive;

        c[(int)ImGuiCol.Tab] = Mixed(Rgb(23, 26, 33));
        c[(int)ImGuiCol.TabHovered] = Mixed(Rgb(46, 72, 102));
        c[(int)ImGuiCol.TabSelected] = Mixed(Rgb(32, 46, 64));
        c[(int)ImGuiCol.TabSelectedOverline] = AccentActive;
        c[(int)ImGuiCol.TabDimmed] = Mixed(Rgb(20, 22, 28));
        c[(int)ImGuiCol.TabDimmedSelected] = Mixed(Rgb(27, 34, 46));
        c[(int)ImGuiCol.TabDimmedSelectedOverline] = Mixed(Rgb(44, 74, 110));

        c[(int)ImGuiCol.PlotLines] = Accent;
        c[(int)ImGuiCol.PlotLinesHovered] = AccentActive;
        c[(int)ImGuiCol.PlotHistogram] = Accent;
        c[(int)ImGuiCol.PlotHistogramHovered] = AccentActive;

        c[(int)ImGuiCol.TableHeaderBg] = Mixed(Rgb(27, 31, 40));
        c[(int)ImGuiCol.TableBorderStrong] = Mixed(Rgb(50, 56, 69));
        c[(int)ImGuiCol.TableBorderLight] = Mixed(Rgb(34, 39, 49));
        c[(int)ImGuiCol.TableRowBg] = Vector4.Zero;
        c[(int)ImGuiCol.TableRowBgAlt] = Mixed(Rgba(255, 255, 255, 0.022f));

        c[(int)ImGuiCol.DragDropTarget] = AccentActive;
        // Hides ImGui's own focus frame, which sits 4 px off the item and under anything drawn later. MainWindow draws one instead.
        c[(int)ImGuiCol.NavCursor] = Vector4.Zero;
        c[(int)ImGuiCol.NavWindowingHighlight] = Vector4.Zero;
        c[(int)ImGuiCol.NavWindowingDimBg] = Rgba(20, 22, 28, Palette.Light ? 0.3f : 0.6f);
        c[(int)ImGuiCol.ModalWindowDimBg] = Rgba(10, 11, 14, Palette.Light ? 0.3f : 0.55f);

        style.ScaleAllSizes(scale);
        // Set after ScaleAllSizes, so that lines stay thin on displays with a high scale.
        style.WindowBorderSize = style.ChildBorderSize = style.PopupBorderSize = style.TabBarBorderSize = 1f;
        style.SeparatorSize = style.InputTextCursorSize = 1f;
        style.FrameBorderSize = Palette.Light ? 1f : 0f;
        style.SeparatorTextBorderSize = 2f;
        style.ScrollbarPadding = 3f;
        style.FontScaleDpi = scale;
    }

    public static bool PrimaryButton(string label, Vector2 size = default)
    {
        PushFilled();
        bool clicked = ImGui.Button(label, size);
        PopFilled();
        return clicked;
    }

    public static bool DangerButton(string label, Vector2 size = default)
    {
        PushFilled(Danger, DangerHover, DangerActive);
        bool clicked = ImGui.Button(label, size);
        PopFilled();
        return clicked;
    }

    public static void PushFilled() => PushFilled(Accent, AccentHover, AccentActive);

    private static void PushFilled(Vector4 fill, Vector4 hover, Vector4 active)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, fill);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, hover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, active);
        ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(Palette.TextOver(fill.AsVector3()), 1f));
    }

    public static void PopFilled() => ImGui.PopStyleColor(4);

    public static Vector4 Legible(Vector4 color) => new(Palette.Legible(color.AsVector3(), color.AsVector3()), color.W);

    private static Vector4 Mixed(Vector4 dark) => new(Palette.Mixed(dark.AsVector3()), dark.W);

    private static Vector4 Rgba(int r, int g, int b, float a) => new(r / 255f, g / 255f, b / 255f, a);
}
