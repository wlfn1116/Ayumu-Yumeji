using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class SoundButton
{
    public static void Draw(Workspace work, string id, string folder, Sound sound, Game? from = null, bool exact = false)
    {
        bool playing = exact ? work.IsPlaying(folder, sound, from) : work.IsPlaying(folder, sound.Name, from), pressed = PlayButton(id, playing);
        var player = work.Player(folder);
        if (pressed && playing) player.Stop();
        else if (pressed) work.PlaySound(folder, sound, from);
        else if (playing) player.Shown(sound, ImGui.GetID(id));
    }
}
