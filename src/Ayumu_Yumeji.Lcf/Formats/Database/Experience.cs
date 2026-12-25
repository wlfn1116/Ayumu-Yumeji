namespace Ayumu_Yumeji.Lcf;

public static class Experience
{
    public static int Levels(bool is2003) => RuntimeLimits.Official(Measure.Level, is2003);

    public static (bool Is2003, int Most) Rules(DatabaseLists db)
    {
        var system = db.Single(DbSections.System);
        int Of(string key) => LcfValue.Int(system, LcfSchema.Struct(DbSections.System.Struct).Field(key)!, db.Is2003);
        int formula = Of("easyrpg_alternative_exp"), most = Of("easyrpg_max_exp");
        return (formula > 0 ? formula != 1 : db.Is2003, most != -1 ? most : db.Is2003 ? 9999999 : 999999);
    }

    public static int Total(int level, int start, int extra, int correction, (bool Is2003, int Most) rules)
    {
        int steps = level - 1;
        long sum = 0;
        if (rules.Is2003)
        {
            for (int i = 1; i <= steps; i++) sum += start + (long)i * extra + correction;
        }
        else
        {
            // Keep the game's order of operations. Any other order rounds differently.
            double value = start, rate = 1.5 + extra * 0.01;
            for (int i = 0; i < steps; i++)
            {
                sum += (long)Math.Min(correction + value, int.MaxValue);
                value *= rate;
                rate = (level * 0.002 + 0.8) * (rate - 1) + 1;
            }
        }
        return (int)Math.Clamp(sum, int.MinValue, rules.Most);
    }
}
