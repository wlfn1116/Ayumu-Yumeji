using System.Globalization;
using System.Text;
using static Ayumu_Yumeji.Lcf.Words;

namespace Ayumu_Yumeji.Lcf;

public enum CommandKind { Other, Comment, Message, Flow, Data, Travel, Picture, Sound, Screen, Call, Character, System }

public sealed partial class CommandText(Database db, MapTree tree, Encoding encoding, Translation? translation = null)
{
    public Encoding Encoding => encoding;

    private static readonly string[] Operators = ["=", "+=", "-=", "*=", "/=", "%=", "|=", "&=", "^=", "<<=", ">>="];
    private static readonly string[] BinarySigns = ["+", "-", "*", "/", "%", "|", "&", "^", "<<", ">>"];
    private static readonly string[] Compares = ["==", ">=", "<=", ">", "<", "!="];
    private static readonly string[] Vehicles = ["Boat", "Ship", "Airship"];
    private static readonly string[] ActorFields =
        ["Level", "Experience", "HP", "MP", "Maximum HP", "Maximum MP", "Attack", "Defense", "Mind", "Agility",
         "Weapon ID", "Shield ID", "Body ID", "Head ID", "Accessory ID", "ID", "ATB gauge", "Required experience"];
    private static readonly string[] EventFields = ["Map ID", "X coordinate", "Y coordinate", "Direction", "Screen X", "Screen Y", "ID"];
    private static readonly string[] OtherFields = FormChoices(Cmd.Variable, 5, 7, false), OtherFields2003 = FormChoices(Cmd.Variable, 5, 7);
    private static readonly string[] EnemyFields = FormChoices(Cmd.Variable, 6, 8);
    private static readonly string[] Others = FormChoices(Cmd.Branch, 1, 11);
    private static readonly string[] SystemChecks = FormChoices(Cmd.Branch, 1, 12);
    private static readonly string[] StringChecks = ["is", "is not", "contains", "doesn't contain"];
    private static readonly string[] MapLayers = FormChoices(Cmd.ShowPicture, 27), BattleLayers = FormChoices(Cmd.ShowPicture, 28);
    private static readonly (int Bit, string Changed)[] PictureFlags =
        [(1, "Stays on map change"), (2, "Erased on battle end"), (16, "Tinted"), (32, "Not flashed"), (64, "Not shaken")];
    public static readonly string[] Parameters = ["Maximum HP", "Maximum MP", "Attack", "Defense", "Mind", "Agility"];
    private static readonly string[] RemoveTypes = ["Weapon", "Shield", "Body", "Head", "Accessory", "All"];
    private static readonly string[] SystemBgms = ["Battle", "Battle end", "Inn", "Boat", "Ship", "Airship", "Game over"];
    private static readonly string[] SystemSes =
        ["Cursor", "Select", "Cancel", "Buzzer", "Battle start", "Escape", "Enemy attack", "Enemy damage", "Actor damage", "Evasion",
         "Enemy collapse", "Use item"];
    private static readonly string[] TransitionTypes =
        ["Transfer player (hide)", "Transfer player (show)", "Start battle (hide)", "Start battle (show)", "End battle (hide)",
         "End battle (show)"];
    private static readonly string[] Hides =
        ["Fade out", "Random blocks across screen", "Random blocks from above", "Random blocks from below", "Close blinds",
         "Horizontal blinds", "Vertical blinds", "Inwards", "Center outwards", "Scroll up", "Scroll down", "Scroll left", "Scroll right",
         "Horizontal split", "Vertical split", "Quadrisection", "Zoom in", "Mosaic", "Raster scroll", "Cut out", "Instantaneous"];
    private static readonly string[] Shows =
        ["Fade in", "Random blocks across screen", "Random blocks from above", "Random blocks from below", "Open blinds",
         "Horizontal blinds", "Vertical blinds", "Inwards", "Center outwards", "Scroll down", "Scroll up", "Scroll right", "Scroll left",
         "Join horizontally", "Join vertically", "Omnidirectional", "Zoom out", "Mosaic", "Raster scroll", "Cut in", "Instantaneous"];
    public static readonly string[] Weathers = FormChoices(Cmd.Weather, 0), WeatherPowers = FormChoices(Cmd.Weather, 1);

