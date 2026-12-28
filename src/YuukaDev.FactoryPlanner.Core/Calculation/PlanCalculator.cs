using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.Core.Calculation;

/// <summary>
/// 計画の全体を計算する（設計書「計算」の 2〜8）: 線ごとの流量，口ごとの過不足，「あと k 台」の手がかり，製品ごとの収支，合計，建設コスト．
/// 画面は編集のたびにこれを呼ぶので，データに無い箱や，指す先の無い線がある計画でも，例外にしない．
/// 結果は，計画の中の箱と線の並び順に依存しない．
/// </summary>
public static class PlanCalculator
{
    /// <summary>計画の全体を計算する．</summary>
    public static CalcResult Calculate(Plan plan, Dataset dataset)
    {
        // 同じ ID の箱が 2 つあるとき（読み込みと編集では作れない）は，Plan.FindNode と同じく，最初の 1 つを使う
        var boxes = plan.Nodes.DistinctBy(node => node.Id)
            .Select(node => (Node: node, Ports: PortLookup.Describe(node, dataset)))
            .ToList();
        var ports = boxes
            .SelectMany(box => box.Ports.Inputs.Concat(box.Ports.Outputs).Select(info => new Port(box.Node, info)))
            .ToDictionary(port => PortKey.Of(port.Node.Id, port.Info));
        var links = plan.Links.Distinct().ToList();     // まったく同じ線は，1 本として扱う

        var nets = SplitIntoNets(links.Where(link => IsCounted(link, ports)));
        var flows = nets.SelectMany(net => SolveNet(net, ports)).ToDictionary();    // 計算に入れた線だけが入る
        var results = EvaluatePorts(ports, flows);
        AddHints(nets, ports, results);

        var machines = boxes.Where(box => box.Ports.Status == NodeStatus.Ok).Select(box => box.Node).OfType<MachineNode>().ToList();
        return new CalcResult(
            boxes.ToImmutableDictionary(box => box.Node.Id, box => ToNodeResult(box.Ports, results)),
            links.ToImmutableDictionary(link => link, link => flows.TryGetValue(link, out var flow)
                ? new LinkResult(flow, ports[PortKey.Inlet(link)].Info.IsDisposal)
                : new LinkResult(null, false)),
            BuildBalance(ports, results),
            CountTotals(machines, dataset),
            CountBuildCost(machines, dataset));
    }

    // 計算に入れる線: 別の箱どうしで製品が同じ，出口と入口の両方があり，どちらの量も決まっている．
    // 口が出せない箱（データに無い箱など）には口が無いので，ここで外れる
    private static bool IsCounted(PlanLink link, Dictionary<PortKey, Port> ports) =>
        link.From.NodeId != link.To.NodeId
        && link.From.ProductId == link.To.ProductId
        && HasAmount(PortKey.Outlet(link), ports)
        && HasAmount(PortKey.Inlet(link), ports);

    // 量が負になるのは，壊れた計画（台数が負など）だけ．FlowSolver は負の量を受け付けないので，線を外す
    private static bool HasAmount(PortKey key, Dictionary<PortKey, Port> ports) =>
        ports.TryGetValue(key, out var port) && port.Info.Quantity is { Sign: >= 0 };

    // 線でつながった出口と入口のまとまり（網）に分ける．線は同じ製品の口どうしを結ぶので，1 つの網の製品は 1 つ
    private static List<Net> SplitIntoNets(IEnumerable<PlanLink> links)
    {
        var linksAt = links
            .SelectMany(link => new[] { (Port: PortKey.Outlet(link), Link: link), (Port: PortKey.Inlet(link), Link: link) })
            .ToLookup(end => end.Port, end => end.Link);
        var seen = new HashSet<PortKey>();
        var nets = new List<Net>();
        foreach (var start in linksAt.Select(group => group.Key))
        {
            if (!seen.Add(start))
            {
                continue;
            }

            // start から線をたどって，届く口を全部集める
            var net = new Net([], [], []);
            var queue = new Queue<PortKey>([start]);
            while (queue.TryDequeue(out var port))
            {
                var isOutlet = port.Direction == PortDirection.Output;
                (isOutlet ? net.Outlets : net.Inlets).Add(port);
                foreach (var link in linksAt[port])
                {
                    if (isOutlet)
                    {
                        net.Links.Add(link);    // どの線も出口は 1 つなので，出口の側で数えれば 1 回になる
                    }

                    var other = isOutlet ? PortKey.Inlet(link) : PortKey.Outlet(link);
                    if (seen.Add(other))
                    {
                        queue.Enqueue(other);
                    }
                }
            }

            nets.Add(net);
        }

        return nets;
    }

