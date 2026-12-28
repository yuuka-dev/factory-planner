using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Plans;

/// <summary>
/// 計画の編集．どの関数も，渡された計画は変えずに，新しい計画を返す．
/// 何も変わらないときは，渡された計画そのもの（同じインスタンス）を返す．
/// </summary>
public static class PlanEdits
{
    /// <summary>
    /// 次の箱の ID．箱の ID と線の両端が指す ID のうち，<c>n&lt;数&gt;</c> の形のものの，数の最大 + 1（無ければ <c>n1</c>）．
    /// 線の端も数えるのは，先の箱が無い線が，新しい箱に勝手につながらないようにするため．
    /// </summary>
    public static string NewNodeId(Plan plan)
    {
        var usedIds = plan.Nodes.Select(node => node.Id)
            .Concat(plan.Links.Select(link => link.From.NodeId))
            .Concat(plan.Links.Select(link => link.To.NodeId));

        // 計画ファイルから来る ID は，数が何桁でもありうるので，あふれない BigInteger で数える．
        var max = BigInteger.Zero;
        foreach (var id in usedIds)
        {
            // NumberStyles.None は，数字だけを受け付ける（符号や空白があるものは数えない）．
            if (id.StartsWith('n')
                && BigInteger.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                max = BigInteger.Max(max, number);
            }
        }

        return "n" + (max + 1).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>機械の箱を足す．</summary>
    public static (Plan Plan, string NodeId) AddMachineNode(Plan plan, string buildingId, string recipeId, int count,
        double x, double y)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var id = NewNodeId(plan);
        var node = new MachineNode(id, buildingId, recipeId, count, x, y);
        return (plan with { Nodes = plan.Nodes.Add(node) }, id);
    }

    /// <summary>手入力の箱を足す．</summary>
    public static (Plan Plan, string NodeId) AddManualNode(Plan plan, string title, IEnumerable<ManualItem> inputs,
        IEnumerable<ManualItem> outputs, double x, double y)
    {
        var id = NewNodeId(plan);
        var node = new ManualNode(id, title, ToRows(inputs), ToRows(outputs), x, y);
        return (plan with { Nodes = plan.Nodes.Add(node) }, id);
    }

    /// <summary>箱と，その箱につながる線（出る線も入る線も）を消す．無い ID は無視する．</summary>
    public static Plan RemoveNodes(Plan plan, IEnumerable<string> nodeIds)
    {
        var requested = nodeIds.ToHashSet(StringComparer.Ordinal);

        // 線を消すのは，実際にある箱のぶんだけ（無い ID を指している線は，そのまま持ち続ける）．
        var removed = plan.Nodes.Select(node => node.Id).Where(requested.Contains).ToHashSet(StringComparer.Ordinal);
        if (removed.Count == 0)
        {
            return plan;
        }

        return plan with
        {
            Nodes = plan.Nodes.RemoveAll(node => removed.Contains(node.Id)),
            Links = plan.Links.RemoveAll(link => removed.Contains(link.From.NodeId) || removed.Contains(link.To.NodeId)),
        };
    }

    /// <summary>箱の位置だけを変える．無い ID は無視する．</summary>
    public static Plan MoveNodes(Plan plan, IReadOnlyDictionary<string, (double X, double Y)> positions)
    {
        var nodes = plan.Nodes;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (positions.TryGetValue(node.Id, out var position))
            {
                var moved = node with { X = position.X, Y = position.Y };
                if (moved != node)
                {
                    nodes = nodes.SetItem(i, moved);
                }
            }
        }

