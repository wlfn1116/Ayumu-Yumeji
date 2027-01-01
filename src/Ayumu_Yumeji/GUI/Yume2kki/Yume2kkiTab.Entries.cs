using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;
using Ayumu_Yumeji.Yume2kki;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class Yume2kkiTab
{
    private static float MostGroups(float room) => MathF.Max(Em(10f), room - Em(24f));

    private void DrawPanes(Game game, bool quick)
    {
        var style = ImGui.GetStyle();
        float height = MathF.Floor(MathF.Max(ImGui.GetContentRegionAvail().Y, ImGui.GetFrameHeightWithSpacing() * 10f));
        float name = TextWidth("Group"), count = TextWidth("Count");
        foreach (var line in _lines) (name, count) = (MathF.Max(name, TextWidth(line.Name)), MathF.Max(count, TextWidth(line.Count)));
        float natural = name + count + (Viewing ? 0f : TextWidth("100%")) + (Unlocking ? Toggle(named: false) : 0f) +
                        GroupColumns * (style.CellPadding.X * 2f + 1f) + style.ScrollbarSize;
        if (quick) natural = MathF.Max(natural, QuickWidth);
        float most = MostGroups(ImGui.GetContentRegionAvail().X);
        var width = PaneSize.Of(natural + _wider, MathF.Min(natural, most), most);
        ImGui.BeginGroup();
        DrawGroups(new Vector2(width.Shown, MathF.Max(ImGui.GetFrameHeightWithSpacing() * 4f, height - (quick ? _quick + style.ItemSpacing.Y : 0f))), name);
        if (quick && work.Save is { } save)
        {
            DrawQuick(game, save, width.Shown);
            Remember(ref _quick, ImGui.GetItemRectSize().Y);
        }
        ImGui.EndGroup();
        ImGui.SameLine();
        if (Splitter("##y2_split", new Vector2(6f, height), sideBySide: true, wholeLine: true) is var moved and not 0f) _wider = width.Moved(moved) - natural;
        ImGui.SameLine();
        DrawEntries(game, height);
    }

    private int GroupColumns => Viewing ? 2 : Unlocking ? 4 : 3;

    private static float Toggle(bool named) => MathF.Max(Glyphs.Width("Unlock", Glyph.Unlock, named), Glyphs.Width("Lock", Glyph.Lock, named));

    private void DrawGroups(Vector2 size, float name)
    {
        if (!ImGui.BeginTable(Unlocking ? "##y2_groups_unlocker" : Viewing ? "##y2_groups_viewer" : "##y2_groups", GroupColumns, Grid | ImGuiTableFlags.ScrollY, size)) return;
        ImGui.TableSetupScrollFreeze(0, 1);
        TextColumn("Group", name);
        ImGui.TableSetupColumn("Count", ImGuiTableColumnFlags.WidthStretch);
        if (!Viewing) TextColumn("%", TextWidth("100%"), Unlocking ? ImGuiTableColumnFlags.NoResize : ImGuiTableColumnFlags.None);
        float toggle = Toggle(named: false);
        if (Unlocking) ControlColumn("##toggle", toggle);
        HeadersRow("yume2kki_groups", _lines, false, LineOrder);
        bool changeable = Changeable;
        for (int i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            var key = (line.Group.Kind, line.Group.Where);
            ImGui.PushID(i);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (RowSelectable("##group", _group == key, framed: true, overlap: true)) _group = _group == key ? null : key;
            ImGui.SameLine(0, 0);
            TextFitted(line.Name);
            ImGui.TableNextColumn();
            if (line.Group.Broken) TextFitted(Yellow, line.Count);
            else TextFitted(line.Count);
            if (!Viewing)
            {
                ImGui.TableNextColumn();
                TextFitted(line.Percent);
            }
            if (Unlocking)
            {
                ImGui.TableNextColumn();
                bool unlock = line.Missing.Count > 0;
                ImGui.BeginDisabled(!changeable || (!unlock && line.Earned.Count == 0));
                if (Glyphs.Button(unlock ? "Unlock" : "Lock", unlock ? Glyph.Unlock : Glyph.Lock, name: false, small: true, width: toggle))
                    Change(unlock ? line.Missing : line.Earned, locking: !unlock);
                ImGui.EndDisabled();
                if (line.Group.Kind == GroupKind.Other) Tip("Hostile and out of reach entries are left out.", disabled: true);
            }
            ImGui.PopID();
        }
        EndGrid();
    }

    private void DrawEntries(Game game, float height)
    {
        var shown = Shown(out bool fresh);
        bool kinds = _group is not { } picked || picked.Kind == GroupKind.Other;
        bool where = work.Settings.Yume2kkiShowWhere, marks = Unlocking || (!Viewing && !work.Settings.Yume2kkiOnlyMissing);
        if (!ImGui.BeginTable(Id(kinds ? "##y2_entries_kinds" : "##y2_entries", where ? "_where" : "", Unlocking ? "_unlocker" : marks ? "" : "_plain"),
                              (kinds ? 3 : 2) + (marks ? 1 : 0) + (where ? 2 : 0), Grid | ImGuiTableFlags.ScrollY, new Vector2(0f, height)))
            return;
        ImGui.TableSetupScrollFreeze(0, 1);
        if (kinds) ImGui.TableSetupColumn(_group == null ? "Group" : "Kind", ImGuiTableColumnFlags.WidthFixed, LabelWidth("Map out of reach", "Worlds Visited", "PC Wallpapers"));
        ImGui.TableSetupColumn("No.", ImGuiTableColumnFlags.WidthFixed, LabelWidth("0000"));
        ControlColumn("Name", MathF.Max(LookWidth, ListenWidth), stretch: true, weight: 3f, flags: where ? ImGuiTableColumnFlags.None : ImGuiTableColumnFlags.NoResize);
        if (where)
        {
            ImGui.TableSetupColumn("Needs", ImGuiTableColumnFlags.WidthStretch, 3f);
            ControlColumn("Where", PlaceWidth, stretch: true, weight: 2f, flags: ImGuiTableColumnFlags.NoResize);
        }
        if (marks) ControlColumn("##buttons", Unlocking ? Toggle(named: true) : Glyphs.Available ? Glyphs.MarkWidth : TextWidth("Done"));
        HeadersRow("yume2kki_entries", shown, fresh, EntryOrder);
        StartAtTop(ref _listed, (_shownFor.Filter, _shownFor.Group, _shownFor.OnlyMissing));
        if (shown.Count == 0)
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(kinds ? 2 : 1);
            ImGui.AlignTextToFramePadding();
            TextFitted(Gray, WhyEmpty());
        }
        bool changeable = Changeable;
        foreach (int i in VisibleRows(shown.Count))
        {
            var row = _rows[shown[i]];
            ImGui.PushID(i);
            DrawEntry(game, row, kinds);
            if (where) DrawPlace(game, row);
            if (Unlocking) DrawToggle(row.Entry, changeable);
            else if (marks && row.Entry.Done)
            {
                ImGui.TableNextColumn();
                if (Glyphs.Available) Glyphs.Mark(Glyph.Check, ImGui.GetColorU32(Green));
                else ColoredText(Green, "Done");
            }
            ImGui.PopID();
        }
        EndGrid();
    }

    private static float LookWidth => Glyphs.Width("Picture", Glyph.Show, name: false);

    private static float ListenWidth => MathF.Max(Glyphs.Width("Play", Glyph.Note, name: false), Glyphs.Width("Stop", Glyph.Note, name: false));

    private static float PlaceWidth =>
        Glyphs.Width("Show on map", Glyph.MapPin, name: false) + ImGui.GetStyle().ItemSpacing.X + Glyphs.Width("Route", Glyph.Directions, name: false);

    private void DrawEntry(Game game, Row row, bool kinds)
    {
        var entry = row.Entry;
        bool pictured = Pictured(game, entry);
        var tune = !pictured && entry.Tune is { } heard && game.FilePath(heard.Folder, heard.Sound.Name) != null ? heard : null;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        RowSelectable("##entry", framed: true, overlap: true);
        bool doubled = RowDoubleClicked();
        if (doubled && ImGui.TableGetHoveredColumn() == (kinds ? 2 : 1) && (pictured || tune != null))
        {
            if (tune != null) Play(tune);
            else View(row);
        }
        else if (entry.Place is { } at && (doubled || EnterOnItem())) Show(at);
        ImGui.SameLine(0, 0);
        if (kinds)
        {
            TextFitted(entry.Other == OtherKind.Hostile ? Red : Gray, row.Kind);
            ImGui.TableNextColumn();
        }
        TextFitted(row.Number);
        ImGui.TableNextColumn();
        if (pictured)
        {
            TextBefore(row.Name, LookWidth);
            if (Glyphs.Button("Picture", Glyph.Show, name: false, small: true, tip: false)) View(row);
            Peek(game, entry.Pictures);
        }
        else if (tune != null)
        {
            float listen = ListenWidth;
            TextBefore(row.Name, listen);
            Listen(tune, listen);
        }
        else TextFitted(row.Name);
    }

    private void DrawPlace(Game game, Row row)
    {
        ImGui.TableNextColumn();
        TextFitted(NeedsText(row));
        ImGui.TableNextColumn();
        string at = WhereText(row);
        if (row.Entry.Place is not { } place)
        {
            TextFitted(at);
            return;
        }
        TextBefore(at, PlaceWidth);
        if (Glyphs.Button("Show on map", Glyph.MapPin, name: false, small: true, tip: false)) Show(place);
        Spot(game, place);
        ImGui.SameLine();
        if (Glyphs.Button("Route", Glyph.Directions, name: false, small: true)) work.AskExplorer(select: place.Map, onlyRoutes: true, show: true);
        Tip("Shows the way there on the Explorer tab.");
    }

    private void DrawToggle(Entry entry, bool changeable)
    {
        ImGui.TableNextColumn();
        bool can = entry.Done ? entry.Lockable : entry.Unlockable;
        ImGui.BeginDisabled(!changeable || !can);
        if (Glyphs.Button(entry.Done ? "Lock" : "Unlock", entry.Done ? Glyph.Lock : Glyph.Unlock, small: true, width: Toggle(named: true)))
            Change(new HashSet<string> { entry.Key }, locking: entry.Done);
        ImGui.EndDisabled();
        if (!can) Tip(entry.Done ? "Can't be locked." : entry.Needs.Count > 0 ? "Only Unlock all unlocks this." : "Can't be unlocked.", disabled: true);
    }

    private static bool Pictured(Game game, Entry entry) => entry.Pictures.Any(p => game.Asset(p.Folder, p.Name) != null);

    private void View(Row row)
    {
        _viewing = row.Entry.Key;
        _picture.Open();
    }

    private void Listen(Tune tune, float width)
    {
        bool file = work.IsPlaying(tune.Folder, tune.Sound.Name), exact = file && Exact(tune);
        if (file && !exact) ImGui.PushStyleColor(ImGuiCol.Button, SameFile);
        bool pressed = Glyphs.Button(exact ? "Stop###note" : "Play###note", Glyph.Note, filled: exact, name: false, small: true, width: width, tip: false);
        if (file && !exact) ImGui.PopStyleColor();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip)) WrappedTooltip(tune.Sound.Name);
        if (pressed) Play(tune);
    }

    private bool Exact(Tune tune) => work.IsPlaying(tune.Folder, tune.Sound);

    private void Play(Tune tune)
    {
        if (Exact(tune)) work.Player(tune.Folder).Stop();
        else work.PlaySound(tune.Folder, tune.Sound);
    }

    private List<Texture> Loaded(Game game, IReadOnlyList<Art> pictures) =>
        [.. pictures.Select(p => work.Previews.Get(game, p.Folder, p.Name, p.Keyed, solid: p is { Folder: "Picture", Keyed: false })).OfType<Texture>()];

    private static Vector2 PeekSize(int pictures)
    {
        var (window, half) = TooltipRoom();
        return Snap(GameArt.Screen * PixelFit(new Vector2(window.X, half.Y), GameArt.Screen * new Vector2(pictures, 1f), PixelZoom(1f)));
    }

    private void Peek(Game game, IReadOnlyList<Art> pictures)
    {
        if (!ImGui.IsItemHovered() || Loaded(game, pictures) is not { Count: > 0 } loaded) return;
        ImGui.BeginTooltip();
        Vector2 size = PeekSize(loaded.Count);
        var dl = ImGui.GetWindowDrawList();
        for (int i = 0; i < loaded.Count; i++)
        {
            if (i > 0) ImGui.SameLine();
            Vector2 at = Snap(ImGui.GetCursorScreenPos());
            ImGui.Dummy(size);
            dl.AddRectFilled(at, at + size, 0xFF000000);
            Previews.DrawFitted(dl, loaded[i], at, size);
        }
        ImGui.EndTooltip();
    }

    private void DrawPicture(Game game)
    {
        if (!_picture.IsOpen) return;
        int index = -1;
        var row = _viewing != null && _rowAt.TryGetValue(_viewing, out index) ? _rows[index] : null;
        var style = ImGui.GetStyle();
        float under = style.ItemSpacing.Y * 2f + ImGui.GetFrameHeight();
        Vector2 Around(Vector2 box) => DialogAround(box + new Vector2(2f, 2f + under));
        string title = row != null ? Id(row.Kind, " ", row.Number) : "";
        if (!_picture.Begin(title, row != null, Around(GameArt.Screen * PixelZoom(2f)), Around(GameArt.Screen * style.FontScaleDpi), work)) return;
        int at = _shown.IndexOf(index), back = Neighbor(game, at, -1), next = Neighbor(game, at, 1);
        var space = ImGui.GetContentRegionAvail();
        Vector2 box = new(space.X, space.Y - under), corner = GameArt.Box("##picture", box);
        var loaded = Loaded(game, row!.Entry.Pictures);
        float part = (box.X - 2f) / Math.Max(1, loaded.Count);
        for (int i = 0; i < loaded.Count; i++)
        {
            Vector2 from = corner + new Vector2(1f + i * part, 1f), size = new(part, box.Y - 2f);
            GameArt.Whole(ImGui.GetWindowDrawList(), loaded[i], from, size);
            var whole = GameArt.Frame(loaded[i], GraphicKind.Whole);
            PictureWindow.Picture(Id("##picture", i.ToString()), from, from + size, whole.Size, dl => GameArt.Draw(dl, whole, Vector2.Zero, 1f), loaded.Count == 1, work.Log);
        }
        ImGui.Spacing();
        var (name, artist) = row.Group.Kind == GroupKind.Wallpapers
            ? (Translated(row.Group.TextMap, row.Entry.Name), Translated(row.Group.TextMap, row.Entry.Detail))
            : (row.Name, "");
        float left = ImGui.GetCursorPosX(), width = ImGui.GetContentRegionAvail().X;
        float middle = left + MathF.Floor((width - PictureWindow.StepsWidth) * 0.5f), room = middle - left - style.ItemSpacing.X;
        ImGui.AlignTextToFramePadding();
        if (name.Length > 0)
        {
            TextFitted("Name: " + name, width - room);
            ImGui.SameLine();
        }
        ImGui.SetCursorPosX(middle);
        int step = PictureWindow.Steps(back >= 0, next >= 0);
        if (artist.Length > 0)
        {
            string by = "Artist: " + artist;
            ImGui.SameLine();
            ImGui.SetCursorPosX(left + width - MathF.Min(TextWidth(by), room));
            TextFitted(by);
        }
        if (step != 0) _viewing = _rows[_shown[step < 0 ? back : next]].Entry.Key;
        ImGui.EndPopup();
    }

    private int Neighbor(Game game, int at, int step)
    {
        if (at < 0) return -1;
        var group = _rows[_shown[at]].Group;
        for (int i = at + step; i >= 0 && i < _shown.Count; i += step)
        {
            var row = _rows[_shown[i]];
            if (row.Group.Kind == group.Kind && row.Group.Where == group.Where && Pictured(game, row.Entry)) return i;
        }
        return -1;
    }

    private void Show(Place place) =>
        work.OpenMap(place.X >= 0 && place.Y >= 0 ? new MapTarget(place.Map, place.X, place.Y) : new MapTarget(place.Map, -1, -1, place.Event));

    private void Spot(Game game, Place place)
    {
        if (!ImGui.IsItemHovered()) return;
        _spot.Want(game, place.Map, work.MapInMemory, (place.X, place.Y));
        if (_spot.Scene() == null) return;
        ImGui.BeginTooltip();
        Vector2 at = Snap(ImGui.GetCursorScreenPos()), size = PeekSize(1);
        ImGui.Dummy(size);
        _spot.Draw(ImGui.GetWindowDrawList(), place.X, place.Y, game.Database.NewGame, at, size);
        ImGui.EndTooltip();
    }

    private void DrawAlso()
    {
        bool locking = _changeFor.Lock;
        string verb = locking ? "Lock" : "Unlock";
        OpenAsked(AlsoPopup, ref _ask);
        if (!BeginDialog(verb + AlsoPopup)) return;
        if (_pending is not { } pending)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        ImGui.TextUnformatted($"This also {(locking ? "locks" : "unlocks")} {Entries(pending.Names.Length)}:");
        if (pending.Names.Length > MostListed) DrawNames(pending, ImGui.GetItemRectSize().X);
        else DialogList(pending.Names);
        ImGui.Spacing();
        if (Theme.PrimaryButton(verb, DialogButton))
        {
            _pending = null;
            ImGui.CloseCurrentPopup();
            if (Stale() is { } why) work.Log.LogWarning(why);
            else Apply(pending.Changes, locking);
        }
        ImGui.SetItemDefaultFocus();
        ImGui.SameLine();
        if (CancelButton()) _pending = null;
        ImGui.EndPopup();
    }

    private static void DrawNames(Question asked, float least)
    {
        var style = ImGui.GetStyle();
        float font = ImGui.GetFontSize(), line = ImGui.GetTextLineHeightWithSpacing();
        if (asked.Font != font) (asked.Font, asked.Widest) = (font, asked.Names.Max(name => ImGui.CalcTextSize(name).X));
        float wide = MathF.Max(asked.Widest + style.ScrollbarSize + style.WindowPadding.X * 2f, MathF.Max(least, DialogButton.X * 2f + style.ItemSpacing.X));
        ImGui.BeginChild("##also", new Vector2(MathF.Min(MathF.Ceiling(wide), DialogRoom.X), line * MostListed - style.ItemSpacing.Y + style.WindowPadding.Y * 2f), ImGuiChildFlags.Borders);
        foreach (int row in VisibleRows(asked.Names.Length, line)) TextFitted(asked.Names[row]);
        ImGui.EndChild();
    }

    private string RowText(string key)
    {
        if (!_rowAt.TryGetValue(key, out int at)) return key;
        var row = _rows[at];
        return OneLine(string.Join(' ', ((string[])[row.Kind, row.Number, row.Name]).Where(part => part.Length > 0)));
    }

    public void Frame()
    {
        if (!ReferenceEquals(_game, work.Game)) Reset(work.Game);
        if (_game == null) return;
        if (_building.TryTake(out var completion, out var failed))
        {
            work.EndProgress(_building);
            (_builtFor, _completion) = (_buildingFor, completion);
            if (completion == null)
            {
                _counting.Cancel();
                Forget();
                work.Log.LogError("Could not count Yume 2kki's progress: " + failed?.Message);
            }
        }
        else if (_building.Progress is var (done, total)) work.ShowProgress(_building, done, total, "Counting progress");
        if (_counting.TryTake(out var tally, out failed))
        {
            if (tally != null) (_tally, _tallyFor) = (tally, _countFor);
            else work.Log.LogError("Could not count the save's progress: " + failed?.Message);
        }
        if (_changing.TryTake(out var changes, out failed)) Changed(changes, failed);
        if (_tally != null && !ReferenceEquals(_tallyFor.Save, work.Save)) Forget();
    }
}