    // 1 つの網の流れを FlowSolver に決めてもらう．網の製品は 1 つなので，出口も入口も，箱の ID で区別できる
    private static IEnumerable<(PlanLink Link, Rational Flow)> SolveNet(Net net, Dictionary<PortKey, Port> ports)
    {
        var flows = FlowSolver.Solve(
            [.. net.Outlets.Select(key => new FlowOutlet(key.NodeId, ports[key].Info.Quantity!.Value, ports[key].Node is ManualNode))],
            [.. net.Inlets.Select(key => new FlowInlet(key.NodeId, ports[key].Info.Quantity!.Value, ports[key].Info.IsDisposal))],
            [.. net.Links.Select(link => (link.From.NodeId, link.To.NodeId))]);
        return net.Links.Select(link => (link, flows[(link.From.NodeId, link.To.NodeId)]));
    }

    // 全部の口の結果を出す（手がかりは，あとで足す）
    private static Dictionary<PortKey, PortResult> EvaluatePorts(Dictionary<PortKey, Port> ports,
        Dictionary<PlanLink, Rational> flows)
    {
        // 口ごとの，流れた量の合計．計算に入れる線が 1 本も無い口は，ここに入らない
        var moved = new Dictionary<PortKey, Rational>();
        foreach (var (link, flow) in flows)
        {
            foreach (var key in new[] { PortKey.Outlet(link), PortKey.Inlet(link) })
            {
                moved[key] = moved.GetValueOrDefault(key) + flow;
            }
        }

        return ports.ToDictionary(
            pair => pair.Key,
            pair => Evaluate(pair.Value.Info, moved.TryGetValue(pair.Key, out var total) ? total : null));
    }

    // 口の状態（設計書「計算」の 4）．moved は流れた量の合計で，線がつながっていなければ null
    private static PortResult Evaluate(PortInfo port, Rational? moved)
    {
        if (port.Quantity is not { } quantity)
        {
            return new PortResult(port.ProductId, port.Direction, null, PortState.UnknownQuantity,
                Rational.Zero, Rational.Zero, null);
        }

        var delivered = moved ?? Rational.Zero;
        var gap = quantity - delivered;
        var state = gap.Sign <= 0 ? PortState.Balanced
            : port.Direction == PortDirection.Output ? PortState.Surplus
            : port.IsDisposal ? PortState.Headroom
            : moved is null ? PortState.External
            : PortState.Shortage;
        return new PortResult(port.ProductId, port.Direction, quantity, state, delivered, gap, null);
    }

    // 「あと k 台」（設計書「計算」の 5）．出口を持つ箱が機械の箱 1 つだけの網で，不足している入口の全部に，同じ手がかりを付ける
    private static void AddHints(List<Net> nets, Dictionary<PortKey, Port> ports, Dictionary<PortKey, PortResult> results)
    {
        foreach (var net in nets)
        {
            // 1 台あたりの量が 0 の出口は，何台足しても足りないので，付けない
            if (net.Outlets is not [var outlet]
                || ports[outlet] is not { Node: MachineNode machine, Info.PerMachine: { Sign: > 0 } perMachine })
            {
                continue;
            }

            var shortInlets = net.Inlets.Where(key => results[key].State == PortState.Shortage).ToList();
            var count = (Sum(shortInlets.Select(key => results[key].Gap)) / perMachine).Ceiling();
            if (count > int.MaxValue)   // 台数にできないほど大きい不足（手入力の量が桁外れに大きいなど）には，付けない
            {
                continue;
            }

            foreach (var key in shortInlets)
            {
                results[key] = results[key] with { Hint = new MoreMachinesHint(machine.Id, machine.BuildingId, (int)count) };
            }
        }
    }

    // 口の並びは，PortLookup が出した順（レシピの順．手入力の箱は行の順）のまま
    private static NodeResult ToNodeResult(NodePorts box, Dictionary<PortKey, PortResult> results) => new(
        box.NodeId,
        box.Status,
        [.. box.Inputs.Select(info => results[PortKey.Of(box.NodeId, info)])],
        [.. box.Outputs.Select(info => results[PortKey.Of(box.NodeId, info)])]);

