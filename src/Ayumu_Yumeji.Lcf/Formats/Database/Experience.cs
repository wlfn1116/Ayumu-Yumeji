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
        int steps = Math.Max(0, level - 1);
        Int128 sum = 0;
        if (rules.Is2003) sum = steps * ((Int128)start + correction) + steps * (steps + 1L) / 2 * (Int128)extra;
        else if (start == 0) sum = steps * (Int128)correction;
        else
        {
            // Keep the game's order of operations. Any other order rounds differently.
            double value = start, rate = 1.5 + extra * 0.01;
            for (int i = 0; i < steps && (sum < rules.Most || rate < 1); i++)
            {
                sum += (long)Math.Min(correction + value, int.MaxValue);
                value *= rate;
                rate = (level * 0.002 + 0.8) * (rate - 1) + 1;
            }
        }
        return (int)Int128.Clamp(sum, int.MinValue, rules.Most);
    }
}
