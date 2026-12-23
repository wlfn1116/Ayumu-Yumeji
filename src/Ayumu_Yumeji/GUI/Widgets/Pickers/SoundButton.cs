using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class SoundButton
{
    public static void Draw(Workspace work, string id, string folder, string name, int volume = 100, int tempo = 100, int balance = 50, Game? from = null, bool exact = false)
    {
        bool playing = exact ? work.IsPlaying(folder, name, (volume, tempo, balance), from) : work.IsPlaying(folder, name, from);
        if (!PlayButton(id, playing)) return;
        if (playing) work.Player(folder).Stop();
        else work.PlaySound(folder, name, volume, tempo, balance, from: from);
    }

    public static void Draw(Workspace work, string id, string folder, string name, ChunkList sound, Game game, bool exact = false)
    {
        var parts = LcfSchema.Struct(folder);
        Draw(work, id, folder, name, Part("volume"), Part("tempo"), Part("balance"), game, exact);

        int Part(string key) => LcfValue.Int(sound, parts.Field(key)!, game.Database.Is2003);
    }
}
