using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class SoundPlayer
{
    internal const string Unplayable = "The file is damaged or isn't a sound this can play.";

    private const double Settled = 0.3;

    private Sound _how = Sound.None;
    private Sound? _next;
    private double _nextSince;
    private bool _loop;
    private readonly Dictionary<uint, (Sound How, int Frame)> _shown = [];

    public string Path { get; private set; } = "";

    public bool Playing => Path.Length > 0;

    public Sound Playback { get; private set; } = Sound.None;

    public (TimeSpan At, TimeSpan Length) Time { get; private set; }

    public static int Master { get; set; } = 100;

    private int Heard => _how.Volume * Math.Clamp(Master, 0, 100) / 100;

    public void Play(string path, Sound how, bool loop = false)
    {
        Stop();
        Take(how);
        _loop = loop;
        Begin(path);
    }

    private partial void Begin(string path);

    public string? Update()
    {
        if (Playing && _next is { } next && ImGui.GetTime() - _nextSince >= Settled) Play(Path, next, _loop);
        return Advance();
    }

    private partial string? Advance();

    public void Take(Sound how) => (Playback, _next, _how) = (how, null, how with
    {
        Volume = Math.Clamp(how.Volume, 0, 100),
        Tempo = Math.Clamp(how.Tempo, PlayerLimits.LeastTempo, PlayerLimits.MostTempo),
        Balance = Math.Clamp(how.Balance, 0, 100),
        FadeIn = Math.Max(0, how.FadeIn),
    });

    public void Follow(Sound how)
    {
        if (how.Volume != Playback.Volume) Take(Playback with { Volume = how.Volume });
        if (how == Playback) _next = null;
        else if (how != _next) (_next, _nextSince) = (how, ImGui.GetTime());
    }

    public void Shown(Sound how, uint by)
    {
        int frame = ImGui.GetFrameCount();
        how = how with { Name = Playback.Name };
        if (_shown.TryGetValue(by, out var last) && last.Frame == frame - 1 && last.How != how) Follow(how);
        _shown[by] = (how, frame);
    }
}
