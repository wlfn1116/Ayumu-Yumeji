using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class RecordNames(Workspace work, string table)
{
    private readonly bool _grows = DbSections.Of(table) is { } section && DbSections.Grows(section);
    private string?[] _names = [], _lines = [];
    private (int Records, int Translation) _madeFor = (-1, -1);
    private float _widest, _widestAt;

    public int Count => _names.Length;

    public int Most => _grows ? Math.Max(Count, FileLimits.Names) : Count;

    public int Offered => Math.Min(Math.Max(Count, 1), Most);

    public string Name(int id) => id < 1 || id > Count ? "" : _names[id - 1] ??= work.Translated(table, work.Game!.NameOf(table, id));

    public string Line(int id) => id < 1 || id > Count ? $"{id:0000}: " : _lines[id - 1] ??= $"{id:0000}: {Name(id)}";

    public string Shown(int id, string zero = "") => id >= 1 ? Line(id) : zero.Length > 0 ? zero : id.ToString();

    public float Widest
    {
        get
        {
            float font = ImGui.GetFontSize();
            if (_widestAt == font) return _widest;
            (_widest, _widestAt) = (0f, font);
            for (int id = 1; id <= Count; id++) _widest = MathF.Max(_widest, ImGui.CalcTextSize(UI.OneLine(Name(id))).X);
            return _widest;
        }
    }

    public RecordNames Current()
    {
        var game = work.Game!;
        var now = (table == "Map" ? work.GameVersion : game.Database.Version, work.TranslationVersion);
        if (now == _madeFor) return this;
        int count = game.CountOf(table);
        (_madeFor, _names, _lines, _widestAt) = (now, new string?[count], new string?[count], 0f);
        return this;
    }
}
