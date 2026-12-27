using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using Hexa.NET.ImGui.Backends.OpenGL3;
using Hexa.NET.ImGui.Backends.SDL3;
using Hexa.NET.OpenGL;
using Hexa.NET.SDL3;
using SDLWindow = Hexa.NET.ImGui.Backends.SDL3.SDLWindow;
using SDLWindowPtr = Hexa.NET.SDL3.SDLWindowPtr;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed unsafe partial class AppWindow(Logger log) : IDisposable
{
    private const float MostStartScale = 1.5f;
    private const int StartWidth = 1320, StartHeight = 880, RoomAround = 80;

    private SDLGLContext _context;
    private ImGuiContextPtr _gui;
    private DrawDataRenderer? _renderer;
    private bool _sdlBackend, _openGLBackend, _rounded;
    private float _scale;
    private ThemeColors _colors;

    public SDLWindowPtr Handle { get; private set; }
    public uint Id { get; private set; }
    public GL Gl { get; private set; } = null!;

    private SDLWindowFlags Flags => (SDLWindowFlags)SDL.GetWindowFlags(Handle);

    public bool Minimized => (Flags & SDLWindowFlags.Minimized) != 0;

    private bool FillsScreen => (Flags & (SDLWindowFlags.Maximized | SDLWindowFlags.Fullscreen)) != 0;

    public void Restore()
    {
        if (Minimized) SDL.RestoreWindow(Handle);
    }

    public string? Open(int width, int height)
    {
        SDL.SetHint(SDL.SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH, "1");
        if (!SDL.Init((uint)(SDLInitFlags.Events | SDLInitFlags.Video))) return "Could not initialize SDL: " + SDL.GetErrorS();
        float primary = SDL.GetDisplayContentScale(SDL.GetPrimaryDisplay());
        float scale = Platform.SizesOpenWindow || primary <= 0f ? 1f : MathF.Min(primary, MostStartScale);

        _gui = ImGui.CreateContext();
        ImGui.SetCurrentContext(_gui);
        var io = ImGui.GetIO();
        io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
        io.IniFilename = null;
        Fonts.Setup(io, log);

        using (var format = WindowPixelFormat.Find())
            if (!Create(scale, format.Source, width, height) && (format.Source == 0 || !Create(scale, 0, width, height)))
                return "Could not open the window: " + SDL.GetErrorS();
        Id = SDL.GetWindowID(Handle);
        AppIcon.Apply(Handle);
        Platform.AfterStart();

        float shown = DisplayScale();
        if (Platform.SizesOpenWindow && width <= 0 && shown > 1f) StartLarger(MathF.Min(shown, MostStartScale));
        Style(shown, AppSettings.ReadyThemes[0].Colors, rounded: false);
        return StartDrawing();
    }

    private bool Create(float scale, nint source, int width, int height)
    {
        Platform.BeforeWindow();
        var start = StartSize(SDL.GetPrimaryDisplay(), scale);
        uint props = SDL.CreateProperties();
        SDL.SetStringProperty(props, SDL.SDL_PROP_WINDOW_CREATE_TITLE_STRING, AppInfo.Name);
        SDL.SetNumberProperty(props, SDL.SDL_PROP_WINDOW_CREATE_WIDTH_NUMBER, width > 0 ? width : start.Width);
        SDL.SetNumberProperty(props, SDL.SDL_PROP_WINDOW_CREATE_HEIGHT_NUMBER, height > 0 ? height : start.Height);
        SDL.SetNumberProperty(props, SDL.SDL_PROP_WINDOW_CREATE_FLAGS_NUMBER,
                              (long)(SDLWindowFlags.Resizable | SDLWindowFlags.Opengl | SDLWindowFlags.HighPixelDensity));
        if (source != 0) SDL.SetPointerProperty(props, SDL.SDL_PROP_WINDOW_CREATE_WIN32_PIXEL_FORMAT_HWND_POINTER, (void*)source);
        Handle = SDL.CreateWindowWithProperties(props);
        SDL.DestroyProperties(props);
        if (Handle.Handle == null) return false;
        _context = SDL.GLCreateContext(Handle);
        if (_context.Handle != 0) return true;
        SDL.DestroyWindow(Handle);
        Handle = default;
        return false;
    }

    private static (int Width, int Height) StartSize(uint display, float scale)
    {
        float width = StartWidth * scale, height = StartHeight * scale, around = RoomAround * scale;
        SDLRect usable = default;
        if (SDL.GetDisplayUsableBounds(display, ref usable) && usable is { W: > 0, H: > 0 })
            (width, height) = (MathF.Min(width, usable.W - around), MathF.Min(height, usable.H - around));
        return ((int)MathF.Max(width, StartOptions.LeastWidth), (int)MathF.Max(height, StartOptions.LeastHeight));
    }

    private void StartLarger(float scale)
    {
        if (FillsScreen) return;
        uint display = SDL.GetDisplayForWindow(Handle);
        var (width, height) = StartSize(display, scale);
        int middle = (int)(SDL.SDL_WINDOWPOS_CENTERED_MASK | display);
        SDL.SetWindowSize(Handle, width, height);
        SDL.SetWindowPosition(Handle, middle, middle);
    }

    private string? StartDrawing()
    {
        // Some drivers busy-wait on vsync. DisplayVBlank paces the frames instead.
        SDL.GLSetSwapInterval(0);

        ImGuiImplSDL3.SetCurrentContext(_gui);
        _sdlBackend = ImGuiImplSDL3.InitForOpenGL((SDLWindow*)Handle.Handle, (void*)_context.Handle);
        if (!_sdlBackend) return "Could not initialize the ImGui SDL3 backend.";

        Gl = new GL(new BindingsContext(Handle, _context));
        LogGraphics();
        _renderer = DrawDataRenderer.TryCreate(Gl, log);
        if (_renderer != null)
        {
            CardTiles.Start(Gl, log);
            return null;
        }
        ImGuiImplOpenGL3.SetCurrentContext(_gui);
        _openGLBackend = ImGuiImplOpenGL3.Init(Platform.BackendShaderVersion);
        return _openGLBackend ? null : "Could not initialize the ImGui OpenGL3 backend.";
    }

    private void LogGraphics()
    {
        string Text(GLStringName name) => Marshal.PtrToStringUTF8((nint)Gl.GetString(name)) ?? "?";
        string marked = WindowPixelFormat.MarkedSrgb(Handle) switch
        {
            true => ", window marked sRGB",
            false => ", linear window: dark colors turn gray if Windows' \"Automatically manage color for apps\" is on",
            null => "",
        };
        log.Log($"Graphics: {Text(GLStringName.Renderer)} ({Text(GLStringName.Vendor)}), OpenGL {Text(GLStringName.Version)}{marked}.");
    }

    private float DisplayScale()
    {
        float scale = SDL.GetWindowDisplayScale(Handle), density = SDL.GetWindowPixelDensity(Handle);
        return scale <= 0f ? 1f : density > 0f ? scale / density : scale;
    }

    private void Resize(float ratio)
    {
        if (FillsScreen) return;
        int width = 0, height = 0;
        if (!SDL.GetWindowSize(Handle, ref width, ref height) || width <= 0 || height <= 0) return;
        uint display = SDL.GetDisplayForWindow(Handle);
        (width, height) = ((int)MathF.Round(width * ratio), (int)MathF.Round(height * ratio));
        SDL.SetWindowSize(Handle, width, height);
        KeepMiddleOn(display, width, height);
    }

    private void KeepMiddleOn(uint display, int width, int height)
    {
        int x = 0, y = 0;
        SDLRect screen = default;
        if (!SDL.GetWindowPosition(Handle, ref x, ref y) || !SDL.GetDisplayBounds(display, ref screen) || screen is not { W: > 0, H: > 0 }) return;
        int left = Math.Clamp(x, screen.X - width / 2, screen.X + screen.W - 1 - width / 2);
        int top = Math.Clamp(y, screen.Y - height / 2, screen.Y + screen.H - 1 - height / 2);
        if ((left, top) != (x, y)) SDL.SetWindowPosition(Handle, left, top);
    }

    private void Style(float scale, ThemeColors colors, bool rounded)
    {
        (_scale, _colors, _rounded) = (scale, colors, rounded);
        Theme.Apply(ImGui.GetStyle(), colors, scale, rounded);
    }

    public void Rescale()
    {
        float next = DisplayScale();
        if (MathF.Abs(next - _scale) <= 0.01f) return;
        Resize(next / _scale);
        Style(next, _colors, _rounded);
    }

    public void Restyle(ThemeColors colors, bool rounded)
    {
        if (colors != _colors || rounded != _rounded) Style(_scale, colors, rounded);
    }

    public void NewFrame()
    {
        // The theme's colours are already sRGB. A driver or overlay that enables this turns dark colours grey.
        Gl.Disable(GLEnableCap.FramebufferSrgb);
        var ground = Theme.Palette.Background;
        Gl.ClearColor(ground.X, ground.Y, ground.Z, 1f);
        Gl.Clear(GLClearBufferMask.ColorBufferBit);
        if (_openGLBackend) ImGuiImplOpenGL3.NewFrame();
        ImGuiImplSDL3.NewFrame();
    }

    public void Render(ImDrawDataPtr data) => Render(_renderer, data);

    private static void Render(DrawDataRenderer? renderer, ImDrawDataPtr data)
    {
        if (renderer != null) renderer.Render(data);
        else ImGuiImplOpenGL3.RenderDrawData(data);
    }

    public void Dispose()
    {
        CardTiles.Stop();
        _renderer?.Dispose();
        if (_openGLBackend) ImGuiImplOpenGL3.Shutdown();
        if (_sdlBackend) ImGuiImplSDL3.Shutdown();
        if (_gui.Handle != null) ImGui.DestroyContext(_gui);
        Gl?.Dispose();
        if (_context.Handle != 0) SDL.GLDestroyContext(_context);
        if (Handle.Handle != null) SDL.DestroyWindow(Handle);
        Platform.BeforeQuit();
        SDL.Quit();
    }
}
