namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectDetails
{
    public IReadOnlyList<EffectLook> Looks { get; }

    public void SetLook(EffectLook look, string graphic, int place)
    {
        if (look.Line < 0)
        {
            Equipping?.AddLook(graphic, place);
            return;
        }
        _db.SetCommand(look.CommonEvent, look.Line, EffectLook.With(_db, _db.Commands(look.CommonEvent)[look.Line], graphic, place));
    }

    public int Speed
    {
        get => Equipping?.Speed ?? 0;
        set
        {
            if (Equipping == null) return;
            Equipping.Speed = value;
            if (value > 0) MakeSure(WalkingSpeed.Sets, to => to.Walk(_system.NormalSpeed));
            else ResetWhatOthersChange();
        }
    }

    public (string Name, int Place) Face
    {
        get => _effect.Face is { } face && (face.Graphic, face.Place) is var shown && shown != EffectLook.Own(_db, "face") ? shown : ("", 0);
        set
        {
            if (_effect.Face is not { } old) Equipping?.AddFace(value.Name, value.Place);
            else if (value.Name.Length > 0) SetLook(old, value.Name, value.Place);
            else _db.SetCommands(old.CommonEvent, CommandEdit.Remove(_db.Commands(old.CommonEvent), old.Line));
            var (own, place) = EffectLook.Own(_db, "face");
            if (value.Name.Length > 0) MakeSure(c => c.Code == Cmd.HeroFace, to => to.Face(own, place));
            else ResetWhatOthersChange();
        }
    }
}
