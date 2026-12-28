using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.Core.Calculation;

/// <summary>
/// 口の状態．<see cref="Balanced"/> は過不足なし．<see cref="Shortage"/> は不足，<see cref="External"/> は外から要る
/// （つながっていない入口），<see cref="Headroom"/> は捨てる入口の余力，<see cref="Surplus"/> は出口の余り，
/// <see cref="UnknownQuantity"/> は量が決まっていない口．
/// </summary>
public enum PortState { Balanced, Shortage, External, Headroom, Surplus, UnknownQuantity }

/// <summary>「〈建物〉をあと <c>Count</c> 台で足りる」という手がかり．</summary>
/// <param name="NodeId">足りない製品を出している箱の ID．</param>
/// <param name="BuildingId">その箱の建物の ID．</param>
/// <param name="Count">足す台数（1 以上）．</param>
public sealed record MoreMachinesHint(string NodeId, string BuildingId, int Count);

/// <summary>口の 1 つの計算結果．量は月あたり．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="Direction">入口か出口か．</param>
/// <param name="Quantity">箱の量．決まっていなければ null．</param>
/// <param name="State">口の状態．</param>
/// <param name="Delivered">入口なら届いた量の合計，出口なら流した量の合計．</param>
/// <param name="Gap">不足・外から要る量・余力・余りの量（どれかは <c>State</c> で決まる）．無ければ 0．</param>
/// <param name="Hint">不足している入口に付く手がかり．付かないときは null．</param>
public sealed record PortResult(string ProductId, PortDirection Direction, Rational? Quantity, PortState State,
    Rational Delivered, Rational Gap, MoreMachinesHint? Hint);

/// <summary>
/// 箱の 1 つの計算結果．口の並びは <see cref="NodePorts"/> と同じ．
/// <c>Status</c> が <see cref="NodeStatus.Ok"/> でない箱は，口が空．
/// </summary>
public sealed record NodeResult(string NodeId, NodeStatus Status, ImmutableArray<PortResult> Inputs,
    ImmutableArray<PortResult> Outputs);

/// <summary>線の 1 本の計算結果．</summary>
/// <param name="Flow">流れる量（月あたり）．null は，計算に入れなかった線．</param>
/// <param name="IsToDisposal">捨てる入口への線なら真（計算に入れなかった線では偽）．</param>
public sealed record LinkResult(Rational? Flow, bool IsToDisposal);

/// <summary>収支の「不足」の行．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="Shortage">不足している入口の，不足の合計．</param>
/// <param name="Produced">計画全体の作る量（出口の量の合計．手入力の箱も入る）．</param>
/// <param name="Consumed">計画全体の使う量（ふつうの入口の量の合計）．</param>
public sealed record ShortageRow(string ProductId, Rational Shortage, Rational Produced, Rational Consumed);

/// <summary>収支の「外から要る」の行．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="Unconnected">つながっていない，ふつうの入口の必要量の合計．</param>
/// <param name="FromManual">手入力の箱の出口から流れた量の合計．</param>
public sealed record ExternalRow(string ProductId, Rational Unconnected, Rational FromManual)
{
    /// <summary>外から要る量（<c>Unconnected</c> + <c>FromManual</c>）．</summary>
    public Rational Total => Unconnected + FromManual;
}

/// <summary>収支の「余る・できる」の行．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="Surplus">機械の箱の，出口の余りの合計．</param>
public sealed record SurplusRow(string ProductId, Rational Surplus);

/// <summary>収支の「捨てる」の行．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="Disposed">捨てる入口に届いた量の合計．</param>
/// <param name="Headroom">捨てる入口の余力の合計．</param>
public sealed record DisposalRow(string ProductId, Rational Disposed, Rational Headroom);

/// <summary>製品ごとの収支．どの欄も，量が 0 の行は無い．行は，量の大きい順（同じなら製品の ID の順）．</summary>
public sealed record Balance(ImmutableArray<ShortageRow> Shortages, ImmutableArray<ExternalRow> External,
    ImmutableArray<SurplusRow> Surplus, ImmutableArray<DisposalRow> Disposal);

/// <summary>計画全体の合計．口が出せた機械の箱だけを数える．</summary>
/// <param name="Machines">台数の合計．</param>
/// <param name="Workers">労働者の合計．</param>
/// <param name="ElectricityConsumedKw">消費する電力の合計（kW）．</param>
/// <param name="ElectricityGeneratedKw">発電する電力の合計（kW）．</param>
public sealed record Totals(long Machines, long Workers, Rational ElectricityConsumedKw, Rational ElectricityGeneratedKw);

/// <summary>建設コストの合計の行．</summary>
/// <param name="ProductId">資材の製品の ID．</param>
/// <param name="Quantity">個数（1 台あたりの個数 × 台数の和）．</param>
public sealed record BuildCostRow(string ProductId, long Quantity);

/// <summary>計画に置いた機械の，建設コストの合計．口が出せた機械の箱だけを数える．</summary>
/// <param name="Rows">資材ごとの行．個数の多い順（同じなら製品の ID の順）．個数が 0 の行は無い．</param>
/// <param name="UnknownMachines">コストが不明な機械の台数（<c>Rows</c> には入っていない）．</param>
public sealed record BuildCostTotal(ImmutableArray<BuildCostRow> Rows, long UnknownMachines)
{
    /// <summary>資材の行も，不明な機械も無い合計．</summary>
    public static BuildCostTotal Empty { get; } = new([], 0);
}

/// <summary>計画全体の計算の結果．</summary>
/// <param name="Nodes">箱の ID ごとの結果．計画の箱の全部が入る．</param>
/// <param name="Links">線ごとの結果．計画の線の全部が入る（まったく同じ線は 1 つ）．</param>
/// <param name="Balance">製品ごとの収支．</param>
/// <param name="Totals">台数・労働者・電力の合計．</param>
/// <param name="BuildCost">建設コストの合計．</param>
public sealed record CalcResult(ImmutableDictionary<string, NodeResult> Nodes,
    ImmutableDictionary<PlanLink, LinkResult> Links, Balance Balance, Totals Totals, BuildCostTotal BuildCost);