    public static CommandKind Kind(int code) => code switch
    {
        Cmd.Comment or Cmd.CommentLine => CommandKind.Comment,
        Cmd.ShowMessage or Cmd.MessageLine or Cmd.MessageOptions or Cmd.ChangeFace or Cmd.ShowChoice or Cmd.ChoiceCase
            or Cmd.ChoiceEnd or Cmd.InputNumber => CommandKind.Message,
        Cmd.Branch or Cmd.Else or Cmd.EndBranch or Cmd.Loop or Cmd.EndLoop or Cmd.BreakLoop or Cmd.Label or Cmd.JumpToLabel
            or Cmd.EndEvent or Cmd.EraseEvent or Cmd.BattleBranch or Cmd.BattleElse or Cmd.BattleEndBranch => CommandKind.Flow,
        Cmd.Switch or Cmd.Variable or Cmd.Timer or Cmd.Gold or Cmd.Item or Cmd.Party or Cmd.Exp or Cmd.Level or Cmd.Parameters
            or Cmd.Skills or Cmd.Equipment or Cmd.Hp or Cmd.Sp or Cmd.Condition or Cmd.FullHeal or Cmd.KeyInput
            or Cmd.StoreTerrainId or Cmd.StoreEventId or Cmd.ChangeEnemyHp or Cmd.ChangeEnemyMp or Cmd.ChangeEnemyState => CommandKind.Data,
        Cmd.Teleport or Cmd.MemorizeLocation or Cmd.RecallLocation or Cmd.EnterExitVehicle or Cmd.SetVehicleLocation
            or Cmd.SetEventLocation or Cmd.SwapEventLocations or Cmd.TeleportTargets or Cmd.EscapeTarget => CommandKind.Travel,
        Cmd.ShowPicture or Cmd.MovePicture or Cmd.ErasePicture or Cmd.BattleAnimation or Cmd.BattleShowAnimation => CommandKind.Picture,
        Cmd.PlayBgm or Cmd.FadeOutBgm or Cmd.MemorizeBgm or Cmd.PlayMemorizedBgm or Cmd.PlaySound or Cmd.PlayMovie
            or Cmd.SystemBgm or Cmd.SystemSe => CommandKind.Sound,
        Cmd.EraseScreen or Cmd.ShowScreen or Cmd.TintScreen or Cmd.FlashScreen or Cmd.ShakeScreen or Cmd.PanScreen
            or Cmd.Weather or Cmd.ChangeTileset or Cmd.ChangeParallax or Cmd.TileSubstitution or Cmd.ScreenTransition
            or Cmd.ChangeBattleBackground => CommandKind.Screen,
        Cmd.CallEvent or Cmd.BattleCallCommonEvent => CommandKind.Call,
        Cmd.HeroTransparency or Cmd.FlashSprite or Cmd.MoveEvent or Cmd.ProceedWithMovement or Cmd.HaltAllMovement
            or Cmd.HeroName or Cmd.HeroTitle or Cmd.HeroSprite or Cmd.HeroFace or Cmd.VehicleGraphic => CommandKind.Character,
        Cmd.Wait => CommandKind.Other,
        Cmd.GetSaveInfo or Cmd.GetMousePosition or Cmd.SetMousePosition or Cmd.ControlVariableArray or Cmd.KeyInputEx or Cmd.GetGameInfo
            or Cmd.ControlGlobalSave or Cmd.ProcessJson or Cmd.GetPictureInfo or Cmd.GetBattleInfo or Cmd.ControlStrings => CommandKind.Data,
        Cmd.RewriteMap or Cmd.EditTile or Cmd.Zoom => CommandKind.Screen,
        Cmd.ChangePictureId or Cmd.ShowStringPicture or Cmd.EditPicture or Cmd.WritePicture => CommandKind.Picture,
        Cmd.TriggerEventAt or Cmd.Pathfinder or Cmd.WaitForSingleMovement or Cmd.CloneMapEvent or Cmd.DestroyMapEvent
            or Cmd.CallMovementAction or Cmd.AddMoveRoute => CommandKind.Character,
        Cmd.CallCommand => CommandKind.Call,
        _ => CommandKind.System,
    };

