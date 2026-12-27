using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private static readonly (string Name, string Url, string Text)[] MadeWith =
    [
        ("Dear ImGui", "https://github.com/ocornut/imgui", "By Omar Cornut, under the MIT License"),
        ("Hexa.NET", "https://github.com/HexaEngine", "Its ImGui, SDL and OpenGL bindings, by Juna Meinhold, under the MIT License"),
        ("SDL", "https://www.libsdl.org", "By Sam Lantinga, under the zlib License"),
        ("Tomlyn", "https://github.com/xoofx/Tomlyn", "By Alexandre Mutel, under the BSD 2-Clause License"),
        (".NET", "https://dotnet.microsoft.com", "By the .NET Foundation, under the MIT License"),
        ("Concentus", "https://github.com/lostromb/concentus", "By Logan Stromberg, for Opus sounds; under the BSD 3-Clause License"),
        ("NVorbis", "https://github.com/NVorbis/NVorbis", "By Andrew Ward, for Ogg Vorbis sounds; under the MIT License"),
        .. Platform.MadeWith,
    ];

    private static readonly (string Name, string Url, string Text)[] ThanksTo =
    [
        ("EasyRPG", "https://easyrpg.org",
            "liblcf, for how the RPG Maker files are laid out; EasyRPG Player, for playtesting; and EasyRPG Editor, whose project files Ayumu Yumeji opens and makes"),
        ("Maniac Patch commands", "https://jetrotal.github.io/CSA/", "jetrotal's reference to the commands of the Maniac Patch by BingShan, for how they are laid out"),
        ("TkoolBridge", "http://suppy.bob.buttobi.net/tool/tb.html", "By すっぴぃ; the As TKcode view reads and writes its TKcode"),
        ("Yume 2kki Explorer", "https://explorer.yume.wiki", "By Flashfyre; the Explorer is modelled on it"),
    ];

    private static readonly string[] AboutNames = ["Made by", "Source code", "Licence", "Settings", .. MadeWith.Select(m => m.Name), .. ThanksTo.Select(t => t.Name)];

    private const string Author = "https://x.com/wlfn_", Licence = "https://www.gnu.org/licenses/gpl-3.0.html",
                         Somnidiscotheque = "https://www.youtube.com/watch?v=o9wuB4CFJlw";

    private static readonly ImGuiKey[] Code =
    [
        ImGuiKey.UpArrow, ImGuiKey.UpArrow, ImGuiKey.DownArrow, ImGuiKey.DownArrow, ImGuiKey.LeftArrow, ImGuiKey.RightArrow, ImGuiKey.LeftArrow, ImGuiKey.RightArrow,
        ImGuiKey.B, ImGuiKey.A, ImGuiKey.Enter,
    ];

    private static readonly ImGuiKey[] CodeKeys = [.. Code.Distinct()];

    private const int FramesToSize = 2;

    private int _entered, _reveals;
    private bool _somnidiscotheque;

    private void DrawAbout(float width)
    {
        float column = LabelWidth(AboutNames) + ImGui.GetStyle().ItemSpacing.X;

        BeginCard("##set_about", width, "About");
        ImGui.TextUnformatted(AppInfo.NameAndVersion);
        ColoredText(Gray, "A viewer and editor for RPG Maker 2000 and 2003 games and their saves.");
        ImGui.Spacing();
        InfoRow(column, "Made by", "wlfn", textUrl: Author);
        InfoRow(column, "Source code", "github.com/" + AppInfo.Repository, textUrl: AppInfo.Source);
        InfoRow(column, "Licence", "GNU General Public License version 3", textUrl: Licence);
        InfoRow(column, "Settings", DataFolder.BesideProgram ? "Saved in settings.toml next to the program" : $"Saved in {DataFolder.Path}settings.toml");
        EndCard();

        BeginCard("##about_made_with", width, "Made with");
        foreach (var (name, url, text) in MadeWith) InfoRow(column, name, text, url);
        EndCard();

        BeginCard("##about_thanks", width, "Thanks to");
        foreach (var (name, url, text) in ThanksTo) InfoRow(column, name, text, url);
        EndCard();

        if (CodeEntered()) (_somnidiscotheque, _reveals) = (true, FramesToSize);
        if (!_somnidiscotheque) return;
        BeginCard("##about_somnidiscotheque", width, "夢路 歩 - Somnidiscotheque");
        ImGui.TextLinkOpenURL(Somnidiscotheque);
        EndCard();
        if (_reveals == 0) return;
        _reveals--;
        ImGui.SetScrollHereY(1f);
    }

    private bool CodeEntered()
    {
        if (ImGui.IsWindowAppearing()) _entered = 0;
        if (!ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)) return false;
        foreach (var key in CodeKeys)
            if (key == ImGuiKey.Enter ? EnterKey() : ImGui.IsKeyPressed(key, false))
            {
                _entered = key == Code[_entered] ? _entered + 1 : key != Code[0] ? 0 : _entered == 2 ? 2 : 1;
                if (_entered < Code.Length) continue;
                _entered = 0;
                return true;
            }
        if (_entered < Code.Length - 1) return false;
        uint id = ImGui.GetID("##code");
        ImGuiP.SetKeyOwner(ImGuiKey.Enter, id);
        ImGuiP.SetKeyOwner(ImGuiKey.KeypadEnter, id);
        return false;
    }
}
