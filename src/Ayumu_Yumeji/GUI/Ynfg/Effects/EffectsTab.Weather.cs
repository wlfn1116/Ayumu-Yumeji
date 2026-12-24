using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class EffectsTab
{
    private const string WhenUnequipped = "When unequipped", WhenSwitched = "When switched";

    private static readonly Weather NoChange = Weather.StrongRain with { Type = -1 };
    private static readonly int[] Weathers = [NoChange.Type, .. Weather.Types(is2003: false)], Weathers2003 = [NoChange.Type, .. Weather.Types(is2003: true)];
    private static readonly string[] WeatherEnds = ["It clears up", "The original weather returns", "It goes on until the player leaves", "It goes on"];

    private static string WeatherName(int type) => type == NoChange.Type ? Unchanged : Words.Named(CommandText.Weathers, type);

    private static bool WeatherField(bool is2003, ref Weather weather, float width, int first)
    {
        int[] types = is2003 ? Weathers2003 : Weathers;
        var (type, power) = weather;
        float powers = ComboWidth(CommandText.WeatherPowers);
        ImGui.SetNextItemWidth(width - powers - InnerGap);
        bool picked = Dropdown("##weather", ref type, types.AsSpan(Array.IndexOf(types, first)), WeatherName);
        ImGui.SameLine(0, InnerGap);
        ImGui.BeginDisabled(type <= Weather.None.Type);
        ImGui.SetNextItemWidth(powers);
        picked |= Dropdown("##power", ref power, CommandText.WeatherPowers);
        ImGui.EndDisabled();
        weather = new Weather(type, power);
        return picked;
    }

    private static bool EndRow(string name, bool picks, string help, ref WeatherEnd end, float label, float width)
    {
        FormLabel(name, label);
        int picked = (int)end - 1;
        ImGui.BeginDisabled(!picks);
        ImGui.SetNextItemWidth(width > 0 ? width : Inner);
        bool changed = Dropdown(Id("##", name), ref picked, WeatherEnds);
        ImGui.EndDisabled();
        Tip(picks ? help : OwnEvents, disabled: true);
        end = (WeatherEnd)(picked + 1);
        return changed;
    }

    private static bool EndRows(ref EffectWeather weather, bool picksUnequipped, bool picksSwitched, float label, float width = 0f)
    {
        var (unequipped, switched) = (weather.Unequipped, weather.Switched);
        bool changed = EndRow(WhenUnequipped, picksUnequipped, "What happens to the weather when the effect is unequipped.", ref unequipped, label, width);
        changed |= EndRow(WhenSwitched, picksSwitched, "What happens to the weather when another effect is equipped.", ref switched, label, width);
        weather = weather with { Unequipped = unequipped, Switched = switched };
        return changed;
    }

    private void DrawWeather(Game game, EffectDetails details)
    {
        var weather = details.Weather ?? work.EffectSystem.UsualWeather with { Weather = NoChange };
        var falls = weather.Weather;
        ImGui.BeginDisabled(details.Equipping == null || work.ReadOnly || work.FullIndex == null);
        FormLabel("Weather", _label);
        bool changed = WeatherField(game.Runtime.Commands2003, ref falls, Inner, NoChange.Type);
        weather = weather with { Weather = falls };
        ImGui.BeginDisabled(falls.Type <= Weather.None.Type || !details.EndsWeather);
        changed |= EndRows(ref weather, details.PicksUnequipped, details.PicksSwitched, _label);
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        if (changed) Change(Doing, records => details.SetWeather(records, falls.Type < 0 ? null : weather));
    }
}
