using System.Text.Json.Serialization;

namespace Ayumu_Yumeji.Lcf;

public enum DeltaKind { Added, Changed, Removed }

public sealed record DeltaChange(string File, string Part, int Id, DeltaKind Kind, string Name, string Detail, string? Base,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Content = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Original = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool InPatch = false)
{
    public const string MapPart = "map", TreePart = "tree", StartPart = "start", FilePart = "file";

    private static readonly Dictionary<string, string> Singular = new()
    {
        ["actors"] = "Actor", ["skills"] = "Skill", ["items"] = "Item", ["enemies"] = "Enemy", ["troops"] = "Troop", ["elements"] = "Element",
        ["states"] = "State", ["animations"] = "Animation", ["tilesets"] = "Tileset", ["common"] = "Common Event", ["switches"] = "Switch",
        ["variables"] = "Variable", ["strings"] = "String Variable", ["classes"] = "Class", ["battlers"] = "Battler Animation",
    };

    public string Type => Part switch
    {
        MapPart => "Map", TreePart => "Map tree", StartPart => "Start position", FilePart => "File",
        _ => Singular.GetValueOrDefault(Part) ?? DbSections.All.FirstOrDefault(s => s.Key == Part)?.Label ?? Part,
    };

    public string Label => Part switch
    {
        StartPart => "",
        FilePart => File,
        _ => Id > 0 ? Words.Numbered(Id, Name) : Name,
    };

    public string What => $"{Type} {Label}".TrimEnd();

    internal DbSection? Section => DbSections.All.FirstOrDefault(section => section.Key == Part);

    internal bool Mergeable => Part == MapPart || Section is { } section && !DbSections.Grows(section);

    internal bool HoldsOriginal => Section != null ? Kind != DeltaKind.Added : this is { Part: MapPart, Kind: DeltaKind.Changed } or { Part: StartPart };

    public bool Compares => Kind == DeltaKind.Changed && Detail != DeltaFolder.SavedDifferently && Mergeable;
}

public sealed record DeltaFile(string Path, string Hash,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Under = null);

public sealed record DeltaMetadata(int Format, string Id, string Game, List<DeltaFile> Files, List<DeltaChange> Changes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Collaborator = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProjectData? Project = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<MapFingerprint>? Originals = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<DeltaChange>? Newer = null);
