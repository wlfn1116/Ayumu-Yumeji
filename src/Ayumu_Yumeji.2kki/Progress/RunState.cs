using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Yume2kki;

internal sealed class Hero
{
    public string Name = "";
    public int Level = 1, Hp, HpBonus;
    public HashSet<int> Skills = [];
}

internal sealed class RunState
{
    public bool[] Switches = [false];
    public int[] Variables = [0];
    public Dictionary<int, int> Items = [];
    public List<int> Party = [];
    public int Gold, Map;
    public Dictionary<int, Hero> Heroes = [];
    private readonly List<(Change Kind, int Id, int Old, string? Text)> _journal = [];

    private enum Change : byte { Switch, Variable, Item, Name, Level, Skill, Hp, Bonus, Map }

    public int Mark => _journal.Count;

    public static RunState Blank(DatabaseView db)
    {
        var state = new RunState { Switches = new bool[db.SwitchCount + 2], Variables = new int[db.VariableCount + 2] };
        foreach (var (id, actor) in db.Actors)
            state.Heroes[id] = new Hero { Name = actor.Name, Level = actor.InitialLevel };
        return state;
    }

    public static RunState Of(SaveFile save, DatabaseView db)
    {
        var state = Blank(db);
        (state.Items, state.Party, state.Gold, state.Map) = (new Dictionary<int, int>(save.Items), [.. save.Party], save.Gold, save.MapId);
        for (int id = 1; id < state.Switches.Length; id++) state.Switches[id] = save.Switch(id);
        for (int id = 1; id < state.Variables.Length; id++) state.Variables[id] = save.Variable(id);
        foreach (var (id, actor) in save.Actors)
        {
            var hero = state.Hero(id);
            if (actor.Name != null) hero.Name = actor.Name;
            hero.Level = actor.Level;
            hero.Hp = actor.Hp;
            hero.HpBonus = actor.HpBonus;
            hero.Skills = [.. actor.Skills.Select(s => (int)s)];
        }
        return state;
    }

    public RunState Clone() => new()
    {
        Switches = [.. Switches],
        Variables = [.. Variables],
        Items = new Dictionary<int, int>(Items),
        Party = [.. Party],
        Gold = Gold,
        Map = Map,
        Heroes = Heroes.ToDictionary(h => h.Key, h => new Hero { Name = h.Value.Name, Level = h.Value.Level, Hp = h.Value.Hp, HpBonus = h.Value.HpBonus, Skills = [.. h.Value.Skills] }),
    };

    public Hero Hero(int id)
    {
        if (!Heroes.TryGetValue(id, out var hero)) Heroes[id] = hero = new Hero();
        return hero;
    }

    public bool Switch(int id) => Switches.At(id, false);

    public int Variable(int id) => Variables.At(id, 0);

    public int Item(int id) => Items.GetValueOrDefault(id);

    public void SetSwitch(int id, bool on)
    {
        if (id <= 0 || id >= Switches.Length || Switches[id] == on) return;
        _journal.Add((Change.Switch, id, Switches[id] ? 1 : 0, null));
        Switches[id] = on;
    }

    public void SetVariable(int id, long value)
    {
        if (id <= 0 || id >= Variables.Length) return;
        int clamped = (int)Math.Clamp(value, EventRun.Least, EventRun.Most);
        if (Variables[id] == clamped) return;
        _journal.Add((Change.Variable, id, Variables[id], null));
        Variables[id] = clamped;
    }

    public void SetItem(int id, int count)
    {
        count = Math.Clamp(count, 0, 99);
        if (Item(id) == count) return;
        _journal.Add((Change.Item, id, Item(id), null));
        if (count == 0) Items.Remove(id);
        else Items[id] = count;
    }

    public void SetName(int actor, string name)
    {
        var hero = Hero(actor);
        if (hero.Name == name) return;
        _journal.Add((Change.Name, actor, 0, hero.Name));
        hero.Name = name;
    }

    public void SetLevel(int actor, int level)
    {
        var hero = Hero(actor);
        if (hero.Level == level) return;
        _journal.Add((Change.Level, actor, hero.Level, null));
        hero.Level = level;
    }

    public void SetSkill(int actor, int skill, bool learned)
    {
        var skills = Hero(actor).Skills;
        if (skills.Contains(skill) == learned) return;
        _journal.Add((Change.Skill, actor, learned ? skill : -skill, null));
        if (learned) skills.Add(skill);
        else skills.Remove(skill);
    }

    public void SetHp(int actor, int bonus, int hp)
    {
        var hero = Hero(actor);
        if (hero.HpBonus != bonus) _journal.Add((Change.Bonus, actor, hero.HpBonus, null));
        if (hero.Hp != hp) _journal.Add((Change.Hp, actor, hero.Hp, null));
        (hero.HpBonus, hero.Hp) = (bonus, hp);
    }

    public void SetMap(int map)
    {
        if (Map == map) return;
        _journal.Add((Change.Map, 0, Map, null));
        Map = map;
    }

    public void Touched(int mark, HashSet<int> variables, HashSet<int> switches)
    {
        for (int i = mark; i < _journal.Count; i++)
            if (_journal[i].Kind == Change.Variable) variables.Add(_journal[i].Id);
            else if (_journal[i].Kind == Change.Switch) switches.Add(_journal[i].Id);
    }

    public void Undo(int mark)
    {
        for (int i = _journal.Count - 1; i >= mark; i--)
        {
            var (kind, id, old, text) = _journal[i];
            switch (kind)
            {
                case Change.Switch: Switches[id] = old != 0; break;
                case Change.Variable: Variables[id] = old; break;
                case Change.Item:
                    if (old == 0) Items.Remove(id);
                    else Items[id] = old;
                    break;
                case Change.Name: Hero(id).Name = text!; break;
                case Change.Level: Hero(id).Level = old; break;
                case Change.Skill:
                    if (old > 0) Hero(id).Skills.Remove(old);
                    else Hero(id).Skills.Add(-old);
                    break;
                case Change.Hp: Hero(id).Hp = old; break;
                case Change.Bonus: Hero(id).HpBonus = old; break;
                case Change.Map: Map = old; break;
            }
        }
        _journal.RemoveRange(mark, _journal.Count - mark);
    }
}
