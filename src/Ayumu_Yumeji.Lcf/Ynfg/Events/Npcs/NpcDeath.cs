namespace Ayumu_Yumeji.Lcf;

public enum StaysDead { ThisVisit, ThisDream, ForGood }

public sealed record NpcDeath
{
    private const int UsualMoney = 100, UsualOdds = 8;

    public int Animation, Runs, Money = UsualMoney, OneIn = UsualOdds, MoneyAnimation, Wakes, BodyPlace;
    public string Body = "";
    public Sound Sound = Sound.None;
    public StaysDead Stays;

    public string? Problem => Stays == StaysDead.ThisDream && Wakes == 0 ? DreamEvents.NoWakingUp : null;

    internal NpcDeath Turned() => new()
    {
        Animation = Animation + 1, Runs = Runs + 1, Money = Money + 1, OneIn = OneIn + 1, MoneyAnimation = MoneyAnimation + 1, Wakes = Wakes + 1, Body = $"{Body}+",
        Sound = Sound.Turned(), Stays = Stays == StaysDead.ThisVisit ? StaysDead.ForGood : StaysDead.ThisVisit,
    };

    internal bool LeavesBody => Stays != StaysDead.ThisVisit && Body.Length > 0;
}
