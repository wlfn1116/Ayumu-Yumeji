using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Hexa.NET.ImGui;
using Hexa.NET.SDL3;

namespace Ayumu_Yumeji.GUI;

internal static partial class Platform
{
    public const string ShaderVersion = "#version 330 core";
    public const string? BackendShaderVersion = ShaderVersion;
    public const bool SizesOpenWindow = true;

    private const string ObjectiveC = "/usr/lib/libobjc.dylib";
    private const int Control = (int)(SDL.SDL_KMOD_LCTRL | SDL.SDL_KMOD_RCTRL), Command = (int)SDL.SDL_KMOD_LGUI;

    public static readonly (string Name, string Url, string Text)[] MadeWith =
    [
        ("Concentus", "https://github.com/lostromb/concentus", "By Logan Stromberg, for Opus sounds; under the BSD 3-Clause License"),
        ("NLayer", "https://github.com/naudio/NLayer", "By Mark Heath and Andrew Ward, for MP3 sounds; under the MIT License"),
        ("NVorbis", "https://github.com/NVorbis/NVorbis", "By Andrew Ward, for Ogg Vorbis sounds; under the MIT License"),
        ("MeltySynth", "https://github.com/sinshu/meltysynth", "By Nobuaki Tanaka, for MIDI music; under the MIT License"),
        ("Lucide", "https://lucide.dev", "The icons on the buttons, by the Lucide contributors, under the ISC License, and by Cole Bemis, under the MIT License"),
        ("VL Gothic", "http://vlgothic.dicey.org", "The font for messages and code, by Daisuke Suzuki and the M+ Fonts Project, under the VL Gothic font licence"),
        ("TimGM6mb", "https://packages.debian.org/sid/timgm6mb-soundfont", "The instruments for MIDI music on Linux, by Tim Brechbill, under the GNU General Public License version 2"),
    ];

    private static bool _deleting;

    public static string FolderPlayersCanRead =>
        OperatingSystem.IsLinux() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache") : Path.GetTempPath();

    public static void BeforeWindow()
    {
        SDL.GLSetAttribute(SDLGLAttr.ContextMajorVersion, 3);
        SDL.GLSetAttribute(SDLGLAttr.ContextMinorVersion, 3);
        SDL.GLSetAttribute(SDLGLAttr.ContextProfileMask, (int)SDL.SDL_GL_CONTEXT_PROFILE_CORE);
        SDL.GLSetAttribute(SDLGLAttr.ContextFlags, (int)SDL.SDL_GL_CONTEXT_FORWARD_COMPATIBLE_FLAG);
    }

    public static void AfterStart()
    {
        if (OperatingSystem.IsMacOS()) FreeMenuKeys();
    }

    public static void AskBeforeShutdown(SDLWindowPtr window, Func<bool> unsaved) { }

    public static void BeforeQuit() => Voice.Finish();

    public static void Note(ref SDLEvent sdlEvent)
    {
        var type = (SDLEventType)sdlEvent.Type;
        if (type == SDLEventType.ClipboardUpdate) Clips.Changed();
        if (!OperatingSystem.IsMacOS() || type is not (SDLEventType.KeyDown or SDLEventType.KeyUp)) return;
        if (sdlEvent.Key.Scancode == SDLScancode.Space && (sdlEvent.Key.Mod & Control) != 0) sdlEvent.Key.Mod = (ushort)(sdlEvent.Key.Mod & ~Control | Command);
        if (sdlEvent.Key.Scancode != SDLScancode.Backspace) return;
        if (type == SDLEventType.KeyDown && sdlEvent.Key.Repeat == 0) _deleting = !ImGui.GetIO().WantTextInput;
        if (_deleting) (sdlEvent.Key.Scancode, sdlEvent.Key.Key) = (SDLScancode.Delete, (int)SDL.SDLK_DELETE);
    }

    public static string Keys(string text) =>
        !OperatingSystem.IsMacOS() ? text : MacKey().Replace(text, key => key.Value switch { "Ctrl" => "Cmd", "Alt" => "Option", _ => "Delete" });

    [GeneratedRegex(@"\bCtrl\b(?!\+(?:Shift\+)?(?:Tab|Space))|\bAlt\b|\bDel\b")]
    private static partial Regex MacKey();

    private static void FreeMenuKeys()
    {
        nint empty = Send(Class("NSString"), Selector("string")), menu = Send(Send(Class("NSApplication"), Selector("sharedApplication")), Selector("mainMenu"));
        for (nint i = Send(menu, Selector("numberOfItems")) - 1; i >= 0; i--)
        {
            nint submenu = Send(Send(menu, Selector("itemAtIndex:"), i), Selector("submenu"));
            for (nint j = Send(submenu, Selector("numberOfItems")) - 1; j >= 0; j--)
            {
                nint item = Send(submenu, Selector("itemAtIndex:"), j);
                if (Marshal.PtrToStringUTF8(Send(Send(item, Selector("keyEquivalent")), Selector("UTF8String"))) is "w" or "h") Send(item, Selector("setKeyEquivalent:"), empty);
            }
        }
    }

    [DllImport(ObjectiveC, EntryPoint = "objc_getClass")] private static extern nint Class([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(ObjectiveC, EntryPoint = "sel_registerName")] private static extern nint Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint receiver, nint selector);
    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint receiver, nint selector, nint argument);
}
