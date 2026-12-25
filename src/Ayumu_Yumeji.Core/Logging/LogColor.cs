using System.Text.RegularExpressions;

namespace Ayumu_Yumeji.Core;

internal static partial class LogColor
{
    public static string Color(string text, int rgb) => $"\e[38;2;{rgb >> 16};{rgb >> 8 & 255};{rgb & 255}m{text}\e[0m";

    public static string White(string text) => Color(text, 0xFFFFFF);

    public static string Remove(string text) => Code().Replace(text, "");

    [GeneratedRegex(@"\e\[(?:38;2;([0-9]{1,3});([0-9]{1,3});([0-9]{1,3})|0)m")]
    public static partial Regex Code();
}
