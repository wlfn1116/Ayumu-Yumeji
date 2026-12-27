using System.Diagnostics;
using Hexa.NET.SDL3;

namespace Ayumu_Yumeji.GUI;

internal sealed unsafe class Voice
{
    private const int BlockFrames = 1024, FrameBytes = 2 * sizeof(float);
    private const double Ahead = 0.15, Shortest = 0.01;
    private const uint DefaultPlayback = uint.MaxValue;
    private const int MostWaitMs = 1000;

    private static readonly CountdownEvent Alive = new(1);
    private static bool _ready;

    private readonly SampleSource _source;
    private readonly SDLAudioStreamPtr _stream;
    private readonly double _rate, _fadeIn;
    private readonly float _left, _right;
    private readonly ManualResetEventSlim _stop = new();
    private long _fed, _from;

    public volatile bool Loop;
    public volatile int Volume;

    public bool Ended { get; private set; }
    public string? Failed { get; private set; }

    private Voice(SampleSource source, SDLAudioStreamPtr stream, int volume, int tempo, int balance, int fadeIn, bool loop)
    {
        (_source, _stream, _rate, _fadeIn, Volume, Loop) = (source, stream, source.Rate * tempo / 100.0, fadeIn / 1000.0, volume, loop);
        (_left, _right) = (Math.Min(1f, (100 - balance) / 50f), Math.Min(1f, balance / 50f));
        SDL.SetAudioStreamFrequencyRatio(stream, tempo / 100f);
        new Thread(Run) { IsBackground = true, Name = "Sound", Priority = ThreadPriority.AboveNormal }.Start();
    }

    public static void Prepare() => _ready = _ready || SDL.InitSubSystem((uint)SDLInitFlags.Audio);

    public static Voice? Start(SampleSource source, int volume, int tempo, int balance, int fadeIn, bool loop, out string why)
    {
        why = "";
        if (!Alive.TryAddCount()) return null;
        var spec = new SDLAudioSpec(SDLAudioFormat.F32Le, 2, source.Rate);
        var stream = SDL.OpenAudioDeviceStream(DefaultPlayback, &spec, default(SDLAudioStreamCallback)!, null);
        if (!stream.IsNull) return new Voice(source, stream, volume, tempo, balance, fadeIn, loop);
        why = SDL.GetErrorS();
        Alive.Signal();
        return null;
    }

    public static void Finish()
    {
        Alive.Signal();
        Alive.Wait(MostWaitMs);
    }

    public TimeSpan Length => Timed(_source.Frames);

    public TimeSpan Position
    {
        get
        {
            long heard = Volatile.Read(ref _fed) - SDL.GetAudioStreamQueued(_stream) / FrameBytes, from = Volatile.Read(ref _from);
            return Timed(heard < from && _source.Frames > 0 ? heard - from + _source.Frames : Math.Max(from, heard));
        }
    }

    private TimeSpan Timed(long frames) => frames / _rate is var seconds && seconds < TimeSpan.MaxValue.TotalSeconds ? TimeSpan.FromSeconds(seconds) : default;

    public void Stop() => _stop.Set();

    private void Run()
    {
        try { Feed(); }
        catch (Exception ex) { Failed = SampleSource.Problem(ex); }
        _stop.Wait();
        SDL.DestroyAudioStream(_stream);
        Alive.Signal();
    }

    private void Feed()
    {
        var block = new float[BlockFrames * 2];
        var clock = Stopwatch.StartNew();
        float given = -1f;
        bool started = false, finished = false;
        while (!_stop.IsSet)
        {
            float gain = Volume / 100f * (_fadeIn > 0 ? (float)Math.Min(1, clock.Elapsed.TotalSeconds / _fadeIn) : 1f);
            if (gain != given) SDL.SetAudioStreamGain(_stream, given = gain);
            double queued = SDL.GetAudioStreamQueued(_stream) / FrameBytes / _rate;
            if (finished && queued <= 0)
            {
                Ended = true;
                return;
            }
            if (finished || queued >= Ahead)
            {
                if (!started) started = SDL.ResumeAudioStreamDevice(_stream);
                _stop.Wait(_fadeIn > 0 ? 10 : 15);
                continue;
            }
            int read = _source.Read(block);
            if (read > 0)
            {
                Place(block.AsSpan(0, read));
                fixed (float* samples = block) SDL.PutAudioStreamData(_stream, samples, read * sizeof(float));
                Volatile.Write(ref _fed, _fed + read / 2);
                continue;
            }
            if (Loop && (_fed - _source.LoopFrom) / _rate > Shortest)
            {
                _source.Rewind();
                Volatile.Write(ref _from, _source.LoopFrom);
                Volatile.Write(ref _fed, _source.LoopFrom);
                continue;
            }
            SDL.FlushAudioStream(_stream);
            finished = true;
        }
    }

    private void Place(Span<float> stereo)
    {
        if (_left == 1f && _right == 1f) return;
        for (int i = 0; i < stereo.Length; i += 2) (stereo[i], stereo[i + 1]) = (stereo[i] * _left, stereo[i + 1] * _right);
    }
}
