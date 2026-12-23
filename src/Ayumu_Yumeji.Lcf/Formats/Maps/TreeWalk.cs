namespace Ayumu_Yumeji.Lcf;

public interface ITreeEntry
{
    int Id { get; }
    int Parent { get; }
}

public static class TreeWalk
{
    public static IEnumerable<T> Upwards<T>(this IReadOnlyDictionary<int, T> maps, int id) where T : ITreeEntry
    {
        for (int steps = 0; steps < 256 && maps.TryGetValue(id, out var entry); steps++, id = entry.Parent)
        {
            yield return entry;
            if (id == 0 || entry.Parent == id) yield break;
        }
    }

    public static int Depth<T>(this IReadOnlyDictionary<int, T> maps, int id) where T : ITreeEntry => maps.Upwards(id).Count(entry => entry.Id != 0);
}
