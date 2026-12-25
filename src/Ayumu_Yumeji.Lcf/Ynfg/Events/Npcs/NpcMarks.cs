namespace Ayumu_Yumeji.Lcf;

internal readonly record struct NpcMarks(int Alarm, int Chases, int Hostile, int Dead)
{
    public const string AnyAttackedOn = "An NPC was attacked on ", Chasing = " chases", Angry = " is hostile", Buried = " is dead";

    public static string AlarmOn(int map) => $"{AnyAttackedOn}{map:0000}";

    public static bool Named(string name, string mark) => name.StartsWith("EV", StringComparison.Ordinal) && name.EndsWith(mark, StringComparison.Ordinal);

    public static bool Made(string name) => Named(name, Chasing) || Named(name, Buried) || name.StartsWith(AnyAttackedOn, StringComparison.Ordinal);

    public bool Holds(int id) => id > 0 && (id == Alarm || id == Chases || id == Hostile || id == Dead);
}
