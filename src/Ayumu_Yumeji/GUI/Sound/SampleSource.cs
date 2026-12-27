namespace Ayumu_Yumeji.GUI;

internal abstract partial class SampleSource
{
    public int Rate { get; protected init; }
    public long Frames { get; protected init; }

    public abstract int Read(Span<float> stereo);
    public abstract void Rewind();

    public static SampleSource? Ogg(byte[] file)
    {
        ReadOnlySpan<byte> head = file.AsSpan(0, Math.Min(64, file.Length));
        if (!head.StartsWith("OggS"u8)) return null;
        return head.IndexOf("OpusHead"u8) >= 0 ? new OpusSource(file) : new VorbisSource(file);
    }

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
