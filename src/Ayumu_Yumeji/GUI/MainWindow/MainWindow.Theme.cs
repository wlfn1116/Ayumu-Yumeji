using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Config;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private const string DeleteTheme = "Delete theme";

    private void DrawThemeSettings(float width)
    {
        BeginCard("##set_theme", width, "Theme");
        float buttons = ButtonWidth("New theme") + ButtonWidth(DeleteTheme) + ImGui.GetStyle().ItemSpacing.X * 2f;
        ImGui.SetNextItemWidth(MathF.Min(Em(14f), ImGui.GetContentRegionAvail().X - buttons));
        if (FittedCombo("##theme", _settings.Theme))
        {
            foreach (string known in _settings.ThemeNames)
                if (ComboRow(known, known == _settings.Theme)) _settings.Theme = known;
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (ImGui.Button("New theme")) _settings.AddTheme();
        Tip("Makes a theme of your own, with the colors of this one to start from.");
        if (_settings.OwnThemes.TryGetValue(_settings.Theme, out var colors)) DrawOwnTheme(colors);
        EndCard();
    }

    private void DrawOwnTheme(ThemeColors colors)
    {
        ImGui.SameLine();
        if (ImGui.Button(DeleteTheme)) ImGui.OpenPopup(DeleteTheme);
        float end = ImGui.GetItemRectMax().X, label = LabelWidth("Name", "Colors");

        FormLabel("Name", label);
        ImGui.SetNextItemWidth(end - ImGui.GetCursorScreenPos().X);
        string name = _settings.Theme;
        Input("##theme_name", ref name);
        if (TypedIn(out bool left)) WhenLeft(left, _ => RenameTheme(name));

        FormLabel("Colors", label);
        var row = new OptionRow();
        var (background, text, accent) = colors;
        Square("Background", ref background);
        Square("Text", ref text);
        Square("Accent", ref accent);
        _settings.OwnThemes[_settings.Theme] = new ThemeColors(background, text, accent);

        if (!BeginDialog(DeleteTheme)) return;
        ImGui.TextUnformatted($"Delete \"{_settings.Theme}\"?");
        if (DangerButtons("Delete")) _settings.DeleteTheme();
        ImGui.EndPopup();

        void Square(string part, ref string color)
        {
            row.Place(ImGui.GetFrameHeight() + InnerGap + TextWidth(part));
            ColorSquare(part, ref color);
        }
    }

    private void RenameTheme(string name)
    {
        name = name.Trim();
        if (name.Length > 0 && _settings.OwnThemes.ContainsKey(_settings.Theme)) _settings.RenameTheme(name);
    }
}
