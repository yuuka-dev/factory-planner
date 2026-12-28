namespace YuukaDev.FactoryPlanner.Core.Tests;

public class RationalTests
{
    private static Rational R(long n, long d = 1) => new(n, d);
    private static decimal Dec(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);

    // 約分し，分母を正にする
    [Theory]
    [InlineData(6, 4, 3, 2)]
    [InlineData(1, -2, -1, 2)]
    [InlineData(0, 5, 0, 1)]
    [InlineData(-6, -3, 2, 1)]
    public void Constructor_Normalizes(long n, long d, long expectedN, long expectedD)
    {
        var r = R(n, d);
        Assert.Equal(new BigInteger(expectedN), r.Numerator);
        Assert.Equal(new BigInteger(expectedD), r.Denominator);
    }

    // 分母 0 は作れない
    [Fact]
    public void Constructor_ZeroDenominator_Throws() => Assert.Throws<DivideByZeroException>(() => R(1, 0));

    // default は 0 として振る舞う
    [Fact]
    public void Default_BehavesAsZero()
    {
        Rational d = default;
        Assert.True(d.IsZero);
        Assert.Equal(BigInteger.One, d.Denominator);
        Assert.Equal(Rational.Zero, d);
        Assert.Equal(Rational.Zero.GetHashCode(), d.GetHashCode());
        Assert.Equal(R(1), d + 1);
        Assert.Equal("0", d.ToString());
    }

    // 四則．割り切れない量でも誤差が出ない
    [Fact]
    public void Arithmetic_IsExact()
    {
        Assert.Equal(R(1, 2), R(1, 3) + R(1, 6));
        Assert.Equal(R(1), R(1, 3) * 3);
        Assert.True((R(100, 3) * 3 - 100).IsZero);
        Assert.True((R(1) - R(1, 3) - R(1, 3) - R(1, 3)).IsZero);
        Assert.Equal(R(3, 2), R(1, 2) / R(1, 3));
        Assert.Equal(R(-1, 2), -R(1, 2));
    }

    // 0 では割れない
    [Fact]
    public void Divide_ByZero_Throws() => Assert.Throws<DivideByZeroException>(() => R(1) / Rational.Zero);

    // 大小と等しさ
    [Fact]
    public void Comparison_Works()
    {
        Assert.True(R(1, 3) < R(1, 2));
        Assert.True(R(-1, 2) < R(1, 3));
        Assert.True(R(2, 4) == R(1, 2));
        Assert.True(R(1, 2) >= R(1, 2));
        Assert.Equal(R(1, 3), Rational.Min(R(1, 3), R(1, 2)));
        Assert.Equal(R(1, 2), Rational.Max(R(1, 3), R(1, 2)));
        Assert.Equal(-1, R(-5).Sign);
        Assert.True(R(4, 2).IsInteger);
        Assert.False(R(1, 2).IsInteger);
        Assert.Equal("3/7", R(3, 7).ToString());
    }

    // 小数から，正確に作る
    [Theory]
    [InlineData("12.5", 25, 2)]
    [InlineData("0.1", 1, 10)]
    [InlineData("-3", -3, 1)]
    [InlineData("0", 0, 1)]
    [InlineData("2.50", 5, 2)]
    public void FromDecimal_IsExact(string text, long n, long d) => Assert.Equal(R(n, d), Rational.FromDecimal(Dec(text)));

    // 小数で正確に書けるのは，分母の素因数が 2 と 5 だけのとき
    [Theory]
    [InlineData(25, 2, true, "12.5")]
    [InlineData(1, 8, true, "0.125")]
    [InlineData(7, 1, true, "7")]
    [InlineData(1, 3, false, "0")]
    [InlineData(100, 7, false, "0")]
    public void TryToExactDecimal_OnlyForTerminatingDecimals(long n, long d, bool expectedOk, string expected)
    {
        Assert.Equal(expectedOk, R(n, d).TryToExactDecimal(out var value));
        Assert.Equal(Dec(expected), value);
    }

    // decimal の端の値（96 ビットを全部使う値，小数 28 桁）も，正確に行き来できる
    [Fact]
    public void DecimalConversions_AreExactAtTheLimits()
    {
        var max = Rational.FromDecimal(decimal.MaxValue);
        Assert.Equal((BigInteger.One << 96) - 1, max.Numerator);
        Assert.True(max.TryToExactDecimal(out var maxBack));
        Assert.Equal(decimal.MaxValue, maxBack);
        Assert.True(Rational.FromDecimal(decimal.MinValue).TryToExactDecimal(out var minBack));
        Assert.Equal(decimal.MinValue, minBack);
        Assert.True(new Rational(1, BigInteger.Pow(10, 28)).TryToExactDecimal(out var smallest));
        Assert.Equal(Dec("0.0000000000000000000000000001"), smallest);
    }

    // 分母が 2 と 5 だけでも，decimal に入らない値（小数 29 桁以上，大きすぎる値）は false で，value は 0
    [Fact]
    public void TryToExactDecimal_BeyondDecimalLimits_ReturnsFalse()
    {
        Assert.False(new Rational(1, BigInteger.Pow(10, 29)).TryToExactDecimal(out var tooFine));
        Assert.Equal(0m, tooFine);
        Assert.False(new Rational(BigInteger.One << 96, 1).TryToExactDecimal(out var tooLarge));
        Assert.Equal(0m, tooLarge);
    }

    // この数以上の，最小の整数
    [Theory]
    [InlineData(7, 2, 4)]
    [InlineData(4, 1, 4)]
    [InlineData(-7, 2, -3)]
    [InlineData(0, 1, 0)]
    [InlineData(1, 1000, 1)]
    public void Ceiling_RoundsUp(long n, long d, long expected) => Assert.Equal(new BigInteger(expected), R(n, d).Ceiling());

    // 小数第 1 位に切り上げ
    [Theory]
    [InlineData(100, 3, 167, 5)]     // 33.33… → 33.4
    [InlineData(49, 4, 123, 10)]     // 12.25 → 12.3
    [InlineData(5, 1, 5, 1)]
    [InlineData(1, 1000, 1, 10)]
    public void CeilingToDecimals_OnePlace(long n, long d, long expectedN, long expectedD) =>
        Assert.Equal(R(expectedN, expectedD), R(n, d).CeilingToDecimals(1));

    // 四捨五入（ちょうど半分は，0 から遠い方へ）
    [Theory]
    [InlineData(64, 3, "21.3")]
    [InlineData(80, 3, "26.7")]
    [InlineData(1, 20, "0.1")]
    [InlineData(1, 4, "0.3")]
    [InlineData(-1, 4, "-0.3")]
    [InlineData(60, 1, "60")]
    public void ToDecimalRounded_OnePlace(long n, long d, string expected) => Assert.Equal(Dec(expected), R(n, d).ToDecimalRounded(1));
}
