using System.Text;

namespace Ayumu_Yumeji.Lcf;

public enum SoundOrder { Random, NoRepeats, InOrder }

public sealed record PlayedSound(Sound Sound)
{
    public static readonly PlayedSound None = new(Sound.None);

    private readonly EventCommand[] _lines = [];
    private readonly Sound? _was;

    private PlayedSound(Sound sound, EventCommand[] lines) : this(sound) => (_lines, _was) = (lines, sound);

    internal bool Writes => Sound.Plays || _lines.Length > 1;

    internal static PlayedSound? In(EventCommand[] lines, Encoding encoding) =>
        Array.FindAll(lines, c => c.Code == Cmd.PlaySound) is [var only] ? new(Sound.Of(only, encoding), lines) : null;

    internal void Write(CommandWriter to)
    {
        if (_lines.Length == 0) to.PlayOrStop(Sound);
        foreach (var line in _lines)
            if (line.Code == Cmd.PlaySound && Sound != _was) to.PlayOrStop(Sound);
            else to.Add([line]);
    }
}

public sealed record SoundSet(SoundOrder Order, params PlayedSound[] Sounds)
{
    public static readonly SoundSet None = new(SoundOrder.Random, PlayedSound.None);

    public bool Several => Sounds.Length > 1;
}
