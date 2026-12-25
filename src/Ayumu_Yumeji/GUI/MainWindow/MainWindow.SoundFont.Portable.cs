using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private readonly DiskCheck _soundFontCheck = new();

    partial void UseSoundFont() => SoundFonts.Chosen = Lcf.OnDisk.Typed(_settings.SoundFont);

    partial void DrawSoundFont()
    {
        FormLabel("SoundFont", SettingsLabelCol);
        ImGui.SetNextItemWidth(-(Glyphs.Width("Browse...", Glyph.Browse) + ImGui.GetStyle().ItemSpacing.X + HelpMarkerWidth));
        InputHint("##sound_font", OperatingSystem.IsMacOS() ? "The system's instruments" : "Found automatically", ref _settings.SoundFont);
        ImGui.SameLine();
        ImGui.PushID("sound_font");
        if (Glyphs.Button("Browse...", Glyph.Browse) && NativeDialogs.PickFile(SoundFonts.Chosen, "SoundFont (*.sf2)", "*.sf2", out string picked)) _settings.SoundFont = picked;
        ImGui.PopID();
        HelpMarker("The .sf2 file with the instruments MIDI music is played with.");
        UseSoundFont();
        WarnOfPath(_soundFontCheck, SoundFonts.Chosen, path => File.Exists(path) ? null : NoSuchFile);
    }
}
