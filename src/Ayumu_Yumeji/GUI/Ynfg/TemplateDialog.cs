using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class TemplateDialog(Workspace work)
{
    private const string Title = "Add a YNFG template";
    private const float Column = 26f;
    private const int MostWorlds = 99, MostNumbers = 5, PictureRows = 4, TextLines = 4;
    private static readonly string[] Speeds = EventPage.SpeedNames[(YnfgTemplate.SlowestSpeed - 1)..];
    private static readonly string[] Layouts = ["In a circle", "In a grid", "In a row", "Along a corridor"];
    private static readonly string[] Saves = ["Never", "Only while awake", "Always"];
    private static readonly string[] Endings = ["(nothing)", "The bedroom door opens", "A stepladder is on the balcony"], WithoutBalcony = Endings[..2];

    private YnfgTemplate _template = new(is2003: true);
    private string _folder = "", _credits = "";
    private bool _open, _added;

    public void Ask(Game game)
    {
        if (game.Folder != _folder || game.Database.Is2003 != _template.Is2003) (_folder, _template, _credits) = (game.Folder, new YnfgTemplate(game.Database.Is2003), "");
        _template.WithEffects = work.EffectsOn;
        _template.FitTo(game.Database);
        _open = true;
    }

    public void Draw()
    {
        OpenAsked(Title, ref _open);
        if (!BeginDialog(Title, BodyScrolls)) return;
        BeginBody();
        int columns = ColumnsFitting(Em(Column), 3);
        bool wide = columns == 3;
        if (BeginColumns("##parts", columns, MathF.Min(Em(Column), DialogRoom.X)))
        {
            float left = LabelWidth("Doors in the nexus"), right = LabelWidth("Save in the main menu");
            if (columns == 1) left = right = MathF.Max(left, right);
            ImGui.TableNextColumn();
            DrawMaps(left);
            ImGui.TableNextColumn();
            DrawWaking(right);
            DrawMenu(right);
            DrawNights(right);
            ImGui.TableNextColumn();
            DrawNewGame(left);
            if (!wide) ImGui.TableNextColumn();
            DrawInstructions(wide ? left : right);
            if (_template.WithEffects)
            {
                if (!wide) ImGui.TableNextColumn();
                DrawEnding(left);
                if (!wide) ImGui.TableNextColumn();
                DrawCredits();
            }
            ImGui.EndTable();
        }
        DrawAdded();
        if (work.Game is { } to) DrawLost(to.Encoding, columns * MathF.Min(Em(Column), DialogRoom.X));
        EndBody();
        if (DialogButtons("Add", problem: work.FullIndex == null ? work.MapsUnread : _template.Problem) && work.Game is { } game) Add(game);
        ImGui.EndPopup();
    }

    private void DrawMaps(float label)
    {
        Heading("Maps");
        Part("Bedroom", _template.Bedroom, label);
        ImGui.BeginDisabled(!_template.Bedroom.On);
        Part("Balcony", _template.Balcony, label);
        ImGui.EndDisabled();
        Part("Dream room", _template.DreamRoom, label);
        ImGui.BeginDisabled(!_template.DreamRoom.On);
        Part("Dream balcony", _template.DreamBalcony, label);
        Tip("The dream starts here.", disabled: true);
        ImGui.EndDisabled();
        Part("Nexus", _template.Nexus, label);
        ImGui.BeginDisabled(!_template.Nexus.On);
        FormLabel("Doors in the nexus", label);
        ImGui.SetNextItemWidth(Fill);
        int layout = (int)_template.Layout;
        if (Dropdown("##layout", ref layout, Layouts)) _template.Layout = (NexusLayout)layout;
        Tip("Yume Nikki has them in a circle, Yume 2kki in a grid that loops.", disabled: true);
        DrawNexus();
        ImGui.EndDisabled();
        FormLabel("Worlds", label);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        WholeNumber("##worlds", ref _template.Worlds);
        _template.Worlds = Math.Clamp(_template.Worlds, 0, MostWorlds);
        ImGui.BeginDisabled(_template.Worlds == 0);
        FormLabel("World size", label);
        var size = new OptionRow(ImGui.GetStyle().ItemSpacing.X);
        size.Place(ShortNumberWidth * 2f + MapsTab.BetweenSizes);
        MapsTab.SizeInputs(ref _template.WorldWidth, ref _template.WorldHeight, YnfgTemplate.LeastWidth, YnfgTemplate.LeastHeight);
        size.Checkbox("They loop", ref _template.WorldsLoop);
        ImGui.EndDisabled();
    }

    private static void Part(string name, TemplatePart part, float label)
    {
        FormLabel(name, label);
        ImGui.Checkbox(Id("##has_", name), ref part.On);
        ImGui.SameLine(0, InnerGap);
        ImGui.SetNextItemWidth(Fill);
        ImGui.BeginDisabled(!part.On);
        Input(Id("##", name), ref part.Name);
        ImGui.EndDisabled();
    }

    private void DrawNexus()
    {
        var plan = _template.PlanNexus();
        Vector2 size = new(ImGui.GetContentRegionAvail().X, PictureRows * ImGui.GetFrameHeightWithSpacing() - ImGui.GetStyle().ItemSpacing.Y), at = GameArt.Box("##nexus", size), room = size - new Vector2(2f);
        float square = MathF.Min(room.X / plan.Width, room.Y / plan.Height);
        if (square > 1f) square = MathF.Floor(square);
        Vector2 whole = new Vector2(plan.Width, plan.Height) * square, corner = Snap(at + (size - whole) * 0.5f);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(corner, corner + whole, Rgba(38, 43, 53));
        void Mark(int x, int y, uint color) => dl.AddRectFilled(corner + new Vector2(x, y) * square, corner + new Vector2(x + 1, y + 1) * square, color);
        foreach (var door in plan.Doors) Mark(door.X, door.Y, Rgba(96, 178, 255));
        Mark(plan.Home.InX, plan.Home.InY, Rgba(255, 253, 0));
        Tip("Blue squares are the doors to the worlds. The player comes in on the yellow one.");
    }

    private void DrawNewGame(float label)
    {
        Heading("New game");
        ImGui.Checkbox("Only one character, without skills of their own", ref _template.OneCharacter);
        FormLabel("Walking speed", label);
        ImGui.SetNextItemWidth(Fill);
        int speed = _template.Speed;
        ImGui.BeginDisabled(_template.KnowsSpeed);
        if (Dropdown("##speed", ref speed, Speeds, YnfgTemplate.SlowestSpeed)) _template.Speed = speed;
        Tip(_template.KnowsSpeed ? "The game already sets it." : "It's 3 in Yume Nikki and its fangames. The Bicycle adds 1, the Severed Head takes away 2.", disabled: true);
        ImGui.EndDisabled();
        FormLabel("Introduction", label);
        InputLines("##introduction", ref _template.Introduction, new Vector2(Fill, LinesTall(TextLines)));
        Tip("Text a new game starts with. Leave it empty for none.");
    }

    private void DrawInstructions(float label)
    {
        Heading("Instructions");
        Part("Item", _template.Instructions, label);
        Tip("The player gets it when a new game starts and sees the text right away. Using it shows the text again, awake or asleep.", disabled: true);
        ImGui.BeginDisabled(!_template.Instructions.On);
        FormLabel("Text", label);
        string text = _template.InstructionsText;
        if (InputLines("##instructions", ref text, new Vector2(Fill, LinesTall(TextLines)))) _template.InstructionsText = text;
        ImGui.EndDisabled();
    }

    private void DrawEnding(float label)
    {
        Heading("Ending");
        ImGui.BeginDisabled(!_template.Bedroom.On);
        FormLabel("With every effect", label);
        ImGui.SetNextItemWidth(Fill);
        int ending = (int)_template.EndsWith;
        if (Dropdown("##ending", ref ending, _template.Balcony.On ? Endings : WithoutBalcony)) _template.Ending = (TemplateEnding)ending;
        Tip("Once the player has found every effect of the game, including the ones you make later. For other endings, right-click a map in the Editor.", disabled: true);
        ImGui.EndDisabled();
    }

    private void DrawCredits()
    {
        Heading("Credits");
        ImGui.BeginDisabled(!_template.HasEnding);
        InputLines("##credits", ref _credits, new Vector2(Fill, LinesTall(TextLines)));
        Tip("Text that rolls over a black screen at the end. Leave it empty for none.");
        ImGui.EndDisabled();
    }

    private void DrawWaking(float label)
    {
        Heading("Waking up");
        ImGui.BeginDisabled(!_template.Sleeps);
        Part("Skill", _template.WakingSkill, label);
        Tip("It's in the main menu, and grayed out while the player is awake.", disabled: true);
        FormLabel("Key", label);
        ImGui.Checkbox("##key_wakes", ref _template.KeyWakes);
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(!_template.KeyWakes);
        ImGui.SetNextItemWidth(Fill);
        Dropdown("##key", ref _template.Key, GameKeys.Of(_template.Is2003), GameKeys.Name);
        ImGui.EndDisabled();
        ImGui.EndDisabled();
    }

    private void DrawMenu(float label)
    {
        Heading("Main menu");
        if (_template.Is2003) ImGui.Checkbox(_template.SkillWorks ? "Only Items and Skills###short" : "Only Items###short", ref _template.ShortMenu);
        string items = _template.ItemsCalled;
        Called("Items", ref items, label);
        if (items != _template.ItemsCalled) _template.ItemsCalled = items;
        ImGui.BeginDisabled(_template.ShortMenu && !_template.SkillWorks);
        Called("Skills", ref _template.SkillsCalled, label);
        ImGui.EndDisabled();
        if (!_template.Is2003) Called("Equipment", ref _template.EquipmentCalled, label);
        FormLabel("Save in the main menu", label);
        ImGui.SetNextItemWidth(Fill);
        ImGui.BeginDisabled(_template.ShortMenu);
        int saving = (int)(_template.ShortMenu ? MenuSaving.Never : _template.Saving);
        if (Dropdown("##saving", ref saving, Saves)) _template.Saving = (MenuSaving)saving;
        ImGui.EndDisabled();
        if (!_template.Is2003) Tip("RPG Maker 2000 always has Save in the main menu. If it never works there, it's left without a name.");
        ImGui.BeginDisabled(!_template.Bedroom.On);
        ImGui.Checkbox("A diary in the bedroom opens the save menu", ref _template.Diary);
        ImGui.EndDisabled();
    }

    private static void Called(string entry, ref string name, float label)
    {
        FormLabel(entry, label);
        ImGui.SetNextItemWidth(Fill);
        Input(Id("##called_", entry), ref name);
        Tip("The name in the main menu.", disabled: true);
    }

    private void DrawNights(float label)
    {
        Heading("Every night");
        ImGui.BeginDisabled(!_template.Sleeps);
        ImGui.Checkbox("Count the nights slept", ref _template.CountsNights);
        FormLabel("Random numbers", label);
        if (Glyphs.Button("Add random number", Glyph.Add))
        {
            _template.Nightly.Add(new NightlyNumber());
            _added = true;
        }
        Tip("Variables that get a new random number every time the player falls asleep.", disabled: true);
        ImGui.EndDisabled();
        if (_template.Nightly.Count > 0) DrawNumbers();
    }

    private void DrawNumbers()
    {
        const string From = "1 to";
        float cross = ImGui.GetFrameHeight(), number = InnerGap * 3f + ImGui.CalcTextSize(From).X + ShortNumberWidth + cross;
        NightlyNumber? gone = null;
        ImGui.BeginDisabled(!_template.Sleeps);
        float height = Math.Min(_template.Nightly.Count, MostNumbers) * ImGui.GetFrameHeightWithSpacing() - ImGui.GetStyle().ItemSpacing.Y;
        ImGui.BeginChild("##numbers", new Vector2(0f, height), ImGuiChildFlags.None, ImGuiWindowFlags.NoBackground);
        foreach (var (i, random) in _template.Nightly.Index())
        {
            ImGui.PushID(i);
            ImGui.SetNextItemWidth(-number);
            if (_added && i == _template.Nightly.Count - 1)
            {
                ImGui.SetKeyboardFocusHere();
                _added = false;
            }
            InputHint("##name", "Variable name", ref random.Name);
            bool delete = DeleteOnItem();
            ImGui.SameLine(0, InnerGap);
            InlineLabel(Gray, From, InnerGap);
            ImGui.SetNextItemWidth(ShortNumberWidth);
            if (WholeNumber("##highest", ref random.Highest)) random.Highest = Math.Max(2, random.Highest);
            ImGui.SameLine(0, InnerGap);
            if (GlyphButton("×##delete", cross) || delete) gone = random;
            Tip("Delete");
            ImGui.PopID();
        }
        ImGui.EndChild();
        ImGui.EndDisabled();
        if (gone != null) _template.Nightly.Remove(gone);
    }

    private void DrawAdded()
    {
        Heading("What it adds");
        if (!BeginFacts("##added", ImGui.CalcTextSize("Common events").X)) return;
        foreach (var (what, names) in _template.Makes())
        {
            FactName(what);
            TextFitted(names.Length == 0 ? Words.None : string.Join(", ", names.Where(name => name.Length > 0)));
        }
        EndFacts();
    }

    private void DrawLost(Encoding encoding, float width)
    {
        string[] texts =
        [
            .. _template.Makes().SelectMany(made => made.Names), _template.ItemsCalled, _template.SkillsCalled, _template.Is2003 ? "" : _template.EquipmentCalled,
            _template.Introduction, _template.Instructions.On ? _template.InstructionsText : "",
        ];
        string[] lost = [.. texts.SelectMany(text => text.Split('\n')).Where(line => !Transcode.Fits(line, encoding))];
        if (lost.Length > 0) WrappedText(Yellow, Transcode.LostNote(lost, encoding), width);
    }

    private void Add(Game game)
    {
        if (work.ReadOnly || work.FullIndex is not { } index) return;
        var records = work.NewRecords(index);
        List<int> made = [];
        _template.Credits = _template.HasEnding ? Credits.Pictures(game, _credits) : [];
        try
        {
            work.Edits.Apart(game.Database, () => Credits.With(work, game, _credits, _template.Credits, () => made = game.ChangeMaps(files => _template.Make(game, files, records), work.Settings.SaveBackups)));
        }
        catch (Exception ex) when (LcfIO.Failed(ex))
        {
            work.Log.LogError($"Could not add the YNFG template: {ex.Message}");
            return;
        }
        var tree = game.Tree;
        work.Log.Log($"Added the YNFG template (maps {string.Join(", ", made.Select(id => id.ToString("0000")))}). New games now start on map {tree.StartMap:0000} at ({tree.StartX}, {tree.StartY}).");
        work.WarnOutside(records.Outside, "the YNFG template");
        work.SaveDatabase();
        work.GameChanged();
        work.Reindex(made);
    }
}
