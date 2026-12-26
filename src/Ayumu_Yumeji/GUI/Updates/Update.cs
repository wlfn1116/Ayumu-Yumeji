namespace Ayumu_Yumeji.GUI;

internal sealed record Update(Release Release, (int Newer, int Older)? Apart, List<(string Name, string Text)> News)
{
    public bool IsOwn => Apart is (0, 0);
    public bool IsNew => Apart is { Newer: > 0 };
    public bool IsOld => Apart is { Newer: 0, Older: > 0 };

    public string Title { get; } = $"{(Release.Number != null ? "Stable" : "Latest")} {Release.Name}";

    public string Facts { get; } = $"{Release.Published:yyyy-MM-dd}" + Apart switch
    {
        { Newer: > 0 and var newer } => $", {Changes(newer)} newer than your version",
        { Older: > 0 and var older } => $", {Changes(older)} older than your version",
        _ => "",
    };

    private static string Changes(int count) => count == 1 ? "1 change" : $"{count} changes";

    public static Update Newest(string channel, string own, CancellationToken cancel)
    {
        var releases = channel == Updater.Stable ? GitHub.Numbered(cancel) : GitHub.Latest(cancel);
        if (releases is not [var newest, ..]) throw new FileNotFoundException(GitHub.Nothing);
        var apart = GitHub.Apart(own, newest.Revision, cancel);
        List<(string Name, string Text)> news = apart is not { Newer: > 0 } ? [] :
            newest.Number == null ? [(newest.Name, GitHub.Changes(own, newest.Commit, cancel))] :
            [.. releases.Where(release => release == newest || Version.TryParse(own, out var mine) && release.Number > mine).Select(release => (release.Name, release.Text))];
        return new Update(newest, apart, news.FindAll(one => one.Text.Length > 0));
    }
}
