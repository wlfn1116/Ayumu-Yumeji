using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class GraphicPicker
{
    private uint _for, _doneFor;
    private readonly GridCursor _cursor = new();
    private bool _open;
    private string _title = "", _folder = "", _name = "", _doneName = "";
    private readonly ListFilter _filter = new();
    private readonly RowKeys _keys = new();
    private int _index, _doneIndex;
    private GraphicKind _kind;
    private bool _keyed;
    private NameList _files = [];

    public void Ask(uint field, string title, string folder, string name, int index, GraphicKind kind, bool keyed = false)
    {
        (_for, _open, _title, _folder, _name, _index, _kind, _keyed) = (field, true, title, folder, name, index, kind, keyed);
        _filter.Reset();
    }

    public bool Took(uint field, out string name, out int index)
    {
        (name, index) = (_doneName, _doneIndex);
        if (field == 0 || _doneFor != field) return false;
        _doneFor = 0;
        return true;
    }

    public bool Field(Game game, Workspace work, uint field, string title, GraphicKind kind, ref string name, ref int index)
    {
        string folder = kind == GraphicKind.Face ? "FaceSet" : "CharSet";
        Vector2 size = kind == GraphicKind.Face ? new(Em(4f)) : new(Em(3f), Em(4f));
        ImGui.PushID((int)field);
        Vector2 at = GameArt.Box("##preview", size);
        bool ask = DoubleClicked();
        if (work.Previews.Get(game, folder, name, keyed: kind == GraphicKind.Character) is { } sheet) GameArt.Fit(ImGui.GetWindowDrawList(), GameArt.Frame(sheet, kind, index, ImGui.GetTime()), at, size);
        ImGui.SameLine();
        ImGui.BeginGroup();
        ask |= ImGui.Button("Set...");
        NotedText(kind == GraphicKind.Character ? work.Previews.CharSetNote(game, name) : null, Gray, Shown(name, index));
        ImGui.EndGroup();
        ImGui.PopID();
        if (ask) Ask(field, title, folder, name, index, kind);
        if (!Took(field, out string picked, out int place) || picked == name && place == index) return false;
        (name, index) = (picked, place);
        return true;
    }

    public static string Shown(string name, int index) => name.Length == 0 ? Words.None : $"{name}, number {index + 1}";

    public void Draw(Game game, Workspace work)
    {
        if (OpenAsked("###graphic_picker", ref _open)) _files = game.FileNames(_folder, fresh: true);
        var viewport = ImGui.GetMainViewport();
        var style = ImGui.GetStyle();
        float list = Em(16f), under = style.ItemSpacing.Y * 2f + ImGui.GetFrameHeight();
        Vector2 Around(Vector2 box) => DialogAround(new Vector2(list + style.ItemSpacing.X + box.X, box.Y + under));
        Vector2 sheet = new(320f, 256f), roomy = Vector2.Min(sheet * PixelZoom(2f), viewport.WorkSize - new Vector2(Em(24f), Em(12f)));
        if (!BeginResizable(Id(_title, "###graphic_picker"), "graphic_picker", Around(roomy), Around(sheet), work.Settings.DialogSizes)) return;
        var space = ImGui.GetContentRegionAvail();
        Vector2 box = new(space.X - list - style.ItemSpacing.X, space.Y - under);
        bool accept = DrawFiles(game, work, new Vector2(list, box.Y));
        ImGui.SameLine();
        accept |= DrawPicture(work.Previews.Get(game, _folder, _name, _keyed), box);

        if (DialogButtons(accepted: accept)) (_doneFor, _doneName, _doneIndex) = (_for, _name, _kind == GraphicKind.Whole || _name.Length == 0 ? 0 : _index);
        ImGui.EndPopup();
    }

    private bool DrawFiles(Game game, Workspace work, Vector2 size)
    {
        bool accept = false;
        ImGui.BeginGroup();
        ImGui.SetNextItemWidth(size.X);
        FilterBox("##filter", "Filter by name", ref _filter.Text);
        string filter = _filter.Apply(_files.Count, i => _files[i]);
        var rows = _filter.Rows;
        ImGui.BeginChild("##files", size with { Y = size.Y - ImGui.GetFrameHeightWithSpacing() }, ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        float line = ImGui.GetTextLineHeightWithSpacing();
        _keys.Begin(rows.Count, row => _files[rows[row]], () => rows.FindIndex(i => string.Equals(_files[i], _name, StringComparison.OrdinalIgnoreCase)));
        if (filter.Length == 0)
        {
            if (ImGui.Selectable(Words.None, _name.Length == 0) || (ImGui.IsItemFocused() && ImGui.GetIO().NavVisible && _files.Contains(_name, StringComparer.OrdinalIgnoreCase))) _name = "";
            ImGui.SetItemDefaultFocus();
            if (ItemOpened()) accept = true;
        }
        foreach (int row in VisibleRows(rows.Count, line, _keys.Shown))
        {
            string file = _files[rows[row]];
            ImGui.PushID(rows[row]);
            bool on = string.Equals(file, _name, StringComparison.OrdinalIgnoreCase);
            if (ImGui.Selectable("##file", on, ImGuiSelectableFlags.AllowOverlap) || (ImGui.IsItemFocused() && !on && ImGui.GetIO().NavVisible)) _name = file;
            _keys.Row(row);
            if (ItemOpened()) accept = true;
            ImGui.SameLine(0, 0);
            string? note = on && _kind == GraphicKind.Character ? work.Previews.CharSetNote(game, file) : null;
            BeginNote(note);
            TextFitted(_files.Label(file));
            EndNote(note);
            ImGui.PopID();
        }
        _keys.Center(filter.Length == 0 ? 1 : 0, line);
        ImGui.EndChild();
        ImGui.EndGroup();
        return accept;
    }

    private bool DrawPicture(Texture? picture, Vector2 box)
    {
        bool parts = _kind != GraphicKind.Whole;
        Vector2 corner = GameArt.Box("##picture", box, keys: parts);
        int across = _kind == GraphicKind.Pose ? 1 : 4, down = _kind switch { GraphicKind.Character => 2, GraphicKind.Pose => 8, _ => 4 };
        bool keys = parts && _cursor.Update(across, down);
        if (picture == null) return false;
        if (parts) return DrawParts(picture, corner, box, across, down, keys);
        GameArt.Whole(ImGui.GetWindowDrawList(), picture, corner + Vector2.One, box - new Vector2(2f));
        return false;
    }

    private bool DrawParts(Texture picture, Vector2 corner, Vector2 box, int across, int down, bool keys)
    {
        bool accept = false;
        var dl = ImGui.GetWindowDrawList();
        var whole = GameArt.Frame(picture, GraphicKind.Whole);
        float scale = PixelFit(box, whole.Size, float.MaxValue);
        Vector2 size = whole.Size * scale, min = Snap(corner + (box - size) * 0.5f);
        GameArt.Draw(dl, whole, min, scale);
        Vector2 cell = new(size.X / across, size.Y / down);
        if (MouseActivated())
        {
            Vector2 mouse = ImGui.GetIO().MousePos - min;
            if (mouse.X >= 0f && mouse.Y >= 0f && mouse.X < size.X && mouse.Y < size.Y)
                _index = (int)(mouse.X / cell.X) + (int)(mouse.Y / cell.Y) * across;
        }
        else if (_cursor.Space || _cursor.Enter)
        {
            _index = _cursor.X + _cursor.Y * across;
            accept |= _cursor.Enter;
        }
        _index = Math.Clamp(_index, 0, across * down - 1);
        Vector2 picked = min + new Vector2(_index % across, _index / across) * cell;
        dl.AddPicked(picked, picked + cell);
        if (keys) _cursor.Mark(dl, min, cell);
        else _cursor.Place(_index % across, _index / across);
        return accept;
    }
}
