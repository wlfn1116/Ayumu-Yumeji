using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab
{
    private const uint GraphicField = 1, FaceField = 2, LightField = 3, FirstLook = 4;
    private const string CharacterFolder = "CharSet", PictureFolder = "Picture";
    private const string NoSwitch = "Needs a switch that is ON while the effect is equipped. This effect doesn't have one.";
    private static readonly string[] Speeds = ["Doesn't change", .. EventPage.SpeedNames];
    private static readonly EffectLight NewLight = new("", Number: 20, Transparency: 50);

    private (int Animation, double From) _playing;

    private void DrawPreview(Game game, Database db, Effect effect, EffectDetails details)
    {
        Vector2 size = new(Inner, Rest(Em(6f))), at = GameArt.Box("##preview", size), middle = Snap(at + size * 0.5f);
        float zoom = PixelFit(size, new Vector2(128f, 88f), PixelZoom(3f));
        var dl = ImGui.GetWindowDrawList();
        GameArt.ClipInside(dl, at, size);
        if (work.Previews.Get(game, CharacterFolder, effect.Look.Graphic, keyed: true) is { } sheet)
        {
            var cut = GameArt.Frame(sheet, GraphicKind.Character, effect.Look.Place, ImGui.GetTime());
            GameArt.Draw(dl, cut, Snap(middle - cut.Size * zoom * 0.5f), zoom);
        }
        if (details.Light is { } light && work.Previews.Get(game, PictureFolder, light.Picture, keyed: true) is { } picture)
        {
            Vector2 half = new Vector2(picture.Width, picture.Height) * zoom * 0.5f;
            dl.AddImage(picture.Ref, middle - half, middle + half, Vector2.Zero, Vector2.One, Rgba(255, 255, 255, 255 - light.Transparency * 255 / 100));
        }
        if (_playing.Animation > 0 && !DrawAnimation(game, db, _playing.Animation, ImGui.GetTime() - _playing.From, middle, zoom)) _playing = default;
        dl.PopClipRect();
    }

    private void DrawFacts(Database db, Effect effect)
    {
        var def = LcfSchema.Struct("Item");
        var items = db.Table(DbSections.Items);
        if (!items.TryGetValue(effect.Items[0], out var record)) return;
        var item = _form.On(def, record);
        _form.Touched = false;
        FormLabel("Name", _label);
        item.TextBox("name");
        FormLabel("Description", _label);
        item.TextBox("description");
        if (_form.Touched)
        {
            foreach (int twin in effect.Items[1..])
                if (items.TryGetValue(twin, out var other))
                    foreach (string key in (ReadOnlySpan<string>)["name", "description"]) _form.Set(def, other, key, item.Str(key));
            db.Touch(DbSections.Items);
        }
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
        FormLabel("Face", _label);
        var (face, faceAt) = details.Face;
        ImGui.BeginDisabled(details.Equipping == null && face.Length == 0);
        if (_graphics.Field(game, work, FaceField, "Face", GraphicKind.Face, ref face, ref faceAt)) details.Face = (face, faceAt);
        ImGui.EndDisabled();
        foreach (var (row, look) in details.Looks.Index())
        {
            FormLabel(row == 0 ? "Graphic" : "", _label);
            var (graphic, place) = (look.Graphic, look.Place);
            if (_graphics.Field(game, work, FirstLook + (uint)row, "Graphic", GraphicKind.Character, ref graphic, ref place)) details.SetLook(look, graphic, place);
        }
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
        void Set(Func<EffectLight, EffectLight?> change) => Change($"the picture of {game.Database.ItemName(_picked)}", records => details.SetLight(records, change(details.Light ?? NewLight)));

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
        if (SliderBox("##transparency", ref transparency, 0, 100, Inner - TextWidth("%") - InnerGap)) Set(now => now with { Transparency = Math.Clamp(transparency, 0, 100) });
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
