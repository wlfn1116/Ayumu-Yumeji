namespace Ayumu_Yumeji.Lcf;

public sealed class Drafted
{
    public Drafted(NewRecords draft)
    {
        (Database, Outside) = (draft.Database, draft.Outside);
        foreach (var change in draft.Changes) Events[(change.Map.Id, change.Id)] = change;
        foreach (var edit in Database.TakeEdits())
            foreach (var (id, state) in edit.Made) Records[(edit.Section, id)] = state;
    }

    public Database Database { get; }
    public bool Outside { get; }

    internal Dictionary<(int Map, int Id), EventChange> Events { get; } = [];
    internal Dictionary<(DbSection Section, int Id), ChunkList?> Records { get; } = [];
}
