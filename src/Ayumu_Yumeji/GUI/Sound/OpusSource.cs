using System.Buffers.Binary;
using Concentus;
using Concentus.Oggfile;
using Concentus.Structs;

namespace Ayumu_Yumeji.GUI;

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
        Frames = _opus.GranuleCount - Start(Open(file)) - _padding;
        if (Frames <= 0) throw Damaged;
        _done = -_padding * 2L;
    }

    private static InvalidDataException Damaged => new("The Opus file is damaged.");

    private static OpusOggReadStream Open(byte[] file) => new(OpusCodecFactory.CreateDecoder(OpusRate, 2), new MemoryStream(file, writable: false));

    private static long Start(OpusOggReadStream opus)
    {
        long page = opus.PageGranulePosition, heard = 0;
        while (opus.HasNextPacket && opus.PageGranulePosition == page) heard += Math.Max(0, OpusPacketInfo.GetNumSamples(opus.ReadNextRawPacket(), OpusRate));
        return page <= opus.GranuleCount ? Math.Max(0, page - heard) : 0;
    }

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
