namespace Ayumu_Yumeji.Lcf;

public sealed class RecordChange : MergeChange
{
    public const string Other = "other", Conditions = "Conditions";

    internal RecordChange(IReadOnlyList<FieldDef> fields, CommandMerge? commands, PageMerge? pages, IReadOnlyList<MergePart> parts, MergeSide side, bool conflict, string why) : base(side, conflict, why)
    {
        (Fields, Commands, Pages) = (fields, commands, pages);
        Hold(parts);
    }

    internal RecordChange(FieldDef field, ListMerge list, MergePlace place, MergeSide side, bool conflict, string why) : base(side, conflict, why)
    {
        (Fields, List, Place) = ([field], list, place);
        Hold([place.Part]);
    }

    public IReadOnlyList<FieldDef> Fields { get; }
    public CommandMerge? Commands { get; }
    public PageMerge? Pages { get; }
    public ListMerge? List { get; }
    public MergePlace Place { get; }
    public string Field => KeyOf(Fields);
    public IReadOnlyList<FieldPiece> Pieces(bool here) => List is not { } list ? [] : [.. here ? list.Here.Take(Place.Here..Place.HereEnd) : list.There.Take(Place.There..Place.ThereEnd)];
    internal override string Key => List != null ? Place.Part.Key : Field;

    internal static string KeyOf(IReadOnlyList<FieldDef> fields) => fields.Count > 0 ? fields[0].Key : Other;
}

public sealed class RecordMerge : ItemMerge
{
    private readonly StructDef _def;
    private readonly Side _here, _there, _made;
    private readonly Side? _was;

    private sealed record Side(ChunkList Raw, ChunkList Plain);

    public DbSection Section { get; }
    public ChunkList Here => _here.Raw;
    public ChunkList There => _there.Raw;
    public ChunkList Made { get; }
    public override bool Known => _was != null;

    internal RecordMerge(DbSection section, ChunkList? was, ChunkList here, ChunkList there, ChunkList made, IReadOnlyList<string>? left, bool again, MergeContext context) : base(context, again)
    {
        (Section, _def) = (section, LcfSchema.Struct(section.Struct));
        (_was, _here, _there, _made, Made) = (was == null ? null : Of(was), Of(here), Of(there), Of(again ? there : made), made);
        Left.UnionWith(left ?? []);
        foreach (var fields in RecordFields.Groups(section)) AddField(fields);
        AddField([]);
        Sort();

        Side Of(ChunkList record) => new(record, RecordFields.Plain(section, record, context.Is2003));
    }

    internal static RecordMerge Between(DbSection section, ChunkList here, ChunkList there, MergeContext context) => new(section, null, here, there, there, null, again: false, context);

    internal static string Told(DbSection section, ChunkList was, ChunkList now, MergeContext context, Func<RecordChange, bool>? which = null) =>
        LcfIO.Readable(() => new RecordText(context.NameOf, context.Encoding, context.Is2003).Changed(Between(section, was, now, context), which ?? (_ => true))) ?? DeltaFolder.SavedDifferently;

    private bool Same(IReadOnlyList<FieldDef> fields, Side a, Side b) => fields.Count > 0 ? RecordFields.Same(fields, a.Plain, b.Plain) : Unlisted(a).Same(Unlisted(b));

    private ChunkList Unlisted(Side side) => [.. side.Plain.Where(chunk => _def.Field(chunk.Id) == null)];

    private void AddField(IReadOnlyList<FieldDef> fields)
    {
        if (Same(fields, _here, _there)) return;
        foreach (var side in new[] { _here, _there }) RecordFields.Check(fields, side.Raw, Context.Is2003);
        if (fields is [var field] && Entries(field) is { Places.Count: > 0 } list)
        {
            foreach (var place in list.Places)
            {
                bool again = AsksAgain(place.Part.Side, place.Part.Key);
                Add(by => new RecordChange(field, list, place, by, Conflicting(by), Why(by, again)) { AsksAgain = again }, place.Part.Side);
            }
            return;
        }
        var change = Change(fields, _was);
        Add(by => by == change.Side ? change : Change(fields, _here), change.Side);
    }

