namespace Ayumu_Yumeji.Lcf;

public sealed record DbSection(string Key, string Label, int Chunk, string Struct, bool IsTable, bool Only2003 = false);

public static class DbSections
{
    public static readonly DbSection Actors = new("actors", "Actors", 0x0B, "Actor", true),
        Skills = new("skills", "Skills", 0x0C, "Skill", true), Items = new("items", "Items", 0x0D, "Item", true),
        Enemies = new("enemies", "Enemies", 0x0E, "Enemy", true), Troops = new("troops", "Troops", 0x0F, "Troop", true),
        Elements = new("elements", "Elements", 0x11, "Attribute", true), States = new("states", "States", 0x12, "State", true),
        Animations = new("animations", "Animations", 0x13, "Animation", true), Terrain = new("terrain", "Terrain", 0x10, "Terrain", true),
        Tilesets = new("tilesets", "Tilesets", 0x14, "Chipset", true), Terms = new("terms", "Terms", 0x15, "Terms", false),
        System = new("system", "System", 0x16, "System", false),
        CommonEvents = new("common", "Common Events", 0x19, "CommonEvent", true),
        Switches = new("switches", "Switches", 0x17, "Switch", true), Variables = new("variables", "Variables", 0x18, "Variable", true),
        StringVariables = new("strings", "String Variables", 0x21, "StringVariable", true),
        Classes = new("classes", "Classes", 0x1E, "Class", true, true), Battle = new("battle", "Battle", 0x1D, "BattleCommands", false, true),
        BattlerAnimations = new("battlers", "Battler Animations", 0x20, "BattlerAnimation", true, true);

    public static IReadOnlyList<DbSection> All { get; } =
        [Actors, Skills, Items, Enemies, Troops, Elements, States, Animations, Terrain, Tilesets, Terms, System, CommonEvents, Switches,
         Variables, StringVariables, Classes, Battle, BattlerAnimations];

    public static DbSection? Of(string structName)
    {
        foreach (var section in All)
            if (section.IsTable && section.Struct == structName) return section;
        return null;
    }

    public static bool Grows(DbSection section) => section == Switches || section == Variables || section == StringVariables;

    public static int Most(DbSection section) =>
        section == Actors || section == Items || section == Skills || section == Terrain ? PlayerLimits.MostShort : FileLimits.Names;
}
