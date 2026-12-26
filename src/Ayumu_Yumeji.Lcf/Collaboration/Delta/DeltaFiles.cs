using System.Buffers;
using System.Collections.Concurrent;

namespace Ayumu_Yumeji.Lcf;

public sealed class DeltaFiles
{
    private ConcurrentDictionary<(string Mine, string Theirs), (FileStamp Mine, FileStamp Theirs, bool Same)> _compared = [];

    internal IReadOnlySet<string> All { get; private init; } = new HashSet<string>();
    internal IReadOnlyList<string> Changed { get; private init; } = [];
    internal int Same { get; private init; }

    public static DeltaFiles Read(Game game, string delta, string? baseFolder = null, DeltaFiles? before = null, CancellationToken cancel = default)
    {
        CheckFolder(delta);
        if (game.Layers.Append(baseFolder).Any(folder => folder != null && DeltaFolder.Overlaps(folder, delta)))
            throw new IOException($"Pick a {Words.Delta} folder that is outside the game folder and outside its own {Words.Delta} folder.");
        if (!DeltaFolder.Fits(delta)) throw new IOException($"That folder doesn't look like a {Words.Delta} folder.");
        if (OtherKind(game, delta) is { } other) throw new IOException(other);
        if (baseFolder != null)
        {
            CheckFolder(baseFolder);
            if (!Game.LooksLikeGame(baseFolder)) throw new IOException("The base game isn't a game folder.");
        }
        var under = baseFolder == null ? null : Game.Open(baseFolder, game.CodePage, readOnly: true);
        if (under != null && under.IsEasyRpg != game.IsEasyRpg)
            throw new IOException(game.IsEasyRpg ? "The base game holds RPG Maker's files and this game is an EasyRPG Editor project, so they can't be compared."
                                                 : "The base game is an EasyRPG Editor project and this game isn't, so they can't be compared.");
        var read = Read(game.Layers, delta, baseFolder == null ? null : [baseFolder], before, cancel);
        if (under != null && read.Changed.Count > 0) DeltaFolder.BaseIndex(under, cancel);
        return read;
    }

    public static void CheckFolder(string folder)
    {
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException(File.Exists(folder) ? $"{folder} is a file, not a folder." : $"{folder} doesn't exist.");
    }

    public static string? OtherKind(Game game, string delta) =>
        !Holds(delta, easy: !game.IsEasyRpg) || Holds(delta, easy: game.IsEasyRpg) ? null
        : game.IsEasyRpg ? "That folder holds RPG Maker's files and this game is an EasyRPG Editor project. You can import its maps under Another copy of the game."
        : "That folder is an EasyRPG Editor project and this game isn't. You can import its maps under Another copy of the game.";

    private static bool Holds(string folder, bool easy) =>
        Directory.EnumerateFiles(folder).Any(file => easy ? ProjectFiles.IsEasyRpg(file) : Path.GetExtension(file).ToLowerInvariant() is ".ldb" or ".lmt" or ".lmu");

    internal static DeltaFiles Read(IReadOnlyList<string> layers, string delta, IReadOnlyList<string>? under = null, DeltaFiles? before = null, CancellationToken cancel = default)
    {
        var compared = before?._compared ?? [];
        var files = DeltaFolder.Files(delta);
        var (here, below) = (new bool[files.Count], new bool[files.Count]);
        Parallel.For(0, files.Count, Workers.Options(cancel), at =>
        {
            here[at] = Matches(layers, files[at]);
            below[at] = under == null ? here[at] : Matches(under, files[at]);
        });
        return new DeltaFiles
        {
            _compared = compared, All = files.ToHashSet(StringComparer.OrdinalIgnoreCase), Changed = [.. files.Where((_, at) => !below[at])], Same = here.Count(same => same),
        };

        bool Matches(IReadOnlyList<string> folders, string file)
        {
            string theirs = OnDisk.Place(delta, file);
            foreach (string folder in folders)
            {
                string mine = OnDisk.Place(folder, OnDisk.Named([folder], file));
                var (a, b) = (FileStamp.Of(mine), FileStamp.Of(theirs));
                if (!a.Exists) continue;
                if (a.Length != b.Length) return false;
                if (compared.TryGetValue((mine, theirs), out var known) && (known.Mine, known.Theirs) == (a, b)) return known.Same;
                bool same = SameContents(mine, theirs);
                compared[(mine, theirs)] = (a, b, same);
                return same;
            }
            return false;
        }
    }

    internal static bool SameContents(string a, string b)
    {
        const int block = 1 << 17;
        byte[] left = ArrayPool<byte>.Shared.Rent(block), right = ArrayPool<byte>.Shared.Rent(block);
        try
        {
            using FileStream x = File.OpenRead(a), y = File.OpenRead(b);
            if (x.Length != y.Length) return false;
            for (int read = block; read == block;)
            {
                read = x.ReadAtLeast(left.AsSpan(0, block), block, throwOnEndOfStream: false);
                if (y.ReadAtLeast(right.AsSpan(0, block), block, throwOnEndOfStream: false) != read || !left.AsSpan(0, read).SequenceEqual(right.AsSpan(0, read))) return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        finally
        {
            ArrayPool<byte>.Shared.Return(left);
            ArrayPool<byte>.Shared.Return(right);
        }
    }
}
