namespace Ayumu_Yumeji.Lcf;

public sealed record EffectLight(string Picture, int Number, int Transparency)
{
    internal static bool Erases(EventCommand c, int picture) => c.Code == Cmd.ErasePicture && c.Arg(0) == picture;
}

public sealed partial class EffectDetails
{
    private const int NumberArg = 0, ByVariables = 1, TransparencyArg = 6, HalfCharacter = 16;

    private static int LightAt(EventCommand[] list) => Array.FindIndex(list, c => c.Code == Cmd.ShowPicture && c.Arg(1) == ByVariables);

    public EffectLight? Light => _light == 0 || _db.Commands(_light) is var list && LightAt(list) is var line && line < 0
        ? null : new EffectLight(list[line].Text(_db.Encoding), list[line].Arg(NumberArg), list[line].Arg(TransparencyArg));

    private void StopErasing(int picture)
    {
        foreach (int id in Shared.Concat(_system.Effects.Select(effect => effect.CommonEvent)))
            if (Array.Exists(_db.Commands(id), c => EffectLight.Erases(c, picture))) _db.SetCommands(id, [.. _db.Commands(id).Where(c => !EffectLight.Erases(c, picture))]);
    }

    public void SetLight(NewRecords records, EffectLight? light)
    {
        var old = Light;
        if (old != null && old.Number != light?.Number && !records.ShowsPicture(old.Number, exceptIn: _light)) StopErasing(old.Number);
        if (old != null)
        {
            var list = _db.Commands(_light);
            int line = LightAt(list);
            var shows = list[line];
            if (light != null) _db.SetCommand(_light, line, new EventCommand(shows.Code, shows.Indent, _db.Encoding.GetBytes(light.Picture), Shown(shows.Args, light)));
            else Keep(_light, CommandEdit.Remove(list, line), shows.Arg(2), shows.Arg(3));
        }
        else if (light != null)
        {
            light = light with { Number = records.FreePictures(light.Number, count: 1)[0] };
            int x = records.SharedVariable("Player's screen X"), y = records.SharedVariable("Player's screen Y");
            var to = new CommandWriter(_db);
            to.Set(x, Operand.Of(MapEvent.Player, Operand.ScreenX));
            to.Set(y, Operand.Of(MapEvent.Player, Operand.ScreenY));
            to.Lower(y, HalfCharacter);
            to.Add(Cmd.ShowPicture, light.Picture, Shown([0, ByVariables, x, y, .. CommandEdit.NewCommand(Cmd.ShowPicture, _db.Is2003)[0].Args[4..]], light));
            to.Wait(0);
            Add(records, "picture", to.Commands);
        }
        if (light != null && old?.Number != light.Number) MakeSure(c => EffectLight.Erases(c, light.Number), to => to.Add(Cmd.ErasePicture, light.Number));
    }

    private static int[] Shown(int[] args, EffectLight light)
    {
        int[] shown = [.. args];
        (shown[NumberArg], shown[TransparencyArg]) = (light.Number, light.Transparency);
        return shown;
    }
}
