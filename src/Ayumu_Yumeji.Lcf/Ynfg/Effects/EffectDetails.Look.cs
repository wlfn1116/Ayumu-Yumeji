namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectDetails
{
    public IReadOnlyList<EffectLook> Looks { get; }

    public void SetLook(EffectLook look, string graphic, int place)
    {
        EffectLook[] alike =
        [
            look, .. _reversed?.Looks.Where(look.Shows) ?? [], .. Action == null ? [] : look.Same(_db, Action.CommonEvent), .. Swing is var (id, swing) ? look.Same(_db, id, swing) : [],
        ];
        foreach (var (commonEvent, line, _, _) in alike)
            if (line >= 0) _db.SetCommand(commonEvent, line, EffectLook.With(_db, _db.Commands(commonEvent)[line], graphic, place));
        if (look.Line < 0) Equipping?.AddLook(graphic, place);
    }

    public int Speed
    {
        get => Equipping?.Speed ?? 0;
        set
        {
            if (Equipping == null) return;
            Equipping.Speed = value;
            if (value > 0) MakeSure(WalkingSpeed.Sets, _system.WalkNormally);
            else ResetWhatOthersChange();
        }
    }

    private bool ActsOnWeather => CommonEvents.Any(id => id != _effect.CommonEvent && _system.Does(_db.Commands(id), c => c.Code == Cmd.Weather && !Lcf.Weather.Clears(c)));

    public Weather? Weather
    {
        get => Equipping?.Weather;
        set
        {
            if (Equipping == null || _parts == null) return;
            Equipping.Weather = value;
            var unequipping = Part(_effect.CommonEvent, list => EffectParts.Of(list)?.Unequipping);
            if (value is { Type: > 0 })
            {
                if (!_system.Does(unequipping.Commands.ToArray(), Lcf.Weather.Clears)) unequipping.Weather = Lcf.Weather.None;
                var to = new CommandWriter(_db);
                to.SetWeather(Lcf.Weather.None);
                foreach (int waking in _system.Waking(_parts.Equipped))
                    if (!_system.Does(_db.Commands(waking), Lcf.Weather.Clears)) DreamEvents.BeforeWaking(_db, waking, to.Lines);
            }
            else if (!ActsOnWeather) unequipping.Weather = null;
        }
    }

    public (string Name, int Place) Face
    {
        get => _effect.Face is { } face && (face.Graphic, face.Place) is var shown && shown != EffectLook.Own(_db, "face") ? shown : ("", 0);
        set
        {
            EffectLook[] faces = [.. new[] { _effect.Face, _reversed?._effect.Face }.OfType<EffectLook>().Distinct().OrderByDescending(face => face.Line)];
            if (faces.Length == 0) Equipping?.AddFace(value.Name, value.Place);
            foreach (var old in faces)
                if (value.Name.Length > 0) SetLook(old, value.Name, value.Place);
                else _db.SetCommands(old.CommonEvent, CommandEdit.Remove(_db.Commands(old.CommonEvent), old.Line));
            var (own, place) = EffectLook.Own(_db, "face");
            if (value.Name.Length == 0) ResetWhatOthersChange();
            else if (faces.Length == 0) MakeSure(c => c.Code == Cmd.HeroFace, to => to.Face(own, place));
        }
    }
}
