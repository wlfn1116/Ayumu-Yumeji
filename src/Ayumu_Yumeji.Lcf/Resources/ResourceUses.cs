using System.Runtime.InteropServices;
using System.Text;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct ResourceUse(string Folder, string Name, CommandPlace? At, string Where = "", (DbSection Section, int Id)? Record = null, int Map = 0);

public readonly record struct FileUses(ResourceUse First, int Count);

public static class ResourceUses
{
    public const string FontFolder = "Font";

    public static bool IsNone(string name) => name.Length == 0 || name == Words.Silence;

    public static bool SilentWithoutFile(string folder, string name) => folder is "Music" or "Sound" && name is ['(', .., ')'];

    public static bool ReplacesName(EventCommand command) => command.Code == Cmd.ShowPicture && command.Arg(18) > 0 && command.Arg(19) != 0;

    public static string? FolderOf(EventCommand command) => command.Code switch
    {
        Cmd.ShowPicture => ReplacesName(command) ? null : "Picture",
        Cmd.ChangeFace or Cmd.HeroFace => "FaceSet",
        Cmd.HeroSprite or Cmd.VehicleGraphic => "CharSet",
        Cmd.SystemBgm or Cmd.PlayBgm => "Music",
        Cmd.SystemSe or Cmd.PlaySound => "Sound",
        Cmd.SystemGraphic => "System",
        Cmd.PlayMovie => "Movie",
        Cmd.ChangeParallax => "Panorama",
        Cmd.ChangeBattleBackground => "Backdrop",
        Cmd.EnemyEncounter when command.Arg(2) == 1 => "Backdrop",
        Cmd.AddMoveRoute => CommandForms.RouteFolder(command.Args),
        _ => null,
    };

    public static string FolderOf(StructDef def, FieldDef field, ChunkList record) =>
        field.Of == "Battle" && record.Int(def.Field("large")!.Id) != 0 ? "Battle2" : field.Of;

    public static void InCommands(EventCommand[] commands, Encoding encoding, CommandPlace at, Action<ResourceUse> found, Func<byte[], string>? decode = null)
    {
        for (int line = 0; line < commands.Length; line++)
        {
            var command = commands[line];
            if (command.RawText.Length > 0 && FolderOf(command) is { } folder && CommandForms.Of(command.Code, is2003: true)!.TextUsed(command.Args))
                Named(folder, Text(command), line);
            else if (command.Code == Cmd.ShowStringPicture)
            {
                var (modes, texts) = TextPieces.Split(Text(command));
                if (modes[1] == 0) Named("System", texts[1], line);
                if (modes[2] == 0) Named(FontFolder, texts[2], line);
            }
            else if (command.Code == Cmd.MoveEvent && MoveRoute.MayNameFiles(command.Args))
                foreach (var step in MoveRoute.StepsFromArgs(command.Args, encoding)) InStep(step, at with { Line = line }, found);
        }

        string Text(EventCommand command) => decode?.Invoke(command.RawText) ?? command.Text(encoding);

        void Named(string folder, string name, int line)
        {
            if (!IsNone(name)) found(new ResourceUse(folder, name, at with { Line = line }));
        }
    }

    private static void InStep(MoveStep step, CommandPlace at, Action<ResourceUse> found)
    {
        if (step.HasText && !IsNone(step.Text)) found(new ResourceUse(step.Code == MoveStep.ChangeGraphic ? "CharSet" : "Sound", step.Text, at));
    }

    public static List<ResourceUse> InMap(Map map, Encoding encoding)
    {
        var uses = new List<ResourceUse>();
        InMap(map, encoding, uses.Add);
        return uses;
    }

    public static void InMap(Map map, Encoding encoding, Action<ResourceUse> found, Func<byte[], string>? decode = null)
    {
        if (map.HasParallax && !IsNone(map.ParallaxName)) found(new ResourceUse("Panorama", map.ParallaxName, null, $"Map {map.Id:0000}: background", Map: map.Id));
        foreach (var ev in map.Events.Values) InEvent(ev, map.Id, encoding, found, decode);
    }

    public static void InEvent(MapEvent ev, int mapId, Encoding encoding, Action<ResourceUse> found, Func<byte[], string>? decode = null)
    {
        foreach (var page in ev.Pages)
        {
            var at = new CommandPlace(mapId, ev.Id, page.Number, -1);
            if (page.CharSet.Length > 0) found(new ResourceUse("CharSet", page.CharSet, at));
            if (page.RouteMayNameFiles)
                foreach (var step in page.Route(encoding).Steps) InStep(step, at, found);
            InCommands(page.Commands, encoding, at, found, decode);
        }
    }

