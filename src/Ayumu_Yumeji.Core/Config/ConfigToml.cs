using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Tomlyn;
using Tomlyn.Model;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.Config;

internal static class ConfigToml
{
    private static volatile bool _notesTaken;

    internal static TomlTable? ParseToml(string path, out bool startedOver, out bool locked)
    {
        (startedOver, locked) = (false, false);
        if (!File.Exists(path)) return null;
        (var model, string problem, locked) = TryParse(path);
        if (model != null) return model;
        string backup = path + ".bak", name = Path.GetFileName(path);
        problem = problem.TrimEnd('.');
        string then = locked ? " Changes to the settings aren't saved until the app is started again." : OwnFile.KeepDamaged(path);
        if (File.Exists(backup) && TryParse(backup).Model is { } saved)
        {
            if (!locked) OwnFile.TryCopy(backup, path);
            Note($"Could not read {name} ({problem}), so {name}.bak was read in its place.{then}");
            return saved;
        }
        Note($"Could not read {name} ({problem}), so the defaults are used in its place.{then}");
        startedOver = !locked;
        return null;
    }

    private static readonly ConcurrentQueue<string> Notes = new();

    private static readonly HashSet<string> Noted = [];

    private static void Note(string text)
    {
        lock (Noted)
            if (!Noted.Add(text)) return;
        Logger.Current.LogWarning(text);
        if (!_notesTaken) Notes.Enqueue(text);
    }

    internal static List<string> TakeNotes()
    {
        _notesTaken = true;
        var taken = new List<string>();
        while (Notes.TryDequeue(out string? text)) taken.Add(text);
        return taken;
    }

    private static (TomlTable? Model, string Problem, bool Locked) TryParse(string path)
    {
        string text;
        try { text = OwnFile.Read(path) ?? ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (null, ex.Message, true); }
        if (string.IsNullOrWhiteSpace(text) && File.Exists(path + ".bak")) return (null, "the file is empty", false);
        var (model, problem) = Model(text);
        return (model, problem, false);
    }

    internal static (TomlTable? Held, string Problem) Model(string text)
    {
        try { return (Toml.ToModel(text), ""); }
        catch (Exception ex) { return (null, FirstError(ex.Message)); }
    }

    private static string FirstError(string message)
    {
        string first = message.Split('\n')[0].Trim();
        var at = Regex.Match(first, @"^\((\d+),\d+\)\s*:\s*error\s*:\s*(.*)$");
        return at.Success ? $"line {at.Groups[1].Value}: {at.Groups[2].Value}" : first;
    }

    internal static TomlTable Section(TomlTable file, string name)
    {
        if (file.TryGetValue(name, out var held) && held is TomlTable table) return table;
        var made = new TomlTable();
        file[name] = made;
        return made;
    }

    internal static TomlArray StringArray(IEnumerable<string>? values)
    {
        var arr = new TomlArray();
        foreach (var v in values ?? [])
            arr.Add(v);
        return arr;
    }

    internal static List<string> StrList(TomlTable t, string k) =>
        t.TryGetValue(k, out var v) && v is TomlArray a
            ? [.. a.Select(AsString).Where(s => !string.IsNullOrEmpty(s)).Select(s => s!)]
            : [];

    internal static string? Str(TomlTable t, string k) => t.TryGetValue(k, out var v) ? AsString(v) : null;
    internal static double? Dbl(TomlTable t, string k) => t.TryGetValue(k, out var v) ? AsDouble(v) : null;
    internal static int? Int(TomlTable t, string k) => AsDouble(t.TryGetValue(k, out var v) ? v : null) is double d ? (int)d : null;
    internal static bool? Bool(TomlTable t, string k) => t.TryGetValue(k, out var v) ? AsBool(v) : null;

    internal static string? AsString(object? v) => v switch
    {
        null or TomlArray or TomlTable => null,
        string s => s.Contains('\0') ? null : s,
        bool b => b ? "true" : "false",
        long l => l.ToString(CultureInfo.InvariantCulture),
        double d => d.ToString(CultureInfo.InvariantCulture),
        _ => v.ToString()
    };

    internal static double? AsDouble(object? v) => v switch
    {
        long l => l,
        double d when double.IsFinite(d) => d,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double r) && double.IsFinite(r) => r,
        _ => null
    };

    internal static bool? AsBool(object? v) => v switch
    {
        bool b => b,
        string s when bool.TryParse(s, out bool r) => r,
        _ => null
    };
}
