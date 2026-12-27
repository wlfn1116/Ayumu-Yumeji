using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed record CollaborationMode(bool On, string Delta);

[JsonSerializable(typeof(CollaborationMode))]
[JsonSerializable(typeof(List<NumberRange>))]
[JsonSerializable(typeof(Dictionary<string, Dictionary<string, Placed>>))]
internal sealed partial class GameDataJson : JsonSerializerContext { }

internal sealed partial class GameData(string configDir, string key)
{
    private readonly WriteQueue _writes = new(OwnFile.Write);
    private readonly Dictionary<string, FileStamp> _stamps = [];
    private Game? _game;
    private List<NumberRange> _ranges = [];
    private string _collaborator = "";
    private Players? _runsOn;

    public string Key => key;
    public string Templates { get; } = Path.Combine(configDir, "templates", key);
    public string ModeFile => Path.Combine(Templates, "collaboration_mode.json");
    public string BroughtInMaps => Path.Combine(Templates, "brought_in");
    private string BroughtInFile => Path.Combine(Templates, "brought_in.json");
    private string RangesFile => Path.Combine(Templates, "ranges.json");
    private string CollaboratorFile => Path.Combine(Templates, "collaborator.txt");
    private string PlayersFile => Path.Combine(Templates, "players.txt");
    private const string RpgRtWord = "RPG_RT", EasyRpgWord = "EasyRPG";
    private string ConditionsFile => Path.Combine(Templates, "conditions.txt");
    private static readonly (NeedKind Kind, string Word)[] ConditionWords =
        [(NeedKind.Switch, "switch"), (NeedKind.Variable, "variable"), (NeedKind.Item, "item"), (NeedKind.Actor, "actor"), (NeedKind.Other, "timer")];

    public CollaborationMode? Mode { get; private set; }
    public Dictionary<string, Dictionary<string, Placed>> BroughtIn { get; private set; } = [];
    public List<(NeedKind Kind, int Id, int Value)> Conditions { get; private set; } = [];

    public void Read()
    {
        Mode = Parsed(ModeFile, GameDataJson.Default.CollaborationMode, new(false, ""));
        ReadBroughtIn();
        ReadRanges();
        _collaborator = OwnFile.Read(CollaboratorFile)?.Trim() ?? "";
        _runsOn = PlayersOf(OwnFile.Read(PlayersFile) ?? "");
        Conditions = ConditionsOf(OwnFile.Read(ConditionsFile) ?? "");
        ReadExplorer();
    }

    private void ReadBroughtIn()
    {
        if (Parsed(BroughtInFile, GameDataJson.Default.DictionaryStringDictionaryStringPlaced, BroughtIn) is not { } read) return;
        BroughtIn = read.Where(brought => brought.Value != null)
            .ToDictionary(brought => brought.Key, brought => brought.Value.Where(placed => placed.Value is { Hash: not null }).ToDictionary());
    }

    private void ReadRanges()
    {
        if (Parsed(RangesFile, GameDataJson.Default.ListNumberRange, _ranges) is { } read) _ranges = NumberRange.Sound(read);
    }

    public void Follow()
    {
        if (_game is not { } game || _marksWritten != Marks.NotesVersion || !_writes.Idle) return;
        Follow(NotesFile, ReadNotes);
        Follow(RangesFile, ReadRanges);
        Follow(BroughtInFile, ReadBroughtIn);
        bool shared = Follow(ProjectFile.Target(game), () => Reread(game)) | Follow(ProjectFile.InGame(game), () => Reread(game));
        _marksWritten = _marksSeen = Marks.NotesVersion;
        if (shared && _marksNotShared) WriteMarks();
    }

    private bool Follow(string file, Action read)
    {
        var now = FileStamp.Of(file);
        if (now == _stamps.GetValueOrDefault(file, FileStamp.None) || !WasRead(read)) return false;
        _stamps[file] = now;
        return true;
    }

    private static bool WasRead(Action read) => LcfIO.Readable(() =>
    {
        read();
        return "";
    }) != null;

    private static T? Parsed<T>(string path, JsonTypeInfo<T> type, T otherwise) where T : class
    {
        if (OwnFile.Read(path) is not { } text) return otherwise;
        try { return JsonSerializer.Deserialize(text, type) ?? otherwise; }
        catch (JsonException)
        {
            OwnFile.StartOver(path, "it's damaged");
            return null;
        }
    }

