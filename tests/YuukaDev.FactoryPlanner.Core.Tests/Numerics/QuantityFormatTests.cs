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
