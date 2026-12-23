using System.Globalization;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class GameData
{
    private const int MarksDelayMs = 600;

    private int _marksSeen, _marksWritten;
    private long _marksChangedAt;
    private bool _marksNotShared;
    private string? _arrangement;

    public string Explorer { get; } = Path.Combine(configDir, "explorer", key);
    private string NotesFile => Path.Combine(Explorer, "notes.txt");
    private string CenterFile => Path.Combine(Explorer, "center.txt");
    private string ArrangementFile => Path.Combine(Explorer, "arrangement.txt");

    public ExplorerMarks Marks { get; private set; } = new();
    public int Center { get; private set; }

    private void ReadExplorer()
    {
        if (OwnFile.Read(NotesFile) is { } notes)
        {
            if (ExplorerMarks.Of(notes) is { } marks) Marks = marks;
            else OwnFile.StartOver(NotesFile, "it isn't a list of notes");
        }
        Center = int.TryParse(OwnFile.Read(CenterFile), CultureInfo.InvariantCulture, out int map) && map > 0 ? map : 0;
        _arrangement = OwnFile.Read(ArrangementFile);
    }

    public bool IsCenter(int map) => map == (Center != 0 ? Center : _game!.Tree.StartMap);

    public void SetCenter(int map, bool on)
    {
        Center = on && map != _game!.Tree.StartMap ? map : 0;
        _writes.Put(CenterFile, Center == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"{Center}\n"));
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
        _marksWritten = _marksSeen = Marks.NotesVersion;
        _writes.Put(NotesFile, Marks.NotesText());
        try
        {
            Update(data => data with { DebugRooms = [.. Marks.DebugRooms.Order()], Notes = new(Marks.Notes) });
            _marksNotShared = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _marksNotShared = true;
            Logger.Current.LogWarning($"Could not save the shared notes: {ex.Message}");
        }
    }
}
