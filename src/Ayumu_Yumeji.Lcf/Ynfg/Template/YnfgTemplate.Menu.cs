namespace Ayumu_Yumeji.Lcf;

public sealed partial class YnfgTemplate
{
    private const int ItemsInMenu = 1, SkillsInMenu = 2;
    private static readonly FieldDef Party = LcfSchema.Struct("System").Field("party")!, MenuCommands = LcfSchema.Struct("System").Field("menu_commands")!;

    private void SetMenu(Database db)
    {
        var (terms, system) = (db.Single(DbSections.Terms), db.Single(DbSections.System));
        void Call(string term, string name) => LcfValue.SetText(terms, LcfSchema.Struct("Terms").Field(term)!, name, db.Encoding);
        Call("command_item", ItemsCalled);
        Call("command_skill", SkillsCalled);
        if (!db.Is2003)
        {
            Call("menu_equipment", EquipmentCalled);
            if (Saving == MenuSaving.Never) Call("menu_save", "");
        }
        else if (ShortMenu) LcfValue.SetNumbers(system, MenuCommands, SkillWorks ? [ItemsInMenu, SkillsInMenu] : [ItemsInMenu]);
        else if (SkillWorks && LcfValue.Numbers(system, MenuCommands) is var shown && !shown.Contains(SkillsInMenu))
        {
            int after = Array.IndexOf(shown, ItemsInMenu) + 1;
            LcfValue.SetNumbers(system, MenuCommands, [.. shown[..after], SkillsInMenu, .. shown[after..]]);
        }
        if (OneCharacter && Database.InitialParty(system.Get(Party.Id)) is [var first, ..])
        {
            LcfValue.SetNumbers(system, Party, [first]);
            SetSkills(db, _ => []);
        }
        db.Touch(DbSections.Terms);
        db.Touch(DbSections.System);
    }

    private (int Usable, int GrayedOut) MakeSkill(NewRecords records, int waking)
    {
        int usable = records.Skill(WakingSkill.Name, waking), grayedOut = records.Copy(DbSections.Skills, usable, "occasion_field", 0);
        var learned = new ChunkList();
        LcfValue.SetInt(learned, LcfSchema.Struct("Learning").Field("skill_id")!, grayedOut);
        SetSkills(records.Database, known => new(known) { [known.Keys.LastOrDefault() + 1] = learned });
        return (usable, grayedOut);
    }

    private static void SetSkills(Database db, Func<SortedDictionary<int, ChunkList>, SortedDictionary<int, ChunkList>> change)
    {
        var (skills, @class) = (LcfSchema.Struct("Actor").Field("skills")!, LcfSchema.Struct("Actor").Field("class_id")!);
        var learners = new HashSet<ChunkList>();
        foreach (int id in Database.InitialParty(db.Single(DbSections.System).Get(Party.Id)))
            if (db.Table(DbSections.Actors).TryGetValue(id, out var actor))
                learners.Add(db.Is2003 && db.Table(DbSections.Classes).TryGetValue(LcfValue.Int(actor, @class, is2003: true), out var own) ? own : actor);
        foreach (var learner in learners) learner.Set(skills.Id, LcfIO.ArrayBytes(change(LcfIO.ReadArray(learner.Get(skills.Id)))));
        db.Touch(DbSections.Actors);
        if (db.Is2003) db.Touch(DbSections.Classes);
    }
}