    public static Dictionary<(string Folder, string Name), FileUses> InMaps(GameSnapshot game, CancellationToken cancel = default)
    {
        int[] ids = [.. game.MapFiles.Keys.Order()];
        var parts = new Dictionary<(string, string), FileUses>[ids.Length];
        Parallel.For(0, ids.Length, Workers.Options(cancel),
            () => (Maps: new MapReader(game), Names: new Dictionary<byte[], string>(BytesComparer.Instance)),
            (i, _, own) =>
            {
                Workers.Enter(cancel);
                try
                {
                    var part = parts[i] = new Dictionary<(string, string), FileUses>(FileKey.Comparer);
                    Map map;
                    try { map = own.Maps.Read(ids[i]); }
                    catch (Exception ex) when (LcfIO.Failed(ex)) { return own; }
                    string Decode(byte[] raw)
                    {
                        ref string? name = ref CollectionsMarshal.GetValueRefOrAddDefault(own.Names, raw, out bool known);
                        if (!known) name = game.Encoding.GetString(raw);
                        return name!;
                    }
                    InMap(map, game.Encoding, use => Count(part, use, 1), Decode);
                    return own;
                }
                finally { Workers.Leave(); }
            },
            _ => { });
        var all = new Dictionary<(string Folder, string Name), FileUses>(FileKey.Comparer);
        foreach (var part in parts)
            if (part != null)
                foreach (var uses in part.Values) Count(all, uses.First, uses.Count);
        return all;
    }

    private static void Count(Dictionary<(string, string), FileUses> files, ResourceUse use, int count)
    {
        ref var uses = ref CollectionsMarshal.GetValueRefOrAddDefault(files, (use.Folder, use.Name), out bool seen);
        uses = seen ? uses with { Count = uses.Count + count } : new FileUses(use, count);
    }

    public static IEnumerable<ResourceUse> InTree(TreeView tree)
    {
        foreach (var node in tree.Maps.Values.OrderBy(node => node.Id))
            foreach (var use in InMapSettings(node.Id, node.MusicType, node.Music, node.BackgroundType, node.Background)) yield return use;
    }

    public static IEnumerable<ResourceUse> InMapSettings(int id, int musicType, string music, int backgroundType, string background)
    {
        if (musicType == 2 && !IsNone(music)) yield return new ResourceUse("Music", music, null, $"Map {id:0000}: BGM", Map: id);
        if (backgroundType == 2 && !IsNone(background)) yield return new ResourceUse("Backdrop", background, null, $"Map {id:0000}: battle background", Map: id);
    }

    public static IEnumerable<ResourceUse> InDatabase(IReadOnlyDictionary<int, ReadOnlyMemory<byte>?> parts, Encoding encoding, bool is2003) =>
        DbSections.All.Where(section => is2003 || !section.Only2003)
                  .SelectMany(section => LcfIO.Readable(() => InSection(section, parts.GetValueOrDefault(section.Chunk), encoding, is2003)) ?? []);

    private static List<ResourceUse> InSection(DbSection section, ReadOnlyMemory<byte>? bytes, Encoding encoding, bool is2003)
    {
        var uses = new List<ResourceUse>();
        var def = LcfSchema.Struct(section.Struct);
        if (section.IsTable)
            foreach (var (id, record) in LcfIO.ReadItems(bytes))
                Walk(record, def, encoding, is2003, $"{section.Label} {id:0000}", uses, (section, id));
        else Walk(LcfIO.ReadStruct(bytes), def, encoding, is2003, section.Label, uses, (section, 0));
        return uses;
    }

    public static Dictionary<int, ReadOnlyMemory<byte>?> Parts(Database database) =>
        DbSections.All.ToDictionary(section => section.Chunk, section => database.Raw.Get(section.Chunk));

    private static void Walk(ChunkList record, StructDef def, Encoding encoding, bool is2003, string where, List<ResourceUse> uses, (DbSection Section, int Id) of)
    {
        string At(FieldDef field) => $"{where}: {field.LabelFor(is2003)}";
        foreach (var field in def.Fields)
        {
            if (field.Only2003 && !is2003) continue;
            switch (field.Kind)
            {
                case FieldKind.Text when field.Of.Length > 0:
                    if (record.Get(field.Id) is { Length: > 0 } text && encoding.GetString(text.Span) is var name && !IsNone(name))
                        uses.Add(new ResourceUse(FolderOf(def, field, record), name, null, At(field), of));
                    break;
                case FieldKind.Struct when record.Get(field.Id) is { } inner:
                    Walk(LcfIO.ReadStruct(inner), LcfSchema.Struct(field.Of), encoding, is2003, At(field), uses, of);
                    break;
                case FieldKind.Records when record.Get(field.Id) is { } records:
                    foreach (var (id, sub) in LcfIO.ReadItems(records))
                        Walk(sub, LcfSchema.Struct(field.Of), encoding, is2003, $"{At(field)} {id}", uses, of);
                    break;
                case FieldKind.Commands when record.Get(field.Id) is { } list:
                    InCommands(EventCommand.ReadList(list), encoding, new CommandPlace(0, of.Id, 0, 0), use =>
                        uses.Add(of.Section == DbSections.CommonEvents ? use : new ResourceUse(use.Folder, use.Name, null, $"{where}, line {use.At!.Value.Line + 1}", of)));
                    break;
            }
        }
    }
}
