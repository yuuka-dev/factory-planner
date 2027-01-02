using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>集落の入力の既定（書き出したときの人口）のテスト．</summary>
public sealed class SettlementDefaultsTests
{
    // 空の入力は，今の人口が 1 以上なら，人口だけを入れた入力にする
    [Theory]
    [InlineData(1L)]
    [InlineData(1234L)]
    public void Effective_EmptyInput_UsesTheCurrentPopulation(long current)
    {
        var effective = SettlementDefaults.Effective(SettlementInput.Empty, current);

        Assert.Equal(SettlementInput.Empty with { Population = current }, effective);
    }

    // 今の人口が無いか 0 なら，空のまま
    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public void Effective_NoCurrentPopulation_StaysEmpty(long? current)
    {
        Assert.Same(SettlementInput.Empty, SettlementDefaults.Effective(SettlementInput.Empty, current));
    }

    // 空でない入力は，そのまま使う（人口 0 を入れてあっても，0 のまま）
    [Fact]
    public void Effective_NonEmptyInput_IsUnchanged()
    {
        var housingOnly = SettlementInput.Empty with { HousingId = "Sample_House" };
        var populationOnly = SettlementInput.Empty with { Population = 50 };

        Assert.Same(housingOnly, SettlementDefaults.Effective(housingOnly, 1234));
        Assert.Same(populationOnly, SettlementDefaults.Effective(populationOnly, 1234));
    }
}
