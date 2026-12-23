using System.Reflection;

namespace Ayumu_Yumeji.Core;

internal static class AppInfo
{
    public const string Name = "Ayumu Yumeji", Repository = "wlfn1116/Ayumu-Yumeji", Source = "https://github.com/" + Repository;

    private const string BuiltHere = "dev", BuiltFromCommit = "latest";

    private static readonly string[] Parts =
        (typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? BuiltHere).Split('+', 2);

    public static string Revision { get; } = Parts is [_, { Length: > 0 } commit] ? commit : Parts[0];

    public static bool IsLocal => Parts[0] == BuiltHere;

    public static bool IsNumbered => Parts[0] is not (BuiltHere or BuiltFromCommit);

    public static string Version { get; } = IsNumbered ? Revision : Short(Revision);

    public static string NameAndVersion => $"{Name} {Version}";

    public static string Short(string commit) => commit[..Math.Min(7, commit.Length)];
}
