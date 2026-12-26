using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Playtest
{
    private ReadOnlyMemory<byte>? _initialFrom;
    private List<int> _initial = [1];
    private readonly (int Version, int Actor, List<int>[] Lists)[] _wearable = new (int, int, List<int>[])[4];
    private readonly (Starter Kit, int Version, int[] Values, string[] Texts)[] _stats = new (Starter, int, int[], string[])[4];

    private List<int> InitialParty(Game game)
    {
        var held = game.Database.Single(DbSections.System).Get(0x16);
        if (Nullable.Equals(held, _initialFrom)) return _initial;
        (_initialFrom, _initial) = (held, [.. Database.InitialParty(held).Take(4)]);
        return _initial;
    }

    private static readonly string[] ActorIds = ["##play_actor1", "##play_actor2", "##play_actor3", "##play_actor4"];

    private static void DrawMembers(Workspace work, List<int> party, float inner)
    {
        var actors = work.Records(DbSections.Actors);
        for (int i = 0; i < ActorIds.Length; i++)
        {
            int member = i < party.Count ? party[i] : 0;
            if (i > 0) ImGui.SameLine(0, inner);
            ImGui.SetNextItemWidth(MemberWidth);
            ImGui.BeginDisabled(i > party.Count);
            bool picked = NamePicker.Record(ActorIds[i], ref member, actors, Words.None, needed: i == 0);
            ImGui.EndDisabled();
            if (!picked) continue;
            if (member == 0) party.RemoveRange(i, party.Count - i);
            else if (i < party.Count) party[i] = member;
            else party.Add(member);
        }
    }

    private const int KitSize = 2 + ActorStats.Slots;
    private static readonly string[] SlotNames = ["Weapon", "Shield", "Armor", "Helmet", "Accessory"];

    private static Starter Initial(Game game, int actor)
    {
        var worn = new int[ActorStats.Slots];
        if (!game.Database.Table(DbSections.Actors).TryGetValue(actor, out var record)) return new Starter(actor, 1, worn);
        var def = LcfSchema.Struct("Actor");
        var held = LcfIO.Numbers<short>(record.Get(def.Field("initial_equipment")!.Id));
        for (int slot = 0; slot < worn.Length && slot < held.Length; slot++) worn[slot] = held[slot];
        return Kept(game.Database, actor, LcfValue.Int(record, def.Field("initial_level")!, game.Database.Is2003), worn);
    }

    private static Starter Kept(Database db, int actor, int level, int[] worn)
    {
        for (int slot = 0; slot < worn.Length; slot++)
            if (!ActorStats.Keeps(db, actor, slot, worn[slot])) worn[slot] = 0;
        return new Starter(actor, level, worn);
    }

    private static (Starter Starter, bool Changed) Kit(Game game, List<int> kits, int actor)
    {
        for (int at = 0; at + KitSize <= kits.Count; at += KitSize)
            if (kits[at] == actor) return (Kept(game.Database, actor, kits[at + 1], [.. kits.GetRange(at + 2, ActorStats.Slots)]), true);
        return (Initial(game, actor), false);
    }

    private static void SetKit(Game game, List<int> kits, List<int> party, Starter kit)
    {
        for (int at = kits.Count / KitSize * KitSize - KitSize; at >= 0; at -= KitSize)
            if (kits[at] == kit.Actor || !party.Contains(kits[at])) kits.RemoveRange(at, KitSize);
        var own = Initial(game, kit.Actor);
        if (kit.Level == own.Level && kit.Worn.AsSpan().SequenceEqual(own.Worn)) return;
        kits.Add(kit.Actor);
        kits.Add(kit.Level);
        kits.AddRange(kit.Worn);
    }

    private string[] StatTexts(Game game, int slot, Starter kit)
    {
        int version = game.Database.Version;
        ref var held = ref _stats[slot];
        if (held.Texts == null || held.Version != version || held.Kit.Actor != kit.Actor || held.Kit.Level != kit.Level || !held.Kit.Worn.AsSpan().SequenceEqual(kit.Worn))
        {
            int[] values = ActorStats.Of(game, kit.Actor, kit.Level, kit.Worn);
            held = (kit with { Worn = [.. kit.Worn] }, version, values, [.. values.Select(value => value.ToString())]);
        }
        return held.Texts;
    }

    private void DrawKits(Workspace work, Game game, List<int> party, float inner)
    {
        var db = game.Database;
        var def = LcfSchema.Struct("Actor");
        var kits = party.Select(actor => Kit(game, work.Settings.PlayPartyKits, actor).Starter).ToArray();
        var edited = new bool[kits.Length];
        float least = ImGui.GetStyle().CellPadding.Y;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(0f, least));
        if (ImGui.BeginTable("##party_kits", 1 + kits.Length, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.TableSetupColumn("##kit_label", ImGuiTableColumnFlags.WidthFixed, TickColumn + inner);
            for (int member = 0; member < kits.Length; member++) ImGui.TableSetupColumn(ActorIds[member], ImGuiTableColumnFlags.WidthFixed, MemberWidth + inner);

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ColoredText(Gray, "Level");
            for (int member = 0; member < kits.Length; member++)
            {
                ImGui.TableNextColumn();
                int top = db.Table(DbSections.Actors).TryGetValue(kits[member].Actor, out var record)
                    ? Math.Max(1, Math.Min(LcfValue.Int(record, def.Field("final_level")!, db.Is2003), game.Runtime.Most(Measure.Level))) : 1;
                int level = kits[member].Level;
                ImGui.PushID(member);
                ImGui.SetNextItemWidth(MemberWidth);
                if (WholeNumber("##kit_level", ref level, 1, top))
                {
                    kits[member] = kits[member] with { Level = level };
                    edited[member] = true;
                }
                ImGui.PopID();
            }
            for (int slot = 0; slot < ActorStats.Slots; slot++)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ColoredText(Gray, SlotNames[slot]);
                for (int member = 0; member < kits.Length; member++)
                {
                    ImGui.TableNextColumn();
                    edited[member] |= DrawWorn(work, game, member, ref kits[member], slot);
                }
            }
            for (int stat = 0; stat < RuntimeLimits.Curves.Length; stat++)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ColoredText(Gray, CurveEditor.Names[stat]);
                for (int member = 0; member < kits.Length; member++)
                {
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(StatTexts(game, member, kits[member])[stat]);
                }
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        for (int member = 0; member < kits.Length; member++)
            if (edited[member]) SetKit(game, work.Settings.PlayPartyKits, party, kits[member]);
    }

    private bool DrawWorn(Workspace work, Game game, int member, ref Starter kit, int slot)
    {
        var db = game.Database;
        ref var held = ref _wearable[member];
        if (held.Lists == null || held.Version != db.Version || held.Actor != kit.Actor) held = (db.Version, kit.Actor, ActorStats.Wearable(db, kit.Actor));
        var list = held.Lists[ActorStats.KindFor(db, kit.Actor, slot) - 1];
        int item = kit.Worn[slot];
        ImGui.PushID(member * ActorStats.Slots + slot);
        ImGui.SetNextItemWidth(MemberWidth);
        bool picked = NamePicker.Among("##kit_worn", ref item, work.Records(DbSections.Items), list);
        ImGui.PopID();
        if (picked) kit.Worn[slot] = item;
        return picked;
    }
}
