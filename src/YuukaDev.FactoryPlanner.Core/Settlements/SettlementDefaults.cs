namespace YuukaDev.FactoryPlanner.Core.Settlements;

/// <summary>集落の入力の既定．計画には書かず，画面が「使う入力」として使う．</summary>
public static class SettlementDefaults
{
    /// <summary>
    /// 使う入力．<paramref name="input"/> が空で，書き出したときの人口が 1 以上なら，人口だけをその値にした入力．
    /// ほかは <paramref name="input"/> のまま（人口 0 を入れてあっても，空でなければ 0 のまま）．
    /// </summary>
    /// <param name="input">計画の集落の入力．</param>
    /// <param name="currentPopulation">書き出したときの人口．分からなければ null．</param>
    public static SettlementInput Effective(SettlementInput input, long? currentPopulation) =>
        input.IsEmpty && currentPopulation is >= 1 and { } population ? input with { Population = population } : input;
}
