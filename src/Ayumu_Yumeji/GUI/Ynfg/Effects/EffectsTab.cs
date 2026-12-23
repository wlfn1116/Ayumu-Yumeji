using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab(Workspace workspace) : BoxedPage(workspace), ITab
{
    public string Title => "Effects";
    public bool Available => work.EffectsOn;

    private const float LeastPage = 70f, LeastList = 9f;

    private int _picked, _inView = -1;
    private float _listWidth, _label;
    private EffectDetails? _details;
    private (int Database, int Item) _detailsOf;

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
        TakeBack(db, work.Edits.Keys());
        DrawTop(game, db);
        if (work.EffectSystem.Effects is { Count: > 0 } effects) DrawEffects(game, db, effects);
        work.Edits.Settle(db);
    }

    private void DrawTop(Game game, Database db)
    {
        ImGui.BeginDisabled(work.ReadOnly);
        if (Glyphs.Button("New effect...", Glyph.Add)) AskNew();
        ImGui.EndDisabled();
        Tip(work.ReadOnly ? DatabaseEdits.ReadOnly : "Makes a Switch item that changes the actor's graphic when used, and changes it back when used again.", disabled: true);
        ImGui.SameLine();
        int count = work.EffectSystem.Effects.Count;
        InlineLabel(Gray, count == 0 ? "No effects found." : Words.Counted(count, "effect"));
        Tip("Effects are the Switch items whose common event equips something and unequips it again, or changes an actor's graphic.");
        float room = ImGui.GetContentRegionAvail().X;
        bool names = room >= DatabaseEdits.Width();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, room - DatabaseEdits.Width(names)));
        TakeBack(db, work.Edits.Buttons(db, names));
        DrawNew(game);
    }

    private void TakeBack(Database db, int way)
    {
        if (work.Edits.TakeBack(db, way) is not var (section, id)) return;
        var changed = work.EffectSystem.Effects.Find(effect => section == DbSections.Items ? effect.Items.Contains(id) : section == DbSections.CommonEvents && effect.CommonEvent == id);
        if (changed != null) _picked = changed.Items[0];
    }

    private void DrawEffects(Game game, Database db, List<Effect> effects)
    {
        int shown = Math.Max(0, effects.FindIndex(effect => effect.Items[0] == _picked));
        _picked = effects[shown].Items[0];
        float avail = ImGui.GetContentRegionAvail().X, least = Em(LeastList);
        if (_listWidth <= 0f) _listWidth = Math.Clamp(avail * 0.15f, Em(12f), Em(17f));
        _listWidth = Math.Clamp(_listWidth, least, MathF.Max(least, avail - Em(20f)));
        ImGui.BeginChild("##effect_list", new Vector2(_listWidth, 0f));
        DrawList(game, effects, shown);
        ImGui.EndChild();
        ImGui.SameLine();
        _listWidth += Splitter("##effect_split", new Vector2(6f, ImGui.GetContentRegionAvail().Y), sideBySide: true, wholeLine: true);
        ImGui.SameLine();
        ImGui.BeginChild("##effect_detail", Vector2.Zero, ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar);
        var effect = effects[shown];
        if (_details == null || _detailsOf != (db.Version, effect.Items[0])) (_details, _detailsOf) = (new EffectDetails(work.EffectSystem, effect), (db.Version, effect.Items[0]));
        ImGui.PushID(effect.Items[0]);
        DrawEffect(game, db, effect, _details);
        ImGui.PopID();
        _graphics.Draw(game, work);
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
            int item = effect.Items[0];
            ImGui.PushID(item);
            Vector2 at = ImGui.GetCursorScreenPos();
            float left = ImGui.GetCursorPosX();
            if (ImGui.Selectable("##effect", i == shown, ImGuiSelectableFlags.None, new Vector2(0f, tall))) _picked = item;
            if (work.Previews.Get(game, CharacterFolder, effect.Look.Graphic, keyed: true) is { } sheet)
                GameArt.Fit(ImGui.GetWindowDrawList(), GameArt.Frame(sheet, GraphicKind.Character, effect.Look.Place), at, new Vector2(tall));
            ImGui.SameLine(left + tall + InnerGap);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + MathF.Floor((tall - ImGui.GetTextLineHeight()) * 0.5f));
            TextFitted(names.Line(item));
            ImGui.PopID();
        }
    }

    private void DrawEffect(Game game, Database db, Effect effect, EffectDetails details)
    {
        _page = Title;
        BeginPage(LeastPage, 1f, 1f, 1.25f);

        Panel([1f], [1f, 0f, 0f, 0f], 9f);
        _label = LabelWidth("Walking speed", "Transparency", "Description", "Number");
        Box("Preview", 0, 0);
        DrawPreview(game, db, effect, details);
        EndBox();
        Box("Effect", 0, 1);
        DrawFacts(db, effect);
        EndBox();
        Box("Graphic and speed", 0, 2);
        DrawLook(game, effect, details);
        EndBox();
        Box("Picture over the player", 0, 3);
        DrawLight(game, details);
        EndBox();

        Panel([1f], [0f, 0f, 0f, 0f, 1f], 7f);
        _label = LabelWidth("Common event", "Toggle switch", "Repeat every", "Animation");
        Box("Equipping", 0, 0);
        DrawPart("on", details, details.Equipping);
        EndBox();
        Box("Unequipping", 0, 1);
        DrawOff(details);
        EndBox();
        Box("Action key", 0, 2);
        DrawAction(db, details);
        EndBox();
        Box("While equipped", 0, 3);
        DrawPassive(details);
        EndBox();
        Box("Maps where it can't be used", 0, 4);
        DrawForbidden(game, details);
        EndBox();

        Panel([1f], [2f, 1f, 1f], 9f);
        Box("Event commands", 0, 0);
        DrawCommands(db, details);
        EndBox();
        DrawUses(game, effect, details);
        EndPage();
    }
}
