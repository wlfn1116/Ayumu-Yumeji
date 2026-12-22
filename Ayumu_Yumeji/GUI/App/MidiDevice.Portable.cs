using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.GUI;

internal sealed class MidiDevice
{
    private const string Audio = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    private const uint Apple = 0x6170706C, Output = 0x61756F75, DefaultOutput = 0x64656620, Instrument = 0x61756D75, BuiltInSounds = 0x646C7320;

    [StructLayout(LayoutKind.Sequential)]
    private struct Description
    {
        public uint Type, SubType, Maker, Flags, Mask;
    }

    [DllImport(Audio)] private static extern int NewAUGraph(out nint graph);
    [DllImport(Audio)] private static extern int DisposeAUGraph(nint graph);
    [DllImport(Audio)] private static extern int AUGraphAddNode(nint graph, in Description description, out int node);
    [DllImport(Audio)] private static extern int AUGraphConnectNodeInput(nint graph, int from, uint output, int to, uint input);
    [DllImport(Audio)] private static extern int AUGraphOpen(nint graph);
    [DllImport(Audio)] private static extern int AUGraphNodeInfo(nint graph, int node, nint description, out nint unit);
    [DllImport(Audio)] private static extern int AUGraphInitialize(nint graph);
    [DllImport(Audio)] private static extern int AUGraphStart(nint graph);
    [DllImport(Audio)] private static extern int AUGraphStop(nint graph);
    [DllImport(Audio)] private static extern int MusicDeviceMIDIEvent(nint unit, uint status, uint first, uint second, uint offset);
    [DllImport(Audio)] private static extern int MusicDeviceSysEx(nint unit, byte[] data, uint length);

    private readonly nint _graph, _unit;

    private MidiDevice(nint graph, nint unit) => (_graph, _unit) = (graph, unit);

    public static MidiDevice? Open()
    {
        if (!OperatingSystem.IsMacOS() || NewAUGraph(out nint graph) != 0) return null;
        nint unit = 0;
        bool ready = AUGraphAddNode(graph, new Description { Type = Instrument, SubType = BuiltInSounds, Maker = Apple }, out int instrument) == 0 &&
                     AUGraphAddNode(graph, new Description { Type = Output, SubType = DefaultOutput, Maker = Apple }, out int output) == 0 &&
                     AUGraphConnectNodeInput(graph, instrument, 0, output, 0) == 0 && AUGraphOpen(graph) == 0 &&
                     AUGraphNodeInfo(graph, instrument, 0, out unit) == 0 && AUGraphInitialize(graph) == 0 && AUGraphStart(graph) == 0;
        if (ready) return new MidiDevice(graph, unit);
        DisposeAUGraph(graph);
        return null;
    }

    public void Close()
    {
        AUGraphStop(_graph);
        DisposeAUGraph(_graph);
    }

    public void Send(uint message) => MusicDeviceMIDIEvent(_unit, message & 0xFF, message >> 8 & 0x7F, message >> 16 & 0x7F, 0);

    public void SendLong(byte[] bytes) => MusicDeviceSysEx(_unit, bytes, (uint)bytes.Length);
}
