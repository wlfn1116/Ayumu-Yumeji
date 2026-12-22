using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.GUI;

internal sealed class MidiDevice
{
    private const uint Mapper = uint.MaxValue, HeaderDone = 1, StillPlaying = 65;

    [DllImport("winmm.dll")] private static extern uint midiOutOpen(out nint device, uint id, nint callback, nint instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint midiOutShortMsg(nint device, uint message);
    [DllImport("winmm.dll")] private static extern uint midiOutPrepareHeader(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern uint midiOutLongMsg(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern uint midiOutUnprepareHeader(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern uint midiOutReset(nint device);
    [DllImport("winmm.dll")] private static extern uint midiOutClose(nint device);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint milliseconds);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint milliseconds);

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public nint Data;
        public uint Length, Recorded;
        public nint User;
        public uint Flags;
        public nint Next, Reserved;
        public uint Offset;
        public nint Reserved0, Reserved1, Reserved2, Reserved3, Reserved4, Reserved5, Reserved6, Reserved7;
    }

    private readonly nint _device;

    private MidiDevice(nint device) => _device = device;

    public static MidiDevice? Open()
    {
        if (midiOutOpen(out nint device, Mapper, 0, 0, 0) != 0) return null;
        timeBeginPeriod(1);
        return new MidiDevice(device);
    }

    public void Close()
    {
        midiOutReset(_device);
        midiOutClose(_device);
        timeEndPeriod(1);
    }

    public void Send(uint message) => midiOutShortMsg(_device, message);

    public unsafe void SendLong(byte[] bytes)
    {
        uint size = (uint)sizeof(Header);
        byte* block = (byte*)NativeMemory.AllocZeroed(size + (nuint)bytes.Length);
        var header = (Header*)block;
        header->Data = (nint)(block + size);
        header->Length = (uint)bytes.Length;
        bytes.CopyTo(new Span<byte>(block + size, bytes.Length));
        if (midiOutPrepareHeader(_device, (nint)header, size) == 0)
        {
            if (midiOutLongMsg(_device, (nint)header, size) == 0)
                for (int waited = 0; waited < 500 && (header->Flags & HeaderDone) == 0; waited++) Thread.Sleep(1);
            if (midiOutUnprepareHeader(_device, (nint)header, size) == StillPlaying)
            {
                midiOutReset(_device);
                midiOutUnprepareHeader(_device, (nint)header, size);
            }
        }
        NativeMemory.Free(block);
    }
}
