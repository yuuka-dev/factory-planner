namespace YuukaDev.FactoryPlanner.Core.Tests;

public class QuantityFormatTests
{
    // 整数はそのまま，端数は小数第 1 位まで
    [Theory]
    [InlineData(60, 1, "60")]
    [InlineData(64, 3, "21.3")]
    [InlineData(1, 4, "0.3")]
    [InlineData(299, 100, "3.0")]     // 整数でない量は，丸めて整数になっても小数第 1 位まで出す
    [InlineData(0, 1, "0")]
    [InlineData(1000000, 1, "1000000")]
    [InlineData(-25, 2, "-12.5")]
    public void Format_IntegersAsIs_OthersToOneDecimal(long n, long d, string expected) =>
        Assert.Equal(expected, QuantityFormat.Format(new Rational(n, d)));

    // decimal に入らないほど大きい端数の量も，落ちずに小数第 1 位まで出す
    [Fact]
    public void Format_HugeFraction_IsRoundedToOneDecimal() =>
        Assert.Equal("1" + new string('0', 30) + ".3", QuantityFormat.Format(new Rational(3 * BigInteger.Pow(10, 30) + 1, 3)));

    // 大きい負の端数にも「-」を付けて，0 から遠い方へ丸める
    [Fact]
    public void Format_HugeNegativeFraction_IsRoundedAwayFromZero() =>
        Assert.Equal("-1" + new string('0', 30) + ".7", QuantityFormat.Format(new Rational(-(3 * BigInteger.Pow(10, 30) + 2), 3)));

    // 丸めで整数の桁に繰り上がっても，小数第 1 位まで出す
    [Fact]
    public void Format_HugeFraction_CarriesIntoIntegerPart() =>
        Assert.Equal("1" + new string('0', 30) + ".0", QuantityFormat.Format(new Rational(25 * BigInteger.Pow(10, 30) - 1, 25)));

    // ちょうど半分は 0 から遠い方へ丸める．0 に丸まる負の数には「-」を付けない
    [Theory]
    [InlineData(-1, 25, "0.0")]
    [InlineData(1, 20, "0.1")]
    [InlineData(-1, 20, "-0.1")]
    [InlineData(19, 20, "1.0")]
    public void Format_HalfAwayFromZero_AndNoMinusOnZero(long n, long d, string expected) =>
        Assert.Equal(expected, QuantityFormat.Format(new Rational(n, d)));

    // PC の文化に依存しない（小数点は「.」）
    [Fact]
    public void Format_IgnoresCurrentCulture()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("21.3", QuantityFormat.Format(new Rational(64, 3)));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
}
