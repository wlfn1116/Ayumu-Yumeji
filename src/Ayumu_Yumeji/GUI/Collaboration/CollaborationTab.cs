using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class CollaborationTab(Workspace work) : ITab
{
    public const string Experiment = "collaboration", Name = "Collaboration";

    public string Title => Name;
    public bool Available => work.Settings.Experiment(Experiment);

    private string NotListed => _ownChanges?.NotSaved ?? "";

    public int Unsaved => NotListed.Length > 0 || work.Data.NotShared.Length > 0 ? 1 : 0;

    public IEnumerable<string> UnsavedFiles => Unsaved > 0 && work.Game is { } game ? [Path.GetFileName(ProjectFile.Target(game))] : [];

    public IEnumerable<string> WhyUnsaved => ((string[])[NotListed, work.Data.NotShared]).Where(why => why.Length > 0);

    private const int LastListMs = 30_000;

    private readonly ItemCompare _compare = new(work);
    private DeltaMetadata? _comparedOwn;
    private bool _saysPatch = Words.SaysPatch;

    private static float LabelColumn => MathF.Max(LabelCol, LabelWidth(FolderLabel, "Base game", "Other copy"));

    private static string FolderLabel => Words.SaysPatch ? "Patch folder" : "Delta folder";

    private void Reword(Game game)
    {
        if (_saysPatch == Words.SaysPatch) return;
        _saysPatch = Words.SaysPatch;
        _compare.Close();
        Plan(game);
    }

    public void ForgetGame()
    {
        _compare.Close();
        (_modeText, _modeProblem) = (Mode.Delta, "");
        ReadRanges();
        ForgetMerge();
        (_compareAgain, _plan) = (_comparing.Running || _compared, null);
        if (work.Game is not { } game || game.Folder == _otherOf) return;
        Show(game, null, _otherFolder);
        _files = null;
    }

    public void SaveAll()
    {
        work.Data.ShareAgain();
        _ownChanges?.SaveAgain();
    }

    public void Discard()
    {
        work.Data.LeaveNotShared();
        _ownChanges?.LeaveUnsaved();
    }

    public void Draw()
    {
        if (work.Game is not { } game)
        {
            ColoredText(Gray, "Open a game on the Game tab first.");
            return;
        }
        Reword(game);
        if (_compare.IsOpen && _comparedOwn != null && _ownChanges is { Listed: { } now } own && !ReferenceEquals(_comparedOwn, now)) CompareOwn(own, now, null);
        if (_compare.IsOpen && _compare.Draw()) return;
        BeginScrolling("##collaboration_scroll", 32.5f);
        float width = ImGui.GetContentRegionAvail().X;
        DrawMode(game, width);
        DrawMerge(game, width);
        DrawOther(game, width);
        DrawRanges(width);
        DrawShared(game, width);
        ImGui.EndChild();
        DrawPlan(game);
        DrawMerging();
    }

    public void Dispose()
    {
        _merging.Wait();
        Follow(null);
        _finishing?.Wait(LastListMs);
        work.Data.Finish();
        _compare.Close();
    }

    private void Open(IReadOnlyList<Comparison> all, int at)
    {
        _comparedOwn = null;
        _compare.Open(all, at);
    }

    private const string CompareLabel = "Compare...";

    private static float CompareWidth => ButtonWidth(CompareLabel);

    private static bool CompareButton(bool filled = false)
    {
        bool pressed = filled ? Theme.PrimaryButton(CompareLabel) : ImGui.Button(CompareLabel);
        Tip("Shows both versions, with every change marked.");
        return pressed;
    }

    private static string Parent(Game game) => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(game.Folder)) ?? game.Folder;

    private static Game Saved(Game game, bool readOnly = true)
    {
        SafeWrite.CheckThere(game.Folder);
        var saved = Game.Open(game.Folder, game.CodePage, readOnly, game.Deltas);
        saved.Players = game.Players;
        return saved;
    }
}
