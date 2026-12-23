using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal static class GameProfiles
{
    public static GameProfile Of(Game game) => Yume2kki.Yume2kkiGame.Detect(game) ? Yume2kki.Yume2kkiGame.Profile : GameProfile.Unknown;
}
