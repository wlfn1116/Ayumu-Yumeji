using NVorbis;
using NVorbis.Contracts;
using NVorbis.Ogg;
using IPacketProvider = NVorbis.Contracts.IPacketProvider;

namespace Ayumu_Yumeji.GUI;

internal sealed class VorbisSource : DecodedSource
{
    private readonly StreamDecoder _vorbis;
    private long _heard;
    private bool _measured;

    public VorbisSource(byte[] file) : this(Open(file)) { }

    private VorbisSource(StreamDecoder vorbis) : base(vorbis.Channels) =>
        (_vorbis, Rate, Frames) = (vorbis, vorbis.SampleRate, Math.Max(0, vorbis.TotalSamples));

    private static StreamDecoder Open(byte[] file)
    {
        StreamDecoder? vorbis = null;
        var ogg = new ContainerReader(new MemoryStream(file, writable: false), closeOnDispose: true)
        {
            NewStreamCallback = packets =>
            {
                vorbis = new StreamDecoder(new Packets(packets));
                return true;
            },
        };
        return ogg.TryInit() && vorbis != null ? vorbis : throw new InvalidDataException(SoundPlayer.Unplayable);
    }

    protected override int Decode(Span<float> samples)
    {
        int frames = samples.Length / Channels;
        if (Frames > 0) frames = (int)Math.Clamp(Frames - _heard, 0, frames);
        int read = _vorbis.Read(samples, 0, frames * Channels);
        _heard += read / Channels;
        if (!_measured) Frames = Math.Max(0, _vorbis.TotalSamples - _vorbis.SamplePosition + _heard);
        return read;
    }

    public override void Rewind()
    {
        _vorbis.SeekTo(0);
        (_heard, _measured) = (0, true);
    }

    // NVorbis 0.10.5 loops forever when the last packet ends before the sound it has already given, so that end is hidden from it.
    private sealed class Packets(IPacketProvider packets) : IPacketProvider
    {
        public bool CanSeek => packets.CanSeek;
        public int StreamSerial => packets.StreamSerial;

        public IPacket GetNextPacket()
        {
            var next = packets.GetNextPacket();
            if (next is DataPacket { IsEndOfStream: true } last) last.GranulePosition = null;
            return next;
        }

        public IPacket PeekNextPacket() => packets.PeekNextPacket();
        public long GetGranuleCount() => packets.GetGranuleCount();
        public long SeekTo(long position, int preRoll, GetPacketGranuleCount count) => packets.SeekTo(position, preRoll, count);
    }
}
