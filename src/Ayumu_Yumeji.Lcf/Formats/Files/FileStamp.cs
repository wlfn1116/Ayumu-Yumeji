namespace Ayumu_Yumeji.Lcf;

public readonly record struct FileStamp(long Length, DateTime WrittenUtc)
{
    public static readonly FileStamp None = new(-1, default);

    public bool Exists => Length >= 0;

    public static FileStamp Of(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? new FileStamp(info.Length, info.LastWriteTimeUtc) : None;
    }

    public static FileStamp Of(string path, string? under) => Of(ReadFrom(path, under));

    public static string ReadFrom(string path, string? under) => under == null || File.Exists(path) ? path : under;

    public static byte[] Read(string path, out FileStamp stamp)
    {
        byte[] bytes = [];
        int length = Read(path, ref bytes, out stamp).Length;
        return length == bytes.Length ? bytes : bytes[..length];
    }

    internal static ReadOnlyMemory<byte> Read(string path, ref byte[] buffer, out FileStamp stamp)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = RandomAccess.GetLength(handle);
        if (length > Array.MaxLength) throw new IOException($"{Path.GetFileName(path)} is too large to read.");
        if (length > buffer.Length) buffer = GC.AllocateUninitializedArray<byte>((int)Math.Clamp(2L * buffer.Length, length, Array.MaxLength));
        int read = 0;
        while (read < length && RandomAccess.Read(handle, buffer.AsSpan(read, (int)length - read), read) is > 0 and int n) read += n;
        stamp = new FileStamp(length, File.GetLastWriteTimeUtc(handle));
        return buffer.AsMemory(0, read);
    }
}
