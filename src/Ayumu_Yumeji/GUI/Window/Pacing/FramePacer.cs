using System.Diagnostics;
using Hexa.NET.OpenGL;
using Hexa.NET.SDL3;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed class FramePacer(Logger log) : IDisposable
{
    private const double CutOffStep = 0.25;

    private readonly DisplayVBlank _vblank = new();
    private double _cutOff = double.NaN;
    private int _divider = 1;

    public void Follow(SDLWindowPtr window)
    {
        var followed = (_vblank.Device, _vblank.RefreshHz);
        if (!_vblank.Follow(window) || followed == (_vblank.Device, _vblank.RefreshHz)) return;
        Note($"{_vblank.Device} at {_vblank.RefreshHz:0.###} Hz{_vblank.Compositor}.");
        (_cutOff, _divider) = (double.NaN, 1);
    }

    public void Show(GL gl, long frameStart)
    {
        long waited = 0;
        if (_vblank.UntilHandOver() is > 0 and var untilHandOver)
        {
            gl.Flush();
            long from = Stopwatch.GetTimestamp();
            SDL.DelayNS(untilHandOver);
            waited = Stopwatch.GetTimestamp() - from;
        }
        gl.SwapBuffers();
        _vblank.Drawn(Stopwatch.GetTimestamp() - frameStart - waited);
        bool paced = _vblank.Wait();
        NoteCutOff();
        NoteDivider();
        if (paced) return;
        double budget = 1 / (_vblank.RefreshHz >= 1 ? _vblank.RefreshHz : 60), left = budget - Stopwatch.GetElapsedTime(frameStart).TotalSeconds;
        if (left > 0) SDL.DelayNS((ulong)(left * 1e9));
    }

    private void Note(string what) => log.LogDebug(DebugArea.Frames, "Frame pacing: " + what);

    private void NoteCutOff()
    {
        double cutOff = _vblank.CutOffMs;
        if (double.IsNaN(cutOff) || cutOff < _cutOff + CutOffStep) return;
        _cutOff = cutOff;
        Note($"{_vblank.Device} shows what a compositor tick composed at the first blank {cutOff:0.00} ms or more after it.");
    }

    private void NoteDivider()
    {
        int divider = _vblank.Divider;
        if (divider == _divider) return;
        _divider = divider;
        Note(divider == 1 ? $"a frame for every refresh of {_vblank.Device} again."
            : $"a frame every {divider} refreshes of {_vblank.Device}, as one takes {_vblank.FrameCostMs:0.00} ms to draw and swap.");
    }

    public void Dispose() => _vblank.Dispose();
}
