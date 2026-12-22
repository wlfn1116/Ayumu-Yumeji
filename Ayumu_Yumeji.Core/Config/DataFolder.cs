namespace Ayumu_Yumeji.Config;

internal static class DataFolder
{
    private const string Name = "Ayumu Yumeji";

    public static string Path { get; } = Find();

    public static bool BesideProgram => Path == AppContext.BaseDirectory;

    private static string Find()
    {
        string beside = AppContext.BaseDirectory;
        if (OperatingSystem.IsWindows() || !beside.Contains(".app/Contents/", StringComparison.Ordinal) && Writable(beside)) return beside;
        string own = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name);
        Directory.CreateDirectory(own);
        return own + System.IO.Path.DirectorySeparatorChar;
    }

    private static bool Writable(string folder)
    {
        try
        {
            using var probe = new FileStream(System.IO.Path.Combine(folder, $".{Environment.ProcessId}.probe"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