    public void Finish()
    {
        FinishMarks();
        _writes.Finish();
    }

    public void SetMode(CollaborationMode mode)
    {
        OwnFile.Write(ModeFile, JsonSerializer.Serialize(mode, GameDataJson.Default.CollaborationMode));
        Mode = mode;
    }

    public void Remember(string delta, IEnumerable<KeyValuePair<string, Placed?>> placements)
    {
        if (_writes.Finish()) WasRead(ReadBroughtIn);
        var placed = new Dictionary<string, Placed>(BroughtIn.GetValueOrDefault(delta) ?? []);
        foreach (var (what, at) in placements)
            if (at != null) placed[what] = at;
            else placed.Remove(what);
        BroughtIn = new(BroughtIn) { [delta] = placed };
        _writes.Put(BroughtInFile, JsonSerializer.Serialize(BroughtIn, GameDataJson.Default.DictionaryStringDictionaryStringPlaced));
    }

    public string Collaborator
    {
        get => _collaborator;
        set
        {
            _collaborator = value;
            _writes.Put(CollaboratorFile, value);
        }
    }

    public List<NumberRange> Ranges => _rangesNotShared?.Typed ?? Shared?.Ranges ?? _ranges;

    public NumberRange? OwnRange() => _collaborator.Length > 0 ? Ranges.Find(range => range.Name == _collaborator) : null;

    public void SetRanges(List<NumberRange> ranges)
    {
        var known = Ranges;
        KeepRanges(ReferenceEquals(known, _ranges) ? ranges : [.. _ranges.Except(known.Except(ranges)).Union(ranges.Except(known))]);
        if (!IsShared) return;
        _rangesNotShared = (ranges, _rangesNotShared?.Known ?? known);
        WriteMarks();
    }

    private void KeepRanges(List<NumberRange> ranges)
    {
        _ranges = ranges;
        _writes.Put(RangesFile, JsonSerializer.Serialize(ranges, GameDataJson.Default.ListNumberRange));
    }

    public Players? RunsOn => Shared?.Players ?? _runsOn;

    private static Players? PlayersOf(string text)
    {
        var players = Players.None;
        foreach (string word in text.Split((char[])[' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries))
            players |= word switch { RpgRtWord => Players.RpgRt, EasyRpgWord => Players.EasyRpg, _ => Players.None };
        return players == Players.None ? null : players;
    }

    public void SetRunsOn(Players players)
    {
        KeepRunsOn(players);
        Update(data => data with { Players = players });
    }

    private void KeepRunsOn(Players players)
    {
        var words = new List<string>(2);
        if ((players & Players.RpgRt) != 0) words.Add(RpgRtWord);
        if ((players & Players.EasyRpg) != 0) words.Add(EasyRpgWord);
        OwnFile.Write(PlayersFile, string.Join(' ', words));
        _runsOn = players;
    }

    private static List<(NeedKind Kind, int Id, int Value)> ConditionsOf(string text)
    {
        var facts = new List<(NeedKind Kind, int Id, int Value)>();
        foreach (string line in text.Split((char[])['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int known = words.Length == 3 ? Array.FindIndex(ConditionWords, condition => condition.Word == words[0]) : -1;
            if (known >= 0 && int.TryParse(words[1], CultureInfo.InvariantCulture, out int id) && int.TryParse(words[2], CultureInfo.InvariantCulture, out int value))
                facts.Add((ConditionWords[known].Kind, id, value));
        }
        return facts;
    }

    public void KeepConditions(IEnumerable<(NeedKind Kind, int Id, int Value)> facts) =>
        _writes.Put(ConditionsFile, string.Concat(facts.Order().Select(fact =>
            string.Create(CultureInfo.InvariantCulture, $"{Array.Find(ConditionWords, condition => condition.Kind == fact.Kind).Word} {fact.Id} {fact.Value}\n"))));

    public string Play(string game) =>
        new[] { Path.Combine(Templates, "play"), Path.Combine(Path.GetTempPath(), "ayumu-yumeji-play", key) }.FirstOrDefault(folder => PlayFolder.SameDrive(folder, game))
        ?? Path.Combine(Templates, "play");
    public string Playtest { get; } = Path.Combine(Platform.FolderPlayersCanRead, "ayumu-yumeji-playtest", key);
    public string Copy => Path.Combine(Playtest, "game");
}
