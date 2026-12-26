using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.Config;

internal sealed class WriteQueue(Action<string, string> write)
{
    private readonly Dictionary<string, string> _unwritten = [];
    private Task _writing = Task.CompletedTask;

    public void Put(string path, string text)
    {
        lock (_unwritten)
        {
            _unwritten[path] = text;
            _writing = _writing.ContinueWith(_ => Write(path), TaskScheduler.Default);
        }
    }

    public bool Idle
    {
        get
        {
            lock (_unwritten) return _unwritten.Count == 0;
        }
    }

    public bool Finish()
    {
        Task writing;
        lock (_unwritten) writing = _writing;
        writing.Wait();
        string[] failed;
        lock (_unwritten) failed = [.. _unwritten.Keys];
        foreach (string path in failed) Write(path);
        lock (_unwritten) return _unwritten.Count == 0;
    }

    private void Write(string path)
    {
        string? text;
        lock (_unwritten)
            if (!_unwritten.TryGetValue(path, out text)) return;
        try { write(path, text); }
        catch (Exception ex)
        {
            Logger.Current.LogWarning($"Could not save {path}: {ex.Message}");
            return;
        }
        lock (_unwritten)
            if (ReferenceEquals(_unwritten.GetValueOrDefault(path), text)) _unwritten.Remove(path);
    }
}
