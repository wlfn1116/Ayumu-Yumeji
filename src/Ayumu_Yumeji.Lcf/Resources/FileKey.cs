namespace Ayumu_Yumeji.Lcf;

public static class FileKey
{
    public static IEqualityComparer<(string Folder, string Name)> Comparer { get; } = new IgnoringCase();

    private sealed class IgnoringCase : IEqualityComparer<(string Folder, string Name)>
    {
        public bool Equals((string Folder, string Name) a, (string Folder, string Name) b) =>
            string.Equals(a.Folder, b.Folder, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Folder, string Name) key) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(key.Folder), StringComparer.OrdinalIgnoreCase.GetHashCode(key.Name));
    }
}
