using System.Globalization;

namespace YuukaDev.FactoryPlanner.Core.Numerics;

/// <summary>量を，画面に出す文字列にする．</summary>
public static class QuantityFormat
{
    /// <summary>
    /// 整数はそのまま，端数は小数第 1 位まで（四捨五入）．整数でない量は，丸めて整数になっても小数第 1 位まで出す．
    /// 桁区切りは付けない．PC の文化に依存しない（小数点は「.」，負の数の記号は「-」）．
    /// </summary>
    public static string Format(Rational value) => value.IsInteger
        ? value.Numerator.ToString(CultureInfo.InvariantCulture)
        : value.ToDecimalRounded(1).ToString("0.0", CultureInfo.InvariantCulture);
}
