using System.Numerics;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Candidates;

/// <summary>候補の箱を足すときの，台数（手入力の箱では量）を出す．</summary>
public static class MachineCount
{
    /// <summary>
    /// <paramref name="needed"/> を満たす最小の台数．
    /// <paramref name="needed"/> が 0 以下か，<paramref name="perMachine"/> が null か 0 以下なら 1．
    /// int に収まらないときは <see cref="int.MaxValue"/>．
    /// </summary>
    public static int MinimumFor(Rational needed, Rational? perMachine)
    {
        if (needed.Sign <= 0 || perMachine is not { Sign: > 0 } each)
        {
            return 1;
        }

        return (int)BigInteger.Min((needed / each).Ceiling(), int.MaxValue);
    }

    /// <summary>
    /// 「手入力の箱で入れる」で足す量．小数で正確に書けるならその値，書けなければ小数第 1 位に切り上げた値
    /// （不足を残さないため）．0 以下なら 0．decimal に収まらないときは <see cref="decimal.MaxValue"/>．
    /// </summary>
    public static decimal ManualAmountFor(Rational needed)
    {
        if (needed.Sign <= 0)
        {
            return 0m;
        }

        if (needed.TryToExactDecimal(out var exact))
        {
            return exact;
        }

        return needed.CeilingToDecimals(1).TryToExactDecimal(out var rounded) ? rounded : decimal.MaxValue;
    }
}
