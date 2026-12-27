using System.Buffers.Binary;
using Hexa.NET.SDL3;
using NLayer;

namespace Ayumu_Yumeji.GUI;

internal abstract partial class SampleSource
{
    public long LoopFrom { get; protected init; }

    public static SampleSource? Of(byte[] file)
    {
        ReadOnlySpan<byte> head = file.AsSpan(0, Math.Min(64, file.Length));
        if (head.StartsWith("RIFF"u8))
            return WaveUnpacker.Chunks(file) is ({ } format, { } data) && BinaryPrimitives.ReadUInt16LittleEndian(format) is 0x50 or 0x55 ? new Mp3Source(data) : WaveSource.Load(file);
        if (Ogg(file) is { } ogg) return ogg;
        if (head.StartsWith("fLaC"u8)) return new FlacSource(file);
        return head.StartsWith("ID3"u8) || file.AsSpan(0, Math.Min(4096, file.Length)).IndexOf((byte)0xFF) >= 0 ? new Mp3Source(file) : null;
    }

    public static string Problem(Exception ex) =>
        ex is IOException and not EndOfStreamException or UnauthorizedAccessException or InvalidDataException ? ex.Message
            : SoundPlayer.Unplayable;
}

internal sealed class Mp3Source : DecodedSource
{
    private readonly byte[] _file;
    private MpegFile _mp3;

    public Mp3Source(byte[] file) : this(file, new MpegFile(new MemoryStream(file, writable: false))) { }

    private Mp3Source(byte[] file, MpegFile mp3) : base(mp3.Channels) =>
        (_file, _mp3, Rate, Frames) = (file, mp3, mp3.SampleRate, (long)(mp3.Duration.TotalSeconds * mp3.SampleRate));

    protected override int Decode(Span<float> samples) => Math.Max(0, _mp3.ReadSamples(samples));

    public override void Rewind()
    {
        _mp3.Dispose();
        _mp3 = new MpegFile(new MemoryStream(_file, writable: false));
    }
}

internal sealed unsafe class WaveSource : SampleSource
{
    private readonly float[] _stereo;
    private int _at;

    private WaveSource(float[] stereo, int rate) => (_stereo, Rate, Frames) = (stereo, rate, stereo.Length / 2);

    public static WaveSource? Load(byte[] file)
    {
        SDLAudioSpec spec = default;
        byte* sound = null, wide = null;
        uint length = 0;
        fixed (byte* start = file)
            if (!SDL.LoadWAVIO(SDL.IOFromConstMem(start, (nuint)file.Length), true, &spec, &sound, &length)) return null;
        var plain = new SDLAudioSpec(SDLAudioFormat.F32Le, 2, spec.Freq);
        int size = 0;
        bool converted = SDL.ConvertAudioSamples(&spec, sound, (int)length, &plain, &wide, &size);
        SDL.Free(sound);
        if (!converted) return null;
        float[] stereo = new Span<float>(wide, size / sizeof(float)).ToArray();
        SDL.Free(wide);
        return new WaveSource(stereo, spec.Freq);
    }

    public override int Read(Span<float> stereo)
    {
        var next = _stereo.AsSpan(_at, Math.Min(stereo.Length, _stereo.Length - _at));
        next.CopyTo(stereo);
        _at += next.Length;
        return next.Length;
    }

    public override void Rewind() => _at = 0;
}
