using System.Globalization;
using System.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Numerics;

/// <summary>量を，画面に出す文字列にする．</summary>
public static class QuantityFormat
{
    /// <summary>
    /// 整数はそのまま，端数は小数第 1 位まで（四捨五入．ちょうど半分は 0 から遠い方へ）．
    /// 整数でない量は，丸めて整数になっても小数第 1 位まで出す．「-」は，丸めた結果が 0 でない負の数にだけ付ける．
    /// 桁区切りは付けない．PC の文化に依存しない（小数点は「.」，負の数の記号は「-」）．
    /// </summary>
    public static string Format(Rational value)
    {
        if (value.IsInteger)
        {
            return value.Numerator.ToString(CultureInfo.InvariantCulture);
        }

        // decimal に直すと，桁の大きい量で例外になるので，BigInteger のまま「0.1 が何個か」を数える（丸めは Rational.ToDecimalRounded と同じ）
        var tenths = BigInteger.DivRem(BigInteger.Abs(value.Numerator) * 10, value.Denominator, out var remainder);
        if (remainder * 2 >= value.Denominator)
        {
            tenths++;
        }

        var sign = value.Sign < 0 && !tenths.IsZero ? "-" : "";
        var integerPart = BigInteger.DivRem(tenths, 10, out var fraction);
        return string.Create(CultureInfo.InvariantCulture, $"{sign}{integerPart}.{fraction}");
    }
}
