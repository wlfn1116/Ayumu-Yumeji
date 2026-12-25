using MeltySynth;

namespace Ayumu_Yumeji.GUI;

internal sealed class MidiSource : SampleSource
{
    private const int SynthRate = 44100;
    private const int Pan = 10;

    private static readonly Lock Gate = new();
    private static (string Path, DateTime Written, SoundFont Sounds)? _loaded;

    private readonly MidiMessage[] _messages;
    private readonly Synthesizer _synth;
    private readonly double _framesPerMicro;
    private readonly int _balance;
    private float[] _left = [], _right = [];
    private int _next;
    private long _frame;

    private MidiSource(MidiMessage[] messages, long length, long loopFrom, SoundFont sounds, int tempo, int balance)
    {
        (_messages, _balance, _synth) = (messages, balance, new Synthesizer(sounds, SynthRate));
        _framesPerMicro = SynthRate / 1e6 * 100 / tempo;
        (Rate, Frames, LoopFrom) = (SynthRate, (long)(length * _framesPerMicro), (long)(loopFrom * _framesPerMicro));
        Center();
    }

    public static MidiSource? Of(byte[] file, string soundFont, int tempo, int balance)
    {
        if (MidiFile.Read(file) is not { } read) return null;
        lock (Gate)
        {
            DateTime written = File.GetLastWriteTimeUtc(soundFont);
            if (_loaded is not { } held || held.Path != soundFont || held.Written != written) _loaded = held = (soundFont, written, Load(soundFont));
            return new MidiSource(read.Messages, read.Length, read.LoopFrom, held.Sounds, tempo, balance);
        }
    }

    private static SoundFont Load(string path)
    {
        try { return new SoundFont(path); }
        catch (Exception ex) when (ex is EndOfStreamException or not (IOException or UnauthorizedAccessException))
        {
            throw new InvalidDataException($"{Path.GetFileName(path)} isn't a SoundFont this can use.");
        }
    }

    private void Center()
    {
        for (int channel = 0; channel < _synth.ChannelCount; channel++) _synth.ProcessMidiMessage(channel, 0xB0, Pan, MidiFile.Placed(_balance, 64));
    }

    public override int Read(Span<float> stereo)
    {
        int wanted = (int)Math.Min(stereo.Length / 2, Frames - _frame), done = 0;
        while (done < wanted)
        {
            while (_next < _messages.Length && Due(_next) <= _frame) Send(_messages[_next++]);
            int step = (int)Math.Min(wanted - done, _next < _messages.Length ? Due(_next) - _frame : long.MaxValue);
            if (_left.Length < step) (_left, _right) = (new float[step], new float[step]);
            Span<float> left = _left.AsSpan(0, step), right = _right.AsSpan(0, step);
            _synth.Render(left, right);
            for (int i = 0; i < step; i++) (stereo[(done + i) * 2], stereo[(done + i) * 2 + 1]) = (left[i], right[i]);
            done += step;
            _frame += step;
        }
        return done * 2;
    }

    private long Due(int message) => (long)(_messages[message].Micros * _framesPerMicro);

    private void Send(MidiMessage message)
    {
        if (message.Long is { } bytes)
        {
            if (!MidiFile.Resets(bytes)) return;
            _synth.Reset();
            Center();
            return;
        }
        int status = (int)(message.Short & 0xF0), channel = (int)(message.Short & 0x0F), first = (int)(message.Short >> 8 & 0x7F), second = (int)(message.Short >> 16 & 0x7F);
        _synth.ProcessMidiMessage(channel, status, first, status == 0xB0 && first == Pan ? MidiFile.Placed(_balance, second) : second);
    }

    public override void Rewind()
    {
        (_next, _frame) = (0, LoopFrom);
        while (_next < _messages.Length && Due(_next) < LoopFrom) _next++;
        _synth.NoteOffAll(false);
    }
}
