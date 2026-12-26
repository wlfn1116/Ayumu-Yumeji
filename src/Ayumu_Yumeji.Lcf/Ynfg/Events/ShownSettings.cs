namespace Ayumu_Yumeji.Lcf;

internal static class ShownSettings
{
    public static T Wanted<T>(IHasSettings<T> of, Setting<T>[] all, T shown, Predicate<Setting<T>> touched) where T : ISettings<T>
    {
        var (wanted, own) = (of.Settings.Copy(), all.ToList());
        while (own.Find(setting => touched(setting) || !of.Holds(setting) || setting.Used(wanted) && !setting.Used(of.Settings)) is { } shows)
        {
            shows.Take(wanted, shown);
            own.Remove(shows);
        }
        return wanted;
    }
}
