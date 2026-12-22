namespace Ayumu_Yumeji.GUI;

internal sealed partial class SoundPlayer
{
    private sealed record Started(Voice? Voice, MidiPlayer? Midi, string? Why);

    private Voice? _voice;
    private MidiPlayer? _midi;
    private Task<Started>? _starting;

    private partial void Begin(string path, int fadeIn)
    {
        (Path, _given) = (path, Heard);
        var (how, heard, fade, loop) = (_how, Heard, _fadeIn, _loop);
        Voice.Prepare();
        _starting = Task.Run(() =>
        {
            try { return Make(path, heard, how.Tempo, how.Balance, fade, loop); }
            catch (Exception ex) { return new Started(null, null, ex.Message); }
        });
    }

    private static Started Make(string path, int volume, int tempo, int balance, double fadeIn, bool loop)
    {
        byte[] file = File.ReadAllBytes(path);
        if (file.Length < 4) return new Started(null, null, "The file is empty.");
        bool midi = file.AsSpan().StartsWith("MThd"u8);
        string? sounds = midi ? SoundFonts.Found() : null;
        if (midi && sounds == null)
        {
            if (!OperatingSystem.IsMacOS()) return new Started(null, null, "MIDI music needs a SoundFont (.sf2). Choose one in Settings under Game files.");
            if (MidiPlayer.Start(path, volume, tempo, balance, (int)fadeIn) is not { } player) return new Started(null, null, "It isn't a MIDI file this can read.");
            player.Loop = loop;
            return new Started(null, player, null);
        }
        var source = sounds != null ? MidiSource.Of(file, sounds, tempo, balance) : SampleSource.Of(file);
        if (source == null) return new Started(null, null, midi ? "It isn't a MIDI file this can read." : "It isn't a sound this can play.");
        return Voice.Start(source, volume, midi ? 100 : tempo, midi ? 50 : balance, fadeIn, loop, out string why) is { } voice ? new Started(voice, null, null) : new Started(null, null, why);
    }

    public string? Update(double now)
    {
        if (_starting is { } starting)
        {
            if (!starting.IsCompleted) return null;
            _starting = null;
            var made = starting.Result;
            if (made.Why != null) return Failed(made.Why);
            (_voice, _midi) = (made.Voice, made.Midi);
            SetLoop(_loop);
        }
        if (_voice?.Failed is { } failed) return Failed(failed);
        if (_midi is { Failed: true }) return Failed("The system's MIDI instruments could not be opened.");
        if (_voice is { Ended: true } || _midi is { Ended: true }) Stop();
        if (!Playing) return null;
        if (_given != Heard)
        {
            _given = Heard;
            if (_voice != null) _voice.Volume = _given;
            if (_midi != null) _midi.Volume = _given;
        }
        Time = _voice != null ? (_voice.Position, _voice.Length) : _midi != null ? (_midi.Position, _midi.Length) : default;
        return null;
    }

    private string Failed(string why)
    {
        Stop();
        return why;
    }

    public void SetLoop(bool loop)
    {
        _loop = loop;
        if (_voice != null) _voice.Loop = loop;
        if (_midi != null) _midi.Loop = loop;
    }

    public void Stop()
    {
        _starting?.ContinueWith(made =>
        {
            made.Result.Voice?.Stop();
            made.Result.Midi?.Stop();
        }, TaskScheduler.Default);
        _voice?.Stop();
        _midi?.Stop();
        (_starting, _voice, _midi, Path, Time) = (null, null, null, "", default);
    }
}
