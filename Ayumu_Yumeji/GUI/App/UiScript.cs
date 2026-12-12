using System.Globalization;
using System.Numerics;
using Hexa.NET.ImGui;

namespace Ayumu_Yumeji.GUI;

internal sealed class UiScript
{
    private readonly record struct Beat(Vector2? Move = null, int Button = -1, bool Down = false, ImGuiKey Key = ImGuiKey.None, bool KeyDown = false,
                                        string? Text = null, float Wheel = 0f, double Wait = 0, string? Shot = null);

    private readonly Queue<Beat> _beats = [];
    private Vector2 _at = new(-1f, -1f);
    private double _waitUntil;

    public bool Done => _beats.Count == 0;

    public UiScript(string script)
    {
        foreach (string raw in script.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = raw.IndexOf(':');
            string what = colon < 0 ? raw : raw[..colon], rest = colon < 0 ? "" : raw[(colon + 1)..];
            float[] n = what is "text" or "key" or "shot" or "pick" ? [] : [.. rest.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, CultureInfo.InvariantCulture))];
            switch (what)
            {
                case "move": _beats.Enqueue(new Beat(Move: new Vector2(n[0], n[1]))); break;
                case "click": Click(new Vector2(n[0], n[1]), 0, 1); break;
                case "rclick": Click(new Vector2(n[0], n[1]), 1, 1); break;
                case "dclick": Click(new Vector2(n[0], n[1]), 0, 2); break;
                case "sclick": Click(new Vector2(n[0], n[1]), 0, 1, ImGuiKey.ModShift); break;
                case "cclick": Click(new Vector2(n[0], n[1]), 0, 1, ImGuiKey.ModCtrl); break;
                case "drag":
                    Vector2 from = new(n[0], n[1]), to = new(n[2], n[3]);
                    _beats.Enqueue(new Beat(Move: from));
                    _beats.Enqueue(new Beat(Button: 0, Down: true));
                    for (int i = 1; i <= 12; i++) _beats.Enqueue(new Beat(Move: Vector2.Lerp(from, to, i / 12f)));
                    _beats.Enqueue(new Beat(Button: 0, Down: false));
                    break;
                case "wheel": _beats.Enqueue(new Beat(Wheel: n[0])); break;
                case "text": _beats.Enqueue(new Beat(Text: rest)); break;
                case "key":
                    string[] parts = rest.Split('+');
                    var mods = parts[..^1].Select(m => m switch { "Ctrl" => ImGuiKey.ModCtrl, "Shift" => ImGuiKey.ModShift, _ => ImGuiKey.ModAlt }).ToArray();
                    var key = Enum.Parse<ImGuiKey>(parts[^1]);
                    foreach (var mod in mods) _beats.Enqueue(new Beat(Key: mod, KeyDown: true));
                    _beats.Enqueue(new Beat(Key: key, KeyDown: true));
                    _beats.Enqueue(new Beat(Key: key, KeyDown: false));
                    foreach (var mod in mods) _beats.Enqueue(new Beat(Key: mod, KeyDown: false));
                    break;
                case "wait": _beats.Enqueue(new Beat(Wait: n[0])); break;
                case "shot": _beats.Enqueue(new Beat(Shot: rest)); break;
                case "pick": NativeDialogs.Scripted.Enqueue(rest); break;
                default: throw new FormatException($"The script has no step called {what}.");
            }
            for (int i = 0; i < 3; i++) _beats.Enqueue(new Beat());
        }
    }

    private void Click(Vector2 at, int button, int times, ImGuiKey held = ImGuiKey.None)
    {
        _beats.Enqueue(new Beat(Move: at));
        _beats.Enqueue(new Beat());
        if (held != ImGuiKey.None) _beats.Enqueue(new Beat(Key: held, KeyDown: true));
        for (int i = 0; i < times; i++)
        {
            _beats.Enqueue(new Beat(Button: button, Down: true));
            _beats.Enqueue(new Beat(Button: button, Down: false));
        }
        if (held != ImGuiKey.None) _beats.Enqueue(new Beat(Key: held, KeyDown: false));
    }

    public string? Play(ImGuiIOPtr io, double now)
    {
        if (_at.X >= 0f) io.AddMousePosEvent(_at.X, _at.Y);
        if (_beats.Count == 0 || now < _waitUntil) return null;
        var beat = _beats.Dequeue();
        if (beat.Move is { } to)
        {
            _at = to;
            io.AddMousePosEvent(to.X, to.Y);
        }
        if (beat.Button >= 0) io.AddMouseButtonEvent(beat.Button, beat.Down);
        if (beat.Key != ImGuiKey.None) io.AddKeyEvent(beat.Key, beat.KeyDown);
        if (beat.Text != null) io.AddInputCharactersUTF8(beat.Text);
        if (beat.Wheel != 0f) io.AddMouseWheelEvent(0f, beat.Wheel);
        if (beat.Wait > 0) _waitUntil = now + beat.Wait;
        return beat.Shot;
    }
}
