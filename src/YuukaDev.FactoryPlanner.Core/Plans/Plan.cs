using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Plans;

/// <summary>線の端（箱の口の 1 つ）．入口か出口かは，<see cref="PlanLink"/> のどちら側に置くかで決まる．</summary>
/// <param name="NodeId">箱の ID．</param>
/// <param name="ProductId">製品の ID．</param>
public sealed record PortRef(string NodeId, string ProductId);

/// <summary>線の 1 本．</summary>
/// <param name="From">出口の側．</param>
/// <param name="To">入口の側．</param>
public sealed record PlanLink(PortRef From, PortRef To);

/// <summary>手入力の箱の，入口か出口の 1 行．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="PerMonth">月あたりの量．0 以上．</param>
public sealed record ManualItem(string ProductId, decimal PerMonth);

/// <summary>箱の 1 つ．</summary>
/// <param name="Id">箱の ID．計画の中で重ならない．</param>
/// <param name="X">画面での横の位置．</param>
/// <param name="Y">画面での縦の位置．</param>
public abstract record PlanNode(string Id, double X, double Y);

/// <summary>機械の箱（建物 × レシピ × 台数）．台数（<c>Count</c>）は 1 以上．</summary>
public sealed record MachineNode(string Id, string BuildingId, string RecipeId, int Count, double X, double Y)
    : PlanNode(Id, X, Y);

/// <summary>手入力の箱（レシピで表せないものの代わり）．題と，入口の行・出口の行を持つ．台数は無い．</summary>
public sealed record ManualNode(string Id, string Title, ImmutableList<ManualItem> Inputs, ImmutableList<ManualItem> Outputs,
    double X, double Y) : PlanNode(Id, X, Y);

/// <summary>知らない <c>kind</c> の箱．中身は変えずに持ち続ける．<c>RawJson</c> は元の JSON のオブジェクト．</summary>
public sealed record UnknownNode(string Id, string Kind, string RawJson, double X, double Y) : PlanNode(Id, X, Y);

/// <summary>1 つの計画（箱と線と，集落の入力と，自動で組む入力）．中身は変えられない．編集は，<see cref="PlanEdits"/> が新しい計画を返す．</summary>
public sealed record Plan(ImmutableList<PlanNode> Nodes, ImmutableList<PlanLink> Links)
{
    /// <summary>箱も線も無い計画．</summary>
    public static Plan Empty { get; } = new(ImmutableList<PlanNode>.Empty, ImmutableList<PlanLink>.Empty);

    /// <summary>集落の入力（計画 1 つに，集落 1 つ）．</summary>
    public SettlementInput Settlement { get; init; } = SettlementInput.Empty;

    /// <summary>自動で組む入力（目標と，製品ごとの工程の選択）．</summary>
    public ChainInput Chain { get; init; } = ChainInput.Empty;

    /// <summary>ID が一致する箱．無ければ null．</summary>
    public PlanNode? FindNode(string id) => Nodes.Find(node => node.Id == id);
}
