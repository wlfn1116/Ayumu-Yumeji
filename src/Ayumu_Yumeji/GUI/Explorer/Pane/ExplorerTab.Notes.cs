using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class ExplorerTab
{
    private static readonly uint BookmarkColour = Hex(0xF2C94C);

    private bool[] _bookmarked = [];
    private (MapGraph? Graph, int Version) _bookmarksOf;
    private bool _anyBookmark;
    private readonly List<(int Node, string Label)> _bookmarkLines = [], _debugRoomLines = [];
    private readonly Fold _bookmarkFold = new(), _debugRoomFold = new();
    private (MapGraph? Graph, int Version, int Names) _markedOf;

    private void MakeBookmarked(MapGraph graph)
    {
        if (_bookmarksOf == (graph, Marks.NotesVersion)) return;
        _bookmarksOf = (graph, Marks.NotesVersion);
        if (_bookmarked.Length != graph.Count) _bookmarked = new bool[graph.Count];
        else Array.Clear(_bookmarked);
        _anyBookmark = false;
        foreach (int map in Marks.Bookmarks)
            if (graph.NodeOf(map) is >= 0 and int node) (_bookmarked[node], _anyBookmark) = (true, true);
    }

    private string NoteShown(MapGraph graph, int node) =>
        work.Settings.ExplorerShowMarks && !IsHidden(node) ? Marks.Note(graph.Ids[node]) : "";

    private void DrawNote(MapGraph graph, int node)
    {
        int map = graph.Ids[node];
        bool bookmarked = Marks.IsBookmarked(map);
        if (ImGui.Checkbox("Bookmark", ref bookmarked)) Marks.SetBookmark(map, bookmarked);
        Tip(BookmarkHelp);
        ImGui.SeparatorText("Note");
        string note = Marks.Note(map);
        ImGui.PushID(map);
        if (InputLines("##map_note", ref note, new Vector2(Fill, LinesTall(5)), Data.SharedLocked ? ImGuiInputTextFlags.ReadOnly : ImGuiInputTextFlags.None))
            Marks.SetNote(map, note);
        ImGui.PopID();
    }

    private void ListMarked(MapGraph graph)
    {
        if (_markedOf == (graph, Marks.NotesVersion, _namesVersion)) return;
        _markedOf = (graph, Marks.NotesVersion, _namesVersion);
        _bookmarkLines.Clear();
        _debugRoomLines.Clear();
        for (int node = 0; node < graph.Count; node++)
        {
            if (Marks.IsBookmarked(graph.Ids[node])) _bookmarkLines.Add((node, Name(graph, node)));
            if (Marks.IsDebugRoom(graph.Ids[node])) _debugRoomLines.Add((node, Name(graph, node)));
        }
    }

    private void DrawDebugRooms(MapGraph graph)
    {
        if (_debugRoomLines.Count == 0 || !Folded($"Debug rooms ({Words.Counted(_debugRoomLines.Count, "map")})", "debug_rooms", _debugRoomLines, _debugRoomFold)) return;
        float cross = ImGui.GetFrameHeight(), inner = InnerGap;
        ImGui.BeginDisabled(Data.SharedLocked);
        bool clear = ImGui.Button("Remove all");
        ImGui.EndDisabled();
        int removed = 0;
        foreach (int i in _debugRoomFold.Shown)
        {
            var (node, label) = _debugRoomLines[i];
            float wide = ImGui.GetContentRegionAvail().X - cross - inner;
            ImGui.PushID(i);
            ImGui.AlignTextToFramePadding();
            Vector2 at = ImGui.GetCursorScreenPos() + new Vector2(0f, ImGui.GetStyle().FramePadding.Y);
            if (ImGui.Selectable("##debug_room", false, ImGuiSelectableFlags.None, new Vector2(wide, 0f))) Select(graph, node);
            ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(ImGuiCol.Text), Fit(label, wide));
            ImGui.SameLine(0, inner);
            ImGui.BeginDisabled(Data.SharedLocked);
            if (GlyphButton("×##remove", cross)) removed = graph.Ids[node];
            ImGui.EndDisabled();
            Tip("Remove from the list");
            ImGui.PopID();
        }
        if (clear) Marks.ClearDebugRooms();
        else if (removed != 0) Marks.SetDebugRoom(removed, false);
    }

    private void DrawBookmark(ImDrawListPtr dl, float right, float top)
    {
        float tall = Math.Clamp(MathF.Round(_view.NodeWide * 0.16f), 6f, 14f), wide = MathF.Ceiling(tall * 0.7f);
        float x = MathF.Round(right) - wide, y = MathF.Round(top) - tall - 2f;
        dl.AddRectFilled(new Vector2(x, y), new Vector2(x + wide, y + tall), BookmarkColour);
        dl.AddTriangleFilled(new Vector2(x, y + tall), new Vector2(x + wide, y + tall), new Vector2(x + wide * 0.5f, y + tall - wide * 0.5f), GameArt.Back);
    }
}