    public string[] Describe(EventCommand[] commands, int map, bool battle = false)
    {
        var shown = Translated(commands, map, battle);
        var lines = new string[commands.Length];
        for (int i = 0; i < commands.Length; i++) lines[i] = Describe(commands[i], shown[i] ?? commands[i].Text(encoding));
        return lines;
    }

    public string Unsaid(EventCommand said, EventCommand mine, EventCommand other)
    {
        string text = said.Text(encoding), line = Describe(said, text);
        var parts = new List<string>();
        var (meant, whole) = (new HashSet<int>(), new HashSet<int>());
        if (CommandForms.Of(said.Code, said.Args, db.Is2003) is { } def)
            foreach (var (param, index, label, value) in CommandScript.Meant(def, said.Args, db.Is2003, db))
            {
                meant.Add(index);
                int bits = param.Bits, here = mine.Arg(index) & bits, there = other.Arg(index) & bits;
                if (bits == -1 && !whole.Add(index) || index >= said.Args.Length || !param.Used(other.Args)) continue;
                if (param.Kind == ParamKind.Flag ? here != 0 == (there != 0) : here == there) continue;
                int[] args = [.. said.Args];
                args[index] = args[index] & ~bits | ((args[index] & bits) == there ? here : there);
                if (Describe(new EventCommand(said.Code, said.Indent, said.RawText, args), text) == line)
                    parts.Add(param.Kind == ParamKind.Flag ? $"{label}: {value}" : $"{label} {value.Replace(" %", "%")}");
            }
        if (parts.Count == 0 && Describe(mine, mine.Text(encoding)) == Describe(other, other.Text(encoding)))
            for (int i = 0; i < said.Args.Length; i++)
                if (i >= other.Args.Length || mine.Arg(i) != other.Args[i]) parts.Add($"Number {i + 1}{(meant.Contains(i) ? "" : ", not used here")}: {said.Args[i]}");
        return string.Concat(parts.Select(part => ", " + part));
    }

    public static bool Translatable(int code) =>
        code is Cmd.ShowMessage or Cmd.MessageLine or Cmd.ShowChoice or Cmd.ChoiceCase or Cmd.HeroName or Cmd.HeroTitle or Cmd.Branch;

    public string?[] Translated(EventCommand[] commands, int map, bool battle = false)
    {
        var shown = new string?[commands.Length];
        if (translation is not { } language) return shown;
        string? Found(string original) => In("", original);
        string? In(string context, string original) => battle ? language.BattleMessage(original, context) : language.Message(map, original, context);
        for (int i = 0; i < commands.Length; i++)
        {
            var c = commands[i];
            switch (c.Code)
            {
                case Cmd.ShowMessage:
                    i = Message(commands, i, shown, Found);
                    break;
                case Cmd.ShowChoice:
                    Choices(commands, i, shown, Found);
                    break;
                case Cmd.HeroName:
                case Cmd.Branch when c.Arg(0) == 5 && c.Arg(2) == 1:
                    shown[i] = In("actors.name", c.Text(encoding));
                    break;
                case Cmd.HeroTitle:
                    shown[i] = In("actors.title", c.Text(encoding));
                    break;
            }
        }
        return shown;
    }

    private int Message(EventCommand[] commands, int head, string?[] shown, Func<string, string?> found)
    {
        int end = head + 1;
        while (end < commands.Length && commands[end].Code == Cmd.MessageLine) end++;
        if (found(string.Join('\n', commands[head..end].Select(line => line.Text(encoding)))) is { } text)
        {
            string[] lines = GameText.Shown(text);
            for (int k = head; k < end; k++)
            {
                int n = k - head;
                shown[k] = n >= lines.Length ? "" : k == end - 1 ? string.Join(" / ", lines[n..]) : lines[n];
            }
        }
        return end - 1;
    }

    private void Choices(EventCommand[] commands, int head, string?[] shown, Func<string, string?> found)
    {
        int indent = commands[head].Indent;
        var cases = new List<int>();
        for (int k = head + 1; k < commands.Length && !(commands[k].Code == Cmd.ChoiceEnd && commands[k].Indent == indent); k++)
            if (commands[k].Code == Cmd.ChoiceCase && commands[k].Indent == indent && commands[k].Arg(0) < 4) cases.Add(k);
        if (cases.Count == 0 || found(string.Join('\n', cases.Select(k => commands[k].Text(encoding)))) is not { } text) return;
        string[] options = [.. GameText.Boxes(text, message: false)[^1].DefaultIfEmpty("")];
        for (int n = 0; n < cases.Count && n < options.Length; n++) shown[cases[n]] = options[n];
        shown[head] = string.Join("/", cases.Select(k => shown[k] ?? commands[k].Text(encoding)));
    }

