using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class NeedField(Workspace work, bool needed = false, int effect = 0, bool every = false)
{
    private const int Nothing = 0, Switch = 1, Variable = 2, Item = 3, Effect = 4, Ability = 5, EveryFound = 6, EveryHeld = 7, SomeFound = 8, SomeHeld = 9;
    private static readonly string[] Kinds =
    [
        "(nothing)", "Switch is ON", "Variable is at least", "Item is held", "Effect is equipped", "Ability is active",
        "Every effect was found", "Every effect is held", "Effects found, at least", "Effects held, at least",
    ];

    private readonly string[] _offered = Kinds[(needed ? Switch : Nothing)..(work.EffectsOn ? Kinds.Length : Effect)];
    private int _kind = !needed ? Nothing : effect > 0 ? Effect : every && work.EffectsOn ? EveryFound : Switch;
    private int _switch, _variable, _item, _effect = effect, _ability = (int)Lcf.Ability.Fit, _least = 1;

    public bool Picked => _kind != Nothing;

    public bool Ready => !Picked || Shape != null;

    public Test? Shape => _kind switch
    {
        Switch when _switch > 0 => Test.On(_switch),
        Variable when _variable > 0 => Test.AtLeast(_variable, _least),
        Item when _item > 0 => Test.Has(_item),
        Effect when work.EffectSystem.SwitchOf(_effect) is > 0 and var equipped => Test.On(equipped),
        Ability or EveryFound or EveryHeld => Test.On(1),
        SomeFound or SomeHeld => Test.AtLeast(1, _least),
        _ => null,
    };

    private EffectCounter Counter => _kind is EveryFound or SomeFound ? EffectCounter.Found : EffectCounter.Held;

    public Test? Of(NewRecords records) => _kind switch
    {
        Ability => work.EffectSystem.Abilities.Active(records, (Ability)_ability),
        EveryFound or EveryHeld => Counter.Every(records),
        SomeFound or SomeHeld => Counter.AtLeast(records, _least),
        _ => Shape,
    };

    public void Draw(string id, float width)
    {
        ImGui.PushID(id);
        float kind = ComboWidth(_offered), rest = MathF.Floor(width - kind - InnerGap);
        ImGui.SetNextItemWidth(kind);
        Dropdown("##kind", ref _kind, _offered, first: needed ? Switch : Nothing);
        if (_kind >= EveryFound) Tip(Counter == EffectCounter.Found ? "Effects the player loses later still count." : "Only counts the effects the player has right now, grayed out or not.");
        ImGui.SameLine(0, InnerGap);
        if (_kind is SomeFound or SomeHeld)
        {
            Number();
            ImGui.SameLine(0, 0);
            ImGui.Dummy(new Vector2(rest - ImGui.GetItemRectSize().X, 0f));
        }
        else
        {
            ImGui.BeginDisabled(_kind is Nothing or EveryFound or EveryHeld);
            ImGui.SetNextItemWidth(_kind == Variable ? rest - ShortNumberWidth - InnerGap : rest);
            switch (_kind)
            {
                case Variable: NamePicker.Record("##variable", ref _variable, work.Records(DbSections.Variables), Words.None, needed: true); break;
                case Item: NamePicker.Record("##item", ref _item, work.Records(DbSections.Items), Words.None, needed: true); break;
                case Ability: Dropdown("##ability", ref _ability, EffectsTab.Abilities, first: 1); break;
                case Effect: NamePicker.Among("##effect", ref _effect, work.Records(DbSections.Items), work.EffectSystem.WithSwitch); break;
                default: NamePicker.Record("##switch", ref _switch, work.Records(DbSections.Switches), Words.None, needed: true); break;
            }
            ImGui.EndDisabled();
            if (_kind == Variable)
            {
                ImGui.SameLine(0, InnerGap);
                Number();
            }
        }
        ImGui.PopID();
    }

    private void Number()
    {
        ImGui.SetNextItemWidth(ShortNumberWidth);
        ImGui.InputInt("##least", ref _least, 0, 0);
    }
}
