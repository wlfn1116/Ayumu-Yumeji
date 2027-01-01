using System.Globalization;
using System.Text;

using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.Config;

internal static class GameIdentity
{
    private const string FileName = "games.txt", Head = "Ayumu Yumeji games 1";
    private const double AtFolder = 0.3, Elsewhere = 0.8;
    private const int Hashes = 32;

    private sealed record Entry(string Key, string Folder, uint[] Print);

    public static string KeyOf(Game game, string configDir, string? open = null)
    {
        string folder = Full(game.Folder);
        List<Entry> entries;
        try { entries = Read(configDir); }
        catch (Exception ex) when (open != null && ex is IOException or UnauthorizedAccessException)
        {
            Logger.Current.LogWarning($"Could not read {Path.Combine(configDir, FileName)}: {ex.Message}");
            return open;
        }
        uint[] print = Fingerprint(game);
        var here = entries.FindAll(e => IsAt(e, folder));
        var gone = entries.Where((e, at) => e.Print[0] == print[0] && Similarity(e.Print, print) >= Elsewhere &&
                                            (entries.FindLastIndex(other => IsAt(other, e.Folder)) > at || !SafeWrite.Reaches(e.Folder, folder) || !Directory.Exists(e.Folder)));
        string key = open ?? (Closest(here.Where(e => Shared(e.Print, print) >= AtFolder), print) ?? Closest(gone, print))?.Key
            ?? (here.Count == 0 ? Legacy(folder, configDir) : null) ?? NewKey(folder);
        entries.RemoveAll(e => e.Key == key);
        entries.Add(new Entry(key, folder, print));
        Write(configDir, entries);
        return key;
    }

    public static void Moved(string configDir, string from, string to)
    {
        var entries = Read(configDir);
        int at = entries.FindLastIndex(e => IsAt(e, Full(from)));
        if (at < 0) return;
        entries[at] = entries[at] with { Folder = Full(to) };
        Write(configDir, entries);
    }

    private static bool IsAt(Entry entry, string folder) => string.Equals(entry.Folder, folder, OnDisk.PathCase);

    private static Entry? Closest(IEnumerable<Entry> entries, uint[] print) => entries.Reverse().MaxBy(e => Similarity(e.Print, print));

    private static string Full(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    private static string? Legacy(string folder, string configDir)
    {
        string key = Named(folder, Hash(folder.ToLowerInvariant()).ToString("x8"));
        return Directory.Exists(Path.Combine(configDir, "explorer", key)) || Directory.Exists(Path.Combine(configDir, "templates", key)) ? key : null;
    }

    private static string NewKey(string folder) => Named(folder, Random.Shared.Next().ToString("x8"));

    private static string Named(string folder, string digits)
    {
        var name = new StringBuilder();
        foreach (char c in Path.GetFileName(folder))
            if (name.Length < 40) name.Append(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? char.ToLowerInvariant(c) : '_');
        return $"{name}-{digits}";
    }

    private static uint Hash(string text)
    {
        uint hash = 2166136261;
        foreach (char c in text) hash = (hash ^ c) * 16777619;
        return hash;
    }

    private static uint[] Fingerprint(Game game)
    {
        var print = new uint[Hashes];
        Array.Fill(print, uint.MaxValue);
        print[0] = game.Database.Is2003 ? 2003u : 2000u;
        foreach (var info in game.Tree.Maps.Values)
        {
            if (info.Id == 0) continue;
            ulong hash = Hash($"{info.Id}:{info.Name}");
            for (int i = 1; i < Hashes; i++)
            {
                ulong mixed = (hash ^ (0x9E3779B97F4A7C15UL * (ulong)i)) * 0xBF58476D1CE4E5B9UL;
                uint value = (uint)(mixed >> 32);
                if (value < print[i]) print[i] = value;
            }
        }
        return print;
    }

    private static double Similarity(uint[] a, uint[] b)
    {
        int agree = 0;
        for (int i = 1; i < Hashes; i++)
            if (a[i] == b[i]) agree++;
        return agree / (double)(Hashes - 1);
    }

    private static double Shared(uint[] a, uint[] b) => Math.Max(Kept(a, b), Kept(b, a));

    private static double Kept(uint[] from, uint[] to)
    {
        int kept = 0, seen = 0;
        for (int i = 1; i < Hashes; i++)
        {
            if (from[i] <= to[i]) seen++;
            if (from[i] == to[i]) kept++;
        }
        return seen == 0 ? 0 : kept / (double)seen;
    }

    private static List<Entry> Read(string configDir)
    {
        var entries = new List<Entry>();
        string path = Path.Combine(configDir, FileName);
        if (OwnFile.Read(path) is not { } text) return entries;
        using var lines = new StringReader(text);
        if (lines.ReadLine() != Head)
        {
            OwnFile.StartOver(path, "it isn't a list of games");
            return entries;
        }
        while (lines.ReadLine() is { } line)
            if (line.Split('\t') is [var key, { Length: > 0 } folder, var print] &&
                print.Split(',').Select(n => uint.TryParse(n, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v) ? v : 0u).ToArray() is { Length: Hashes } numbers)
                entries.Add(new Entry(key, folder, numbers));
        return entries;
    }

    private static void Write(string configDir, List<Entry> entries)
    {
        var text = new StringBuilder(Head).Append('\n');
        foreach (var e in entries) text.Append(e.Key).Append('\t').Append(e.Folder).Append('\t').AppendJoin(',', e.Print.Select(n => n.ToString("x8"))).Append('\n');
        string path = Path.Combine(configDir, FileName);
        try { OwnFile.Write(path, text.ToString()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Logger.Current.LogWarning($"Could not save {path}: {ex.Message}"); }
    }
}
