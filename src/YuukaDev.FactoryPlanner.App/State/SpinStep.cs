namespace YuukaDev.FactoryPlanner.App.State;

/// <summary>数字の欄の上下のボタンを 1 回押したあとの値．<c>direction</c> は，上が +1，下が −1．</summary>
internal static class SpinStep
{
    // 人口は，この倍数にそろえる
    private const long PopulationUnit = 10;

    /// <summary>台数は 1 ずつ．1〜<see cref="AmountText.MaxCount"/> に収める．</summary>
    public static int Count(int current, int direction) =>
        (int)Math.Clamp((long)current + direction, 1, AmountText.MaxCount);

    /// <summary>
    /// 人口は，上なら <paramref name="current"/> より大きい最小の 10 の倍数，下なら小さい最大の 10 の倍数．
    /// 0〜<see cref="AmountText.MaxPopulation"/> に収める．
    /// </summary>
    public static long Population(long current, int direction)
    {
        // 桁あふれしないように，先に扱える範囲の 1 つ外までに収める（そこから下を押すと，上限になる）
        var from = Math.Clamp(current, 0, AmountText.MaxPopulation + 1);
        var next = direction > 0 ? (from / PopulationUnit) + 1 : (from - 1) / PopulationUnit;
        return Math.Clamp(next * PopulationUnit, 0, AmountText.MaxPopulation);
    }
}
