using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Ayumu_Yumeji.Lcf;

public readonly record struct ThumbnailKey(long Length, long Time, int X, int Y, long Records, long Pictures);

public sealed class ThumbnailFile : IDisposable
{
    private const uint Magic = 0x48545941, Mark = 0x424D4854;
    private const ushort Version = 7;
    private const int HeaderBytes = 12, EntryBytes = 64;

    private readonly record struct Entry(ThumbnailKey Key, long At, int Bytes, int Width, int Height);
    private readonly SafeFileHandle _handle;
    private readonly SafeFileHandle? _claim;
    private readonly Dictionary<int, Entry> _entries = [];
    private readonly Lock _lock = new();
    private long _end;
    private long _stale;
    private bool _closed;

    private readonly record struct Stored(int Id, ThumbnailKey Key, int Width, int Height, int SmallWidth, int SmallHeight, int ShowsBytes, int SmallBytes, int LargeBytes)
    {
        public int Bytes => EntryBytes + ShowsBytes + SmallBytes + LargeBytes;
    }

    private ThumbnailFile(SafeFileHandle handle, SafeFileHandle? claim = null) => (_handle, _claim) = (handle, claim);

    public static ThumbnailFile Open(string path, Action<int, ThumbnailKey, string, Picture> found)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var claim = ClaimWriting(path);
        SafeFileHandle? handle = null;
        try
        {
            handle = File.OpenHandle(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            var file = new ThumbnailFile(handle, claim);
            long length = RandomAccess.GetLength(handle);
            if (Known(handle, length))
            {
                file.Read(length, found);
                if (file._end < length) RandomAccess.SetLength(handle, file._end);
            }
            else file.Begin();
            return file;
        }
        catch
        {
            handle?.Dispose();
            claim?.Dispose();
            throw;
        }
    }

    private static SafeFileHandle? ClaimWriting(string path) =>
        OperatingSystem.IsWindows() ? null : File.OpenHandle(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, FileOptions.DeleteOnClose);

    private void Begin()
    {
        Span<byte> header = stackalloc byte[HeaderBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(header, Magic);
        BinaryPrimitives.WriteUInt16LittleEndian(header[4..], Version);
        BinaryPrimitives.WriteUInt16LittleEndian(header[6..], MapThumbnails.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], MapThumbnails.Height);
        RandomAccess.SetLength(_handle, 0);
        RandomAccess.Write(_handle, header, 0);
        _end = HeaderBytes;
    }

