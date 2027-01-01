using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private const string UpdatesSection = "Updates", UpdateNote = "Update available";
    private const double Megabyte = 1 << 20;

    private static readonly string[] ChannelNames = ["Stable", "Latest"], ChannelKeys = [Updater.Stable, Updater.Latest];
    private static readonly string YourVersion = AppInfo.IsLocal ? $"{AppInfo.Version}, built on this computer" : AppInfo.Version;

    private readonly Updater _updater;
    private bool _runsTwice;

    internal Installer? Update => _updater.Ready;

    private void DrawUpdates(float width)
    {
        BeginCard("##set_updates", width, UpdatesSection);
        FormLabel("Your version", SettingsLabelCol);
        ImGui.TextUnformatted(YourVersion);

        ImGui.BeginDisabled(_updater.Installing || _updater.Ready != null);
        FormLabel("Update to", SettingsLabelCol);
        string channel = _updater.Channel;
        if (Pick("##update_channel", ref channel, ChannelNames, ChannelKeys, ComboWidth(ChannelNames)))
        {
            _settings.UpdateChannel = channel;
            _updater.Check();
        }
        ImGui.EndDisabled();
        HelpMarker("Stable gets the numbered versions. Latest gets a new build after every change, so it has new things first, and sometimes new bugs too.");

        FormLabel("At start", SettingsLabelCol);
        ImGui.Checkbox("Check for updates", ref _settings.CheckUpdates);
        HelpMarker("Asks GitHub for the newest version. Nothing about you or your games is sent.");

        ImGui.Spacing();
        ImGui.BeginDisabled(_updater.Checking || _updater.Installing || _updater.Ready != null);
        if (ImGui.Button("Check now")) _updater.Check();
        ImGui.EndDisabled();
        DrawCheckResult();
        EndCard();
        if (_updater.Found is { IsOwn: false } found) DrawFoundUpdate(width, found);
    }

    private void DrawCheckResult()
    {
        var (color, result) = _updater.CheckProblem is { } problem ? (Red, problem) : (Gray,
            _updater.Checking ? "Checking..." : _updater.Found is not { } found ? "" : found.IsOwn ? "You have the newest version." : found.IsOld ? "Your version is newer." : "");
        if (result.Length == 0) return;
        ImGui.SameLine();
        WrappedText(color, result);
    }

    private void DrawFoundUpdate(float width, Update found)
    {
        BeginCard("##found_update", width, found.Title);
        WrappedText(Gray, found.Facts);
        ImGui.Spacing();
        if (_updater.Ready is { } ready) DrawReadyUpdate(ready);
        else if (_updater.Installing) DrawDownload();
        else DrawInstall(found);
        if (_updater.InstallProblem is { } problem) WrappedText(Red, problem);
        if (found.News.Count > 0) GroupTitle("What's new");
        foreach (var (name, text) in found.News)
        {
            if (found.News.Count > 1) ColoredText(Theme.Title, name);
            WrappedText(text);
        }
        EndCard();
    }

    private void DrawInstall(Update found)
    {
        string? refusal = Installer.Refusal ?? (found.Release.File == null ? Installer.NoFile : null);
        ImGui.BeginDisabled(refusal != null);
        if (Theme.PrimaryButton(found.IsNew ? "Update" : "Install", DialogButton)) _updater.Install();
        ImGui.EndDisabled();
        if (refusal != null) Tip(refusal, disabled: true);
        ImGui.SameLine();
        ImGui.TextLinkOpenURL("Download page", found.Release.Page);
    }

    private void DrawDownload()
    {
        var (done, total) = _updater.Progress ?? default;
        var bar = new Vector2(Em(20f), 0f);
        var row = new OptionRow(ImGui.GetStyle().ItemSpacing.X);
        row.Place(bar.X);
        ImGui.ProgressBar(total > 0 ? (float)done / total : 0f, bar, "");
        row.Place(DialogButton.X);
        if (ImGui.Button("Cancel", DialogButton)) _updater.Cancel();
        if (total == 0) return;
        row.Place(TextWidth(Megabytes(total, total)));
        ColoredText(Gray, Megabytes(done, total));
    }

    private static string Megabytes(int done, int total) => $"{done / Megabyte:0.0} of {total / Megabyte:0.0} MB";

    private void DrawReadyUpdate(Installer ready)
    {
        if (Theme.PrimaryButton("Restart", DialogButton) && !(_runsTwice = Installer.RunsTwice()))
            _work.Guard(() =>
            {
                ready.StartAgain(_work.Game is not { } game ? [] : game.ReadOnly ? [game.Folder, "--read-only"] : [game.Folder]);
                Closing = true;
            });
        ImGui.SameLine();
        if (ImGui.Button("Cancel", DialogButton)) _updater.Cancel();
        ImGui.SameLine();
        if (_runsTwice) WrappedText(Yellow, $"Close the other {AppInfo.Name} window first.");
        else WrappedText(Gray, $"It gets installed when you restart or close {AppInfo.Name}.");
    }

    private void DrawUpdateNote()
    {
        if (!ImGui.TextLink(UpdateNote)) return;
        (_settingsSection, _restoreTab) = (UpdatesSection, SettingsTab);
        NoteInput();
    }
}
