using System.Runtime.InteropServices;
using System.Text.Json;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed record ReleaseFile(string Address, string Digest);

internal sealed record Release(string Tag, string Commit, DateTime Published, string Text, ReleaseFile? File)
{
    private static readonly bool Intel = RuntimeInformation.ProcessArchitecture == Architecture.X64;

    private static readonly string ForThisSystem =
        OperatingSystem.IsWindows() ? $"-Windows-{(Intel ? "x86_64" : "arm64")}." :
        OperatingSystem.IsMacOS() ? $"-macOS-{(Intel ? "x86_64" : "arm64")}." : $"-Linux-{(Intel ? "x86_64" : "aarch64")}.";

    public Version? Number { get; } = Version.TryParse(Tag, out var number) ? number : null;

    public string Revision => Number != null ? Tag : Commit;

    public string Name => Number != null ? Tag : AppInfo.Short(Commit);

    public string Page => $"{AppInfo.Source}/releases/tag/{Tag}";

    public static Release Read(JsonElement json)
    {
        string Words(string name) => json.GetProperty(name).GetString() ?? "";
        ReleaseFile? file = null;
        foreach (var asset in json.GetProperty("assets").EnumerateArray())
            if (asset.GetProperty("name").GetString() is { } name && name.Contains(ForThisSystem, StringComparison.Ordinal))
                file = new ReleaseFile(asset.GetProperty("browser_download_url").GetString()!, asset.GetProperty("digest").GetString() ?? "");
        return new Release(Words("tag_name"), Words("target_commitish"), json.GetProperty("published_at").GetDateTime().ToLocalTime(), Words("body").Trim(), file);
    }
}
