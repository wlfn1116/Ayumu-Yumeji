using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab(Workspace workspace) : BoxedPage(workspace), ITab
{
    public string Title => "Effects";
    public bool Available => work.EffectsOn;

    private const float LeastPage = 71.5f, LeastList = 9f;
    internal static readonly string[] Abilities = ["(nothing)", "Kills NPCs", "Calls NPCs", "Scares NPCs away", "Stops NPCs", "Makes the player invisible", "Fits through gaps"];

    private (int Item, int With) _picked;
    private int _inView = -1;
    private float _listWidth, _label;
    private EffectSystem? _effectsOf;
    private List<Effect> _effects = [];
    private EffectDetails? _details;
    private (EffectSystem? System, (int Item, int With) Effect) _detailsOf;

    private PoFile? Terms => work.Translation?.Terms;

    private List<Effect> Effects
    {
        get
        {
            var system = work.EffectSystem;
            if (!ReferenceEquals(_effectsOf, system)) (_effectsOf, _effects) = (system, [.. system.Single, .. system.Combined]);
            return _effects;
        }
    }

    public override void ForgetGame()
    {
        base.ForgetGame();
        (_effectsOf, _effects, _details, _detailsOf) = (null, [], null, default);
        (_usesOf, _given, _reactions, _typed) = (default, [], [], (default, "", Sound.None));
    }

    public void Draw()
    {
        if (work.Game is not { } game)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        var db = game.Database;
        work.Edits.Watch(db);
        _form.Bind(game);
        TakeBack(db, work.Edits.Keys(Terms));
        DrawTop(game, db);
        if (Effects is { Count: > 0 } effects) DrawEffects(game, db, effects);
        work.Edits.Settle(db);
    }

    private void DrawTop(Game game, Database db)
    {
        ImGui.BeginDisabled(work.ReadOnly);
        if (Glyphs.Button("New effect...", Glyph.Add)) AskNew();
        ImGui.EndDisabled();
        Tip(work.ReadOnly ? DatabaseEdits.ReadOnly : "Makes a Switch item that changes the actor's graphic when used, and changes it back when used again.", disabled: true);
        ImGui.SameLine();
        int count = work.EffectSystem.Single.Count, combined = work.EffectSystem.Combined.Count;
        InlineLabel(Gray, count == 0 ? "No effects found." : Words.Counted(count, "effect") + (combined == 0 ? "" : $", {combined} combined"));
        Tip("Effects are the Switch items whose common event equips something and unequips it again, or changes an actor's graphic. Combined ones are what two effects turn into together.");
        float room = ImGui.GetContentRegionAvail().X;
        bool names = room >= DatabaseEdits.Width(terms: Terms);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, room - DatabaseEdits.Width(names, Terms)));
        TakeBack(db, work.Edits.Buttons(db, names, Terms));
        DrawNew(game);
    }

    private void TakeBack(Database db, int way)
    {
        var before = Effects;
        if (work.Edits.TakeBack(db, way) is not { Count: > 0 } changed) return;
        bool Changed(DbSection section, int id) => changed.Contains((section, id));
        var found = Effects.FindAll(effect =>
            effect.With == null && effect.Items.Any(id => Changed(DbSections.Items, id)) || effect.EquippedBy.All(id => Changed(DbSections.CommonEvents, id)) || !before.Exists(effect.LooksLike));
        if (found.Count > 0 && !found.Exists(effect => effect.Key == _picked)) _picked = found.MaxBy(effect => effect.EquippedBy.Count())!.Key;
    }

    private void DrawEffects(Game game, Database db, List<Effect> effects)
    {
        int shown = Math.Max(0, effects.FindIndex(effect => effect.Key == _picked));
        _picked = effects[shown].Key;
        float avail = ImGui.GetContentRegionAvail().X, least = Em(LeastList);
        if (_listWidth <= 0f) _listWidth = Math.Clamp(avail * 0.15f, Em(12f), Em(17f));
        var width = PaneSize.Of(_listWidth, least, avail - Em(20f));
        ImGui.BeginChild("##effect_list", new Vector2(width.Shown, 0f));
        DrawList(game, effects, shown);
        ImGui.EndChild();
        ImGui.SameLine();
        if (Splitter("##effect_split", new Vector2(6f, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true) is var moved and not 0f) _listWidth = width.Moved(moved);
        ImGui.SameLine();
        ImGui.BeginChild("##effect_detail", Vector2.Zero, ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar);
        var effect = effects[shown];
        if (_detailsOf.Effect != effect.Key) _playing = default;
        if (_details == null || _detailsOf != (_effectsOf, effect.Key)) (_details, _detailsOf) = (new EffectDetails(work.EffectSystem, effect), (_effectsOf, effect.Key));
        ImGui.PushID(effect.Key.GetHashCode());
        DrawEffect(game, db, effect, _details);
        ImGui.PopID();
        _graphics.Draw(game, work);
        TakePlaces(game, effect);
        ImGui.EndChild();
    }

    private void DrawList(Game game, List<Effect> effects, int shown)
    {
        var names = work.Records(DbSections.Items);
        float tall = MathF.Round(Em(2.2f)), row = tall + ImGui.GetStyle().ItemSpacing.Y;
        if (_inView != shown)
        {
            Vector2 at = ImGui.GetCursorScreenPos() + new Vector2(0f, shown * row);
            GridCursor.ScrollTo(at, at + new Vector2(0f, tall));
            _inView = shown;
        }
        foreach (int i in VisibleRows(effects.Count, row))
        {
            var effect = effects[i];
            ImGui.PushID(i);
            Vector2 at = ImGui.GetCursorScreenPos();
            float left = ImGui.GetCursorPosX();
            if (ImGui.Selectable("##effect", i == shown, ImGuiSelectableFlags.None, new Vector2(0f, tall))) _picked = effect.Key;
            if (work.Previews.Get(game, CharacterFolder, effect.Look.Graphic, keyed: true) is { } sheet)
                GameArt.Fit(ImGui.GetWindowDrawList(), GameArt.Frame(sheet, GraphicKind.Character, effect.Look.Place), at, new Vector2(tall));
            ImGui.SameLine(left + tall + InnerGap);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + MathF.Floor((tall - ImGui.GetTextLineHeight()) * 0.5f));
            var (item, with) = effect.Key;
            TextFitted(with == 0 ? names.Line(item) : $"{names.Name(item)} + {names.Name(with)}");
            ImGui.PopID();
        }
    }

    private void DrawEffect(Game game, Database db, Effect effect, EffectDetails details)
    {
        FindUses(db, effect, details);
        bool combined = effect.With != null;
        _page = combined ? "Combined effects" : Title;
        ReadOnlySpan<float> panels = combined ? [1f, 2.25f] : [1f, 1f, 1.25f];
        BeginPage(LeastPage, panels);
        Panel([1f], [1f, 0f, 0f, 0f], 9f);
        _label = LabelWidth("Walking speed", "Transparency", combined ? "Common event" : work.Translation is { } language ? In(language, "Description") : "Description");
        Box("Preview", 0, 0);
        DrawPreview(game, db, effect.Look, details);
        EndBox();
        Box("Effect", 0, 1);
        if (combined) DrawBoth(effect);
        else DrawFacts(effect, details);
        EndBox();
        Box("Graphic and speed", 0, 2);
        DrawLook(game, effect, details);
        EndBox();
        if (combined) DrawCombined(db, details);
        else DrawParts(game, db, details);
        EndPage();
    }

    private void DrawCombined(Database db, EffectDetails details)
    {
        Box("Equipping", 0, 3);
        DrawChange("on", details, details.Equipping);
        EndBox();

        Panel([1f], [2f, 1f], 9f);
        Box("Event commands", 0, 0);
        DrawCommands(db, details);
        EndBox();
        Box("Events that react to it", 0, 1);
        if (_reactions.Count == 0) ColoredText(Gray, Words.None);
        else DrawPlaces(_reactions);
        EndBox();
    }

    private void DrawParts(Game game, Database db, EffectDetails details)
    {
        Box("Picture over the player", 0, 3);
        DrawLight(game, details);
        EndBox();

        Panel([1f], [0f, 0f, 0f, 1f]);
        _label = LabelWidth(WhenUnequipped, "Common event", "Attack graphic", "Toggle switch", "Repeat every");
        Box("Equipping", 0, 0);
        DrawChange("on", details, details.Equipping);
        EndBox();
        Box("Unequipping", 0, 1);
        DrawChange("off", details, details.Unequipping);
        EndBox();
        Box("Action key", 0, 2);
        DrawAction(game, details);
        EndBox();
        Box("Events that react to it", 0, 3);
        NewPlace("New reaction...", "Changes what an event does while this effect is equipped: it can run away, open, change its graphic, and more.", ReactionField, details.Equipped > 0);
        DrawPlaces(_reactions);
        EndBox();

        Panel([1f, 1f], [0f, 3f, 2f], 10f);
        Box("While equipped", 0, 0, columns: 2);
        DrawPassive(game, details);
        EndBox();
        Box("Event commands", 0, 1, columns: 2);
        DrawCommands(db, details);
        EndBox();
        Box("Given in", 0, 2);
        NewPlace("New event...", "Makes an event that gives the player this effect.", GivenField, enabled: true);
        DrawPlaces(_given);
        EndBox();
        Box("Maps where it can't be used", 1, 2);
        DrawForbidden(game, details);
        EndBox();
    }
}
