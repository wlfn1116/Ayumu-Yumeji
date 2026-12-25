namespace Ayumu_Yumeji.GUI;

internal sealed class DiskCheck
{
    private const int PatienceMs = 50, AgainMs = 1000;

    private Task<string>? _asking;
    private string _asked = "", _problem = "";
    private string? _about;
    private long _since;

    public bool Answered { get; private set; }

    // Asked beside the window, because it takes Windows most of a minute to give up on a computer that is switched off.
    public string Problem(string about, Func<string> ask, int patience = PatienceMs)
    {
        bool known = about == _about;
        if (known ? _asking == null && Environment.TickCount64 - _since >= AgainMs : _asking == null || _asked != about)
        {
            _asked = about;
            _asking = Task.Factory.StartNew(ask, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            if (!known) _asking.Wait(patience);
        }
        if (_asking is { IsCompleted: true } answered) (_about, _problem, _since, _asking) = (_asked, answered.Result, Environment.TickCount64, null);
        Answered = about == _about;
        return _problem;
    }
}
