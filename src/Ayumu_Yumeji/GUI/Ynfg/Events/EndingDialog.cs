using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class EndingDialog : EventDialog
{
    private const uint GraphicField = 1, LookField = 2, FaceField = 3;
    private const int CreditsLines = 6;
    private static readonly string[] Befores = ["It isn't there", "The player shakes their head"];
    private static readonly string[] Starts = ["When the player presses the action key", "When the player touches it", "As soon as it's possible"];
    private static readonly int[] Triggers = [EventPage.ActionButton, EventPage.PlayerTouch, EventPage.Autorun];
    private static readonly string[] Scenes = ["Empty", "The player walks through a door", "The player climbs up and jumps"];
    private static readonly string[] Afters = ["Back to the title screen", "Wake the player up", "The game goes on in another place", "The game goes on here"];

    private readonly MapEvent? _ev;
    private readonly Ending _ending;
    private readonly List<NeedField> _needs = [];
    private readonly GraphicPicker _graphics = new();
    private EventPage? _page;
    private string _credits = "";
    private List<CreditsPicture> _pictures = [];

    public EndingDialog(Workspace workspace, Map map, int x, int y) : this(workspace, map, x, y, null) { }

    public EndingDialog(Workspace workspace, Map map, MapEvent ev, EventPage page) : this(workspace, map, ev.X, ev.Y, ev) => _page = page;

    private EndingDialog(Workspace workspace, Map map, int x, int y, MapEvent? ev) : base(workspace, map)
    {
        _ev = ev;
        _ending = new Ending(map, x, y, ev) { To = (map.Id, x, y), Wakes = DreamEvents.WakingUp(workspace.Game!.Database) };
        Making = $"the ending on map {map.Id:0000}";
        AddNeed();
    }

    protected override float Widest => Em(38f);

    public override string Title => _ev == null ? "New ending" : "Make the event an ending";

    public override string Making { get; }

    public override (int Page, int Line)? Opens => _ending.Written;

    private void AddNeed() => _needs.Add(new NeedField(work, needed: true, every: _needs.Count == 0));

    protected override void Make(NewRecords draft)
    {
        _ending.Needs = [.. _needs.Select(need => need.Of(draft)).OfType<Test>()];
        _ending.Credits = _pictures = Credits.Pictures(work.Game!, _credits);
        _ending.Make(draft);
    }

    public override void Apply(EventPlan plan) => Credits.With(work, work.Game!, _credits, _pictures, plan.Apply);

    protected override string? Fields(Game game)
    {
        _label = LabelWidth("Name", "Page", "What it needs", "Graphic", "Until then", "Message", "Starts", "Scene", "Text", "Music", "Then", "New graphic");
        Row("Name");
        if (DialogOpening) ImGui.SetKeyboardFocusHere();
        Input("##name", ref _ending.Name);
        StoredNote("name", _ending.Name, game.Encoding, Field, _label);
        if (_ev != null && _page != null)
        {
            PageRow(_ev, ref _page);
            _ending.Page = _page;
        }
        DrawNeeds();
        if (_ev == null) DrawNew(game);
        Row("Starts");
        int start = Array.IndexOf(Triggers, _ending.Trigger);
        if (Dropdown("##starts", ref start, Starts)) _ending.Trigger = Triggers[start];
        Row("Scene");
        Dropdown("##scene", ref _ending.Scene, Scenes);
        Tip("After OK, the Editor opens the event at the line where your own scene goes.");
        GroupTitle("Credits");
        DrawCredits();
        GroupTitle("After the ending");
        DrawAfter(game);
        _graphics.Draw(game, work);
        return _needs.TrueForAll(need => need.Ready) ? _ending.Problem : "Pick what it needs.";
    }

    private void DrawNeeds()
    {
        float cross = ImGui.GetFrameHeight();
        bool another = false;
        NeedField? gone = null;
        foreach (var (i, need) in _needs.Index())
        {
            ImGui.PushID(i);
            FormLabel(i == 0 ? "What it needs" : "and", _label);
            need.Draw("##need", Beside(cross));
            ImGui.SameLine(0, InnerGap);
            if (i > 0)
            {
                if (GlyphButton("×##delete", cross)) gone = need;
                Tip("Delete");
            }
            else another = Glyphs.Button("Add condition", Glyph.Add);
            ImGui.PopID();
        }
        if (gone != null) _needs.Remove(gone);
        if (another) AddNeed();
    }

    private void DrawNew(Game game)
    {
        FormLabel("Graphic", _label);
        _graphics.Field(game, work, GraphicField, "Graphic", GraphicKind.Character, ref _ending.Graphic, ref _ending.Place);
        Row("Until then");
        int before = _ending.Hidden ? 0 : 1;
        if (Dropdown("##before", ref before, Befores)) _ending.Hidden = before == 0;
        ImGui.BeginDisabled(_ending.Hidden);
        FormLabel("Message", _label);
        InputLines("##refusal", ref _ending.Refusal, new Vector2(Field, LinesTall(2)));
        ImGui.EndDisabled();
        if (!_ending.Hidden) StoredNote("message", _ending.Refusal, game.Encoding, Field, _label);
    }

    private void DrawCredits()
    {
        float height = LinesTall(CreditsLines), screen = MathF.Round(height * 4f / 3f);
        FormLabel("Text", _label);
        InputLines("##credits", ref _credits, new Vector2(Beside(screen), height));
        ImGui.SameLine(0, InnerGap);
        Credits.Preview(_credits, new Vector2(screen, height));
        Tip("The text rolls over a black screen. It's saved as a picture in the Picture folder.");
        FormLabel("Music", _label);
        _form.Sound("music", ref _ending.Music, Field, music: true);
        Tip("With (OFF), the music that's playing goes on.");
    }

    private void DrawAfter(Game game)
    {
        float kind = ComboWidth(Afters);
        Row("Then", kind);
        Dropdown("##after", ref _ending.After, Afters);
        ImGui.SameLine(0, InnerGap);
        float rest = Beside(kind);
        if (_ending.After == AfterEnding.WakeUp)
        {
            ImGui.SetNextItemWidth(rest);
            CommonEvent("##wakes", ref _ending.Wakes);
            Tip("The common event that wakes the player up.");
        }
        else
        {
            ImGui.BeginDisabled(_ending.After != AfterEnding.Transfer);
            Place(game, ref _ending.To, rest);
            ImGui.EndDisabled();
        }
        ImGui.BeginDisabled(_ending.After == AfterEnding.Title);
        DrawNewLook(game);
        if (work.EffectsOn)
        {
            FormLabel("", _label);
            ImGui.Checkbox("The player loses every effect", ref _ending.LosesEffects);
        }
        ImGui.EndDisabled();
    }

    private void DrawNewLook(Game game)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, Vector2.Zero);
        if (ImGui.BeginTable("##new_look", 2))
        {
            ImGui.TableSetupColumn("##graphic", ImGuiTableColumnFlags.WidthFixed, _label + Field * 0.5f);
            ImGui.TableSetupColumn("##face", ImGuiTableColumnFlags.WidthFixed, Field * 0.5f);
            ImGui.TableNextColumn();
            FormLabel("New graphic", _label);
            _graphics.Field(game, work, LookField, "New graphic", GraphicKind.Character, ref _ending.Look, ref _ending.LookPlace);
            ImGui.TableNextColumn();
            FormLabel("New face", _label);
            _graphics.Field(game, work, FaceField, "New face", GraphicKind.Face, ref _ending.Face, ref _ending.FacePlace);
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }
}
