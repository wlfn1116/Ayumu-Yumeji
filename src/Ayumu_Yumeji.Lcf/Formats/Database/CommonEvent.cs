namespace Ayumu_Yumeji.Lcf;

public sealed class CommonEvent
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int Trigger { get; init; }
    public bool UsesSwitch { get; init; }
    public int SwitchId { get; init; }
    public EventCommand[] Commands { get; init; } = [];
    internal ReadOnlyMemory<byte> Source { get; init; }
}
