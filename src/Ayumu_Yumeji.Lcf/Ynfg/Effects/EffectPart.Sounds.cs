namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectPart
{
    public SoundSet Sounds =>
        _pick?.Set ?? new(SoundOrder.Random, Held(Slot.Sound) is { } c ? PlayedSound.In([c.Moved(-c.Indent)], _db.Encoding)! : PlayedSound.None);

    private string SoundVariable => $"{_db.CommonEventName(CommonEvent)} sound";

    public bool NeedsVariable(SoundSet sounds) =>
        sounds.Several && (_pick == null || _pick.Set.Order == SoundOrder.Random && sounds.Order != SoundOrder.Random && _db.VariableName(_pick.Variable) != SoundVariable);

    public void SetSounds(SoundSet sounds, NewRecords? records = null)
    {
        int variable = records != null && NeedsVariable(sounds) ? records.OwnVariable(SoundVariable) : _pick?.Variable ?? 0;
        Put(Slot.Sound, _ => sounds.Several || sounds.Sounds[0].Writes, to => SoundPick.Write(to, sounds, variable));
    }
}
