using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Settlements;

/// <summary>集落がラインに求めるもの．</summary>
/// <param name="Targets">目標（集落の消費）．製品の ID の順で，電力があれば最後．</param>
/// <param name="Supplies">外から入ってくる物（集落から出てくる下水やごみ）．製品の ID の順．</param>
public sealed record SettlementDemand(ImmutableList<ChainTarget> Targets, ImmutableArray<ChainFlow> Supplies)
{
    /// <summary>目標も供給も無いもの．</summary>
    public static SettlementDemand Empty { get; } = new([], []);
}

/// <summary>集落の計算の結果を，ラインの入力にする．</summary>
public static class SettlementChain
{
    /// <summary>
    /// 集落の消費を目標に，集落から出てくる物を供給にする．どちらも製品ごとに合算し，0 以下の量は入れない．
    /// 電力は，仮の製品 <see cref="ChainProducts.Electricity"/> の目標になる．
    /// </summary>
    public static SettlementDemand ToDemand(SettlementResult result)
    {
        var targets = Sum(result.Consumption.Select(row => (row.ProductId, row.PerMonth)))
            .Select(flow => new ChainTarget(flow.ProductId, flow.PerMonth))
            .ToImmutableList();
        if (result.ElectricityKw.Sign > 0)
        {
            targets = targets.Add(new ChainTarget(ChainProducts.Electricity, result.ElectricityKw));
        }

        return new SettlementDemand(targets, [.. Sum(result.Production.Select(row => (row.ProductId, row.PerMonth)))]);
    }

    // 製品ごとに足して，量が正のものを製品の ID の順に並べる
    private static IEnumerable<ChainFlow> Sum(IEnumerable<(string ProductId, Rational PerMonth)> rows) =>
        rows.GroupBy(row => row.ProductId, StringComparer.Ordinal)
            .Select(group => new ChainFlow(group.Key,
                group.Aggregate(Rational.Zero, (total, row) => total + row.PerMonth)))
            .Where(flow => flow.PerMonth.Sign > 0)
            .OrderBy(flow => flow.ProductId, StringComparer.Ordinal);
}
