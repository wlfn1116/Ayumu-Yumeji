using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal static partial class UI
{
    private static bool _drawAgain;

    public static void DrawAgain() => _drawAgain = true;

    public static bool Ready(Task work)
    {
        if (!work.IsCompleted) DrawAgain();
        return work.IsCompleted;
    }

    public static void Remember<T>(ref T size, T now) where T : IEquatable<T>
    {
        if (!size.Equals(now)) DrawAgain();
        size = now;
    }

    public static unsafe bool Settled()
    {
        var context = ImGui.GetCurrentContext();
        bool settled = !_drawAgain && context.NavInitResult.ID == 0;
        _drawAgain = false;
        for (int i = 0; settled && i < context.Windows.Size; i++) settled = !Outdated(context.Windows[i]);
        for (int i = 0; settled && i < context.Tables.Buf.Size; i++) settled = !Outdated(context.Tables.Buf.Data + i, context.FrameCount);
        for (int i = 0; settled && i < context.TabBars.Buf.Size; i++) settled = !Outdated(context.TabBars.Buf.Data + i, context.FrameCount);
        return settled;
    }

    private static bool Outdated(ImGuiWindowPtr window)
    {
        bool Has(ImGuiWindowFlags flag) => (window.Flags & flag) != 0;
        if (!window.Active) return false;
        if (window.Hidden) return window.HiddenFramesCannotSkipItems > 0;
        if (Has(ImGuiWindowFlags.Popup) && !StillOpen(window)) return true;
        if (window.ScrollTarget.X != float.MaxValue || window.ScrollTarget.Y != float.MaxValue) return true;
        Vector2 content = Vector2.Truncate(window.DC.CursorMaxPos - window.DC.CursorStartPos), given = window.ContentSizeExplicit;
        content = new Vector2(given.X != 0f ? given.X : content.X, given.Y != 0f ? given.Y : content.Y);
        if (Has(ImGuiWindowFlags.AlwaysAutoResize))
        {
            bool sized = content.Y == window.ContentSize.Y && (content.X == window.ContentSize.X || Has(ImGuiWindowFlags.ChildWindow));
            if (!sized || !Has(ImGuiWindowFlags.HorizontalScrollbar)) return !sized;
        }
        if (Has(ImGuiWindowFlags.NoScrollbar)) return false;
        Vector2 needed = content + window.WindowPadding * 2f, room = window.InnerRect.Max - window.InnerRect.Min + window.ScrollbarSizes;
        float bar = ImGui.GetStyle().ScrollbarSize;
        bool down = Has(ImGuiWindowFlags.AlwaysVerticalScrollbar) || needed.Y > room.Y;
        bool across = Has(ImGuiWindowFlags.AlwaysHorizontalScrollbar) || Has(ImGuiWindowFlags.HorizontalScrollbar) && needed.X > room.X - (down ? bar : 0f);
        down |= across && needed.Y > room.Y - bar;
        if (down != window.ScrollbarY || across != window.ScrollbarX)
        {
            // Otherwise ImGui leaves the bar on for good once it came and went a few times.
            window.ScrollbarXStabilizeToggledHistory = 0;
            return true;
        }
        Vector2 furthest = Vector2.Max(Vector2.Zero, needed - (window.InnerRect.Max - window.InnerRect.Min));
        return window.Scroll.X > furthest.X || window.Scroll.Y > furthest.Y;
    }

    private static unsafe bool StillOpen(ImGuiWindowPtr popup)
    {
        var open = ImGui.GetCurrentContext().OpenPopupStack;
        for (int i = 0; i < open.Size; i++)
            if (open[i].Window == popup.Handle) return true;
        return false;
    }

    private static bool Outdated(ImGuiTablePtr table, int frame)
    {
        if (table.LastFrameActive != frame) return false;
        if (table.HasScrollbarYPrev && !table.InnerWindow.ScrollbarY) return true;
        for (int i = 0; i < table.ColumnsCount; i++)
        {
            var column = TableColumn(table, i);
            bool fitting = (column.Flags & ImGuiTableColumnFlags.WidthFixed) != 0 && ((column.Flags & ImGuiTableColumnFlags.NoResize) != 0 || column.AutoFitQueue != 0);
            if (fitting && column.IsRequestOutput && ImGuiP.TableGetColumnWidthAuto(table, column) != column.WidthRequest) return true;
        }
        return false;
    }

    private static unsafe bool Outdated(ImGuiTabBarPtr bar, int frame)
    {
        if (bar.CurrFrameVisible != frame) return false;
        bool shrunk = bar.WidthAllTabs < bar.WidthAllTabsIdeal;
        for (int i = 0; i < bar.Tabs.Size; i++)
        {
            ImGuiTabItemPtr tab = bar.Tabs.Data + i;
            if (tab.LastFrameVisible != frame || tab.IndexDuringLayout < 0 || !shrunk && tab.Width != tab.ContentWidth) return true;
        }
        return false;
    }
}
