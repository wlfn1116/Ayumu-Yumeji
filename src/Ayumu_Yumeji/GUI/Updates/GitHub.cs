using System.Security.Cryptography;
using System.Text.Json;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal static class GitHub
{
    private const string Api = "https://api.github.com/repos/" + AppInfo.Repository + "/";
    private const int MostCommits = 100;

    public const string Nothing = "There is nothing to download right now. Try again in a few minutes.";

    private static JsonElement? Ask(string what, CancellationToken cancel) =>
        Web.Read(Api + what, cancel) is { } answer ? JsonElement.Parse(answer) : null;

    public static List<Release> Numbered(CancellationToken cancel) =>
        Ask("releases?per_page=100", cancel) is not { } releases ? [] :
        [.. releases.EnumerateArray().Where(release => !release.GetProperty("prerelease").GetBoolean()).Select(Release.Read)
            .Where(release => release.Number != null).OrderByDescending(release => release.Number)];

    public static List<Release> Latest(CancellationToken cancel) =>
        Ask("releases/tags/latest", cancel) is { } release ? [Release.Read(release)] : [];

    public static (int Newer, int Older)? Apart(string own, string other, CancellationToken cancel) =>
        own == other ? (0, 0) :
        Ask($"compare/{own}...{other}?per_page=1&page=2", cancel) is { } compared ? (compared.GetProperty("ahead_by").GetInt32(), compared.GetProperty("behind_by").GetInt32()) : null;

    public static string Changes(string own, string other, CancellationToken cancel)
    {
        var known = Commits(own, cancel).Select(Hash).ToHashSet();
        return string.Join('\n', Commits(other, cancel).Where(change => !known.Contains(Hash(change)) && change.GetProperty("parents").GetArrayLength() < 2)
            .Select(change => "-" + change.GetProperty("commit").GetProperty("message").GetString()!.Split('\n')[0].Trim()));

        static string Hash(JsonElement change) => change.GetProperty("sha").GetString()!;
    }

    private static IEnumerable<JsonElement> Commits(string from, CancellationToken cancel) =>
        Ask($"commits?sha={from}&per_page={MostCommits}", cancel) is { } commits ? commits.EnumerateArray() : [];

    public static byte[] Download(ReleaseFile file, CancellationToken cancel, Action<int, int> progress)
    {
        byte[] data = Web.Read(file.Address, cancel, progress) ?? throw new FileNotFoundException(Nothing);
        if ("sha256:" + Convert.ToHexStringLower(SHA256.HashData(data)) != file.Digest) throw new InvalidDataException(PackedFile.Damaged);
        return data;
    }
}
