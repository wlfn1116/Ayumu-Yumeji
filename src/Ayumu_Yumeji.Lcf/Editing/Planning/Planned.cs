namespace Ayumu_Yumeji.Lcf;

public enum PlanStep { None, Added, Changed, Removed }

public readonly record struct PlanPlace(DbSection? Section, int Map, int Id, int Page);

public abstract record Planned(PlanPlace Place, PlanStep Step, bool ByHand, bool Kept, bool Clashes)
{
    public abstract string Label { get; }
}

public sealed record PlannedPage(PlanPlace Place, PlanStep Step, bool ByHand, bool Kept, bool Clashes, string Event, EventPage? Made, EventPage? Now, EventPage? After)
    : Planned(Place, Step, ByHand, Kept, Clashes)
{
    public int Page => Place.Page > 0 ? Place.Page : After!.Number;

    public override string Label => $"{MapEvent.DefaultName(Place.Id)} page {Page}";
}

public sealed record PlannedRecord(PlanPlace Place, PlanStep Step, bool ByHand, bool Kept, bool Clashes, ChunkList? Made, ChunkList? Now, ChunkList? After)
    : Planned(Place, Step, ByHand, Kept, Clashes)
{
    public override string Label => $"{(Place.Section == DbSections.Switches ? "switch" : Place.Section == DbSections.Variables ? "variable" : "common event")} {Place.Id:0000}";

    public RecordMerge Compared(Database db, bool byHand) =>
        RecordMerge.Between(Place.Section!, (byHand ? Made : Now) ?? [], (byHand ? Now : After) ?? [], new MergeContext("", db.Encoding, db.Is2003) { NameOf = db.NameOf });
}
