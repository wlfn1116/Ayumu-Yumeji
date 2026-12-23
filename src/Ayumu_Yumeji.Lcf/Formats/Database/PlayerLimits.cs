namespace Ayumu_Yumeji.Lcf;

public static class PlayerLimits
{
    public const int MostInt = int.MaxValue, MostShort = short.MaxValue, MostByte = byte.MaxValue;
    public const int Tenths = MostInt / 60, TimerSeconds = (MostInt - 59) / 60, PanSquares = MostInt / 256;
    public const int ParallaxSpeed = 30, BackgroundSpeed = 29, Digits = 10, LeastTempo = 10, MostTempo = 400;

    public static (int Least, int Most) OfSound(string field) => field switch { "tempo" => (LeastTempo, MostTempo), "fadein" => (0, 10000), _ => (0, 100) };

    public static int Seconds(int minutes, int seconds) => (int)Math.Clamp(minutes * 60L + Math.Clamp(seconds, 0, 59), 0, TimerSeconds);
}
