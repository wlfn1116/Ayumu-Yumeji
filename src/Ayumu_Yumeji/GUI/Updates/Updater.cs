using System.Text.Json;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed class Updater(AppSettings settings, Logger log)
{
    public const string Stable = "stable", Latest = "latest";

    private readonly Background<Update> _check = new();
    private readonly Background<Installer> _install = new();
    private bool _atStart;

    public Update? Found { get; private set; }
    public Installer? Ready { get; private set; }
    public string? CheckProblem { get; private set; }
    public string? InstallProblem { get; private set; }

    public string Channel => settings.UpdateChannel is Stable or Latest ? settings.UpdateChannel : AppInfo.IsNumbered ? Stable : Latest;

    public bool Checking => _check.Running;

    public bool Installing => _install.Running;

    public (int Done, int Total)? Progress => _install.Progress;

    public void Start()
    {
        Task.Run(Installer.CleanUp);
        if (settings.CheckUpdates) Check(atStart: true);
    }

    public void Check(bool atStart = false)
    {
        (_atStart, Found, CheckProblem, InstallProblem) = (atStart, null, null, null);
        string channel = Channel;
        _check.Start((cancel, _) => Update.Newest(channel, AppInfo.Revision, cancel));
    }

    public void Install()
    {
        InstallProblem = null;
        string channel = Channel;
        _install.Start((cancel, progress) => new Installer(Update.Newest(channel, AppInfo.Revision, cancel), cancel, progress));
    }

    public void Cancel()
    {
        _install.Cancel();
        Ready?.Drop();
        Ready = null;
    }

    public void Frame()
    {
        if (_check.TryTake(out var found, out var error))
        {
            Found = found;
            if (error != null)
            {
                CheckProblem = $"Could not check for updates: {Reason(error)}";
                if (_atStart) log.Log(CheckProblem);
                else log.LogError(CheckProblem);
            }
            else if (found!.IsNew) log.Log($"There is a new version: {found.Title}");
        }
        if (!_install.TryTake(out var ready, out error)) return;
        if (ready != null) (Found, Ready) = (ready.Update, ready);
        else log.LogError(InstallProblem = $"Could not update: {Reason(error!)}");
    }

    private static string Reason(Exception error) =>
        error is JsonException or KeyNotFoundException or InvalidOperationException ? "GitHub's answer can't be read." : error.Message;

    public void Stop()
    {
        _check.Stop();
        _install.Stop();
    }
}
