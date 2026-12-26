namespace Ayumu_Yumeji.Lcf;

public sealed partial class EffectDetails
{
    public IReadOnlyList<EffectLook> Looks { get; }

    private EffectLook[] Faces(bool all)
    {
        if (_effect.Face is not { } shown) return [];
        if (Equipping == null) return [shown];
        bool Changes(EffectLook face) => (face.Graphic, face.Place) != EffectLook.Own(_db, "face");
        if (all) return [.. Equipping.Faces.Where(Changes)];
        return [.. Changes(shown) ? Equipping.Faces.Where(shown.Shows) : Combined ? Equipping.Faces.SkipWhile(face => face != shown) : []];
    }

    private IEnumerable<EffectLook> Showing(EffectLook look) => [.. Looks.Where(look.Shows), .. _otherWay?.Showing(look) ?? []];

    public void SetLook(EffectLook look, string graphic, int place)
    {
        EffectLook[] alike =
        [
            look, .. _otherWay?.Showing(look) ?? [], .. Action == null ? [] : look.Same(_db, Action.CommonEvent), .. Swing is var (id, swing) ? look.Same(_db, id, swing) : [],
        ];
        foreach (var shown in alike)
            if (shown.Line >= 0) Change(shown, graphic, place);
        if (look.Line < 0) Equipping?.AddLook(graphic, place);
    }

    private void Change(EffectLook shown, string graphic, int place) =>
        _db.SetCommand(shown.CommonEvent, shown.Line, EffectLook.With(_db, _db.Commands(shown.CommonEvent)[shown.Line], graphic, place));

    public int Speed
    {
        get => Equipping?.Speed ?? 0;
        set
        {
            if (Equipping == null) return;
            if (value == _system.KnownSpeed) value = 0;
            Equipping.Speed = value;
            if (value > 0) MakeSure(WalkingSpeed.Sets, _system.WalkNormally);
            else ResetWhatOthersChange();
        }
    }

    public (string Name, int Place) Face
    {
        get => _effect.Face is { } face && (face.Graphic, face.Place) is var shown && shown != EffectLook.Own(_db, "face") ? shown : ("", 0);
        set
        {
            var (own, place) = EffectLook.Own(_db, "face");
            if (value == (own, place)) value = ("", 0);
            if (value == Face) return;
            bool had = Face.Name.Length > 0, none = value.Name.Length == 0;
            var (name, at) = none ? (own, place) : value;
            EffectLook[] faces = [.. Faces(all: none).Concat(_otherWay?.Faces(all: none) ?? []).Distinct().OrderByDescending(face => face.Line)];
            if (faces.Length == 0) Equipping?.AddFace(name, at);
            foreach (var old in faces)
                if (none && !Combined) _db.SetCommands(old.CommonEvent, CommandEdit.Remove(_db.Commands(old.CommonEvent), old.Line));
                else Change(old, name, at);
            if (none) ResetWhatOthersChange();
            else if (!had) MakeSure(c => c.Code == Cmd.HeroFace, to => to.Face(own, place));
        }
    }
}
