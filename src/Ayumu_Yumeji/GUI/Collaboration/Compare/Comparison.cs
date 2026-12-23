using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed record Comparison(string Title, Func<ItemMerge?> Read, Game Here, Game There, Game? Origin)
{
    public DeltaItem? Item { get; init; }
    public Func<string, MergeChange?, Action, ItemMerge?>? Decide { get; init; }
    public Func<bool, MergeStep?> Next { get; init; } = _ => null;
    public Func<bool, ItemMerge?>? TakeBack { get; init; }
    public string Key { get; init; } = Title;
    public string Counts { get; init; } = "change";
    public bool Chooses => Item != null;
    public bool Waits => Item is { Waits: true };
    public string Label => !Waits ? Title : $"{Title}, {(Item!.Open > 0 ? $"{Item.Open} to choose" : "not chosen yet")}";
}
