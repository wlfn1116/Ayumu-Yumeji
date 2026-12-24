namespace Ayumu_Yumeji.Lcf;

public interface ISettings<T>
{
    T Copy();

    T Turned();
}

public interface IHasSettings<T> where T : ISettings<T>
{
    T Settings { get; }
    bool Made { get; }

    bool Holds(Setting<T> setting);

    T Wanted(T shown, Predicate<Setting<T>> touched);
}

public sealed class Setting<T>(Action<T, T> take, Predicate<T>? used = null) where T : ISettings<T>
{
    public void Take(T to, T from) => take(to, from);

    public bool Used(T by) => used?.Invoke(by) ?? true;

    public bool Same(T a, T b)
    {
        var taken = a.Copy();
        take(taken, b);
        return taken.Equals(a);
    }
}