    private bool AsksAgain(MergeSide side, string key) => side == MergeSide.Both && Left.Contains(key);

    private string Why(MergeSide side, bool again) => side == MergeSide.Both ? Why("Both sides changed it.", again) : "";

    private RecordChange Change(IReadOnlyList<FieldDef> fields, Side? was)
    {
        var commands = fields is [{ Kind: FieldKind.Commands } listed]
            ? new CommandMerge(listed.Key, was == null ? null : Commands(was.Raw, listed), Commands(Here, listed), Commands(There, listed), Commands(_made.Raw, listed), Commands(Made, listed)) : null;
        var pages = fields is [{ Of: "TroopPage" } paged]
            ? new PageMerge(was == null ? null : PagesOf(was.Raw, paged), PagesOf(Here, paged), PagesOf(There, paged),
                            [.. PagesOf(_made.Raw, paged).Zip(Rows(Made, paged), (made, named) => made with { Named = Commands(named, PageCommands) })]) : null;
        MergePart[] parts = [.. commands?.Parts ?? pages?.Slots.SelectMany(slot => slot.Parts) ?? []];
        var side = was == null ? MergeSide.Unknown
            : MergePart.SideOf(parts.Select(part => part.Side)) ?? MergePart.SideOf(!Same(fields, was, _here), !Same(fields, was, _made)) ?? MergeSide.Delta;
        bool again = AsksAgain(side, RecordChange.KeyOf(fields));
        return new RecordChange(fields, commands, pages, parts, side, Conflicting(side) && parts.All(part => Conflicting(part.Side)), Why(side, again)) { AsksAgain = again };
    }

    private ListMerge? Entries(FieldDef field)
    {
        if (!RecordFields.IsList(field) || field.Of == "TroopPage") return null;
        ChunkList?[] held = [_was?.Raw, Here, There, .. field.Index == "Actor" ? [There, There] : (ChunkList[])[_made.Raw, Made]];
        var sides = Array.ConvertAll(held, side => side == null ? null : LcfIO.Readable(() => RecordFields.Pieces(field, side, Context.Is2003)));
        if (held.Zip(sides).Any(side => side is { First: not null, Second: null })) return null;
        bool numbered = RecordFields.IsNumbered(field);
        if (numbered) sides = Even(field, sides);
        return sides is [var original, { } here, { } there, { } made, { } named] && Fits(field, sides) ? new ListMerge(field.Key, numbered, original, here, there, made, named) : null;
    }

    private static FieldPiece[]?[] Even(FieldDef field, FieldPiece[]?[] sides)
    {
        int most = sides.Max(side => side?.Length ?? 0);
        return [.. sides.Select(side => side == null ? null : (FieldPiece[])[.. side, .. Enumerable.Range(side.Length, most - side.Length).Select(at => RecordFields.Missing(field, at))])];
    }

    private static bool Fits(FieldDef field, FieldPiece[]?[] sides) =>
        field.Kind != FieldKind.Parameters || sides.OfType<FieldPiece[]>().SelectMany(side => side).Select(piece => piece.Curve?.Length).Distinct().Count() == 1;

    private static EventCommand[] Commands(ChunkList record, FieldDef field) => EventCommand.Ended(EventCommand.ReadList(record.Get(field.Id)));

    public static readonly FieldDef PageCommands = LcfSchema.Struct("TroopPage").Field("event_commands")!;
    private static readonly int PageConditions = LcfSchema.Struct("TroopPage").Field("condition")!.Id;

    public static List<ChunkList> Rows(ChunkList record, FieldDef field) => [.. LcfIO.ReadItems(record.Get(field.Id)).Select(row => row.Value)];

    private List<PageSide> PagesOf(ChunkList record, FieldDef field) => Rows(record, field).ConvertAll(page =>
    {
        var plain = RecordFields.Plain(page, LcfSchema.Struct(field.Of), Context.Is2003);
        string rest = Convert.ToBase64String(LcfIO.StructBytes(plain.Except([PageCommands.Id])));
        return new PageSide(DeltaFolder.Hash(LcfIO.StructBytes(plain)), [(RecordChange.Conditions, rest)], 1, Commands(page, PageCommands));
    });

