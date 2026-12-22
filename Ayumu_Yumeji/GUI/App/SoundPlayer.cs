namespace Ayumu_Yumeji.GUI;

internal sealed partial class SoundPlayer : IDisposable
{
    private (int Volume, int Tempo, int Balance) _how;
    private bool _loop;
    private double _fadeIn, _fadeFrom = double.NaN;
    private int _given = -1;

    public string Path { get; private set; } = "";

    public bool Playing => Path.Length > 0;

    public (int Volume, int Tempo, int Balance) Playback => _how;

    public (TimeSpan At, TimeSpan Length) Time { get; private set; }

    public static int Master { get; set; } = 100;

    private int Heard => _how.Volume * Math.Clamp(Master, 0, 100) / 100;

    private void Prepare(int volume, int tempo, int balance, int fadeIn, bool loop)
    {
        _how = (Math.Clamp(volume, 0, 100), Math.Clamp(tempo, Lcf.PlayerLimits.LeastTempo, Lcf.PlayerLimits.MostTempo), Math.Clamp(balance, 0, 100));
        (_fadeIn, _fadeFrom, _loop) = (Math.Max(0, fadeIn), double.NaN, loop);
    }

    public string? Play(string path, int volume = 100, int tempo = 100, int balance = 50, int fadeIn = 0, bool loop = false)
    {
        Stop();
        Prepare(volume, tempo, balance, fadeIn, loop);
        Begin(path, fadeIn);
        return null;
    }

    private partial void Begin(string path, int fadeIn);

    public void SetVolume(int volume) => _how.Volume = Math.Clamp(volume, 0, 100);

    public void Dispose() => Stop();
}
