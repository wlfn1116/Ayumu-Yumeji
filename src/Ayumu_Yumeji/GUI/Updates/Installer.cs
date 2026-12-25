using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class Installer
{
    private const string Mark = ".ayumu_yumeji-update-", Contents = "Contents";
    private const int Patience = 5000, MoveTries = 100;

    public const string NoFile = "This version can only be downloaded from its page.";

    private static readonly string Program = Environment.ProcessPath!, Beside = Path.GetDirectoryName(Program)!;
    private static readonly string Target = OperatingSystem.IsMacOS() ? Path.GetFullPath(Path.Combine(Beside, "..", "..")) : Beside;
    private static readonly string Home = OperatingSystem.IsMacOS() ? Path.GetDirectoryName(Target)! : Target;
    private static readonly string Packed = typeof(Installer).Assembly.GetName().Name + (OperatingSystem.IsWindows() ? ".exe" : "");

    private static int _tries;

    private readonly string _folder = Path.Combine(Home, string.Create(CultureInfo.InvariantCulture, $"{Mark}{Environment.ProcessId}-{Interlocked.Increment(ref _tries)}"));
    private readonly HashSet<string> _parts = [];
    private string[]? _arguments;

    public Update Update { get; }

    private string New => Path.Combine(_folder, "new");

    private string Old => Path.Combine(_folder, "old");

    public static string? Refusal { get; } =
        AppInfo.IsLocal ? "This copy was built on this computer, so it isn't replaced." :
        OperatingSystem.IsMacOS() && (!Target.EndsWith(".app", StringComparison.Ordinal) || Target.Contains("/AppTranslocation/", StringComparison.Ordinal))
            ? $"macOS doesn't let {AppInfo.Name} replace itself here. Move it to the Applications folder first." : null;

    public Installer(Update update, CancellationToken cancel, Action<int, int> progress)
    {
        Update = update;
        if (update.Release.File is not { } file) throw new FileNotFoundException(NoFile);
        try
        {
            try { Directory.CreateDirectory(New); }
            catch (UnauthorizedAccessException) { throw new UnauthorizedAccessException($"{Home} can't be written to."); }
            File.SetAttributes(_folder, FileAttributes.Hidden);
            foreach (var part in Package.Read(GitHub.Download(file, cancel, progress))) Put(part);
            cancel.ThrowIfCancellationRequested();
        }
        catch
        {
            Drop();
            throw;
        }
    }

    private void Put(PackedFile file)
    {
        string name = file.Name == Packed ? Path.GetFileName(Program) : file.Name, path = Path.Combine(New, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        SafeWrite.WriteNew(path, file.Data);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, file.Mode);
        _parts.Add(OperatingSystem.IsMacOS() ? Contents : name);
    }

    public void StartAgain(string[] arguments) => _arguments = arguments;

    public void Drop()
    {
        try { OnDisk.DeleteFolder(_folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Finish()
    {
        Try("updated", () =>
        {
            if (!RunsTwice()) Swap();
        });
        if (_arguments is { } arguments)
            Try("started again", () => Process.Start(OperatingSystem.IsMacOS()
                ? new ProcessStartInfo("open", ["-n", Target, "--args", .. arguments]) : new ProcessStartInfo(Program, arguments))?.Dispose());
    }

    private static void Try(string goal, Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            NativeDialogs.ShowError($"{AppInfo.Name} could not be {goal}.\n\n{ex.Message}");
        }
    }

    // .NET reads its libraries out of the program file when they're first used, which fails once that file is another version's.
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Libraries that were trimmed away are never used.")]
    private static void LoadEverything()
    {
        var seen = new HashSet<string?>();
        var left = new Stack<Assembly>([typeof(Installer).Assembly]);
        while (left.TryPop(out var library))
            foreach (var used in library.GetReferencedAssemblies())
            {
                if (!seen.Add(used.Name)) continue;
                try { left.Push(Assembly.Load(used)); }
                catch (FileNotFoundException) { }
            }
    }

    private void Swap()
    {
        LoadEverything();
        var moved = new Stack<(string From, string To)>();
        try
        {
            foreach (string part in _parts)
            {
                string now = Path.Combine(Target, part);
                if (Path.Exists(now)) Move(now, Path.Combine(Old, part));
                Move(Path.Combine(New, part), now);
            }
        }
        catch (Exception ex)
        {
            while (moved.TryPop(out var move)) PutBack(move.To, move.From);
            string[] missing = [.. _parts.Where(part => Path.Exists(Path.Combine(Old, part)) && !Path.Exists(Path.Combine(Target, part)))];
            if (missing.Length == 0) throw;
            throw new IOException($"{ex.Message}\n\n{Words.Listed(missing)} could not be put back and {(missing.Length == 1 ? "is" : "are")} in {Old} now.", ex);
        }

        void Move(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            SafeWrite.Move(() => Rename(from, to), MoveTries);
            moved.Push((from, to));
        }
    }

    private static void PutBack(string from, string to)
    {
        if (Path.Exists(to)) return;
        try { SafeWrite.Move(() => Rename(from, to), MoveTries); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void Rename(string from, string to)
    {
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }

    public static bool RunsTwice()
    {
        using var own = Process.GetCurrentProcess();
        return Array.Exists(Process.GetProcessesByName(own.ProcessName), other => other.Id != own.Id && IsProgram(other));
    }

    private static bool IsProgram(Process process)
    {
        try { return string.Equals(process.MainModule?.FileName, Program, OnDisk.PathCase); }
        catch (InvalidOperationException) { return false; }
        catch (Win32Exception) { return true; }
    }

    public static void CleanUp()
    {
        try
        {
            foreach (string folder in Directory.GetDirectories(Home, Mark + "*"))
                if (int.TryParse(Path.GetFileName(folder)[Mark.Length..].Split('-')[0], NumberStyles.None, CultureInfo.InvariantCulture, out int id) && HasEnded(id))
                    OnDisk.DeleteFolder(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static bool HasEnded(int id)
    {
        if (id == Environment.ProcessId) return true;
        try
        {
            using var process = Process.GetProcessById(id);
            return process.WaitForExit(Patience);
        }
        catch (ArgumentException) { return true; }
        catch (Win32Exception) { return false; }
    }
}
