using System.Globalization;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public sealed class ExplorerMarks
{
    private const string NotesHead = "Ayumu Yumeji Explorer notes 1", ArrangementHead = "Ayumu Yumeji Explorer arrangement 1";
    private const float FarthestPlace = 100_000f;

    private readonly Dictionary<int, string> _notes = [], _theirs = [];
    private readonly HashSet<int> _bookmarks = [], _debugRooms = [];

    public IReadOnlyDictionary<int, string> Notes => _notes;
    public IReadOnlyDictionary<int, string> Theirs => _theirs;
    public IReadOnlyCollection<int> Bookmarks => _bookmarks;
    public IReadOnlyCollection<int> DebugRooms => _debugRooms;
    public int NotesVersion { get; private set; }
    public int DebugRoomsVersion { get; private set; }
    public int TheirsVersion { get; private set; }

    public string Note(int map) => _notes.GetValueOrDefault(map, "");

    public bool IsBookmarked(int map) => _bookmarks.Contains(map);

    public bool IsDebugRoom(int map) => _debugRooms.Contains(map);

    public void SetNote(int map, string text)
    {
        if (text.Length == 0 ? !_notes.Remove(map) : _notes.TryGetValue(map, out string? was) && was == text) return;
        if (text.Length > 0) _notes[map] = text;
        if (_theirs.GetValueOrDefault(map) == text) _theirs.Remove(map);
        NotesVersion++;
    }

    private void SetTheirs(int map, string? text)
    {
        if (text == Note(map)) text = null;
        if (_theirs.GetValueOrDefault(map) == text) return;
        NotesVersion++;
        if (text == null)
        {
            _theirs.Remove(map);
            return;
        }
        _theirs[map] = text;
        TheirsVersion++;
    }

    public void Settle(int map, string note)
    {
        SetTheirs(map, null);
        SetNote(map, note);
    }

    public Dictionary<int, string> NotesToShare()
    {
        var notes = new Dictionary<int, string>(_notes);
        foreach (var (map, theirs) in _theirs)
            if (theirs.Length > 0) notes[map] = theirs;
            else notes.Remove(map);
        return notes;
    }

    public void SetBookmark(int map, bool on)
    {
        if (on ? !_bookmarks.Add(map) : !_bookmarks.Remove(map)) return;
        NotesVersion++;
    }

    public void SetDebugRoom(int map, bool on)
    {
        if (on ? !_debugRooms.Add(map) : !_debugRooms.Remove(map)) return;
        (NotesVersion, DebugRoomsVersion) = (NotesVersion + 1, DebugRoomsVersion + 1);
    }

    public void ClearDebugRooms()
    {
        if (_debugRooms.Count == 0) return;
        _debugRooms.Clear();
        (NotesVersion, DebugRoomsVersion) = (NotesVersion + 1, DebugRoomsVersion + 1);
    }

    public void Replace(IReadOnlyDictionary<int, string> notes, IEnumerable<int> debugRooms)
    {
        var asked = _theirs.Keys.Select(map => (Map: map, Note: Note(map))).ToList();
        _notes.Clear();
        _theirs.Clear();
        foreach (var (map, note) in notes)
            if (map > 0 && note.Length > 0) _notes[map] = note;
        foreach (var (map, yours) in asked)
        {
            string theirs = Note(map);
            SetNote(map, yours);
            SetTheirs(map, theirs);
        }
        NotesVersion++;
        var rooms = debugRooms.Where(map => map > 0).ToHashSet();
        if (_debugRooms.SetEquals(rooms)) return;
        _debugRooms.Clear();
        _debugRooms.UnionWith(rooms);
        DebugRoomsVersion++;
    }

    public void TakeShared(ExplorerMarks was, ExplorerMarks now) => TakeIn(was, now, SetTheirs);

    public void TakeOwn(ExplorerMarks was, ExplorerMarks now, ExplorerMarks? shared, bool notShared) => TakeIn(was, now, (map, after) =>
    {
        string mine = Note(map);
        if (mine != shared?.Note(map) || !notShared && !now._theirs.ContainsKey(map)) return;
        SetNote(map, after);
        SetTheirs(map, mine);
    });

    private void TakeIn(ExplorerMarks was, ExplorerMarks now, Action<int, string> bothChanged)
    {
        foreach (int map in was._notes.Keys.Union(now._notes.Keys))
        {
            string before = was.Note(map), after = now.Note(map);
            if (Note(map) == before) SetNote(map, after);
            else if (after != before) bothChanged(map, after);
        }
        foreach (int map in was._theirs.Keys.Union(now._theirs.Keys))
            if (_theirs.GetValueOrDefault(map) == was._theirs.GetValueOrDefault(map)) SetTheirs(map, now._theirs.GetValueOrDefault(map));
        foreach (int map in was._bookmarks.Union(now._bookmarks))
            if (IsBookmarked(map) == was.IsBookmarked(map)) SetBookmark(map, now.IsBookmarked(map));
        foreach (int map in was._debugRooms.Union(now._debugRooms))
            if (IsDebugRoom(map) == was.IsDebugRoom(map)) SetDebugRoom(map, now.IsDebugRoom(map));
    }

    public string NotesText()
    {
        var text = new StringBuilder(NotesHead).Append('\n');
        foreach (int map in _bookmarks.Order()) text.Append(CultureInfo.InvariantCulture, $"B {map}\n");
        foreach (int map in _debugRooms.Order()) text.Append(CultureInfo.InvariantCulture, $"D {map}\n");
        foreach (var (map, note) in _notes.OrderBy(entry => entry.Key)) text.Append(CultureInfo.InvariantCulture, $"N {map} {Escape(note)}\n");
        foreach (var (map, theirs) in _theirs.OrderBy(entry => entry.Key)) text.Append(CultureInfo.InvariantCulture, $"T {map} {Escape(theirs)}\n");
        return text.ToString();
    }

    private static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n");

    private static string Unescape(string text)
    {
        if (!text.Contains('\\')) return text;
        var plain = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
            if (text[i] == '\\' && i + 1 < text.Length) plain.Append(text[++i] == 'n' ? '\n' : text[i]);
            else plain.Append(text[i]);
        return plain.ToString();
    }

    public static ExplorerMarks? Of(string text)
    {
        if (Lines(text, NotesHead) is not { } lines) return null;
        var marks = new ExplorerMarks();
        marks.ReadNotes(lines);
        return marks;
    }

    public static string ArrangementText(MapGraph graph, float[] x, float[] y)
    {
        var text = new StringBuilder(ArrangementHead).Append('\n');
        for (int node = 0; node < graph.Count; node++)
            text.Append(CultureInfo.InvariantCulture, $"{graph.Ids[node]} {x[node]:0.##} {y[node]:0.##} {(graph.Groups[node] >= 0 ? 1 : 0)}\n");
        return text.ToString();
    }

    public static Dictionary<int, (float X, float Y, bool Linked)>? ReadArrangement(string text)
    {
        var places = new Dictionary<int, (float, float, bool)>();
        foreach (string line in Lines(text, ArrangementHead) ?? [])
        {
            string[] parts = line.Split(' ');
            if (parts.Length == 4 && int.TryParse(parts[0], out int map) &&
                float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                MathF.Abs(x) <= FarthestPlace && MathF.Abs(y) <= FarthestPlace)
                places[map] = (x, y, parts[3] == "1");
        }
        return places.Count > 0 ? places : null;
    }

    private static List<string>? Lines(string text, string head)
    {
        using var reader = new StringReader(text);
        if (reader.ReadLine() != head) return null;
        var lines = new List<string>();
        while (reader.ReadLine() is { } line) lines.Add(line);
        return lines;
    }

    private void ReadNotes(List<string> lines)
    {
        foreach (string line in lines)
        {
            string[] part = line.Split(' ', 3);
            if (part.Length >= 2 && part[0] == "B" && int.TryParse(part[1], out int bookmarked) && bookmarked > 0) _bookmarks.Add(bookmarked);
            else if (part.Length >= 2 && part[0] == "D" && int.TryParse(part[1], out int debugRoom) && debugRoom > 0) _debugRooms.Add(debugRoom);
            else if (part.Length == 3 && part[0] == "N" && int.TryParse(part[1], out int map) && map > 0 && Unescape(part[2]) is { Length: > 0 } note)
                _notes[map] = note;
            else if (part.Length == 3 && part[0] == "T" && int.TryParse(part[1], out int asked) && asked > 0) SetTheirs(asked, Unescape(part[2]));
        }
    }
}
