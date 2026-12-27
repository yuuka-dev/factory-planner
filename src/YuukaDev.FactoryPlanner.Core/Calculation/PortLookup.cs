using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.Core.Calculation;

/// <summary>口の向き（入口か出口か）．</summary>
public enum PortDirection { Input, Output }

/// <summary>
/// 箱の口を出せたかどうか．<see cref="Ok"/> でない箱には，口が無い．
/// <see cref="MissingInDataset"/> は建物かレシピがデータに無い箱，<see cref="UnknownKind"/> は知らない <c>kind</c> の箱．
/// </summary>
public enum NodeStatus { Ok, MissingInDataset, UnknownKind }

/// <summary>箱の口の 1 つ．量は月あたり．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="Direction">入口か出口か．</param>
/// <param name="Quantity">台数を掛けた，箱の量．決まっていなければ null．</param>
/// <param name="PerMachine">1 台あたりの量．手入力の箱と，量が決まっていない口では null．</param>
/// <param name="IsDisposal">捨てるレシピの入口なら真．</param>
public sealed record PortInfo(string ProductId, PortDirection Direction, Rational? Quantity, Rational? PerMachine, bool IsDisposal);

/// <summary>
/// 1 つの箱の口．並びはレシピの順（手入力の箱では行の順）．同じ側の同じ製品は，1 つの口にまとめてある．
/// </summary>
public sealed record NodePorts(string NodeId, NodeStatus Status, ImmutableArray<PortInfo> Inputs, ImmutableArray<PortInfo> Outputs)
{
    /// <summary>向きと製品が一致する口．無ければ null．</summary>
    public PortInfo? Find(PortDirection direction, string productId)
    {
        var ports = direction == PortDirection.Input ? Inputs : Outputs;
        return ports.FirstOrDefault(port => port.ProductId == productId);
    }
}

/// <summary>
/// 出口から入口へ線を引けるかの判定の結果．問題が複数あるときは，
/// <see cref="NodeNotFound"/> から <see cref="AlreadyLinked"/> まで，この並びの順で最初に当たったものになる．
/// <see cref="NoSuchPort"/> は，出口の側の箱に出口が無いか，入口の側の箱に入口が無いとき．
/// </summary>
public enum LinkCheck { Ok, NodeNotFound, SameNode, DifferentProduct, NoSuchPort, UnknownQuantity, AlreadyLinked }

/// <summary>箱の口と量を出し，2 つの口を線でつなげるかを判定する．</summary>
public static class PortLookup
{
    /// <summary>1 か月のティック数．</summary>
    public const int TicksPerMonth = 600;

    /// <summary>箱の口と，その月あたりの量を出す．</summary>
    public static NodePorts Describe(PlanNode node, Dataset dataset) => node switch
    {
        MachineNode machine => DescribeMachine(machine, dataset),
        ManualNode manual => DescribeManual(manual),
        _ => NoPorts(node, NodeStatus.UnknownKind),   // UnknownNode（知らない kind の箱）
    };

    /// <summary>レシピの片側（入口か出口）の口を，<paramref name="count"/> 台ぶんの量で出す．同じ製品の行は，足して 1 つの口にする．</summary>
    public static ImmutableArray<PortInfo> RecipePorts(Recipe recipe, PortDirection direction, int count)
    {
        var items = direction == PortDirection.Input ? recipe.Inputs : recipe.Outputs;
        return MergeByProduct(items.Select(item => MachinePort(item, direction, recipe, count)));
    }

    /// <summary><paramref name="from"/> の出口から <paramref name="to"/> の入口へ，線を引けるかを判定する．</summary>
    public static LinkCheck CheckLink(Plan plan, Dataset dataset, PortRef from, PortRef to)
    {
        var source = plan.FindNode(from.NodeId);
        var target = plan.FindNode(to.NodeId);
        if (source is null || target is null)
        {
            return LinkCheck.NodeNotFound;
        }

        if (from.NodeId == to.NodeId)
        {
            return LinkCheck.SameNode;
        }

        if (from.ProductId != to.ProductId)
        {
            return LinkCheck.DifferentProduct;
        }

        var output = Describe(source, dataset).Find(PortDirection.Output, from.ProductId);
        var input = Describe(target, dataset).Find(PortDirection.Input, to.ProductId);
        if (output is null || input is null)
        {
            return LinkCheck.NoSuchPort;
        }

        if (output.Quantity is null || input.Quantity is null)
        {
            return LinkCheck.UnknownQuantity;
        }

        return plan.Links.Contains(new PlanLink(from, to)) ? LinkCheck.AlreadyLinked : LinkCheck.Ok;
    }

    private static NodePorts DescribeMachine(MachineNode node, Dataset dataset)
    {
        var recipe = dataset.FindBuilding(node.BuildingId)?.FindRecipe(node.RecipeId);
        if (recipe is null)
        {
            return NoPorts(node, NodeStatus.MissingInDataset);
        }

        return new NodePorts(node.Id, NodeStatus.Ok,
            RecipePorts(recipe, PortDirection.Input, node.Count),
            RecipePorts(recipe, PortDirection.Output, node.Count));
    }

    private static PortInfo MachinePort(RecipeItem item, PortDirection direction, Recipe recipe, int count)
    {
        // 量が決まっていない（null）ときは，掛け算と割り算の結果も null になる
        var perMachine = item.IsRate ? item.Quantity : item.Quantity * TicksPerMonth / recipe.DurationTicks;
        var isDisposal = direction == PortDirection.Input && recipe.IsDisposal;
        return new PortInfo(item.ProductId, direction, perMachine * count, perMachine, isDisposal);
    }

    // 手入力の箱は，入れた量がそのまま箱の量になる（台数が無いので，1 台あたりの量も無い）
    private static NodePorts DescribeManual(ManualNode node) =>
        new(node.Id, NodeStatus.Ok,
            MergeByProduct(node.Inputs.Select(row => ManualPort(row, PortDirection.Input))),
            MergeByProduct(node.Outputs.Select(row => ManualPort(row, PortDirection.Output))));

    private static PortInfo ManualPort(ManualItem row, PortDirection direction) =>
        new(row.ProductId, direction, Rational.FromDecimal(row.PerMonth), PerMachine: null, IsDisposal: false);

    private static NodePorts NoPorts(PlanNode node, NodeStatus status) => new(node.Id, status, [], []);

    // 同じ製品の口を，最初に出てきた位置の 1 つにまとめる（GroupBy は，キーが最初に出てきた順にグループを返す）
    private static ImmutableArray<PortInfo> MergeByProduct(IEnumerable<PortInfo> ports) =>
        [.. ports.GroupBy(port => port.ProductId).Select(group => group.Aggregate(Add))];

    // 量を足す．どちらかが決まっていなければ（null），合計も null
    private static PortInfo Add(PortInfo total, PortInfo port) =>
        total with { Quantity = total.Quantity + port.Quantity, PerMachine = total.PerMachine + port.PerMachine };
}
