using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class SettlementChainTests
{
    private static SettlementResult Result(ImmutableArray<SettlementConsumption> consumption,
        ImmutableArray<SettlementProduction> production, Rational electricity) =>
        new(consumption, production, electricity, []);

    // 消費は製品ごとに合算して目標（製品の ID の順），電力は最後の目標．産出は製品ごとに合算して供給
    [Fact]
    public void SumsByProduct_AndAddsElectricity()
    {
        var demand = SettlementChain.ToDemand(Result(
            [new("Water", "Water", 5), new("Grain", "Food", 3), new("Water", "Health", new Rational(1, 2))],
            [new("Trash", null, 2), new("Sewage", "Water", 4), new("Sewage", "Goods", 1)],
            new Rational(7, 3)));

        Assert.Equal(
            [new ChainTarget("Grain", 3), new ChainTarget("Water", new Rational(11, 2)),
                new ChainTarget(ChainProducts.Electricity, new Rational(7, 3))],
            demand.Targets);
        Assert.Equal([new ChainFlow("Sewage", 5), new ChainFlow("Trash", 2)], demand.Supplies);
    }

    // 0 以下の量は入れない．電力が無ければ，電力の目標も無い
    [Fact]
    public void NonPositiveAmounts_AreDropped()
    {
        var demand = SettlementChain.ToDemand(Result(
            [new("Water", "Water", 0), new("Grain", "Food", -1), new("Goods", "Goods", 2), new("Goods", "Food", -2)],
            [new("Trash", null, 0)],
            Rational.Zero));

        Assert.Empty(demand.Targets);
        Assert.Empty(demand.Supplies);
    }

    // 何も無い結果
    [Fact]
    public void EmptyResult()
    {
        var demand = SettlementChain.ToDemand(SettlementResult.Empty);

        Assert.Empty(demand.Targets);
        Assert.Empty(demand.Supplies);
        Assert.Empty(SettlementDemand.Empty.Targets);
        Assert.Empty(SettlementDemand.Empty.Supplies);
    }
}
