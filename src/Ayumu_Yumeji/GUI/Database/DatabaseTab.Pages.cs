using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private readonly CurveEditor _curves = new();
    private readonly List<int>[] _itemsOfKind = [.. Enumerable.Range(0, 16).Select(_ => new List<int>())];
    private int _itemsVersion;

    private void UsesBox(Game game, int column, int line, int columns = 1)
    {
        if (_lineHeight[line] < Em(4.5f)) return;
        Box("Used in", column, line, columns);
        DrawUses(game, _picked.GetValueOrDefault(_section.Key));
        EndBox();
    }

    private void DrawNamed(Game game, StructDef def, ChunkList record)
    {
        BeginPage(30f, 1f);
        Panel([1f], [0f, 1f], 6f);
        Box("Name", 0, 0);
        _form.On(def, record).TextBox("name");
        EndBox();
        UsesBox(game, 0, 1);
        EndPage();
    }

    private static float RowHeight => ImGui.GetFrameHeight() + ImGui.GetStyle().CellPadding.Y * 2f;

    private static void SkipTo(float at)
    {
        ImGui.SameLine(0, 0);
        ImGui.SetCursorPosX(at);
    }

    private List<int> ItemsOfKind(Database db, int kind)
    {
        if (_itemsVersion != db.Version)
        {
            _itemsVersion = db.Version;
            foreach (var list in _itemsOfKind) list.Clear();
            foreach (var (id, item) in db.Table(DbSections.Items))
                if (item.Int(3) is >= 0 and var of && of < _itemsOfKind.Length) _itemsOfKind[of].Add(id);
        }
        return _itemsOfKind[Math.Clamp(kind, 0, _itemsOfKind.Length - 1)];
    }

    private bool PickItem(string id, Database db, ref int item, int kind)
    {
        ImGui.SetNextItemWidth(Fill);
        ImGui.BeginDisabled(work.ReadOnly);
        bool picked = NamePicker.Among(id, ref item, work.Records(DbSections.Items), ItemsOfKind(db, kind));
        ImGui.EndDisabled();
        return picked;
    }

    private void DrawCurves(Game game, StructDef def, ChunkList record, short[] curves, float height, int toLine = 2, int[]? now = null)
    {
        int levels = curves.Length / CurveEditor.Names.Length;
        if (levels == 0)
        {
            ImGui.BeginDisabled(work.ReadOnly);
            if (ImGui.Button("Create curves")) _form.SetShorts(def, record, "parameters", new short[Levels(levels) * CurveEditor.Names.Length]);
            ImGui.EndDisabled();
        }
        else if (_curves.Draw(ImGui.GetID("parameters"), curves, levels, game.Runtime, _form.Is2003, Inner, height, toLine, work.ReadOnly, now) is { } drawn)
            _form.SetShorts(def, record, "parameters", drawn);
    }

    private static bool PartLine(string id, int fields)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(ImGui.GetStyle().CellPadding.X, 0f));
        if (ImGui.BeginTable(id, fields, ImGuiTableFlags.SizingStretchSame)) return true;
        ImGui.PopStyleVar();
        return false;
    }

    private static void EndPartLine()
    {
        ImGui.EndTable();
        ImGui.PopStyleVar();
    }

    private static IEnumerable<int> InPartLines(int count, int across)
    {
        for (int first = 0; first < count; first += across)
        {
            ImGui.PushID(first);
            if (PartLine("##line", across))
            {
                for (int i = first; i < first + across && i < count; i++)
                {
                    ImGui.TableNextColumn();
                    yield return i;
                }
                EndPartLine();
            }
            ImGui.PopID();
        }
    }

    private static int[] Placed(int[] list, int place, int value)
    {
        if (value == 0) return [.. list[..place], .. list[(place + 1)..]];
        int[] to = place < list.Length ? [.. list] : [.. list, value];
        to[place] = value;
        return to;
    }

    private static void PartName(string name) => PartName(name, Gray);

    private static void PartName(string name, Vector4 color)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(TextWidth(name), ImGui.GetTextLineHeight()));
        ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(color), name);
    }

    private static (float Scale, Vector2 Origin) Stage(Vector2 screen, Vector2 at, Vector2 size)
    {
        float scale = MathF.Min((size.X - 2f) / screen.X, (size.Y - 2f) / screen.Y);
        if (scale >= 1f) scale = MathF.Floor(scale);
        Vector2 origin = at + (size - screen * scale) * 0.5f;
        return (scale, new Vector2(MathF.Round(origin.X), MathF.Round(origin.Y)));
    }

    private static (int X, int Y) Dragged(Vector2 to, Vector2 screen) =>
        (Math.Clamp((int)MathF.Round(to.X), 0, (int)screen.X), Math.Clamp((int)MathF.Round(to.Y), 0, (int)screen.Y));
}
