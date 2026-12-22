using System.Diagnostics;
using System.Runtime.InteropServices;
using Hexa.NET.SDL3;

namespace Ayumu_Yumeji.GUI;

internal sealed unsafe partial class DisplayVBlank : IDisposable
{
    private bool _held;
    private long _shown;

    public long ShowAt => 0;
    public string Device { get; private set; } = "";
    public double RefreshHz { get; private set; }
    public int Top { get; private set; }
    public int Height { get; private set; }
    public double CutOffMs => double.NaN;
    public int Divider => 1;
    public string Compositor => "";
    public double FrameCostMs { get; private set; }

    public void Drawn(long ticks) => FrameCostMs = ticks * 1000.0 / Stopwatch.Frequency;

    public bool Follow(SDLWindowPtr window)
    {
        uint display = SDL.GetDisplayForWindow(window);
        SDLRect bounds = default;
        if (SDL.GetDisplayBounds(display, &bounds)) (Top, Height) = (bounds.Y, bounds.H);
        SDLDisplayMode* mode = SDL.GetCurrentDisplayMode(display);
        RefreshHz = mode != null && mode->RefreshRate is >= 1 and <= 100_000 ? mode->RefreshRate : 60;
        Device = Marshal.PtrToStringUTF8((nint)SDL.GetDisplayName(display)) ?? "the display";
        return _held = SDL.GLSetSwapInterval(1);
    }

    public bool Wait(int timeoutMs)
    {
        long now = Stopwatch.GetTimestamp(), since = now - _shown;
        _shown = now;
        return _held && since > Stopwatch.Frequency / RefreshHz * 0.5;
    }

    public ulong UntilHandOver() => 0;

    public void Dispose() { }
}
