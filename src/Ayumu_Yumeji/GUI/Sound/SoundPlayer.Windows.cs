using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Playback;
using Windows.Media.Transcoding;
using Windows.Storage.Streams;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class SoundPlayer
{
    private static int _made;
    private readonly string _alias = $"ayumu_yumeji_preview{Interlocked.Increment(ref _made)}";

    private Media? _media;
    private MidiPlayer? _midi;
    private bool _device;
    private double _asked;
    private Answer? _answer;
    private Signals? _signals;
    private Start? _starting;

    internal static int LetGo;
    private static (string Path, DateTime Written, byte[] Wave) _unpacked = ("", default, []);
    private string _unpackedFrom = "";
    private int _fadeIn, _given;
    private double _fadeFrom;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, StringBuilder? answer, int size, nint callback);

    private sealed class Signals
    {
        public volatile bool Ended;
        public volatile string? Failed;
    }

    private sealed class Answer
    {
        public volatile string? Mode;
        public volatile int At, Length;
    }

    private enum Kind { Normal, Unpack, Winmm, Sequencer }

    private sealed class Start
    {
        public volatile bool Cancelled;
        public bool Opened;
        public Task<Started> Task = null!;
    }

    private sealed record Media(MediaPlayer Player, MediaSource Source);

    private sealed record Started(Media? Media, MidiPlayer? Midi, bool Device, bool Unpacked, string? Why, Signals Signals);

    private static class Mci
    {
        private static readonly BlockingCollection<Action> Queue = [];

        static Mci()
        {
            var thread = new Thread(() =>
            {
                foreach (var work in Queue.GetConsumingEnumerable()) work();
            }) { IsBackground = true, Name = "winmm" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public static void Post(Action work) => Queue.Add(work);

        public static Task<T> Run<T>(Func<T> work)
        {
            var done = new TaskCompletionSource<T>();
            Post(() => done.SetResult(work()));
            return done.Task;
        }

        public static int Send(string command) => mciSendString(command, null, 0, 0);
    }

    private partial void Begin(string path) => Begin(path, Kind.Normal, "");

    private void Begin(string path, Kind kind, string why)
    {
        (Path, _fadeIn, _fadeFrom) = (path, _how.FadeIn, double.NaN);
        _given = _fadeIn > 0 ? 0 : Heard * 10;
        var signals = new Signals();
        var (how, heard, level, loop) = (_how, Heard, _given, _loop);
        var start = _starting = new Start();
        start.Task = Task.Run(() =>
        {
            try { return Make(start, path, kind, why, how, heard, level, loop, signals); }
            catch (Exception ex) { return new Started(null, null, false, false, ex.Message, signals); }
        });
    }

    private Started Make(Start start, string path, Kind kind, string why, Sound how, int heard, int level, bool loop, Signals signals)
    {
        if (kind == Kind.Normal)
        {
            Span<byte> head = stackalloc byte[4];
            using (var file = File.OpenRead(path))
                if (file.Read(head) < 4) return new Started(null, null, false, false, "The file is empty.", signals);
            if (head[0] == 'M' && head[1] == 'T' && head[2] == 'h' && head[3] == 'd')
            {
                if (start.Cancelled) return new Started(null, null, false, false, null, signals);
                var midi = MidiPlayer.Start(path, heard, how.Tempo, how.Balance, how.FadeIn);
                if (midi != null)
                {
                    midi.Loop = loop;
                    return new Started(null, midi, false, false, null, signals);
                }
                return Open(start, path, "sequencer", level, "Windows could not play it as a MIDI file.", signals);
            }
            if (how.Tempo != 100 && Retimed(path, how.Tempo) is { } retimed)
            {
                if (start.Cancelled) return new Started(null, null, false, false, null, signals);
                return new Started(StartMedia(FromWave(retimed), how.Balance, level, loop, signals), null, false, false, null, signals);
            }
            return new Started(StartMedia(MediaSource.CreateFromUri(new Uri(path)), how.Balance, level, loop, signals), null, false, false, null, signals);
        }
        if (kind == Kind.Unpack && path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) && Unpacked(path) is { } wave)
        {
            if (start.Cancelled) return new Started(null, null, false, false, null, signals);
            try
            {
                byte[] played = how.Tempo != 100 ? WaveUnpacker.Retimed(wave, how.Tempo) ?? wave : wave;
                return new Started(StartMedia(FromWave(played), how.Balance, level, loop, signals), null, false, true, null, signals);
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
            }
        }
        return Open(start, path, kind == Kind.Sequencer ? "sequencer" : "mpegvideo", level, why, signals);
    }

    private static Media StartMedia(MediaSource source, int balance, int level, bool loop, Signals signals)
    {
        var media = new MediaPlayer { Volume = level / 1000.0, AudioBalance = (balance - 50) / 50.0, IsLoopingEnabled = loop };
        // Keeps previews off Windows' media keys and media overlay.
        media.CommandManager.IsEnabled = false;
        media.MediaEnded += (_, _) => signals.Ended = true;
        media.MediaFailed += (_, args) => signals.Failed = args.ErrorMessage is { Length: > 0 } message ? message : args.Error.ToString();
        media.Source = source;
        media.Play();
        return new Media(media, source);
    }

    private static MediaSource FromWave(byte[] wave) =>
        MediaSource.CreateFromStream(new MemoryStream(wave, writable: false).AsRandomAccessStream(), "audio/wav");

    private static byte[]? Retimed(string path, int tempo)
    {
        byte[] file = File.ReadAllBytes(path);
        return WaveUnpacker.Retimed(file, tempo)
            ?? (WaveUnpacker.Unpack(path) is { } unpacked ? WaveUnpacker.Retimed(unpacked, tempo) : null)
            ?? (Decoded(path) is { } decoded ? WaveUnpacker.Retimed(decoded, tempo) : null);
    }

    private static byte[]? Decoded(string path)
    {
        try
        {
            using var input = File.OpenRead(path).AsRandomAccessStream();
            using var output = new InMemoryRandomAccessStream();
            var prepared = new MediaTranscoder().PrepareStreamTranscodeAsync(input, output, MediaEncodingProfile.CreateWav(AudioEncodingQuality.High)).AsTask().GetAwaiter().GetResult();
            if (!prepared.CanTranscode) return null;
            prepared.TranscodeAsync().AsTask().GetAwaiter().GetResult();
            var wave = new byte[output.Size];
            using var read = output.GetInputStreamAt(0).AsStreamForRead();
            read.ReadExactly(wave);
            return wave;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static readonly Lock UnpackedLock = new();

    private static byte[]? Unpacked(string path)
    {
        DateTime written = File.GetLastWriteTimeUtc(path);
        lock (UnpackedLock)
        {
            if (_unpacked.Path != path || _unpacked.Written != written)
            {
                if (WaveUnpacker.Unpack(path) is not { } wave) return null;
                _unpacked = (path, written, wave);
            }
            return _unpacked.Wave;
        }
    }

    private Started Open(Start start, string path, string type, int level, string why, Signals signals)
    {
        bool opened = Mci.Run(() =>
        {
            if (start.Cancelled) return false;
            if (Mci.Send($"open \"{path}\" type {type} alias {_alias}") != 0 && Mci.Send($"open \"{path}\" alias {_alias}") != 0) return false;
            Mci.Send($"set {_alias} time format milliseconds");
            Mci.Send($"setaudio {_alias} volume to {level}");
            if (Mci.Send($"play {_alias}") != 0)
            {
                Mci.Send($"close {_alias}");
                return false;
            }
            return start.Opened = true;
        }).Result;
        return new Started(null, null, opened, false, opened ? null : why, signals);
    }

    private string? Adopt(Start start)
    {
        _starting = null;
        var made = start.Task.Result;
        if (made.Why != null)
        {
            Stop();
            return made.Why;
        }
        (_media, _midi, _device, _signals) = (made.Media, made.Midi, made.Device, made.Signals);
        SetLoop(_loop);
        if (made.Unpacked) _unpackedFrom = Path;
        if (_device) _answer = new Answer();
        return null;
    }

    private partial string? Advance()
    {
        double now = Environment.TickCount64 / 1000.0;
        if (_starting != null)
        {
            if (!_starting.Task.IsCompleted) return null;
            if (Adopt(_starting) is { } why) return why;
        }
        if (_signals is { Failed: { } failed })
        {
            string path = Path, unpackedFrom = _unpackedFrom;
            Stop();
            if (path.Length == 0) return failed;
            Begin(path, unpackedFrom != path ? Kind.Unpack : Kind.Winmm, failed);
            return null;
        }
        if (_midi is { Failed: true })
        {
            string path = Path;
            Stop();
            Begin(path, Kind.Sequencer, "Windows could not play it as a MIDI file.");
            return null;
        }
        if (_signals is { Ended: true } || _midi is { Ended: true }) Stop();
        if (_device && _answer is { } answer && now - _asked > 0.25)
        {
            _asked = now;
            if (answer.Mode is { } mode && mode is not ("playing" or "seeking"))
            {
                if (_loop)
                {
                    answer.Mode = null;
                    Mci.Post(() => Mci.Send($"play {_alias} from 0"));
                }
                else Stop();
            }
            else
            {
                Mci.Post(() =>
                {
                    var reply = new StringBuilder(32);
                    mciSendString($"status {_alias} mode", reply, reply.Capacity, 0);
                    answer.Mode = reply.ToString();
                    answer.At = Status("position");
                    answer.Length = Status("length");
                });
            }
        }
        Time = _midi is { } midi ? (midi.Position, midi.Length)
            : _media is { Player: var media } ? Timed(media)
            : _device && _answer is { } asked ? (TimeSpan.FromMilliseconds(asked.At), TimeSpan.FromMilliseconds(asked.Length))
            : default;
        if (Playing) Give(now);
        return null;
    }

    private int Status(string item)
    {
        var reply = new StringBuilder(32);
        return mciSendString($"status {_alias} {item}", reply, reply.Capacity, 0) == 0 && int.TryParse(reply.ToString(), out int value) ? value : 0;
    }

    private (TimeSpan, TimeSpan) Timed(MediaPlayer media)
    {
        try
        {
            var session = media.PlaybackSession;
            return (session.Position, session.NaturalDuration);
        }
        catch (COMException)
        {
            return Time;
        }
    }

    public void SetLoop(bool loop)
    {
        _loop = loop;
        if (_midi is { } midi) midi.Loop = loop;
        if (_media is { Player: var media })
            try { media.IsLoopingEnabled = loop; }
            catch (COMException) { }
    }

    private void Give(double now)
    {
        _midi?.Volume = Heard;
        int level = (int)(Heard * 10 * Faded(now));
        if (level == _given) return;
        _given = level;
        if (_device) Mci.Post(() => Mci.Send($"setaudio {_alias} volume to {level}"));
        if (_media is { Player: var media })
            try { media.Volume = level / 1000.0; }
            catch (COMException) { }
    }

    private double Faded(double now)
    {
        if (_fadeIn == 0) return 1;
        if (double.IsNaN(_fadeFrom))
        {
            if (_media != null && Time.At == TimeSpan.Zero) return 0;
            _fadeFrom = now - Time.At.TotalSeconds;
        }
        return Math.Min(1, (now - _fadeFrom) * 1000 / _fadeIn);
    }

    public void Stop()
    {
        if (_starting is { } start)
        {
            _starting = null;
            start.Cancelled = true;
            start.Task.ContinueWith(done =>
            {
                if (done.IsCompletedSuccessfully) Discard(done.Result);
            }, TaskScheduler.Default);
            Mci.Post(() =>
            {
                if (!start.Opened) return;
                start.Opened = false;
                Mci.Send($"close {_alias}");
            });
        }
        if (_media is { } media)
        {
            _media = null;
            Discard(media);
        }
        if (_midi is { } midi)
        {
            _midi = null;
            midi.Stop();
        }
        if (_device)
        {
            Mci.Post(() => Mci.Send($"close {_alias}"));
            _device = false;
        }
        (_signals, _answer, Path, _unpackedFrom, Time) = (null, null, "", "", default);
    }

    private static void Discard(Started made)
    {
        made.Midi?.Stop();
        if (made.Media != null) Discard(made.Media);
    }

    private static void Discard(Media media)
    {
        Interlocked.Increment(ref LetGo);
        _ = Task.Run(() =>
        {
            try
            {
                media.Player.Pause();
                media.Player.Source = null;
                media.Player.Dispose();
                media.Source.Dispose();
            }
            catch (COMException) { }
        });
    }
}