    private protected override string Said()
    {
        var made = Changes.OfType<RecordChange>().Where(New).Select(change => change.Field).ToHashSet();
        return Told(Section, _was!.Raw, There, Context, change => made.Contains(change.Field));
    }

    private protected override IReadOnlyList<MergeProblem> Found() => AllHere || AllDelta ? [] : [.. Clashing(), .. Idle(), .. Levels(), .. Crowded()];

    private RecordChange? Changed(string key) => Changes.OfType<RecordChange>().FirstOrDefault(change => change.Key == key);

    private ChunkList Of(MergePick side) => side == MergePick.Here ? Here : There;

    private int Int(ChunkList record, string key) => LcfValue.Int(record, _def.Field(key)!, Context.Is2003);

    private string Chosen(string key, MergePick side) =>
        Int(Of(side), key) is var value && LcfSchema.Choice(_def.Field(key)!.Of, value, Context.Is2003) is { } name ? name : value.ToString();

    private IEnumerable<MergeProblem> Clashing()
    {
        if (Changed("event_commands") is { Commands: { } commands } list)
            foreach (string text in MergeClashes.Of(Context, commands, Side(MergePick.Here), Side(MergePick.Delta))) yield return new(Words.Capital(text)) { Change = list };
        if (Changed("pages") is not { Pages: { } pages } paged) yield break;
        var (here, there) = (Rows(Here, paged.Fields[0]), Rows(There, paged.Fields[0]));
        int at = 0;
        foreach (var (slot, from) in pages.Kept())
        {
            at++;
            if (from != MergePick.Parts) continue;
            foreach (string text in MergeClashes.Of(Context, slot.Commands!, On(slot, MergePick.Here), On(slot, MergePick.Delta))) yield return new($"Page {at}: {text}") { Change = paged, Slot = slot };
        }

        SideChange Side(MergePick by) => commands.Change(by) with
        {
            Needs = Changed("switch_flag")?.Brings(by) == true && Int(Of(by), "switch_flag") != 0 ? [(NeedKind.Switch, Int(Of(by), "switch_id"))] : [],
            Trigger = Chosen("trigger", by), Triggers = Changed("trigger")?.Brings(by) == true,
        };

        SideChange On(PageSlot slot, MergePick by)
        {
            var (own, other) = slot.Pages(here, there, by);
            return slot.Commands!.Change(by) with { Needs = slot.Facts.GetValueOrDefault(RecordChange.Conditions)?.Brings(by) == true ? [.. Needs(own).Except(Needs(other))] : [] };
        }

        IEnumerable<(NeedKind, int)> Needs(ChunkList page) => GameIndex.TroopNeeds(page.Get(PageConditions), Context.Is2003).Select(need => (need.Kind, need.Id));
    }

    private IEnumerable<MergeProblem> Idle()
    {
        if (Changed("type") is not { } typed) yield break;
        foreach (var (by, other) in new[] { (MergePick.Here, MergePick.Delta), (MergePick.Delta, MergePick.Here) })
        {
            if (!typed.Brings(by)) continue;
            var (now, was) = (Int(Of(by), "type"), Int(Of(other), "type"));
            var idle = Changes.OfType<RecordChange>().Where(change => change.Brings(other) && RecordFields.Used(Section, change.Field, was) && !RecordFields.Used(Section, change.Field, now)).ToList();
            if (idle.Count == 0) continue;
            string fields = RecordFields.Listed(idle.Select(change => change.Fields), Context.Is2003);
            yield return new($"{Words.Capital(Context.Whose(by))} change made the type {Chosen("type", by)}, so {Context.Whose(other)} change to {fields} does nothing.") { Change = typed };
        }
    }

    private IEnumerable<MergeProblem> Levels()
    {
        if (_def.Field("initial_level") == null) yield break;
        var result = Result();
        if (Above(result) && !Above(Here) && !Above(There))
            yield return new($"The initial level {Int(result, "initial_level")} is above the max level {Int(result, "final_level")}.") { Change = Changed("initial_level") };

        bool Above(ChunkList record) => Int(record, "initial_level") > Int(record, "final_level");
    }

