using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class NeedField
{
    private static readonly string[] Kinds =
    [
        "(nothing)", "Switch is ON", "Variable is at least", "Item is held", "Weather is", "Weather strength, at least", "Weather has lasted",
        "Effect is equipped", "Ability is active", "Every effect was found", "Every effect is held", "Effects found, at least", "Effects held, at least", "Something else",
    ];
    private const string Seconds = "sec";
    private static readonly string[] Strengths = CommandText.WeatherPowers[1..], Abilities = EffectsTab.Abilities[1..];

    private readonly Workspace work;
    private readonly bool _needed;
    private ConditionKind[] _offered = [];
    private string[] _names = [];
    private ConditionKind _kind;
    private EventCondition _other;
    private int _switch, _variable, _item, _effect, _ability = (int)Ability.Fit, _least = 1, _weather = Weather.StrongRain.Type, _strength, _seconds = 30;

    public NeedField(Workspace workspace, bool needed = false, int effect = 0, bool every = false)
    {
        (work, _needed, _effect) = (workspace, needed, effect);
        Offer(!needed ? ConditionKind.None : effect > 0 ? ConditionKind.Effect : every && work.EffectsOn ? ConditionKind.EveryFound : ConditionKind.Switch);
    }

    public bool Picked => _kind != ConditionKind.None;

    public bool Ready => !Picked || Shape != null;

    public Test? Shape => Value.Shape(work.EffectSystem);

    public Test? Of(NewRecords records) => Value.Of(records, work.EffectSystem);

    public EventCondition Value
    {
        get => _kind switch
        {
            ConditionKind.Switch => new(_kind, _switch),
            ConditionKind.Variable => new(_kind, _variable, _least),
            ConditionKind.Item => new(_kind, _item),
            ConditionKind.Weather => new(_kind, _weather),
            ConditionKind.Strength => new(_kind, _weather, _strength + 1),
            ConditionKind.Lasts => new(_kind, _weather, _seconds),
            ConditionKind.Effect => new(_kind, _effect),
            ConditionKind.Ability => new(_kind, _ability),
            ConditionKind.SomeFound or ConditionKind.SomeHeld => new(_kind, 0, _least),
            ConditionKind.Other => _other,
            _ => new(_kind),
        };
        set
        {
            var (kind, id, number) = value;
            Offer(kind);
            switch (kind)
            {
                case ConditionKind.Switch: _switch = id; break;
                case ConditionKind.Variable: (_variable, _least) = (id, number); break;
                case ConditionKind.Item: _item = id; break;
                case ConditionKind.Weather: _weather = id; break;
                case ConditionKind.Strength: (_weather, _strength) = (id, number - 1); break;
                case ConditionKind.Lasts: (_weather, _seconds) = (id, number); break;
                case ConditionKind.Effect: _effect = id; break;
                case ConditionKind.Ability: _ability = id; break;
                case ConditionKind.SomeFound or ConditionKind.SomeHeld: _least = number; break;
                case ConditionKind.Other: _other = value; break;
            }
        }
    }

    private void Offer(ConditionKind first)
    {
        _kind = first;
        _offered = [.. Enum.GetValues<ConditionKind>().Where(kind => kind == first || kind switch { ConditionKind.None => !_needed, ConditionKind.Other => false, >= ConditionKind.Effect => work.EffectsOn, _ => true })];
        _names = [.. _offered.Select(kind => Kinds[(int)kind])];
    }

    private float Taken => _kind switch
    {
        ConditionKind.Variable => ShortNumberWidth + InnerGap,
        ConditionKind.Strength => ComboWidth(Strengths) + InnerGap,
        ConditionKind.Lasts => ShortNumberWidth + TextWidth(Seconds) + InnerGap * 2f,
        _ => 0f
    };

    public void Draw(string id, float width)
    {
        ImGui.PushID(id);
        float kind = ComboWidth(_names), rest = MathF.Max(Taken + Em(5f), MathF.Floor(width - kind - InnerGap));
        int at = Array.IndexOf(_offered, _kind);
        ImGui.SetNextItemWidth(kind);
        if (Dropdown("##kind", ref at, _names)) _kind = _offered[at];
        if (_kind is ConditionKind.EveryFound or ConditionKind.SomeFound) Tip("Effects the player loses later still count.");
        else if (_kind is ConditionKind.EveryHeld or ConditionKind.SomeHeld) Tip("Only counts the effects the player has right now, grayed out or not.");
        ImGui.SameLine(0, InnerGap);
        if (_kind is ConditionKind.Weather or ConditionKind.Strength or ConditionKind.Lasts) DrawWeather(rest);
        else if (_kind is ConditionKind.SomeFound or ConditionKind.SomeHeld)
        {
            Number();
            ImGui.SameLine(0, 0);
            ImGui.Dummy(new Vector2(rest - ImGui.GetItemRectSize().X, 0f));
        }
        else if (_kind == ConditionKind.Other)
        {
            ImGui.AlignTextToFramePadding();
            TextSlot(Gray, work.Text!.Condition(Shape!.Value), rest);
        }
        else
        {
            ImGui.BeginDisabled(_kind is ConditionKind.None or ConditionKind.EveryFound or ConditionKind.EveryHeld);
            ImGui.SetNextItemWidth(rest - Taken);
            switch (_kind)
            {
                case ConditionKind.Variable: NamePicker.Record("##variable", ref _variable, work.Records(DbSections.Variables), Words.None, needed: true); break;
                case ConditionKind.Item: NamePicker.Record("##item", ref _item, work.Records(DbSections.Items), Words.None, needed: true); break;
                case ConditionKind.Ability: Dropdown("##ability", ref _ability, Abilities, first: 1); break;
                case ConditionKind.Effect: NamePicker.Among("##effect", ref _effect, work.Records(DbSections.Items), work.EffectSystem.WithSwitch); break;
                default: NamePicker.Record("##switch", ref _switch, work.Records(DbSections.Switches), Words.None, needed: true); break;
            }
            ImGui.EndDisabled();
            if (_kind == ConditionKind.Variable)
            {
                ImGui.SameLine(0, InnerGap);
                Number();
            }
        }
        ImGui.PopID();
    }

    private string WeatherName(int type) => type > 0 ? Words.Named(CommandText.Weathers, type) : _kind == ConditionKind.Strength ? "Any weather" : "Clear";

    private void DrawWeather(float width)
    {
        int[] types = [.. Weather.Types(work.Game!.Runtime.Commands2003)];
        if (_kind == ConditionKind.Strength)
        {
            ImGui.SetNextItemWidth(ComboWidth(Strengths));
            Dropdown("##strength", ref _strength, Strengths);
            ImGui.SameLine(0, InnerGap);
        }
        ImGui.SetNextItemWidth(width - Taken);
        Dropdown("##weather", ref _weather, types, WeatherName);
        if (_kind != ConditionKind.Lasts) return;
        ImGui.SameLine(0, InnerGap);
        ImGui.SetNextItemWidth(ShortNumberWidth);
        if (WholeNumber("##seconds", ref _seconds)) _seconds = Math.Max(1, _seconds);
        Unit(Seconds);
    }

    private void Number()
    {
        ImGui.SetNextItemWidth(ShortNumberWidth);
        WholeNumber("##least", ref _least);
    }
}
