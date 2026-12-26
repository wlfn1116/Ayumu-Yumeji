using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal static class CrashLog
{
    private static readonly string LogFile = Path.Combine(DataFolder.Path, "crash.log");

    public static void Watch(bool unattended)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) Write("AppDomain", ex);
            if (unattended) Environment.Exit(1);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Write("Task", e.Exception);
            e.SetObserved();
        };
    }

    public static void Report(Exception ex, Logger log, bool unattended)
    {
        bool written = Write("UI", ex);
        log.LogError("Unhandled UI error: " + ex.Message);
        if (!unattended)
            NativeDialogs.ShowError($"{AppInfo.Name} hit an unexpected error and needs to close.\n\n" +
                                    (written ? $"Full details are in {LogFile}. Include it when reporting the bug.\n\n" : "") + ex.Message);
    }

    private static bool Write(string source, Exception ex)
    {
        try
        {
            File.AppendAllText(LogFile, $"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss} [{source}] ===={Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
            return true;
        }
        catch { return false; }
    }
}