    private IEnumerable<MergeProblem> Crowded()
    {
        foreach (var change in Changes.OfType<RecordChange>().Where(change => change.List is { Numbered: false }).DistinctBy(change => change.Field))
        {
            var (field, list) = (change.Fields[0], change.List!);
            if (RecordFields.Room(field) is not { } room) continue;
            var (made, where) = (list.Result([.. list.Here], [.. list.There]), $"the {Words.Small(field.LabelFor(Context.Is2003))}");
            if (made.Length > room && list.Here.Count <= room && list.There.Count <= room) yield return new($"{made.Length} entries in {where}, but only {room} fit.") { Change = change };
            foreach (int twice in Repeated(made).Except(Repeated(list.Here)).Except(Repeated(list.There)))
                yield return new($"{new RecordText(NameOf, Context.Encoding, Context.Is2003).Entry(field, twice)} is in {where} twice.") { Change = change };
        }

        static IEnumerable<int> Repeated(IEnumerable<FieldPiece> pieces) => pieces.GroupBy(piece => piece.Number).Where(same => same.Skip(1).Any()).Select(same => same.Key);
    }

    private protected override IEnumerable<bool?> Standings() => _was is not { } was ? []
        : RecordFields.Groups(Section).Append([]).Where(fields => !Same(fields, was, _made)).SelectMany(fields =>
            fields is [{ Kind: FieldKind.Commands } listed] && Kept(Commands(Here, listed), Commands(There, listed), Commands(Made, listed), Commands(was.Raw, listed)) is > 0 and var kept
                ? Enumerable.Repeat<bool?>(true, kept) : [Stands(Changes.OfType<RecordChange>().Where(change => change.Field == RecordChange.KeyOf(fields)), _ => false)]);

    public ChunkList Result()
    {
        if (Changes.Count > 0 && AllDelta) return new ChunkList(There);
        var result = new ChunkList(Here);
        foreach (var changes in Changes.OfType<RecordChange>().GroupBy(change => change.Field))
            if (changes.All(change => change.Pick == MergePick.Delta)) Take(result, changes.First().Fields);
            else if (changes.Any(change => change.Pick is MergePick.Delta or MergePick.Parts)) Mix(result, changes.First());
        return result;
    }

    private void Take(ChunkList result, IReadOnlyList<FieldDef> fields)
    {
        if (fields.Count == 0) result.Replace([.. _def.Fields.Select(field => field.Id), .. _def.Fields.Select(field => field.CountId)], There);
        foreach (int id in fields.SelectMany(field => (int[])[field.CountId, field.Id]).Where(id => id > 0))
            if (There.Get(id) is { } data) result.Set(id, data);
            else result.Drop(id);
    }

    private void Mix(ChunkList result, RecordChange change)
    {
        var field = change.Fields[0];
        if (change.Commands is { } commands) LcfValue.SetCommands(result, field, commands.Result(Commands(Here, field), Commands(There, field)));
        else if (change.List is { } list) RecordFields.Write(field, result, list.Result([.. list.Here], [.. list.There]));
        else if (change.Pages is { } pages)
        {
            var (here, there) = (Rows(Here, field), Rows(There, field));
            var rows = pages.Result(at => here[at], at => there[at], Mixed).ToList();
            result.Set(field.Id, LcfIO.ArrayBytes(rows.Count > 0 ? rows : [[]]));
        }

        static ChunkList Mixed(PageSlot slot, ChunkList page, ChunkList theirs)
        {
            var mixed = new ChunkList(page);
            if (slot.Facts.Values.Any(part => part.Pick == MergePick.Delta)) mixed.Replace([PageCommands.Id, PageCommands.CountId], theirs);
            LcfValue.SetCommands(mixed, PageCommands, slot.Commands!.Result(Commands(page, PageCommands), Commands(theirs, PageCommands)));
            return mixed;
        }
    }

    public string NameOf(string table, int id) => Context.NameOf(table, id);

    public override byte[] ToBytes() => LcfIO.StructBytes(Result());

    internal (ChunkList Record, List<string>? LeftOut) Settled() => (There, LeftOut());
}
