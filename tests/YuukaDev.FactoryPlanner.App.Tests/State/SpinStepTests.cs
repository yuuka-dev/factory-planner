using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>上下のボタンを押したあとの値のテスト．</summary>
public sealed class SpinStepTests
{
    // 台数は 1 ずつ．1〜上限に収める．
    [Theory]
    [InlineData(1, 1, 2)]
    [InlineData(1, -1, 1)]
    [InlineData(5, -1, 4)]
    [InlineData(AmountText.MaxCount - 1, 1, AmountText.MaxCount)]
    [InlineData(AmountText.MaxCount, 1, AmountText.MaxCount)]
    [InlineData(int.MaxValue, 1, AmountText.MaxCount)]
    public void Count(int current, int direction, int expected) =>
        Assert.Equal(expected, SpinStep.Count(current, direction));

    // 人口は 10 の倍数にそろえる．上は今より大きい最小の倍数，下は今より小さい最大の倍数．0〜上限に収める．
    [Theory]
    [InlineData(1234L, 1, 1240L)]
    [InlineData(1234L, -1, 1230L)]
    [InlineData(1240L, 1, 1250L)]
    [InlineData(1240L, -1, 1230L)]
    [InlineData(0L, 1, 10L)]
    [InlineData(0L, -1, 0L)]
    [InlineData(5L, -1, 0L)]
    [InlineData(10L, -1, 0L)]
    [InlineData(AmountText.MaxPopulation, 1, AmountText.MaxPopulation)]
    [InlineData(AmountText.MaxPopulation - 3, 1, AmountText.MaxPopulation)]
    [InlineData(AmountText.MaxPopulation, -1, AmountText.MaxPopulation - 10)]
    [InlineData(long.MaxValue, 1, AmountText.MaxPopulation)]
    [InlineData(long.MaxValue, -1, AmountText.MaxPopulation)]
    public void Population(long current, int direction, long expected) =>
        Assert.Equal(expected, SpinStep.Population(current, direction));
}