        return ReferenceEquals(nodes, plan.Nodes) ? plan : plan with { Nodes = nodes };
    }

    /// <summary>機械の箱の台数を変える．</summary>
    public static Plan SetCount(Plan plan, string nodeId, int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var (index, node) = Require<MachineNode>(plan, nodeId);
        return node.Count == count ? plan : plan with { Nodes = plan.Nodes.SetItem(index, node with { Count = count }) };
    }

    /// <summary>手入力の箱の題と行を入れ替える．行が無くなった口につながる線は消す．</summary>
    public static Plan UpdateManualNode(Plan plan, string nodeId, string title, IEnumerable<ManualItem> inputs,
        IEnumerable<ManualItem> outputs)
    {
        var newInputs = ToRows(inputs);
        var newOutputs = ToRows(outputs);
        var (index, node) = Require<ManualNode>(plan, nodeId);

        // record の比較では，行のリストは参照の比較になる．中身は 1 行ずつ比べる．
        if (node.Title == title && node.Inputs.SequenceEqual(newInputs) && node.Outputs.SequenceEqual(newOutputs))
        {
            return plan;
        }

        var lostInputs = LostProducts(node.Inputs, newInputs);
        var lostOutputs = LostProducts(node.Outputs, newOutputs);
        return plan with
        {
            Nodes = plan.Nodes.SetItem(index, node with { Title = title, Inputs = newInputs, Outputs = newOutputs }),
            Links = plan.Links.RemoveAll(link =>
                (link.To.NodeId == nodeId && lostInputs.Contains(link.To.ProductId))
                || (link.From.NodeId == nodeId && lostOutputs.Contains(link.From.ProductId))),
        };
    }

    /// <summary>集落の入力を入れ替える．</summary>
    public static Plan SetSettlement(Plan plan, SettlementInput input) =>
        plan.Settlement.Equals(input) ? plan : plan with { Settlement = input };

    /// <summary>自動で組む入力を入れ替える．</summary>
    public static Plan SetChain(Plan plan, ChainInput input) =>
        plan.Chain.Equals(input) ? plan : plan with { Chain = input };

    /// <summary>
    /// この線を足せるか．両方の箱があり，別の箱で，同じ製品で，同じ線がまだ無いときに真．
    /// 口がレシピにあるかは，データセットが要るので，ここでは見ない．
    /// </summary>
    public static bool CanAddLink(Plan plan, PortRef from, PortRef to) =>
        plan.FindNode(from.NodeId) is not null
        && plan.FindNode(to.NodeId) is not null
        && from.NodeId != to.NodeId
        && from.ProductId == to.ProductId
        && !plan.Links.Contains(new PlanLink(from, to));

    /// <summary>出口 <paramref name="from"/> から入口 <paramref name="to"/> への線を足す．</summary>
    public static Plan AddLink(Plan plan, PortRef from, PortRef to) =>
        CanAddLink(plan, from, to)
            ? plan with { Links = plan.Links.Add(new PlanLink(from, to)) }
            : throw new ArgumentException($"この線は足せません: {from} → {to}");

    /// <summary>線を消す．無い線は無視する．</summary>
    public static Plan RemoveLinks(Plan plan, IEnumerable<PlanLink> links)
    {
        var targets = links.ToHashSet();
        var remaining = plan.Links.RemoveAll(targets.Contains);
        return remaining.Count == plan.Links.Count ? plan : plan with { Links = remaining };
    }

    /// <summary>機械の箱を足して，その出口から入口 <paramref name="inlet"/> へ線を引く．</summary>
    public static (Plan Plan, string NodeId) AddProducerFor(Plan plan, PortRef inlet, string buildingId, string recipeId,
        int count, double x, double y)
    {
        var (added, id) = AddMachineNode(plan, buildingId, recipeId, count, x, y);
        return (AddLink(added, new PortRef(id, inlet.ProductId), inlet), id);
    }

    /// <summary>機械の箱を足して，出口 <paramref name="outlet"/> からその入口へ線を引く．</summary>
    public static (Plan Plan, string NodeId) AddConsumerFor(Plan plan, PortRef outlet, string buildingId, string recipeId,
        int count, double x, double y)
    {
        var (added, id) = AddMachineNode(plan, buildingId, recipeId, count, x, y);
        return (AddLink(added, outlet, new PortRef(id, outlet.ProductId)), id);
    }

    /// <summary>出口の行を 1 つ持つ手入力の箱を足して，その出口から入口 <paramref name="inlet"/> へ線を引く．</summary>
    public static (Plan Plan, string NodeId) AddManualSourceFor(Plan plan, PortRef inlet, string title, decimal perMonth,
        double x, double y)
    {
        var (added, id) = AddManualNode(plan, title, [], [new ManualItem(inlet.ProductId, perMonth)], x, y);
        return (AddLink(added, new PortRef(id, inlet.ProductId), inlet), id);
    }

    // 行を，変えられないリストにする．量が負の行は受け付けない．
    private static ImmutableList<ManualItem> ToRows(IEnumerable<ManualItem> items)
    {
        var rows = items.ToImmutableList();
        var negative = rows.Find(row => row.PerMonth < 0);
        return negative is null
            ? rows
            : throw new ArgumentOutOfRangeException(nameof(ManualItem.PerMonth), negative.PerMonth,
                $"{negative.ProductId} の量が負です．");
    }

    // 指定した種類の箱と，その並びの中の位置．箱が無いか，種類が違えば ArgumentException．
    private static (int Index, TNode Node) Require<TNode>(Plan plan, string nodeId)
        where TNode : PlanNode
    {
        var index = plan.Nodes.FindIndex(node => node.Id == nodeId);
        return index >= 0 && plan.Nodes[index] is TNode found
            ? (index, found)
            : throw new ArgumentException($"{typeof(TNode).Name} の箱がありません: {nodeId}", nameof(nodeId));
    }

    // 書き換えで，行が無くなった製品．
    private static HashSet<string> LostProducts(ImmutableList<ManualItem> before, ImmutableList<ManualItem> after) =>
        before.Select(row => row.ProductId).Except(after.Select(row => row.ProductId)).ToHashSet(StringComparer.Ordinal);
}
