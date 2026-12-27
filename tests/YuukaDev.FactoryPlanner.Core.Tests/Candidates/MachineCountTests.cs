namespace YuukaDev.FactoryPlanner.Core.Tests;

public class MachineCountTests
{
    private static Rational R(long n, long d = 1) => new(n, d);

    // 必要量を満たす最小の台数
    [Theory]
    [InlineData(12, 1, 18, 1, 1)]
    [InlineData(36, 1, 18, 1, 2)]       // ちょうど
    [InlineData(37, 1, 18, 1, 3)]       // 少しだけ超える
    [InlineData(1, 3, 18, 1, 1)]
    [InlineData(100, 3, 30, 7, 8)]      // 33.33… ÷ 4.28… = 7.77… → 8
    [InlineData(0, 1, 18, 1, 1)]        // 足りない量が無ければ 1
    [InlineData(-5, 1, 18, 1, 1)]
    [InlineData(10, 1, 0, 1, 1)]        // 1 台の量が 0 なら 1
    public void MinimumFor_RoundsUp(long needN, long needD, long perN, long perD, int expected) =>
        Assert.Equal(expected, MachineCount.MinimumFor(R(needN, needD), R(perN, perD)));

    // 1 台の量が分からないとき，台数が大きすぎるとき
    [Fact]
    public void MinimumFor_EdgeCases()
    {
        Assert.Equal(1, MachineCount.MinimumFor(R(10), null));
        Assert.Equal(int.MaxValue, MachineCount.MinimumFor(R(long.MaxValue), R(1, 1000)));
    }

    // 手入力の箱の量: 小数で正確に書けるならそのまま，書けなければ小数第 1 位に切り上げ
    [Theory]
    [InlineData(12, 1, "12")]
    [InlineData(25, 2, "12.5")]
    [InlineData(1, 8, "0.125")]
    [InlineData(100, 3, "33.4")]
    [InlineData(30, 7, "4.3")]
    [InlineData(0, 1, "0")]
    [InlineData(-3, 1, "0")]
    public void ManualAmountFor_IsExactOrRoundedUp(long n, long d, string expected) =>
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), MachineCount.ManualAmountFor(R(n, d)));

    // decimal に収まらない量は，例外にせず decimal.MaxValue にする
    [Fact]
    public void ManualAmountFor_TooLarge_IsClamped()
    {
        Assert.Equal(decimal.MaxValue, MachineCount.ManualAmountFor(new Rational(BigInteger.Pow(10, 30), 1)));
        Assert.Equal(decimal.MaxValue, MachineCount.ManualAmountFor(Rational.FromDecimal(decimal.MaxValue) + R(1, 3)));
    }
}
