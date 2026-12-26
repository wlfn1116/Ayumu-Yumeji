using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private static bool BeginRestorableTab(string label, ref string restore)
    {
        var flags = label == restore ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        bool open = ImGui.BeginTabItem(label, ref Unsafe.NullRef<bool>(), flags);
        if (flags != ImGuiTabItemFlags.None) restore = "";
        return open;
    }

    private string ShownTitle => _settingsOpen ? SettingsTab : _explorerOpen ? _explorer.Title : _tabs[_activeTab].Title;

    private const float SwitcherListDelay = 0.15f;

    private unsafe void DrawSwitcher()
    {
        var context = ImGui.GetCurrentContext();
        var list = ImGui.GetForegroundDrawList();
        var shown = context.NavWindowingTargetAnim;
        if (!shown.IsNull && shown.Active && context.NavWindowingHighlightAlpha > 0f)
            list.AddOutline(shown.Pos, shown.Pos + shown.Size, ImGui.GetColorU32((Vector4)Theme.Focus with { W = context.NavWindowingHighlightAlpha }), 2f, shown.WindowRounding);
        var target = context.NavWindowingTarget;
        if (target.IsNull) return;
        var overlay = ImGuiP.FindWindowByName("##NavWindowingOverlay");
        if (!overlay.IsNull) overlay.HiddenFramesForRenderOnly = 2;
        if (context.NavWindowingTimer < SwitcherListDelay) return;
        var rows = new List<(string Label, bool Picked)>();
        var order = context.WindowsFocusOrder;
        for (int i = order.Size - 1; i >= 0; i--)
        {
            var window = order[i];
            if (!ImGuiP.IsWindowNavFocusable(window)) continue;
            string name = Marshal.PtrToStringUTF8((nint)window.Name) ?? "";
            if (name.IndexOf("##", StringComparison.Ordinal) is >= 0 and int hidden) name = name[..hidden];
            rows.Add((name.Length > 0 ? name : ShownTitle, window.Handle == target.Handle));
        }
        if (rows.Count == 0) return;
        var style = ImGui.GetStyle();
        float line = ImGui.GetTextLineHeightWithSpacing(), pad = style.WindowPadding.X, inner = style.FramePadding.X, gap = style.ItemSpacing.Y;
        Vector2 size = new(MathF.Round(rows.Max(row => ImGui.CalcTextSize(row.Label).X) + (pad + inner) * 2f), MathF.Round(rows.Count * line + pad * 2f - gap));
        var viewport = ImGui.GetMainViewport();
        Vector2 center = viewport.Pos + viewport.Size * 0.5f, min = new(MathF.Round(center.X - size.X * 0.5f), MathF.Round(center.Y - size.Y * 0.5f)), max = min + size;
        list.AddRectFilled(min, max, ImGui.GetColorU32(ImGuiCol.PopupBg), style.PopupRounding);
        list.AddOutline(min, max, ImGui.GetColorU32(ImGuiCol.Border), 1f, style.PopupRounding);
        float top = min.Y + pad - gap * 0.5f;
        foreach (var (label, picked) in rows)
        {
            if (picked) list.AddRectFilled(new Vector2(min.X + 1f, MathF.Round(top)), new Vector2(max.X - 1f, MathF.Round(top + line)), ImGui.GetColorU32(ImGuiCol.Header));
            list.AddText(new Vector2(min.X + pad + inner, MathF.Round(top + gap * 0.5f)), ImGui.GetColorU32(ImGuiCol.Text), label);
            top += line;
        }
    }

    // ImGui shows the keyboard focus when the program puts the cursor in a text box, even if the mouse opened it.
    private static void HideFrameOnTextBox()
    {
        var context = ImGui.GetCurrentContext();
        if (context.ActiveId != 0 && context.ActiveId != context.ActiveIdPreviousFrame && context.ActiveId == context.InputTextState.ID)
            context.NavCursorVisible = false;
    }

    private static void DrawFocusFrame()
    {
        var context = ImGui.GetCurrentContext();
        if (!context.NavCursorVisible || !context.NavWindowingTarget.IsNull) return;
        var window = context.NavWindow;
        if (window.IsNull) return;
        var list = ImGui.GetForegroundDrawList();
        uint color = ImGui.GetColorU32(Theme.Focus);
        if (context.NavId == 0)
        {
            var pane = window.OuterRectClipped;
            if ((window.Flags & ImGuiWindowFlags.ChildWindow) != 0) list.AddOutline(pane.Min, pane.Max, color);
            return;
        }
        if (!context.NavIdIsAlive) return;
        var rect = ImGuiP.WindowRectRelToAbs(window, window.NavRectRel[context.NavLayer == ImGuiNavLayer.Main ? 0 : 1]);
        var clip = rect.Max.Y <= window.InnerRect.Min.Y ? window.OuterRectClipped : window.InnerClipRect;
        list.PushClipRect(clip.Min - Vector2.One, clip.Max + Vector2.One, false);
        Vector2 min = new(MathF.Floor(rect.Min.X) - 1f, MathF.Floor(rect.Min.Y) - 1f), max = new(MathF.Ceiling(rect.Max.X) + 1f, MathF.Ceiling(rect.Max.Y) + 1f);
        list.AddOutline(min, max, color, rounding: ImGui.GetStyle().FrameRounding);
        list.PopClipRect();
    }

    private void DrawTabRow()
    {
        var style = ImGui.GetStyle();
        var rowStart = ImGui.GetCursorPos();
        var rowScreen = ImGui.GetCursorScreenPos();
        float full = ImGui.GetContentRegionAvail().X;

        uint separator = ImGui.GetColorU32(ImGuiCol.TabSelected);
        float settingsWidth = _settingsTabWidth > 0f
            ? _settingsTabWidth
            : ImGui.CalcTextSize(SettingsTab).X + ImGui.CalcTextSize(_explorer.Title).X + style.FramePadding.X * 4f + style.ItemInnerSpacing.X + 2f;

        string restoreRight = "";
        if (_restoreTab == SettingsTab || _restoreTab == _explorer.Title)
        {
            (_settingsOpen, _explorerOpen) = (_restoreTab == SettingsTab, _restoreTab != SettingsTab);
            (restoreRight, _restoreTab) = (_restoreTab, "");
        }

        bool showing = _settingsOpen || _explorerOpen;
        if (showing) PushUnselected();

        float barWidth = MathF.Max(1f, full - settingsWidth);
        float lineY = rowScreen.Y + ImGui.GetFrameHeight() - 1f;

        ImGui.BeginChild("##page_tabs", new Vector2(barWidth, ImGui.GetFrameHeight()),
            ImGuiChildFlags.NavFlattened, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (ImGui.BeginTabBar("##pages"))
        {
            bool restoring = _restoreTab.Length > 0;
            int shown = -1, pressed = -1;
            for (int i = 0; i < _tabs.Length; i++)
            {
                if (!_tabs[i].Available || _tabs[i] == _explorer) continue;
                bool open = BeginRestorableTab(_tabs[i].Title, ref _restoreTab);
                if (ImGui.IsItemActivated()) (_settingsOpen, _explorerOpen, pressed) = (false, false, i);
                if (!open) continue;
                shown = i;
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
            if (pressed >= 0) _activeTab = pressed;
            else if (shown >= 0 && !(restoring && _restoreTab.Length == 0)) _activeTab = shown;
            _restoreTab = "";
        }
        Underline(rowScreen.X, barWidth, lineY, separator);
        ImGui.EndChild();
        if (showing) ImGui.PopStyleColor(2);
        float rowEnd = ImGui.GetCursorPosY();

        ImGui.SetCursorPos(new Vector2(rowStart.X + full - settingsWidth, rowStart.Y));

        if (!showing) PushUnselected();
        if (ImGui.BeginTabBar("##settings_bar"))
        {
            float barLeft = ImGui.GetCursorScreenPos().X;
            bool open = BeginRestorableTab(_explorer.Title, ref restoreRight);
            if (ImGui.IsItemActivated()) (_settingsOpen, _explorerOpen) = (false, true);
            if (open) ImGui.EndTabItem();
            open = BeginRestorableTab(SettingsTab, ref restoreRight);
            UI.Remember(ref _settingsTabWidth, ImGui.GetItemRectMax().X - barLeft);
            if (ImGui.IsItemActivated()) (_settingsOpen, _explorerOpen) = (true, false);
            if (open) ImGui.EndTabItem();
            ImGui.EndTabBar();
        }
        if (!showing) ImGui.PopStyleColor(2);

        Underline(rowScreen.X, full, lineY, separator);

        ImGui.SetCursorPos(new Vector2(rowStart.X, rowEnd));
    }

    private static void Underline(float x, float width, float y, uint color) =>
        ImGui.GetWindowDrawList().AddHLine(y, x, x + width, color, MathF.Max(1f, ImGui.GetStyle().TabBarBorderSize));

    private void DrawOpenTab()
    {
        if (_settingsOpen)
        {
            ImGui.BeginChild("##scroll_settings");
            DrawSettingsTab();
            ImGui.EndChild();
            return;
        }
        var tab = _explorerOpen ? _explorer : _tabs[Math.Clamp(_activeTab, 0, _tabs.Length - 1)];
        if (!tab.Available) tab = _tabs[0];
        tab.Draw();
    }

    private static void PushUnselected()
    {
        ImGui.PushStyleColor(ImGuiCol.TabSelected, ImGui.GetColorU32(ImGuiCol.Tab));
        ImGui.PushStyleColor(ImGuiCol.TabSelectedOverline, 0u);
    }

    private void StepTab(int by)
    {
        var row = new List<string>(_tabs.Length + 1);
        foreach (var tab in _tabs)
            if (tab.Available && tab != _explorer) row.Add(tab.Title);
        row.Add(_explorer.Title);
        row.Add(SettingsTab);
        string wanted = row[((Math.Max(0, row.IndexOf(ShownTitle)) + by) % row.Count + row.Count) % row.Count];
        _restoreTab = wanted;
        int index = Array.FindIndex(_tabs, tab => tab.Title == wanted);
        if (index >= 0 && _tabs[index] != _explorer) _activeTab = index;
        (_settingsOpen, _explorerOpen) = (false, false);
    }
}
