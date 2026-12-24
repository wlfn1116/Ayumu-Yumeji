using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab
{
    private static readonly string[] Orders = ["Random", "Random, never twice in a row", "In order"];

    private ((EffectSystem?, (int, int)) Of, string Part, Sound Sound) _typed = (default, "", Sound.None);

    private Sound Typed(string key, Sound held) => held.Plays ? held : (_typed.Of, _typed.Part) == (_detailsOf, key) ? _typed.Sound : Sound.None;

    private bool SoundRow(string label, string key, Sound held, out Sound sound)
    {
        FormLabel(label, _label);
        sound = Typed(key, held);
        if (!_form.Sound(key, ref sound, Inner)) return false;
        _typed = (_detailsOf, key, sound);
        return true;
    }

    private void SoundRows(string key, EffectPart? part)
    {
        var set = part?.Sounds ?? SoundSet.None;
        if (!set.Several) set = new(set.Order, set.Sounds[0] with { Sound = Typed(key, set.Sounds[0].Sound) });
        if (!SoundRows(key, ref set, _label, ready: work.FullIndex != null) || part == null) return;
        _typed = (_detailsOf, key, set.Sounds[0].Sound);
        if (part.NeedsVariable(set)) Change(Doing, records => part.SetSounds(set, records));
        else part.SetSounds(set);
    }

    private bool SoundRows(string key, ref SoundSet set, float label, float width = 0f, bool several = true, bool ready = true)
    {
        float square = ImGui.GetFrameHeight();
        float Room() => width > 0f ? width : Inner;
        var (order, sounds) = set;
        SoundSet? to = null;
        for (int i = 0; i < sounds.Length; i++)
        {
            ImGui.PushID(i);
            ImGui.BeginDisabled(i > 0 && !several);
            FormLabel(i == 0 ? "Sound" : order == SoundOrder.InOrder ? "then" : "or", label);
            var sound = sounds[i].Sound;
            if (_form.Sound(key, ref sound, Room() - square - InnerGap)) to = new(order, [.. sounds[..i], sounds[i] with { Sound = sound }, .. sounds[(i + 1)..]]);
            ImGui.SameLine(0, InnerGap);
            if (i > 0)
            {
                if (GlyphButton("×##delete", square)) to = new(order, [.. sounds[..i], .. sounds[(i + 1)..]]);
                Tip("Delete");
            }
            ImGui.EndDisabled();
            ImGui.PopID();
            if (i > 0) continue;
            ImGui.BeginDisabled(!several || !ready);
            if (Glyphs.Square("+##add_sound", Glyph.Add, "Add another sound", square)) to = new(order, [.. sounds, PlayedSound.None]);
            ImGui.EndDisabled();
        }
        if (sounds.Length > 1)
        {
            ImGui.BeginDisabled(!several || !ready);
            FormLabel("Order", label);
            ImGui.SetNextItemWidth(Room());
            int picked = (int)order;
            if (Dropdown("##order", ref picked, Orders)) to = new((SoundOrder)picked, sounds);
            ImGui.EndDisabled();
        }
        if (to != null) set = to;
        return to != null;
    }
}