    // 収支（設計書「計算」の 6）．製品ごとに合計してから，欄ごとに並べる
    private static Balance BuildBalance(Dictionary<PortKey, Port> ports, Dictionary<PortKey, PortResult> results)
    {
        var products = ports
            .Select(pair => (Result: results[pair.Key], pair.Value.Info.IsDisposal, IsManual: pair.Value.Node is ManualNode))
            .GroupBy(port => port.Result.ProductId)
            .Select(group =>
            {
                var outlets = group.Where(port => port.Result.Direction == PortDirection.Output).ToList();
                var inlets = group.Where(port => port.Result.Direction == PortDirection.Input && !port.IsDisposal).ToList();
                var disposals = group.Where(port => port.IsDisposal).ToList();
                return new ProductSums(
                    group.Key,
                    Shortage: Sum(inlets.Where(port => port.Result.State == PortState.Shortage).Select(port => port.Result.Gap)),
                    Produced: Sum(outlets.Select(port => port.Result.Quantity ?? Rational.Zero)),
                    Consumed: Sum(inlets.Select(port => port.Result.Quantity ?? Rational.Zero)),
                    Unconnected: Sum(inlets.Where(port => port.Result.State == PortState.External).Select(port => port.Result.Gap)),
                    FromManual: Sum(outlets.Where(port => port.IsManual).Select(port => port.Result.Delivered)),
                    Surplus: Sum(outlets.Where(port => !port.IsManual && port.Result.State == PortState.Surplus)
                        .Select(port => port.Result.Gap)),
                    Disposed: Sum(disposals.Select(port => port.Result.Delivered)),
                    Headroom: Sum(disposals.Select(port => port.Result.Gap)));
            })
            .ToList();

        return new Balance(
            [.. Ranked(products, p => p.Shortage).Select(p => new ShortageRow(p.ProductId, p.Shortage, p.Produced, p.Consumed))],
            [.. Ranked(products, p => p.Unconnected + p.FromManual).Select(p => new ExternalRow(p.ProductId, p.Unconnected, p.FromManual))],
            [.. Ranked(products, p => p.Surplus).Select(p => new SurplusRow(p.ProductId, p.Surplus))],
            [.. Ranked(products, p => p.Disposed).Select(p => new DisposalRow(p.ProductId, p.Disposed, p.Headroom))]);
    }

    // 欄に出す製品を選んで並べる: 量が 0 の製品を除き，量の大きい順（同じなら製品の ID の順）
    private static IEnumerable<ProductSums> Ranked(List<ProductSums> products, Func<ProductSums, Rational> amount) =>
        products.Where(product => amount(product).Sign > 0)
            .OrderByDescending(amount)
            .ThenBy(product => product.ProductId, StringComparer.Ordinal);

    // 合計（設計書「計算」の 7）．不足していても，全台がフルに動く前提で数える
    private static Totals CountTotals(IEnumerable<MachineNode> machines, Dataset dataset)
    {
        long count = 0;
        long workers = 0;
        var consumed = Rational.Zero;
        var generated = Rational.Zero;
        foreach (var machine in machines)
        {
            var building = dataset.FindBuilding(machine.BuildingId)!;   // 口が出せた箱なので，建物もレシピもある
            var recipe = building.FindRecipe(machine.RecipeId)!;
            count += machine.Count;
            workers += (long)(building.Workers ?? 0) * machine.Count;
            consumed += (recipe.ElectricityKw ?? Rational.Zero) * machine.Count;
            generated += (recipe.GeneratedKw ?? Rational.Zero) * machine.Count;
        }

        return new Totals(count, workers, consumed, generated);
    }

    // 建設コストの合計: 1 台あたりの個数 × 台数を，資材ごとに足す．コストが不明な建物は，台数だけを数える
    private static BuildCostTotal CountBuildCost(IEnumerable<MachineNode> machines, Dataset dataset)
    {
        // 壊れたデータの桁外れの個数でもあふれないように，Int128 で足して，long の上限で止める
        var quantities = new Dictionary<string, Int128>(StringComparer.Ordinal);
        long unknown = 0;
        foreach (var machine in machines)
        {
            if (dataset.FindBuilding(machine.BuildingId)!.BuildCost is not { } cost)
            {
                unknown += machine.Count;
                continue;
            }

            foreach (var item in cost)
            {
                quantities[item.ProductId] = quantities.GetValueOrDefault(item.ProductId) + (Int128)item.Quantity * machine.Count;
            }
        }

        return new BuildCostTotal(
            [.. quantities.Where(pair => pair.Value > 0)
                .OrderByDescending(pair => pair.Value)
                .ThenBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new BuildCostRow(pair.Key, (long)Int128.Min(pair.Value, long.MaxValue)))],
            unknown);
    }

    private static Rational Sum(IEnumerable<Rational> values) =>
        values.Aggregate(Rational.Zero, (total, value) => total + value);

    // 口の 1 つを指すキー．出口と入口は別なので，同じ箱の同じ製品でも，別の口になる
    private readonly record struct PortKey(string NodeId, PortDirection Direction, string ProductId)
    {
        public static PortKey Of(string nodeId, PortInfo info) => new(nodeId, info.Direction, info.ProductId);

        public static PortKey Outlet(PlanLink link) => new(link.From.NodeId, PortDirection.Output, link.From.ProductId);

        public static PortKey Inlet(PlanLink link) => new(link.To.NodeId, PortDirection.Input, link.To.ProductId);
    }

    // 口と，それを持つ箱
    private sealed record Port(PlanNode Node, PortInfo Info);

    // 線でつながった出口と入口のまとまりと，その間の線
    private sealed record Net(List<PortKey> Outlets, List<PortKey> Inlets, List<PlanLink> Links);

    // 収支のもとになる，製品ごとの合計
    private sealed record ProductSums(string ProductId, Rational Shortage, Rational Produced, Rational Consumed,
        Rational Unconnected, Rational FromManual, Rational Surplus, Rational Disposed, Rational Headroom);
}
