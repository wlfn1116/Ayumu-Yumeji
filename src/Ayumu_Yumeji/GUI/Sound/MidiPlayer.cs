using System.Diagnostics;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed class MidiPlayer
{
    private const int Channels = 16, DefaultVolume = 100, Middle = 64;
    private const long ShortestLoop = 10_000;
    private const int ChannelVolume = 7, Pan = 10, AllSoundOff = 120, ResetControllers = 121, AllNotesOff = 123;

    private readonly string _name;
    private readonly MidiMessage[] _messages;
    private readonly long _length, _loopFrom;
    private readonly int _tempo, _balance;
    private int _volume;
    private volatile int _wanted;
    private readonly double _fadeIn;
    private long _fadeFrom;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _stop = new();
    private MidiDevice _device = null!;
    private volatile bool _ended;
    private readonly int[] _fileVolume = new int[Channels], _filePan = new int[Channels], _sentVolume = new int[Channels];
    private bool _fading;
    private double _gain;

    public bool Ended => _ended;

    private long _since;

    public TimeSpan Position => Volatile.Read(ref _since) is var since and > 0 ? Stopwatch.GetElapsedTime(since) : TimeSpan.Zero;

    public TimeSpan Length => TimeSpan.FromSeconds(Seconds(_length));

    private double Seconds(long micros) => micros / 1e6 * 100.0 / _tempo;

    public bool Failed => _failed;
    private volatile bool _failed;

    private static readonly Lock Output = new();

    public volatile bool Loop;

    public int Volume { set => _wanted = Math.Clamp(value, 0, 100); }

    public static MidiPlayer? Start(string path, int volume, int tempo, int balance, int fadeIn)
    {
        if (MidiFile.Read(File.ReadAllBytes(path)) is not { } read) return null;
        return new MidiPlayer(Path.GetFileName(path), read.Messages, read.Length, read.LoopFrom, volume, tempo, balance, fadeIn);
    }

    private MidiPlayer(string name, MidiMessage[] messages, long length, long loopFrom, int volume, int tempo, int balance, int fadeIn)
    {
        (_name, _messages, _length, _loopFrom) = (name, messages, length, loopFrom);
        (_volume, _tempo, _balance, _fadeIn) = (Math.Clamp(volume, 0, 100), Math.Max(1, tempo), Math.Clamp(balance, 0, 100), fadeIn / 1000.0);
        _wanted = _volume;
        ResetChannels();
        _fading = _fadeIn > 0;
        Logger.Current.LogDebug(DebugArea.Sound, 
            $"MIDI {_name}: {_messages.Length} messages over {_length / 1e6:0.00} s; tempo {_tempo}%, volume {_volume}% (a channel volume of {DefaultVolume} is sent as " +
            $"{(int)Math.Round(DefaultVolume * _volume / 100.0)}), balance {_balance} (a pan of {Middle} is sent as {MidiFile.Placed(_balance, Middle)}), fade-in {_fadeIn:0.###} s.");
        _thread = new Thread(Run) { IsBackground = true, Name = "MIDI", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Stop() => _stop.Set();

    private void Run()
    {
        lock (Output)
        {
            if (_stop.IsSet) return;
            if (MidiDevice.Open() is not { } device)
            {
                (_failed, _ended) = (true, true);
                return;
            }
            _device = device;
            try { Play(); }
            finally { Close(); }
        }
    }

    private void Close()
    {
        for (int channel = 0; channel < Channels; channel++)
        {
            Control(channel, AllNotesOff, 0);
            Control(channel, AllSoundOff, 0);
            Control(channel, ResetControllers, 0);
            Control(channel, ChannelVolume, DefaultVolume);
            Control(channel, Pan, Middle);
        }
        _device.Close();
    }

    private void Play()
    {
        var clock = Stopwatch.StartNew();
        _fadeFrom = Stopwatch.GetTimestamp();
        for (int channel = 0; channel < Channels; channel++)
        {
            Control(channel, ResetControllers, 0);
            Control(channel, Pan, MidiFile.Placed(_balance, Middle));
        }
        Level();
        long from = 0;
        do
        {
            clock.Restart();
            Volatile.Write(ref _since, Stopwatch.GetTimestamp() - (long)(Seconds(from) * Stopwatch.Frequency));
            foreach (var message in _messages)
            {
                if (message.Micros < from) continue;
                if (!WaitUntil(clock, message.Micros - from)) return;
                Send(message);
            }
            if (!WaitUntil(clock, _length - from)) return;
            from = _loopFrom;
        }
        while (Loop && _length - from > ShortestLoop);
        Logger.Current.LogDebug(DebugArea.Sound, $"MIDI {_name}: played through in {clock.Elapsed.TotalSeconds:0.00} s.");
        _ended = true;
    }

    private bool WaitUntil(Stopwatch clock, long micros)
    {
        double due = Seconds(micros);
        while (true)
        {
            double now = clock.Elapsed.TotalSeconds;
            if (_wanted != _volume)
            {
                _volume = _wanted;
                Level();
            }
            else if (_fading) Level();
            double left = due - now;
            if (left <= 0) return !_stop.IsSet;
            int wait = (int)Math.Min(left * 1000.0 - 1.0, _fading ? 33.0 : 100.0);
            if (wait >= 1)
            {
                if (_stop.Wait(wait)) return false;
            }
            else
            {
                if (_stop.IsSet) return false;
                Thread.SpinWait(64);
            }
        }
    }

    private void Level()
    {
        double fade = _fadeIn > 0 ? Math.Min(1.0, Stopwatch.GetElapsedTime(_fadeFrom).TotalSeconds / _fadeIn) : 1.0;
        if (fade >= 1.0) _fading = false;
        _gain = _volume / 100.0 * fade;
        for (int channel = 0; channel < Channels; channel++) SendVolume(channel);
    }

    private void SendVolume(int channel)
    {
        int value = (int)Math.Round(_fileVolume[channel] * _gain);
        if (value == _sentVolume[channel]) return;
        _sentVolume[channel] = value;
        Control(channel, ChannelVolume, value);
    }

    private void Control(int channel, int controller, int value) =>
        _device.Send((uint)(0xB0 | channel) | (uint)controller << 8 | (uint)Math.Clamp(value, 0, 127) << 16);

    private void ResetChannels()
    {
        Array.Fill(_fileVolume, DefaultVolume);
        Array.Fill(_filePan, Middle);
        Array.Fill(_sentVolume, -1);
    }

    private void Send(MidiMessage message)
    {
        if (message.Long is { } bytes)
        {
            _device.SendLong(bytes);
            if (!MidiFile.Resets(bytes)) return;
            ResetChannels();
            for (int channel = 0; channel < Channels; channel++)
            {
                SendVolume(channel);
                Control(channel, Pan, MidiFile.Placed(_balance, Middle));
            }
            return;
        }
        int status = (int)(message.Short & 0xF0), at = (int)(message.Short & 0x0F);
        int first = (int)(message.Short >> 8 & 0x7F), second = (int)(message.Short >> 16 & 0x7F);
        if (status == 0xB0 && first == ChannelVolume)
        {
            _fileVolume[at] = second;
            SendVolume(at);
        }
        else if (status == 0xB0 && first == Pan)
        {
            _filePan[at] = second;
            Control(at, Pan, MidiFile.Placed(_balance, second));
        }
        else _device.Send(message.Short);
    }
}
