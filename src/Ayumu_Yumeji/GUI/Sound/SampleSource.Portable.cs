using System.Buffers.Binary;
using Concentus;
using Concentus.Oggfile;
using Hexa.NET.SDL3;
using NLayer;
using NVorbis;

namespace Ayumu_Yumeji.GUI;

internal abstract class SampleSource
{
    public int Rate { get; protected init; }
    public long Frames { get; protected init; }
    public long LoopFrom { get; protected init; }

    public abstract int Read(Span<float> stereo);
    public abstract void Rewind();

    public static SampleSource? Of(byte[] file)
    {
        ReadOnlySpan<byte> head = file.AsSpan(0, Math.Min(64, file.Length));
        if (head.StartsWith("RIFF"u8))
            return WaveUnpacker.Chunks(file) is ({ } format, { } data) && BinaryPrimitives.ReadUInt16LittleEndian(format) is 0x50 or 0x55 ? new Mp3Source(data) : WaveSource.Load(file);
        if (head.StartsWith("OggS"u8)) return head.IndexOf("OpusHead"u8) >= 0 ? new OpusSource(file) : new VorbisSource(file);
        if (head.StartsWith("fLaC"u8)) return new FlacSource(file);
        return head.StartsWith("ID3"u8) || file.AsSpan(0, Math.Min(4096, file.Length)).IndexOf((byte)0xFF) >= 0 ? new Mp3Source(file) : null;
    }

    public static string Problem(Exception ex) =>
        ex is IOException and not EndOfStreamException or UnauthorizedAccessException or InvalidDataException ? ex.Message
            : "The file is damaged or isn't a sound this can play.";

    protected static int Widen(ReadOnlySpan<float> samples, int channels, Span<float> stereo)
    {
        int frames = samples.Length / channels, right = channels > 1 ? 1 : 0;
        for (int i = 0; i < frames; i++) (stereo[i * 2], stereo[i * 2 + 1]) = (samples[i * channels], samples[i * channels + right]);
        return frames * 2;
    }
}

internal abstract class DecodedSource(int channels) : SampleSource
{
    private float[] _samples = [];

    protected int Channels => channels;

    protected abstract int Decode(Span<float> samples);

    public override int Read(Span<float> stereo)
    {
        int wanted = stereo.Length / 2 * channels;
        if (_samples.Length < wanted) _samples = new float[wanted];
        return Widen(_samples.AsSpan(0, Decode(_samples.AsSpan(0, wanted))), channels, stereo);
    }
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

internal sealed class VorbisSource : DecodedSource
{
    private readonly VorbisReader _ogg;

    public VorbisSource(byte[] file) : this(new VorbisReader(new MemoryStream(file, writable: false))) { }

    private VorbisSource(VorbisReader ogg) : base(ogg.Channels) => (_ogg, Rate, Frames) = (ogg, ogg.SampleRate, ogg.TotalSamples);

    protected override int Decode(Span<float> samples) => _ogg.ReadSamples(samples);

    public override void Rewind() => _ogg.SeekTo(0);
}

internal sealed class OpusSource : SampleSource
{
    private const int OpusRate = 48000;
    private readonly byte[] _file;
    private readonly int _padding;
    private OpusOggReadStream _opus;
    private short[] _packet = [];
    private int _at;
    private long _done;

    public OpusSource(byte[] file)
    {
        (_file, _opus, Rate, _padding) = (file, Open(file), OpusRate, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(file.AsSpan().IndexOf("OpusHead"u8) + 10)));
        Frames = (long)Math.Round(_opus.TotalTime.TotalSeconds * OpusRate) - _padding;
        if (Frames <= 0) throw Damaged;
        _done = -_padding * 2L;
    }

    private static InvalidDataException Damaged => new("The Opus file is damaged.");

    private static OpusOggReadStream Open(byte[] file) => new(OpusCodecFactory.CreateDecoder(OpusRate, 2), new MemoryStream(file, writable: false));

    public override int Read(Span<float> stereo)
    {
        int done = 0;
        while (done < stereo.Length && _done < Frames * 2)
        {
            if (_at == _packet.Length)
            {
                if (!_opus.HasNextPacket) break;
                (_packet, _at) = (_opus.DecodeNextPacket() ?? (_opus.HasNextPacket ? throw Damaged : []), 0);
                continue;
            }
            if (_done++ >= 0) stereo[done++] = _packet[_at] / 32768f;
            _at++;
        }
        return done;
    }

    public override void Rewind() => (_opus, _packet, _at, _done) = (Open(_file), [], 0, -_padding * 2L);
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
