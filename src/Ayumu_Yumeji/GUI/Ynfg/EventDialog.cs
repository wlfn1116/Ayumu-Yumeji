using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal abstract class EventDialog(Workspace workspace, string title)
{
    protected readonly Workspace work = workspace;
    protected readonly RecordForm _form = new(workspace);
    protected float _label;
    private PlacePicker? _place;
    private bool _open = true;

    protected virtual float Field => Em(30f);

    public abstract string Making { get; }

    public abstract List<EventChange> Make(NewRecords records);

    public virtual (int Page, int Line)? Opens => null;

    protected abstract string? Fields(Game game);

    public bool Draw(Game game)
    {
        OpenAsked(title, ref _open);
        if (!BeginDialog(title)) return false;
        _form.Bind(game);
        string? problem = Fields(game);
        bool accepted = DialogButtons(problem: work.FullIndex == null ? work.MapsUnread : problem);
        ImGui.EndPopup();
        return accepted;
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

    protected void EffectRow(ref int item, List<int> effects)
    {
        Row("Effect");
        NamePicker.Among("##effect", ref item, work.Records(DbSections.Items), effects);
    }

    protected void CommonEventRow(string text, string id, ref int commonEvent)
    {
        Row(text);
        NamePicker.Record(id, ref commonEvent, work.Records(DbSections.CommonEvents), Words.None);
    }

    protected void AnimationRow(string text, string id, ref int animation)
    {
        Row(text);
        NamePicker.Record(id, ref animation, work.Records(DbSections.Animations), Words.None);
    }

    protected void SoundRow(string text, string key, ref Sound sound)
    {
        FormLabel(text, _label);
        _form.Sound(key, ref sound, Field);
    }

    protected void Destination(Game game, bool wakesUp, bool transfers, ref int wakes, ref (int Map, int X, int Y) to, float width)
    {
        const uint field = 1;
        if (wakesUp)
        {
            ImGui.SetNextItemWidth(width);
            NamePicker.Record("##wakes", ref wakes, work.Records(DbSections.CommonEvents), Words.None);
            Tip("The common event that wakes the player up.");
            return;
        }
        _place ??= new PlacePicker();
        ImGui.BeginDisabled(!transfers);
        _place.Field(game, work, field, "Where the player goes", ref to, width);
        ImGui.EndDisabled();
        _place.Draw(game, work);
    }
}
