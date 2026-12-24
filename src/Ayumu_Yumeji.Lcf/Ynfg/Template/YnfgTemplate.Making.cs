namespace Ayumu_Yumeji.Lcf;

public sealed partial class YnfgTemplate
{
    private const int Middle = 9, BedY = 6, DiaryX = 12, NextDoorX = 13, BothWays = 3;
    private static readonly Door InWorld = Door.Upright(Middle, BedY), Onward = Door.Upright(NextDoorX, BedY),
                                 AtTop = Door.Upright(Middle, 1), AtBottom = new(Middle, LeastHeight - 2, Middle, LeastHeight - 3);

    private readonly record struct Spot(Map Map, int X, int Y);

    public List<int> Make(Game game, Game.MapFileChange files, NewRecords records)
    {
        var db = game.Database;
        var tileset = db.Chipsets.Values.FirstOrDefault();
        var maps = new List<Map>();
        Map Room(string name, int width = LeastWidth, int height = LeastHeight, bool loops = false)
        {
            var map = Map.FromBytes(Map.NewFile(tileset?.Id ?? 1, width, height, tileset?.Ground ?? 0), "", game.Tree.Add(0, name).Id, game.Encoding, db.Is2003);
            if (loops) map.Set(map.Settings with { ScrollType = BothWays });
            maps.Add(map);
            return map;
        }
        var bedroom = Bedroom.On ? Room(Bedroom.Name) : null;
        var balcony = HasBalcony ? Room(Balcony.Name) : null;
        var dreamRoom = DreamRoom.On ? Room(DreamRoom.Name) : null;
        var dreamBalcony = HasDreamBalcony ? Room(DreamBalcony.Name) : null;
        var plan = PlanNexus();
        var nexus = Nexus.On ? Room(Nexus.Name, plan.Width, plan.Height, plan.Loops) : null;
        Map[] worlds = [.. Enumerable.Range(1, Worlds).Select(number => Room(WorldName(number), WorldWidth, WorldHeight, WorldsLoop))];

        void Lead(Map from, Door door, Map to, Door back, bool opens)
        {
            string name = $"Door to {game.Tree.Name(to.Id)}";
            if (!opens) Put(db, from, door.X, door.Y, name, EventPage.PlayerTouch, write => write.FadeTo(to.Id, back.InX, back.InY));
            else PutDoor(db, from, door, name, write =>
            {
                write.OpenDoor();
                write.HideScreen();
                write.Teleport(to.Id, back.InX, back.InY);
                write.Move(MoveStep.FaceDown);
                write.ShowScreen();
            });
        }
        void Join(Map? from, Door door, Map? to, Door back, bool opens = true)
        {
            if (from == null || to == null) return;
            Lead(from, door, to, back, opens);
            Lead(to, back, from, door, opens);
        }
        Join(bedroom, AtBottom, balcony, AtTop, opens: false);
        Join(dreamRoom, AtBottom, dreamBalcony, AtTop, opens: false);
        Join(dreamRoom, AtTop, nexus ?? worlds.FirstOrDefault(), nexus != null ? plan.Home : InWorld);
        if (nexus != null)
            foreach (var (world, door) in worlds.Zip(plan.Doors)) Join(nexus, door, world, InWorld);
        else
            foreach (var (from, to) in worlds.Zip(worlds.Skip(1))) Join(from, Onward, to, InWorld);

        static Spot Inside(Map map, Door door) => new(map, door.InX, door.InY);
        Spot? dream = dreamBalcony != null ? Inside(dreamBalcony, AtTop) : dreamRoom != null ? Inside(dreamRoom, InWorld)
            : nexus != null ? Inside(nexus, plan.Home) : worlds.Length > 0 ? Inside(worlds[0], InWorld) : null;
        int walking = MakeWalking(records);
        SetMenu(db);
        foreach (var map in maps)
            if (SavingWorks == MenuSaving.Never || SavingWorks == MenuSaving.Awake && map != bedroom && map != balcony)
                game.Tree.SetAccess(map.Id, MapInfo.AsParent, MapInfo.AsParent, MapInfo.Disabled);
        if (dreamRoom != null) Put(db, dreamRoom, Middle, BedY, "Bed", EventPage.ActionButton, to => Rest(to, records));
        if (bedroom != null)
        {
            if (dream is { } asleep)
            {
                int sleep = MakeSleeping(records, bedroom, asleep, walking);
                Put(db, bedroom, Middle, BedY, "Bed", EventPage.ActionButton, to => GoToSleep(to, records, sleep));
            }
            var door = PutDoor(db, bedroom, AtTop, "Door", to => to.ShakeHead());
            if (EndsWith == TemplateEnding.Door) End(records, bedroom, new Ending(bedroom, door.X, door.Y, door) { Page = door.Pages[0], Scene = EndingScene.Door });
            if (EndsWith == TemplateEnding.Stepladder) End(records, balcony!, new Ending(balcony!, Middle, AtBottom.InY - 1) { Name = "Stepladder", Scene = EndingScene.Jump, JumpsTo = MoveStep.Down });
            if (Diary) Put(db, bedroom, DiaryX, BedY, "Diary", EventPage.ActionButton, to => to.Add(Cmd.OpenSaveMenu));
        }
        var start = bedroom != null ? Inside(bedroom, InWorld) : dream!.Value;
        Begin(records, start.Map, walking);
        game.Tree.SetStartOf(0, start.Map.Id, start.X, start.Y);
        foreach (var map in maps) files.Create(map.Id, map.ToBytes());
        return [.. maps.Select(map => map.Id)];
    }

    private void End(NewRecords records, Map map, Ending ending)
    {
        records.Take(map);
        ending.Needs = [EffectCounter.Found.Every(records)];
        ending.Credits = Credits;
        ending.Make(records);
    }

    private static MapEvent PutDoor(Database db, Map map, Door door, string name, Action<CommandWriter> write)
    {
        var ev = Put(db, map, door.X, door.Y, name, EventPage.ActionButton, to => to.If(Test.Faces(MapEvent.Player, door.Way), () => write(to)));
        ev.Pages[0].AnimationType = EventPage.FixedGraphic;
        return ev;
    }

    private static MapEvent Put(Database db, Map map, int x, int y, string name, int trigger, Action<CommandWriter> write)
    {
        var to = new CommandWriter(db);
        write(to);
        var ev = map.AddEvent(x, y);
        ev.Name = name;
        (ev.Pages[0].Trigger, ev.Pages[0].Layer, ev.Pages[0].Commands) = (trigger, trigger == EventPage.Autorun ? 0 : EventPage.SameLayer, to.Commands);
        return ev;
    }
}
