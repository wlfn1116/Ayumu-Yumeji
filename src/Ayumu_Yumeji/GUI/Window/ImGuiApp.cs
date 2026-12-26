using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using Hexa.NET.ImGui.Backends.SDL3;
using Hexa.NET.SDL3;
using SDLEvent = Hexa.NET.SDL3.SDLEvent;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;
using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed unsafe class ImGuiApp
{
    private const int SettleFrames = 40;
    private const double ScriptRest = 0.6;
    private const int MostUnseen = 5;
    private const double LongestUnseen = 0.01;

    private readonly StartOptions _options;
    private readonly UiScript? _script;
    private readonly long _started;
    private readonly AppWindow _window;
    private readonly MainWindow _main;
    private readonly FramePacer _pacer;
    private bool _exiting, _scaleChanged, _displayChanged;
    private int _settled, _unsettled;
    private long _unsettledSince;
    private long _restedSince, _scriptEnded;

    private ImGuiApp(StartOptions options, AppSettings settings, UiScript? script, long started, AppWindow window, Logger log)
    {
        (_options, _script, _started, _window, _pacer) = (options, script, started, window, new FramePacer(log));
        _main = new MainWindow(log, settings, DataFolder.Path, keepState: !options.Unattended, readOnly: options.ReadOnly);
        _main.Ask(options);
        Platform.AskBeforeShutdown(window.Handle, () => _main.Unsaved);
    }

    public static int Start(StartOptions options)
    {
        WindowPixelFormat.LoadDriver();
        var log = new Logger(toFile: true);
        Logger.Install(log);
        Installer? update = null;
        try { return Run(options, log, out update); }
        finally
        {
            log.Close();
            update?.Finish();
        }
    }

    private static int Run(StartOptions options, Logger log, out Installer? update)
    {
        update = null;
        var settings = AppSettings.Load(DataFolder.Path);
        if (OnDisk.Typed(options.GameFolder ?? "") is { Length: > 0 } folder) settings.GameFolder = Path.GetFullPath(folder);
        if (options.Tab != null) settings.ActiveTab = options.Tab;
        if (options.Map > 0) settings.MapId = options.Map;
        long started = Stopwatch.GetTimestamp();
        UiScript? script = null;
        if (options.Script != null && (script = UiScript.Read(options.Script, out string wrong)) == null)
        {
            log.LogError(wrong);
            return 2;
        }
        CrashLog.Watch(options.Unattended);

        using var window = new AppWindow(log);
        ImGuiApp? app = null;
        try
        {
            if (window.Open(options.Width, options.Height) is { } why)
            {
                log.LogError(why);
                if (!options.Unattended) NativeDialogs.ShowError($"{AppInfo.Name} could not start.\n\n{why}");
                return 1;
            }
            app = new ImGuiApp(options, settings, script, started, window, log);
            app.Run();
            update = app._main.Update;
            return 0;
        }
        catch (Exception ex)
        {
            CrashLog.Report(ex, log, options.Unattended);
            return 1;
        }
        finally { app?.Close(); }
    }

    private void Run()
    {
        _pacer.Follow(_window.Handle);
        Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
        using var times = FrameTimes.Asked();
        _restedSince = Stopwatch.GetTimestamp();
        while (!_exiting && !_main.Closing)
        {
            long start = Stopwatch.GetTimestamp();
            ReadEvents(start);
            if (_window.Minimized)
            {
                _main.AdvanceSounds();
                SDL.Delay(10);
                continue;
            }
            DrawFrame(times);
            if (UI.Settled()) _unsettled = 0;
            else if (_unsettled++ == 0) _unsettledSince = start;
            if (_unsettled > 0 && (_unsettled <= MostUnseen || Stopwatch.GetElapsedTime(_unsettledSince).TotalSeconds < LongestUnseen)) continue;
            _pacer.Show(_window.Gl, start);
        }
    }

    private void Close()
    {
        _pacer.Dispose();
        _main.OnShutdown();
    }

    private void ReadEvents(long now)
    {
        FileDrop.Clear();
        SDLEvent sdlEvent = default;
        while (SDL.PollEvent(ref sdlEvent))
        {
            Platform.Note(ref sdlEvent);
            ImGuiImplSDL3.ProcessEvent((Hexa.NET.ImGui.Backends.SDL3.SDLEvent*)&sdlEvent);
            var type = (SDLEventType)sdlEvent.Type;
            if (type is SDLEventType.KeyDown or SDLEventType.MouseButtonDown or SDLEventType.MouseWheel or SDLEventType.MouseMotion) _restedSince = now;
            bool ours = sdlEvent.Window.WindowID == _window.Id;
            switch (type)
            {
                case SDLEventType.Terminating:
                    _exiting = true;
                    break;
                case SDLEventType.Quit:
                case SDLEventType.WindowCloseRequested when ours:
                    _main.AskToClose();
                    if (!_main.Closing) _window.Restore();
                    break;
                case SDLEventType.WindowDisplayChanged or SDLEventType.WindowDisplayScaleChanged when ours:
                    (_scaleChanged, _displayChanged) = (true, true);
                    break;
                case SDLEventType.WindowMoved or SDLEventType.WindowResized when ours:
                case SDLEventType.DisplayAdded or SDLEventType.DisplayRemoved or SDLEventType.DisplayMoved or SDLEventType.DisplayOrientation:
                case SDLEventType.DisplayCurrentModeChanged or SDLEventType.DisplayDesktopModeChanged:
                    _displayChanged = true;
                    break;
                case SDLEventType.WindowFocusGained when ours:
                    _main.Refocused();
                    break;
                case SDLEventType.MouseButtonDown or SDLEventType.MouseButtonUp or SDLEventType.MouseWheel:
                case SDLEventType.KeyDown or SDLEventType.KeyUp or SDLEventType.TextInput:
                case SDLEventType.MouseMotion when sdlEvent.Motion.State != 0:
                    _main.NoteInput();
                    break;
                case SDLEventType.DropFile when sdlEvent.Drop.Data != null:
                    FileDrop.Set(Marshal.PtrToStringUTF8((nint)sdlEvent.Drop.Data) ?? "", new Vector2(sdlEvent.Drop.X, sdlEvent.Drop.Y));
                    break;
            }
        }
        if (ImGui.GetIO().MouseDelta != Vector2.Zero) _restedSince = now;
        MemoryReclaim.WhenIdle(Stopwatch.GetElapsedTime(_restedSince).TotalSeconds);
    }

    private void DrawFrame(FrameTimes? times)
    {
        _window.Gl.MakeCurrent();
        if (_displayChanged) _pacer.Follow(_window.Handle);
        if (_scaleChanged) _window.Rescale();
        (_displayChanged, _scaleChanged) = (false, false);
        _window.Restyle(_main.Colors, _main.RoundedCorners);
        _window.NewFrame();
        string? shot = PlayScript();
        ImGui.NewFrame();
        // ImGui only empties this layer when it sees the time move on, which it stops seeing once the app has run for many hours.
        ((ImGuiViewportP*)ImGui.GetMainViewport().Handle)->BgFgDrawListsLastTimeActive_1 = -1f;

        long began = Stopwatch.GetTimestamp();
        ImGui.PushItemFlag(ImGuiItemFlags.LiveEditOnInputScalar, true);
        _main.Draw();
        ImGui.PopItemFlag();
        ImGui.Render();
        long built = Stopwatch.GetTimestamp();
        _window.Render(ImGui.GetDrawData());
        times?.Add(began, built, Stopwatch.GetTimestamp());

        if (ScreenGrab.Take() is { } grab) _window.Grab(grab);
        if (shot != null) _window.SaveShot(shot);
        if (!Finished) return;
        if (_options.ShotFile is { } last) _window.SaveShot(last);
        _exiting = true;
    }

    private string? PlayScript()
    {
        if (_script == null || _main.Loading || ++_settled <= SettleFrames) return null;
        string? shot = _script.Play(ImGui.GetIO(), ImGui.GetTime());
        if (_script.Done && _scriptEnded == 0) _scriptEnded = Stopwatch.GetTimestamp();
        return shot;
    }

    private bool Finished => _script != null
        ? _scriptEnded != 0 && Stopwatch.GetElapsedTime(_scriptEnded).TotalSeconds >= ScriptRest
        : _options.ShotFile != null && !_main.Loading && Stopwatch.GetElapsedTime(_started).TotalSeconds >= _options.ShotAfter;
}
