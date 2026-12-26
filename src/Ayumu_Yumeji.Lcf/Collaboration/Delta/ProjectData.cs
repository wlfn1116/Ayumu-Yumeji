using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ayumu_Yumeji.Lcf;

public sealed record NumberRange(string Name, int SwitchFrom, int SwitchTo, int VariableFrom, int VariableTo)
{
    public (int From, int To) Of(bool switches) => switches ? (SwitchFrom, SwitchTo) : (VariableFrom, VariableTo);

    public bool Holds(bool switches, int id) => Of(switches) is var (from, to) && (to <= 0 || id >= from && id <= to);

    public static List<NumberRange> Sound(List<NumberRange>? read) => [.. (read ?? []).Where(range => range is { Name: not null })];

    public static List<NumberRange> Others(IEnumerable<NumberRange>? ranges, string? name) => [.. (ranges ?? []).Where(range => range.Name.Length > 0 && range.Name != name)];

    public static int Past(List<NumberRange> others, bool switches, int id)
    {
        int most = DbSections.Most(switches ? DbSections.Switches : DbSections.Variables);
        for (int free = id; free <= most;)
        {
            if (others.Find(range => range.Of(switches) is var (from, to) && from <= free && free <= to) is not { } held) return free;
            free = Math.Min(held.Of(switches).To, most) + 1;
        }
        return id;
    }

    internal static bool Crosses(int first, int last, int from, int to) => Math.Min(first, last) is var start && (start < from || start == from && Math.Max(first, last) >= to);

    public string? Outside(IEnumerable<DeltaChange> changes)
    {
        var parts = new List<string>();
        foreach (var (switches, section) in new[] { (true, DbSections.Switches), (false, DbSections.Variables) })
        {
            var ids = changes.Where(c => c.Part == section.Key && c.Kind != DeltaKind.Removed && !Holds(switches, c.Id))
                             .Select(c => c.Id).Distinct().Order().ToList();
            if (ids.Count == 0) continue;
            var (from, to) = Of(switches);
            parts.Add($"{section.Key} {Words.Listed(ids.Select(id => id.ToString("0000")))} (outside {from} to {to})");
        }
        return parts.Count == 0 ? null : string.Join(" and ", parts);
    }
}

public sealed record ProjectData(List<NumberRange> Ranges, List<int> DebugRooms, Dictionary<int, string> Notes, Players? Players);

[JsonSerializable(typeof(ProjectData))]
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
internal sealed partial class ProjectJson : JsonSerializerContext { }

public static class ProjectFile
{
    public const string Name = "ayumu-yumeji.json";

    public static string InGame(Game game) => Path.Combine(game.Folder, Name);

    public static string Target(Game game) => game.Delta is { } delta ? Path.Combine(delta, DeltaFolder.MetadataFile) : InGame(game);

    public static string? Found(Game game)
    {
        if (game.Delta is { } delta && DeltaFolder.HasProject(delta)) return Path.Combine(delta, DeltaFolder.MetadataFile);
        string file = InGame(game);
        return File.Exists(file) ? file : null;
    }

    public static ProjectData? Read(Game game)
    {
        try { return Stored(game); }
        catch (JsonException) { return null; }
    }

    private static ProjectData? Stored(Game game)
    {
        if (game.Delta is { } delta && DeltaFolder.Project(delta) is { } shared) return Whole(shared);
        string file = InGame(game);
        if (!File.Exists(file)) return null;
        using var stored = File.OpenRead(file);
        return Whole(JsonSerializer.Deserialize(stored, ProjectJson.Default.ProjectData) ?? throw new JsonException());
    }

    private static ProjectData Whole(ProjectData data) => data with
    {
        Ranges = NumberRange.Sound(data.Ranges),
        DebugRooms = data.DebugRooms ?? [],
        Notes = new((data.Notes ?? []).Where(note => note.Value != null)),
    };

    public static ProjectData Change(Game game, Func<ProjectData?, ProjectData> change)
    {
        if (game.ReadOnly) throw new ReadOnlyGameException();
        ProjectData? was;
        try { was = Stored(game); }
        catch (JsonException) { throw new IOException($"{Path.GetFileName(Target(game))} is damaged or from a newer version, so it was left as it is."); }
        var next = change(was);
        if (game.Delta is { } delta) DeltaFolder.WriteProject(delta, next, game.Title);
        else SafeWrite.Update(Target(game), JsonSerializer.SerializeToUtf8Bytes(next, ProjectJson.Default.ProjectData));
        return next;
    }

    public static void Remove(Game game, bool keepDeleted)
    {
        if (game.ReadOnly) throw new ReadOnlyGameException();
        if (game.Delta is { } delta)
        {
            if (DeltaFolder.HasProject(delta)) DeltaFolder.WriteProject(delta, null, game.Title);
        }
        else if (File.Exists(Target(game))) game.Discard(Target(game), keepDeleted);
    }
}