    private static bool WordsManiac(int code) =>
        code is Cmd.Variable or Cmd.Branch or Cmd.Loop or Cmd.EraseEvent or Cmd.CallEvent or Cmd.ShowPicture or Cmd.MovePicture or Cmd.ErasePicture or Cmd.MoveEvent;

    private string Describe(EventCommand c, string s)
    {
        int[] p = c.Args;
        int A(int i) => c.Arg(i);
        string name = CommandEdit.Name(c.Code);
        string Line(string detail) => $"{name}: {detail}";
        if (!CommandEdit.Extended(c.Code) && !WordsManiac(c.Code) && CommandForms.Of(c.Code, p, true) is { } form && form.HoldsManiac(p))
            return FormLine(c, s, name);
        switch (c.Code)
        {
            case Cmd.EmptyLine or Cmd.End: return "";
            case Cmd.Comment: return "Comment: " + s;
            case Cmd.ShowMessage: return "Text: " + s;
            case Cmd.Script:
                string script = A(0) == 0 ? s : StringSide(A(0), A(1), s);
                return Line(Results(c) is { Length: > 0 } results ? $"{script}, Results: {results}" : script);
            case Cmd.CommentLine or Cmd.MessageLine or Cmd.ScriptLine: return ": " + s;
            case Cmd.MessageOptions:
                return Line($"{(A(0) == 0 ? "Normal" : "Transparent")}, {Named(["Top", "Middle", "Bottom"], A(1))}");
            case Cmd.ChangeFace: return Line(s.Length == 0 ? "Erase" : $"{Graphic(s, A(0))}, {(A(1) == 0 ? "Left" : "Right")}" + (A(2) != 0 ? ", Flip horizontally" : ""));
            case Cmd.ShowChoice: return Line(s);
            case Cmd.ChoiceCase: return c.Arg(0) == 4 && s.Length == 0 ? "When cancel" : $"When [{s}]";
            case Cmd.InputNumber: return Line($"{A(0)} {(A(0) == 1 ? "digit" : "digits")}, {Variable(A(1))}");

            case Cmd.Switch:
            {
                string what = A(0) switch
                {
                    0 => Switch(A(1)),
                    1 => $"[{A(1):0000}..{A(2):0000}]",
                    _ => "Variable " + Variable(A(1)),
                };
                return Line($"{what} {Named(["= ON", "= OFF", "Toggle ON/OFF"], A(3))}");
            }
            case Cmd.Variable:
            {
                string what = A(0) switch
                {
                    0 => Variable(A(1)),
                    1 => $"[{A(1):0000}..{A(2):0000}]",
                    2 => "Variable ID " + Variable(A(1)),
                    3 => $"[Variable ID {Variable(A(1))}..{Variable(A(2))}]",
                    _ => Expression(p, A(1) + 1, A(A(1))),
                };
                return Line($"{what} {Named(Operators, A(3))} {VariableOperand(c)}");
            }
            case Cmd.Timer:
                return Line((A(5) != 0 ? "Timer 2, " : "") + A(0) switch
                {
                    0 => "Set time " + (A(1) == 0 ? Minutes(A(2)) : "Variable " + Variable(A(2))),
                    1 => "Start",
                    _ => "Stop",
                });
            case Cmd.Gold: return Line($"{Sign(A(0))} {Operand(A(1), A(2))}");
            case Cmd.Item: return Line($"{(A(1) == 0 ? Item(A(2)) : "Variable " + Variable(A(2)))} {Sign(A(0))} {Operand(A(3), A(4))}");
            case Cmd.Party: return Line($"{(A(0) == 0 ? "Add" : "Remove")} {(A(1) == 0 ? Actor(A(2)) : "Variable " + Variable(A(2)))}");
            case Cmd.Exp or Cmd.Level or Cmd.Hp or Cmd.Sp: return Line($"{Who(c)}, {Sign(A(2))} {Operand(A(3), A(4))}");
            case Cmd.Parameters: return Line($"{Who(c)}, {Named(Parameters, A(3))} {Sign(A(2))} {Operand(A(4), A(5))}");
            case Cmd.Skills: return Line($"{Who(c)}, {(A(2) == 0 ? "Learn" : "Forget")} {(A(3) == 0 ? Skill(A(4)) : "Variable " + Variable(A(4)))}");
            case Cmd.Equipment:
                return Line(A(2) == 0 ? $"{Who(c)}, Change {(A(3) == 0 ? Item(A(4)) : "Variable " + Variable(A(4)))}"
                                      : $"{Who(c)}, Remove {Named(RemoveTypes, A(3))}");
            case Cmd.Condition: return Line($"{Who(c)}, {(A(2) == 0 ? "Add" : "Remove")} {Record(DbSections.States, A(3))}");
            case Cmd.FullHeal: return Line(Who(c));
            case Cmd.SimulatedAttack: return Line($"{Who(c)}, Attack {A(2)}, Defense {A(3)}%, Mind {A(4)}%, Variance {A(5)}");

            case Cmd.HeroName or Cmd.HeroTitle: return Line($"{Actor(A(0))}, {s}");
            case Cmd.HeroSprite: return Line($"{Actor(A(0))}, {Graphic(s, A(1))}" + (A(2) != 0 ? ", Transparent" : ""));
            case Cmd.HeroFace: return Line($"{Actor(A(0))}, {Graphic(s, A(1))}");
            case Cmd.VehicleGraphic: return Line($"{Named(Vehicles, A(0))}, {Graphic(s, A(1))}");
            case Cmd.SystemBgm: return Line($"{Named(SystemBgms, A(0))}, {s}");
            case Cmd.SystemSe: return Line($"{Named(SystemSes, A(0))}, {s}");
            case Cmd.SystemGraphic: return Line(File(s));
            case Cmd.ScreenTransition: return Line($"{Named(TransitionTypes, A(0))}, {Blocks(Named(A(0) % 2 == 0 ? Hides : Shows, A(1)))}");
            case Cmd.EnterHeroName: return Line(Actor(A(0)));

            case Cmd.EnemyEncounter: return Line(A(0) == 0 ? Record(DbSections.Troops, A(1)) : "Variable " + Variable(A(1)));
            case Cmd.BattleVictory or Cmd.BattleEscape or Cmd.BattleDefeat or Cmd.ShopTransaction or Cmd.ShopNoTransaction or Cmd.InnStay or Cmd.InnNoStay
                or Cmd.Else or Cmd.BattleElse or Cmd.EndLoop: return name;
            case var code when CommandEdit.Closes(code): return name;
            case Cmd.OpenShop:
                return Line(Named(["Normal", "Buy only", "Sell only"], A(0)) + string.Concat(p.Skip(4).Select(item => ", " + Item(item))));
            case Cmd.ShowInn: return Line($"Cost {A(1)}");

            case Cmd.Teleport: return Line(Place(A(0), A(1), A(2)) + (A(3) is >= 1 and <= 4 ? ", " + EventPage.DirectionNames[A(3) - 1] : ""));
            case Cmd.MemorizeLocation or Cmd.RecallLocation: return Line($"{Variable(A(0))}, {Variable(A(1))}, {Variable(A(2))}");
            case Cmd.EnterExitVehicle: return name;
            case Cmd.SetVehicleLocation:
                return Line($"{(A(0) == -1 ? "Player" : Named(Vehicles, A(0)))}, " +
                            (A(1) == 0 ? Place(A(2), A(3), A(4)) : $"Variable {Variable(A(2))}, {Variable(A(3))}, {Variable(A(4))}"));
            case Cmd.SetEventLocation: return Line($"{EventName(A(0))}, {Coordinates(A(1), A(2), A(3))}");
            case Cmd.SwapEventLocations: return Line($"{EventName(A(0))}, {EventName(A(1))}");
            case Cmd.StoreTerrainId or Cmd.StoreEventId: return Line($"{Coordinates(A(0), A(1), A(2))}, {Variable(A(3))}");

            case Cmd.EraseScreen: return Line(A(0) < 0 ? "Default" : Blocks(Named(Hides, A(0))));
            case Cmd.ShowScreen: return Line(A(0) < 0 ? "Default" : Blocks(Named(Shows, A(0))));
            case Cmd.TintScreen: return Line($"(R{A(0)},G{A(1)},B{A(2)},S{A(3)}), {Seconds(A(4))}{Wait(A(5))}");
            case Cmd.FlashScreen: return Line(A(6) == 2 ? "End flash" : $"{(A(6) == 1 ? "Start flash, " : "")}(R{A(0)},G{A(1)},B{A(2)},V{A(3)}), {Seconds(A(4))}{Wait(A(5))}");
            case Cmd.ShakeScreen: return Line(A(4) == 2 ? "End shake" : $"{(A(4) == 1 ? "Start shake, " : "")}Power {A(0)}, Speed {A(1)}, {Seconds(A(2))}{Wait(A(3))}");
            case Cmd.PanScreen:
                return Line(A(0) switch
                {
                    0 => "Fix",
                    1 => "Unfix",
                    2 => $"{Named(EventPage.DirectionNames, A(1))} {A(2)}, Speed {A(3)}{Wait(A(4))}",
                    _ => $"Return to origin, Speed {A(3)}{Wait(A(4))}",
                });
            case Cmd.Weather: return Line(Named(Weathers, A(0)) + (A(0) != 0 ? ", " + Named(WeatherPowers, A(1)) : ""));
            case Cmd.ShowPicture:
                return Line($"{Valued(A(17) & 15, A(0))}, {((A(17) >> 8 & 15) == 0 ? File(s) : StringSide(A(17) >> 8 & 15, A(30), s))}, " +
                            $"{Coordinates(A(1) & 255, A(2), A(3))}, Zoom {Percent(A(20) & 15, A(5))}, " +
                            $"Transparency {Percent(A(21), A(6))}{PictureExtras(c)}{ManiacPictureExtras(c, 14, (A(20) >> 4 & 1) != 0 ? A(20) >> 5 & 7 : -1, 31)}");
            case Cmd.MovePicture:
                return Line($"{Valued(A(17) & 15, A(0))}, {Coordinates(A(1) & 255, A(2), A(3))}, Zoom {Percent(A(20) & 15, A(5))}, " +
                            $"Transparency {Percent(A(21), A(6))}, {((A(17) >> 8 & 15) is > 0 and var mode ? Valued(mode, A(14)) : Seconds(A(14)))}{Wait(A(15) & 1)}" +
                            ManiacPictureExtras(c, 16, (A(20) >> 4 & 15) - 1, 18));
            case Cmd.ErasePicture:
                return Line(A(1) switch
                {
                    1 => "Variable " + Variable(A(0)),
                    2 => $"{A(0)} to {A(2)}",
                    3 => $"Variable {Variable(A(0))} to Variable {Variable(A(2))}",
                    4 => "Variable ID " + Variable(A(0)),
                    5 => "All",
                    _ => A(0).ToString(),
                });
            case Cmd.BattleAnimation: return Line($"{Record(DbSections.Animations, A(0))}, {EventName(A(1))}{Wait(A(2))}");
            case Cmd.HeroTransparency: return Line(A(0) == 0 ? "Transparency ON" : "Transparency OFF");
            case Cmd.FlashSprite: return Line($"{EventName(A(0))}, (R{A(1)},G{A(2)},B{A(3)},V{A(4)}), {Seconds(A(5))}{Wait(A(6))}");
            case Cmd.MoveEvent: return Line($"{Picked(A(2) >> 8 & 15, A(0), EventName)}, {RouteText(MoveRoute.StepsFromArgs(p, encoding))}");
            case Cmd.ProceedWithMovement or Cmd.HaltAllMovement: return name;
            case Cmd.Wait: return p.Length > 1 && A(1) != 0 ? Line("Key input") : Line(Seconds(A(0)));

            case Cmd.PlayBgm or Cmd.PlaySound or Cmd.PlayMovie or Cmd.ChangeParallax or Cmd.ChangeBattleBackground: return Line(File(s));
            case Cmd.FadeOutBgm: return Line((A(0) / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " sec");
            case Cmd.MemorizeBgm or Cmd.PlayMemorizedBgm: return name;
            case Cmd.KeyInput: return Line(Variable(A(0)) + Wait(A(1)));
            case Cmd.ChangeTileset: return Line(Record(DbSections.Tilesets, A(0)));
            case Cmd.EncounterRate: return Line($"{A(0)} {(A(0) == 1 ? "step" : "steps")}");
            case Cmd.TileSubstitution: return Line($"{(A(0) == 0 ? "Lower" : "Upper")}, {A(1)} to {A(2)}");
            case Cmd.TeleportTargets:
                return Line(A(0) == 0 ? "Add " + Place(A(1), A(2), A(3)) + (A(4) != 0 ? ", Switch " + Switch(A(5)) : "")
                                      : "Remove " + Node(A(1)));
            case Cmd.EscapeTarget: return Line(Place(A(0), A(1), A(2)) + (A(3) != 0 ? ", Switch " + Switch(A(4)) : ""));
            case Cmd.TeleportAccess or Cmd.EscapeAccess or Cmd.SaveAccess or Cmd.MainMenuAccess: return Line(Access(A(0)));
            case Cmd.OpenSaveMenu or Cmd.OpenMainMenu: return name;

            case Cmd.Branch: return Line(Condition(c, s));
            case Cmd.BattleBranch: return Line(BattleCondition(c));
            case Cmd.Loop: return A(0) == 0 ? name : Line(LoopText(c));
            case Cmd.Label or Cmd.JumpToLabel: return Line(A(0).ToString());
            case Cmd.EraseEvent: return p.Length < 3 ? name : Line($"{Picked(A(0) >> 4 & 15, A(2), EventName)}, {(A(1) == 0 ? "Erase" : "Restore")}");
            case Cmd.BreakLoop or Cmd.EndEvent or Cmd.GameOver or Cmd.ReturnToTitle or Cmd.AbortBattle: return name;
            case Cmd.CallEvent:
                return Line(A(0) switch
                {
                    0 => Record(DbSections.CommonEvents, A(1)),
                    1 => $"{EventName(A(1))}, Page {A(2)}",
                    2 => $"Variable {Variable(A(1))}, Page {Variable(A(2))}",
                    _ => "Common event " + Valued(A(0) - 2, A(1)),
                });

            case Cmd.ChangeEnemyHp:
                return Line($"{A(0) + 1}, {Sign(A(1))} {(A(2) == 1 ? "Variable " + Variable(A(3)) : A(3).ToString())}{(A(2) == 2 ? "%" : "")}");
            case Cmd.ChangeEnemyMp: return Line($"{A(0) + 1}, {Sign(A(1))} {Operand(A(2), A(3))}");
            case Cmd.ChangeEnemyState: return Line($"{A(0) + 1}, {(A(1) == 0 ? "Add" : "Remove")} {Record(DbSections.States, A(2))}");
            case Cmd.EnemyAppears: return Line((A(0) + 1).ToString());
            case Cmd.BattleShowAnimation:
            {
                string target = db.Is2003 && A(3) != 0 ? (A(1) < 0 ? "Entire party" : Actor(A(1)))
                                                      : A(1) < 0 ? "Entire monster troop" : (A(1) + 1).ToString();
                return Line($"{Record(DbSections.Animations, A(0))}, {target}{Wait(A(2))}");
            }
            case Cmd.BattleCallCommonEvent: return Line(Record(DbSections.CommonEvents, A(0)));
            case Cmd.ForceFlee:
                return Line(A(0) switch
                {
                    0 => "Entire party" + (A(2) != 0 ? ", Ignore if surrounded" : ""),
                    1 => "All enemies" + (A(2) != 0 ? ", Ignore if surrounded" : ""),
                    _ => $"Enemy {A(1) + 1}",
                });
            case Cmd.EnableCombo: return Line($"{Actor(A(0))}, {BattleCommand(A(1))} x{A(2)}");

            case Cmd.ChangeClass: return Line($"{Who(c)}, {(A(2) == 0 ? Words.None : Record(DbSections.Classes, A(2)))}");
            case Cmd.ChangeBattleCommands: return Line($"{Who(c)}, {(A(3) == 0 ? "Remove" : "Add")} {(A(2) == 0 ? "(all)" : BattleCommand(A(2)))}");
            default:
                if (CommandEdit.Extended(c.Code)) return FormLine(c, s, name);
                if (CommandEdit.Known(c.Code)) return name;
                return $"Unknown command {c.Code}" + (s.Length > 0 ? $": {s}" : "") + (p.Length > 0 ? $" ({string.Join(", ", p)})" : "");
        }
    }

    private string VariableOperand(EventCommand c)
    {
        int A(int i) => c.Arg(i);
        string Part(int word, int nibble, int at) => Valued(A(word) >> nibble * 4 & 15, A(at));
        return A(4) switch
        {
            0 => A(5).ToString(),
            1 => "Variable " + Variable(A(5)),
            2 => "Variable ID " + Variable(A(5)),
            3 => $"Random [{Part(7, 0, 5)}..{Part(7, 1, 6)}]",
            4 => $"Item {Picked(A(7), A(5), Item)} {(A(6) == 0 ? "in inventory" : "equipped")}",
            5 => $"Actor {Picked(A(7), A(5), Actor)}'s {Named(ActorFields, A(6))}",
            6 => $"{Picked(A(7), A(5), EventName)}'s {Named(EventFields, A(6))}",
            7 => Named(db.Is2003 ? OtherFields2003 : OtherFields, A(5)),
            8 => $"Enemy {Picked(A(7), A(5), id => (id + 1).ToString())}'s {Named(EnemyFields, A(6))}",
            9 => $"Party member {Valued(A(7), A(5))}'s {Named(ActorFields, A(6))}",
            10 => A(6) == 0 ? "Switch " + Switch(A(5)) : "Switch ID " + Variable(A(5)),
            11 => $"pow({Part(7, 0, 5)}, {Part(7, 1, 6)})",
            12 => $"sqrt({Part(7, 0, 5)}) x {A(6)}",
            13 => $"sin({Part(7, 0, 5)} / {Part(7, 1, 8)}) x {A(6)}",
            14 => $"cos({Part(7, 0, 5)} / {Part(7, 1, 8)}) x {A(6)}",
            15 => $"atan2({Part(8, 0, 5)}, {Part(8, 1, 6)}) x {A(7)}",
            16 => $"min({Part(7, 0, 5)}, {Part(7, 1, 6)})",
            17 => $"max({Part(7, 0, 5)}, {Part(7, 1, 6)})",
            18 => $"abs({Part(6, 0, 5)})",
            19 => $"{Part(8, 0, 6)} {Named(BinarySigns, A(5) - 1)} {Part(8, 1, 7)}",
            20 => $"{Part(10, 0, 6)} {Named(Compares, A(5))} {Part(10, 1, 7)} ? {Part(10, 2, 8)} : {Part(10, 3, 9)}",
            21 => Expression(c.Args, 6, A(5)),
            22 => $"lerp({Part(5, 0, 6)}, {Part(5, 1, 7)}, {Part(5, 2, 8)}, {Part(5, 3, 9)})",
            >= 23 and <= 25 => $"{Named(["sum", "amin", "amax"], A(4) - 23)}({((A(5) & 15) == 0 ? Variable(A(6)) : Part(5, 0, 6))}, {Part(5, 1, 7)})",
            _ => $"{A(4)}, {A(5)}, {A(6)}",
        };
    }

    public static string RouteText(IEnumerable<MoveStep> steps)
    {
        var said = new List<(string Step, int Times)>();
        foreach (var step in steps)
        {
            string text = StepText(step);
            if (said.Count > 0 && said[^1].Step == text) said[^1] = (text, said[^1].Times + 1);
            else said.Add((text, 1));
        }
        return string.Join(", ", said.Select(s => s.Times == 1 ? s.Step : $"{s.Step} x{s.Times}"));
    }

    private static string StepText(MoveStep step) => step.Code switch
    {
        MoveStep.SwitchOn or MoveStep.SwitchOff => $"{MoveRoute.StepName(step.Code)}: {step.A:0000}",
        MoveStep.ChangeGraphic => $"{MoveRoute.StepName(step.Code)}: {Graphic(step.Text, step.A)}",
        MoveStep.PlaySound => $"{MoveRoute.StepName(step.Code)}: {step.Text}",
        _ => MoveRoute.StepName(step.Code),
    };
}
