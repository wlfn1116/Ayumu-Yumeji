using Ayumu_Yumeji.Config;

namespace Ayumu_Yumeji.Core;

internal sealed class Logger(bool toFile)
{
    private const int MostFiles = 20;
    private static readonly FileShare NoOtherWriter = OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None;

    private readonly Lock _writing = new();
    private TextWriter? _writer;
    private volatile int _levels = LogLevel.DefaultMask, _debugAreas = DebugArea.DefaultMask;

    public static Logger Current { get; private set; } = new(toFile: false);

    public static void Install(Logger log) => Current = log;

    public event Action<string, string>? LineLogged;

    public int Levels { set => _levels = value; }

    public int DebugAreas { set => _debugAreas = value; }

    public void LogDebug(string area, string message)
    {
        if ((_debugAreas & DebugArea.Bit(area)) != 0) Write(LogLevel.PrefixDebug, message);
    }

    public void Log(string message) => Write(LogLevel.PrefixInfo, message);
    public void LogWarning(string message) => Write(LogLevel.PrefixWarning, message);
    public void LogError(string message) => Write(LogLevel.PrefixError, message);

    private void Write(string level, string message)
    {
        if (!LogLevel.Shows(_levels, level)) return;
        if (toFile)
            lock (_writing) Try(() => (_writer ??= OpenFile()).WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {LogColor.Remove(message)}"));
        LineLogged?.Invoke(level, message);
    }

    private static void Try(Action write)
    {
        try { write(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static TextWriter OpenFile()
    {
        for (int copy = 1; copy <= MostFiles; copy++)
            try
            {
                string name = copy == 1 ? "Ayumu_Yumeji.log" : $"Ayumu_Yumeji.{copy}.log";
                return new StreamWriter(new FileStream(Path.Combine(DataFolder.Path, name), FileMode.Create, FileAccess.Write, NoOtherWriter)) { AutoFlush = true };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return TextWriter.Null;
    }

    public void Close()
    {
        lock (_writing)
        {
            Try(() => _writer?.Close());
            _writer = TextWriter.Null;
        }
    }
}
