using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal abstract class EventDialog(Workspace workspace, Map map, NewRecords? live = null)
{
    protected readonly Workspace work = workspace;
    protected readonly Map _map = map;
    protected readonly RecordForm _form = new(workspace);
    protected readonly HashSet<PlanPlace> _dropped = [];
    protected float _label;
    private readonly PlanPreview _preview = new(workspace, map);
    private NewRecords? _live = live;
    private Drafted? _again;
    private PlacePicker? _place;
    private bool _open = true;

    protected virtual float Widest => Em(30f);

    protected virtual float Field => MathF.Max(Em(10f), MathF.Min(Widest, DialogRoom.X - _label));

    protected float Beside(float taken) => MathF.Max(Em(5f), Field - taken - InnerGap);

    public abstract string Title { get; }

    public abstract string Making { get; }

    public virtual (int Page, int Line)? Opens => null;

    protected abstract string? Fields(Game game);

    protected abstract void Make(NewRecords draft);

    protected virtual void MakeAgain(NewRecords draft) { }

    protected virtual void DrawByHand(string? problem) { }

    public virtual void Apply(EventPlan plan) => plan.Apply();

    protected NewRecords Live => _live ??= work.NewRecords(work.FullIndex!);

    protected EventPlan Planned(Action<NewRecords> make) => new(Live, Again, Draft(make), _dropped);

    protected EventPlan Unchanged() => new(Live, Again, Again, _dropped);

    protected virtual void Restart() => _again = null;

    private Drafted Again => _again ??= Draft(MakeAgain);

    private Drafted Draft(Action<NewRecords> make)
    {
        var draft = Live.Draft();
        make(draft);
        return new Drafted(draft);
    }

    public EventPlan? Draw(Game game)
    {
        OpenAsked(Title, ref _open);
        if (!BeginDialog(Title, BodyScrolls)) return null;
        _form.Bind(game);
        BeginBody();
        string? problem = Fields(game);
        EndBody();
        if (work.FullIndex == null) problem = work.MapsUnread;
        DrawByHand(problem);
        bool accepted = DialogButtons(problem: problem);
        ImGui.SameLine();
        ImGui.BeginDisabled(problem != null);
        if (ImGui.Button("Show changes...")) _preview.Ask();
        ImGui.EndDisabled();
        Tip(problem ?? "Lists the pages, switches, variables, and common events that OK adds or changes.", disabled: true);
        if (_preview.Draw(game, () => Planned(Make), _dropped)) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
        return accepted ? Planned(Make) : null;
    }

    protected void Row(string text, float width = 0f)
    {
        FormLabel(text, _label);
        ImGui.SetNextItemWidth(width > 0f ? width : Field);
    }

    protected string PageLine(EventPage page) => $"{page.Number}: {(page.Condition.Flags == 0 ? "no conditions" : work.Text!.PageCondition(page.Condition))}";

    protected void PageRow(MapEvent ev, ref EventPage page)
    {
        Row("Page");
        ImGui.BeginDisabled(ev.Pages.Count == 1);
        if (FittedCombo("##page", PageLine(page)))
        {
            foreach (var other in ev.Pages)
                if (ComboRow(PageLine(other), other == page)) page = other;
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();
    }

    protected bool CommonEvent(string id, ref int commonEvent) => NamePicker.Record(id, ref commonEvent, work.Records(DbSections.CommonEvents), Words.None);

    protected bool Animation(string id, ref int animation) => NamePicker.Record(id, ref animation, work.Records(DbSections.Animations), Words.None);

    protected void SoundRow(string text, string key, ref Sound sound)
    {
        FormLabel(text, _label);
        _form.Sound(key, ref sound, Field);
    }

    protected void Place(Game game, ref (int Map, int X, int Y) to, float width)
    {
        const uint field = 1;
        _place ??= new PlacePicker();
        _place.Field(game, work, field, "Where the player goes", ref to, width);
        _place.Draw(game, work);
    }
}