    public static bool Read(string path, Action<int, ThumbnailKey, string, Picture> found)
    {
        try
        {
            using var handle = Shared(path);
            long length = RandomAccess.GetLength(handle);
            if (!Known(handle, length)) return false;
            new ThumbnailFile(handle).Read(length, found);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private void Read(long length, Action<int, ThumbnailKey, string, Picture> found)
    {
        var small = new Dictionary<int, (ThumbnailKey Key, string Shows, Picture Picture)>();
        long at = HeaderBytes;
        byte[] entry = new byte[EntryBytes], packed = new byte[4096];
        while (Next(_handle, at, length, entry) is { } stored && stored.Width is > 0 and <= MapThumbnails.Width && stored.Height is > 0 and <= MapThumbnails.Height)
        {
            int first = stored.ShowsBytes + stored.SmallBytes;
            if (packed.Length < first) packed = new byte[first];
            if (RandomAccess.Read(_handle, packed.AsSpan(0, first), at + EntryBytes) != first) break;
            if (Unpack(packed.AsSpan(stored.ShowsBytes, stored.SmallBytes), stored.SmallWidth, stored.SmallHeight) is { } picture)
            {
                if (_entries.TryGetValue(stored.Id, out var before)) _stale += before.Bytes;
                small[stored.Id] = (stored.Key, Encoding.UTF8.GetString(packed, 0, stored.ShowsBytes), picture);
                _entries[stored.Id] = new Entry(stored.Key, at, stored.Bytes, stored.Width, stored.Height);
            }
            else _stale += stored.Bytes;
            at += stored.Bytes;
        }
        _end = at;
        foreach (var (id, (key, shows, picture)) in small) found(id, key, shows, picture);
    }

    private static SafeFileHandle Shared(string path) => File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    public static Dictionary<int, Picture> Small(string path, IReadOnlyDictionary<int, ThumbnailKey> keys)
    {
        var found = new Dictionary<int, Picture>();
        try
        {
            if (!File.Exists(path)) return found;
            using var handle = Shared(path);
            long length = RandomAccess.GetLength(handle);
            if (!Known(handle, length)) return found;
            var latest = new Dictionary<int, (Stored Stored, long At)>();
            long at = HeaderBytes;
            byte[] entry = new byte[EntryBytes];
            while (Next(handle, at, length, entry) is { } stored)
            {
                latest[stored.Id] = (stored, at);
                at += stored.Bytes;
            }

            foreach (var (id, key) in keys)
            {
                if (!latest.TryGetValue(id, out var kept) || kept.Stored.Key != key) continue;
                byte[] packed = new byte[kept.Stored.SmallBytes];
                if (RandomAccess.Read(handle, packed, kept.At + EntryBytes + kept.Stored.ShowsBytes) != packed.Length) continue;
                if (Unpack(packed, kept.Stored.SmallWidth, kept.Stored.SmallHeight) is { } picture) found[id] = picture;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return found;
    }

    private static bool Known(SafeFileHandle handle, long length)
    {
        Span<byte> header = stackalloc byte[HeaderBytes];
        return length >= HeaderBytes && RandomAccess.Read(handle, header, 0) == HeaderBytes &&
               BinaryPrimitives.ReadUInt32LittleEndian(header) == Magic && BinaryPrimitives.ReadUInt16LittleEndian(header[4..]) == Version &&
               BinaryPrimitives.ReadUInt16LittleEndian(header[6..]) == MapThumbnails.Width && BinaryPrimitives.ReadUInt16LittleEndian(header[8..]) == MapThumbnails.Height;
    }

    private static Stored? Next(SafeFileHandle handle, long at, long length, byte[] entry)
    {
        if (at + EntryBytes > length || RandomAccess.Read(handle, entry, at) != EntryBytes || BinaryPrimitives.ReadUInt32LittleEndian(entry) != Mark) return null;
        var stored = new Stored(BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(4)),
            new ThumbnailKey(BinaryPrimitives.ReadInt64LittleEndian(entry.AsSpan(8)), BinaryPrimitives.ReadInt64LittleEndian(entry.AsSpan(16)),
                             BinaryPrimitives.ReadInt16LittleEndian(entry.AsSpan(24)), BinaryPrimitives.ReadInt16LittleEndian(entry.AsSpan(26)),
                             BinaryPrimitives.ReadInt64LittleEndian(entry.AsSpan(44)), BinaryPrimitives.ReadInt64LittleEndian(entry.AsSpan(52))),
            BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(28)), BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(30)),
            BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(32)), BinaryPrimitives.ReadUInt16LittleEndian(entry.AsSpan(34)),
            BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(60)), BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(36)),
            BinaryPrimitives.ReadInt32LittleEndian(entry.AsSpan(40)));
        return stored.ShowsBytes < 0 || stored.SmallBytes < 0 || stored.LargeBytes < 0 || at + EntryBytes + stored.ShowsBytes + stored.SmallBytes + stored.LargeBytes > length ||
               stored.SmallWidth is 0 or > MapThumbnails.SmallWidth || stored.SmallHeight is 0 or > MapThumbnails.SmallHeight ? null : stored;
    }

    public Picture? Large(int id)
    {
        Entry entry;
        byte[] bytes;
        lock (_lock)
        {
            if (_closed || !_entries.TryGetValue(id, out entry)) return null;
            bytes = new byte[entry.Bytes];
            try
            {
                if (RandomAccess.Read(_handle, bytes, entry.At) != bytes.Length) return null;
            }
            catch (IOException) { return null; }
        }
        int smallBytes = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(36)), largeBytes = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(40));
        int showsBytes = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(60));
        if (showsBytes < 0 || smallBytes < 0 || largeBytes < 0 || EntryBytes + (long)showsBytes + smallBytes + largeBytes != bytes.Length) return null;
        return Unpack(bytes.AsSpan(EntryBytes + showsBytes + smallBytes, largeBytes), entry.Width, entry.Height);
    }

    public void Add(int id, ThumbnailKey key, string shows, Picture large, Picture small)
    {
        byte[] showsBytes = Encoding.UTF8.GetBytes(shows), smallBytes = Pack(small), largeBytes = Pack(large);
        byte[] bytes = new byte[EntryBytes + showsBytes.Length + smallBytes.Length + largeBytes.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, Mark);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), id);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(8), key.Length);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(16), key.Time);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(24), (short)key.X);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), (short)key.Y);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), (ushort)large.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(30), (ushort)large.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(32), (ushort)small.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(34), (ushort)small.Height);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(36), smallBytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), largeBytes.Length);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(44), key.Records);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(52), key.Pictures);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(60), showsBytes.Length);
        showsBytes.CopyTo(bytes, EntryBytes);
        smallBytes.CopyTo(bytes, EntryBytes + showsBytes.Length);
        largeBytes.CopyTo(bytes, EntryBytes + showsBytes.Length + smallBytes.Length);
        lock (_lock)
        {
            if (_closed) return;
            RandomAccess.Write(_handle, bytes, _end);
            if (_entries.TryGetValue(id, out var before)) _stale += before.Bytes;
            _entries[id] = new Entry(key, _end, bytes.Length, large.Width, large.Height);
            _end += bytes.Length;
        }
    }

    public void Tidy(Func<int, ThumbnailKey, bool> wanted)
    {
        lock (_lock)
        {
            if (_closed) return;
            long unwanted = _stale;
            foreach (var (id, entry) in _entries)
                if (!wanted(id, entry.Key)) unwanted += entry.Bytes;
            if (unwanted < 1 << 20 || unwanted * 3 < _end) return;
            long to = HeaderBytes;
            byte[] bytes = [];
            foreach (var (id, entry) in _entries.OrderBy(e => e.Value.At).ToList())
            {
                if (!wanted(id, entry.Key))
                {
                    _entries.Remove(id);
                    continue;
                }
                if (bytes.Length < entry.Bytes) bytes = new byte[entry.Bytes];
                RandomAccess.Read(_handle, bytes.AsSpan(0, entry.Bytes), entry.At);
                RandomAccess.Write(_handle, bytes.AsSpan(0, entry.Bytes), to);
                _entries[id] = entry with { At = to };
                to += entry.Bytes;
            }
            RandomAccess.SetLength(_handle, to);
            (_end, _stale) = (to, 0);
        }
    }

    private static byte[] Pack(Picture picture)
    {
        byte[] raw = new byte[picture.Pixels.Length * 3];
        for (int i = 0; i < picture.Pixels.Length; i++)
        {
            uint pixel = picture.Pixels[i];
            (raw[i * 3], raw[i * 3 + 1], raw[i * 3 + 2]) = ((byte)pixel, (byte)(pixel >> 8), (byte)(pixel >> 16));
        }
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, leaveOpen: true)) deflate.Write(raw);
        return packed.ToArray();
    }

    private static Picture? Unpack(ReadOnlySpan<byte> packed, int width, int height)
    {
        byte[] raw = new byte[width * height * 3];
        try
        {
            using var deflate = new DeflateStream(new MemoryStream(packed.ToArray()), CompressionMode.Decompress);
            deflate.ReadExactly(raw);
        }
        catch (Exception ex) when (LcfIO.Failed(ex)) { return null; }
        var pixels = new uint[width * height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (uint)(raw[i * 3] | raw[i * 3 + 1] << 8 | raw[i * 3 + 2] << 16) | 0xFF000000;
        return new Picture(width, height, pixels);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_closed) return;
            _closed = true;
            _handle.Dispose();
            _claim?.Dispose();
        }
    }
}
