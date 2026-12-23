namespace Ayumu_Yumeji.Lcf;

public sealed class SaveActor
{
    public string? Name { get; set; }
    public string? Title { get; set; }
    public int Level { get; set; } = 1;
    public int Exp { get; set; }
    public int HpBonus { get; set; }
    public int Hp { get; set; }
    public List<short> Skills { get; set; } = [];
    public short[] Equipment { get; internal set; } = [];
}
