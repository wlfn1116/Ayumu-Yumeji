namespace Ayumu_Yumeji.Yume2kki;

public static class Yume2kkiRules
{
    private static readonly string[] Hostile =
        ["呪", "祟", "怒り", "怒る", "敵解放", "プンスカ", "閉じ込め", "死亡", "閉店", "sisterchainsawed", "夢よ調和を"];
    private static readonly string[] Collected = ["壁紙", "初取", "到達", "SR", "ｼｽｸﾞﾗ", "パズル", "絵柄"];
    private static readonly string[] Undone = ["抑制", "解除", "防止"];

    public static bool Hostile_(string name) =>
        !Collected.Any(mark => name.Contains(mark, StringComparison.Ordinal)) &&
        !Undone.Any(mark => name.Contains(mark, StringComparison.Ordinal)) &&
        Hostile.Any(mark => name.Contains(mark, StringComparison.OrdinalIgnoreCase));

    public static int Season(int nights) => (nights % RotationLength + 4) / 3 % 4;

    public static IEnumerable<(int Variable, int Value)> Nights(Func<int, string> name, int nights)
    {
        yield return (Yume2kkiGame.Profile.NightsVariable, nights);
        if (name(55).Contains("入眠回数", StringComparison.Ordinal)) yield return (55, nights % RotationLength);
        if (name(94).Contains("季節", StringComparison.Ordinal)) yield return (94, Season(nights));
    }

    public const int RotationLength = 554400;
}
