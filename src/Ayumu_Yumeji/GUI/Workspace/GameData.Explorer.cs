using System.Globalization;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class GameData
{
    private const int MarksDelayMs = 600;
    private const string SharedLine = "S\n";

    private int _marksSeen, _marksWritten;
    private long _marksChangedAt;
    private bool _marksNotShared;
    private string _notesKept = "";
    private string? _arrangement;

    public string Explorer { get; } = Path.Combine(configDir, "explorer", key);
    private string NotesFile => Path.Combine(Explorer, "notes.txt");
    private string CenterFile => Path.Combine(Explorer, "center.txt");
    private string ArrangementFile => Path.Combine(Explorer, "arrangement.txt");

    public ExplorerMarks Marks { get; } = new();
    public int Center { get; private set; }

    private void ReadExplorer()
    {
        ReadNotes();
        Center = int.TryParse(OwnFile.Read(CenterFile), CultureInfo.InvariantCulture, out int map) && map > 0 ? map : 0;
        _arrangement = OwnFile.Read(ArrangementFile);
    }

    private void ReadNotes()
    {
        if (OwnFile.Read(NotesFile) is not { } now || now == _notesKept) return;
        if (ExplorerMarks.Of(now) is { } there)
        {
            Marks.TakeIn(ExplorerMarks.Of(_notesKept) ?? new(), there);
            _notesKept = now;
        }
        else OwnFile.StartOver(NotesFile, "it isn't a list of notes");
    }

    public bool IsCenter(int map) => map == (_game!.MapFiles.ContainsKey(Center) ? Center : _game.Tree.StartMap);

    public void SetCenter(int map, bool on)
    {
        Center = on && map != _game!.Tree.StartMap ? map : 0;
        _writes.Put(CenterFile, Center == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"{Center}\n"));
    }

    private void Forget(int map)
    {
        Marks.SetNote(map, "");
        Marks.SetBookmark(map, false);
        Marks.SetDebugRoom(map, false);
        if (Center == map) SetCenter(map, false);
    }

    public Dictionary<int, (float X, float Y, bool Linked)>? TakeArrangement()
    {
        string? text = _arrangement;
        _arrangement = null;
        return text == null ? null : ExplorerMarks.ReadArrangement(text);
    }

    public void KeepArrangement(string text) => _writes.Put(ArrangementFile, text);

    public void Frame()
    {
        long now = Environment.TickCount64;
        if (_marksSeen != Marks.NotesVersion) (_marksSeen, _marksChangedAt) = (Marks.NotesVersion, now);
        else if (_marksSeen != _marksWritten && now - _marksChangedAt >= MarksDelayMs) WriteMarks();
    }

    private void FinishMarks()
    {
        if (_marksWritten != Marks.NotesVersion || _marksNotShared) WriteMarks();
    }

    private void WriteMarks()
    {
        if (_writes.Finish()) WasRead(ReadNotes);
        try
        {
            Update(data => data with { DebugRooms = [.. Marks.DebugRooms.Order()], Notes = new(Marks.Notes) });
            _marksNotShared = Shared == null && _sharedMarks != null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _marksNotShared = true;
            Logger.Current.LogWarning($"Could not save the shared notes: {ex.Message}");
        }
        finally { PutNotes(); }
    }

    private void PutNotes()
    {
        (_marksWritten, _marksSeen, _notesKept) = (Marks.NotesVersion, Marks.NotesVersion, Marks.NotesText() + (Shared != null && !_marksNotShared ? SharedLine : ""));
        _writes.Put(NotesFile, _notesKept);
    }
}
