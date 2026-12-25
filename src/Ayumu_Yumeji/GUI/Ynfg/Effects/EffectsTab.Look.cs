using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab
{
    private const uint GraphicField = 1, FaceField = 2, LightField = 3, AttackField = 4, FirstLook = 5;
    private const string CharacterFolder = "CharSet", PictureFolder = "Picture";
    private const string NoSwitch = "Needs a switch that is ON while the effect is equipped. This effect doesn't have one.";
    private const string Unchanged = "Doesn't change";
    private static readonly string[] Speeds = [Unchanged, .. EventPage.SpeedNames];
    private static readonly EffectLight NewLight = new("", Number: 20, Transparency: 50);
    private static readonly Vector2 AroundAnimation = new(96f, 96f), AroundLight = new(160f, 120f);
    private const float BetweenWays = 8f;
    private const int Ways = 4;
    private static readonly int[] WaysAcross = [Ways, 2, 1];

    private const double AttackStep = 0.1;

    private (int Animation, bool Attack, double From) _playing;

    private void DrawPreview(Game game, Database db, EffectLook look, EffectDetails details)
    {
        Vector2 size = new(Inner, Rest(Em(6f))), at = GameArt.Box("##preview", size), middle = Snap(at + size * 0.5f);
        var dl = ImGui.GetWindowDrawList();
        GameArt.ClipInside(dl, at, size);
        var (graphic, place, light) = (look.Graphic, look.Place, details.Light);
        if (_playing.Attack)
        {
            int step = (int)((ImGui.GetTime() - _playing.From) / AttackStep);
            if (step < details.Attack.Steps) (graphic, place) = (details.Attack.Graphic, details.Attack.Place + step);
            else _playing = default;
        }
        var sheet = work.Previews.Get(game, CharacterFolder, graphic, keyed: true);
        if (light != null || _playing.Animation > 0) DrawOver(game, db, sheet, place, light, middle, PixelFit(size, light == null ? AroundAnimation : AroundLight, float.MaxValue));
        else if (sheet != null) DrawWays(sheet, place, size, middle);
        dl.PopClipRect();
    }

    private void DrawOver(Game game, Database db, Texture? sheet, int place, EffectLight? light, Vector2 middle, float zoom)
    {
        var dl = ImGui.GetWindowDrawList();
        if (sheet != null)
        {
            var cut = GameArt.Frame(sheet, GraphicKind.Character, place, ImGui.GetTime());
            GameArt.Draw(dl, cut, Snap(middle - cut.Size * zoom * 0.5f), zoom);
        }
        if (light != null && work.Previews.Get(game, PictureFolder, light.Picture, keyed: true) is { } picture)
        {
            Vector2 half = new Vector2(picture.Width, picture.Height) * zoom * 0.5f;
            dl.AddImage(picture.Ref, middle - half, middle + half, Vector2.Zero, Vector2.One, Rgba(255, 255, 255, 255 - light.Transparency * 255 / 100));
        }
        if (_playing.Animation > 0 && !DrawAnimation(game, db, _playing.Animation, ImGui.GetTime() - _playing.From, middle, zoom)) _playing = default;
    }

    private static void DrawWays(Texture sheet, int place, Vector2 size, Vector2 middle)
    {
        Vector2 between = new(BetweenWays), cell = GameArt.Frame(sheet, GraphicKind.Character).Size + between, room = size - new Vector2(Em(0.5f));
        Vector2 Whole(int across) => cell * new Vector2(across, Ways / across) - between;
        float Zoom(int across) => PixelFit(room, Whole(across), float.MaxValue);
        int columns = WaysAcross.MaxBy(Zoom);
        float zoom = Zoom(columns);
        Vector2 from = middle - Whole(columns) * zoom * 0.5f;
        for (int way = 0; way < Ways; way++)
            GameArt.Draw(ImGui.GetWindowDrawList(), GameArt.Frame(sheet, GraphicKind.Character, place, ImGui.GetTime(), way: way),
                         Snap(from + cell * new Vector2(way % columns, way / columns) * zoom), zoom);
    }

    private static string In(Translation language, string label) => $"{label} ({language.Code})";

    private void DrawText(EffectDetails details, string key, string label)
    {
        string text = details.Text(key);
        FormLabel(label, _label);
        ImGui.SetNextItemWidth(Fill);
        bool typed = Input(Id("##", key), ref text) && details.SetText(key, text, Terms);
        if (work.Translation is not { Terms: { } terms } language) return;
        var term = details.Term(key, terms);
        string translated = term?.Text ?? "";
        bool changed = term is { Fuzzy: true };
        FormLabel(In(language, label), _label);
        ImGui.BeginDisabled(text.Length == 0);
        if (changed) ImGui.PushStyleColor(ImGuiCol.Text, Yellow);
        ImGui.SetNextItemWidth(Fill);
        if (Input(Id("##translated_", key), ref translated))
        {
            details.SetTerm(key, translated, terms);
            typed = true;
        }
        if (changed) ImGui.PopStyleColor();
        ImGui.EndDisabled();
        if (changed) Tip("The original changed since this was translated.");
        if (typed) work.TranslationEdits.Edited(language, terms);
    }

    private void DrawBoth(Effect effect)
    {
        var names = work.Records(DbSections.Items);
        var (item, with) = effect.Key;
        FormLabel("Effects", _label);
        EffectLink("##first", item);
        FormLabel("", _label);
        EffectLink("##second", with);

        void EffectLink(string id, int of)
        {
            if (TextRow(id, names.Line(of))) _picked = (of, 0);
            Tip("Click to show it.");
        }
    }

    private void DrawFacts(Database db, Effect effect, EffectDetails details)
    {
        ImGui.BeginDisabled(work.ReadOnly);
        DrawText(details, "name", "Name");
        DrawText(details, "description", "Description");
        ImGui.EndDisabled();
        FormLabel(effect.Items.Length > 1 ? "Items" : "Item", _label);
        RecordLink(DbSections.Items, effect.Items[0], string.Join(", ", effect.Items.Select(id => id.ToString("0000"))));
        FormLabel("Switch", _label);
        RecordLink(DbSections.Switches, effect.Switch, work.Label(effect.Switch, db.SwitchName(effect.Switch)));
    }

    private void RecordLink(DbSection section, int id, string text)
    {
        if (TextRow(Id("##", section.Key), text)) work.OpenRecord(section, id);
        Tip("Click to open it on the Database tab.");
    }

    private void DrawLook(Game game, Effect effect, EffectDetails details)
    {
        var (face, faceAt) = details.Face;
        ImGui.BeginDisabled(work.ReadOnly);
        ImGui.BeginDisabled(details.Equipping == null && face.Length == 0);
        FormLabel("Face", _label);
        if (_graphics.Field(game, work, FaceField, "Face", GraphicKind.Face, ref face, ref faceAt)) details.Face = (face, faceAt);
        ImGui.EndDisabled();
        foreach (var (row, look) in details.Looks.Index())
        {
            FormLabel(row == 0 ? "Graphic" : "", _label);
            var (graphic, place) = (look.Graphic, look.Place);
            if (_graphics.Field(game, work, FirstLook + (uint)row, "Graphic", GraphicKind.Character, ref graphic, ref place)) details.SetLook(look, graphic, place);
        }
        ImGui.EndDisabled();
        if (effect.Look.CommonEvent is var changedIn && changedIn != effect.CommonEvent)
        {
            FormLabel("Changed in", _label);
            RecordLink(DbSections.CommonEvents, changedIn, work.Label(changedIn, game.Database.CommonEventName(changedIn)));
        }
        ImGui.BeginDisabled(details.Equipping == null || work.ReadOnly);
        FormLabel("Walking speed", _label);
        int speed = details.Speed;
        ImGui.SetNextItemWidth(Fill);
        if (Dropdown("##speed", ref speed, Speeds)) details.Speed = speed;
        ImGui.EndDisabled();
    }

    private void DrawLight(Game game, EffectDetails details)
    {
        var light = details.Light ?? NewLight;
        void Set(Func<EffectLight, EffectLight?> change) => Change($"the picture of {game.Database.ItemName(_picked.Item)}", records => details.SetLight(records, change(details.Light ?? NewLight)));

        ImGui.BeginGroup();
        ImGui.BeginDisabled(details.Equipped == 0 || work.ReadOnly || work.FullIndex == null);
        FormLabel("Picture", _label);
        if (ImGui.Button("Set...")) _graphics.Ask(LightField, "Picture over the player", PictureFolder, light.Picture, 0, GraphicKind.Whole, keyed: true);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        TextFitted(Gray, light.Picture.Length == 0 ? Words.None : light.Picture);
        if (_graphics.Took(LightField, out string picked, out _) && picked != light.Picture) Set(now => picked.Length == 0 ? null : now with { Picture = picked });
        ImGui.BeginDisabled(light.Picture.Length == 0);
        FormLabel("Number", _label);
        int number = light.Number, transparency = light.Transparency;
        ImGui.SetNextItemWidth(NumberWidth);
        NumberInput("##number", ref number, game.Runtime.Note(Measure.Picture, number));
        if (TypedIn(out bool left)) work.Edits.WhenLeft(game.Database, left, _ => Set(now => now with { Number = Math.Max(1, number) }));
        FormLabel("Transparency", _label);
        if (SliderBox("##transparency", ref transparency, 0, 100, Inner - TextWidth("%") - InnerGap) && Math.Clamp(transparency, 0, 100) is var shown && shown != light.Transparency)
            Set(now => now with { Transparency = shown });
        Unit("%");
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        ImGui.EndGroup();
        NeedsSwitch(details);
    }

    private static void NeedsSwitch(EffectDetails details)
    {
        if (details.Equipped == 0) Tip(NoSwitch, disabled: true);
    }
}
