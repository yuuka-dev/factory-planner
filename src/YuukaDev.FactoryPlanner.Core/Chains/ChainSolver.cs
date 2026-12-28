using System.Collections.Immutable;
using System.Numerics;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Chains;

/// <summary>
/// 目標の量から，工程の台数を解く（設計書「解き方」）．
/// 製品 p の収支は net(p) = Σ 台数 × (出力 − 入力) − 目標(p) + 供給(p)．
/// 「作る」を割り当てた製品は net ≥ 0，「処理する」は net ≤ 0 を，できるだけ少ない台数で満たす．
/// 工程ごとに，割り当てた製品の 1 つを「決め手」にして net = 0 の連立方程式を有理数で解き，条件が全部そろうまで
/// 決め手と，0 台にする工程を入れ替える．
/// </summary>
public static class ChainSolver
{
    // 決め手が無い（0 台にして外した）工程の印
    private const int Removed = -1;

    /// <summary>
    /// 台数を解く．<paramref name="input"/> は変えない．
    /// <paramref name="supplies"/> は，外から入ってくる製品（無ければ null）．
    /// </summary>
    public static ChainResult Solve(ProcessCatalog catalog, ChainInput input, IReadOnlyList<ChainFlow>? supplies = null)
    {
        var targets = SumPositive(input.Targets.Select(target => (target.ProductId, target.PerMonth)));
        var supplied = SumPositive((supplies ?? []).Select(flow => (flow.ProductId, flow.PerMonth)));
        var issues = new List<ChainIssue>();
        var nodes = Trace(catalog, input, targets, supplied, issues);

        var demands = new Dictionary<string, Rational>(StringComparer.Ordinal);    // 目標 − 供給
        foreach (var (id, amount) in targets)
        {
            demands[id] = amount;
        }

        foreach (var (id, amount) in supplied)
        {
            demands[id] = demands.GetValueOrDefault(id) - amount;
        }

        if (FindMachines(nodes, demands) is not { } machines)
        {
            issues.Add(new ChainIssue(ChainIssueKind.Unsolvable, null, null));
            return ChainResult.Empty with { Issues = [.. issues] };
        }

        var depths = Depths(nodes);
        var steps = nodes.Select((node, i) => ToStep(node, machines[i], depths[i]))
            .OrderBy(step => step.Depth)    // 同じ深さは，たどった順のまま
            .ToImmutableArray();

        // 全部の製品の収支: 工程の入出力と，目標と供給
        var nets = demands.ToDictionary(pair => pair.Key, pair => -pair.Value, StringComparer.Ordinal);
        foreach (var step in steps)
        {
            foreach (var flow in step.Outputs)
            {
                nets[flow.ProductId] = nets.GetValueOrDefault(flow.ProductId) + flow.PerMonth;
            }

            foreach (var flow in step.Inputs)
            {
                nets[flow.ProductId] = nets.GetValueOrDefault(flow.ProductId) - flow.PerMonth;
            }
        }

        return new ChainResult(steps,
            Ranked(nets.Select(pair => new ChainFlow(pair.Key, -pair.Value))),
            Ranked(nets.Select(pair => new ChainFlow(pair.Key, pair.Value))),
            CountTotals(steps),
            [.. issues]);
    }

    // 同じ製品は足す．0 以下の量は無視する．並びは，最初に出てきた順
    private static OrderedDictionary<string, Rational> SumPositive(IEnumerable<(string ProductId, Rational PerMonth)> flows)
    {
        var sums = new OrderedDictionary<string, Rational>(StringComparer.Ordinal);
        foreach (var (id, amount) in flows)
        {
            if (amount.Sign > 0)
            {
                sums[id] = sums.GetValueOrDefault(id) + amount;
            }
        }

        return sums;
    }

    // 工程の集まりを決める: 目標と供給の製品から始めて，割り当てのある製品を，工程の入力と出力へたどる（近い順）
    private static List<Node> Trace(ProcessCatalog catalog, ChainInput input, OrderedDictionary<string, Rational> targets,
        OrderedDictionary<string, Rational> supplied, List<ChainIssue> issues)
    {
        var nodes = new List<Node>();
        var byKey = new Dictionary<ProcessKey, Node>();
        var owners = new Dictionary<string, Node?>(StringComparer.Ordinal);    // 製品 → 割り当てた工程（無ければ null）

        foreach (var id in targets.Keys)
        {
            Visit(id);
        }

        foreach (var id in supplied.Keys)
        {
            Visit(id);
        }

        // nodes は末尾に増えていくので，添字で回すと，たどった順（幅優先）になる
        for (var i = 0; i < nodes.Count; i++)
        {
            foreach (var id in nodes[i].Process.ProductIds)
            {
                Visit(id);
                if (owners[id] is { } next && next != nodes[i])
                {
                    nodes[i].Next.Add(next);
                }
            }
        }

        return nodes;

        // 製品 1 つにつき 1 回だけ，工程を決める（気づきも 1 回になる）
        void Visit(string productId)
        {
            if (owners.ContainsKey(productId))
            {
                return;
            }

            if (Choose(productId) is not { } process)
            {
                owners[productId] = null;
                return;
            }

            if (!byKey.TryGetValue(process.Key, out var node))
            {
                node = new Node(nodes.Count, process);
                byKey.Add(process.Key, node);
                nodes.Add(node);
            }

            node.Assigned.Add(productId);
            owners[productId] = node;
        }

        // 使える選択があればその工程．無ければ，目標の製品だけは既定の工程
        ChainProcess? Choose(string productId)
        {
            if (input.Choices.TryGetValue(productId, out var key))
            {
                // データに無い工程と，その製品を作りも使いもしない工程は，選択が無いものとして扱う
                if (catalog.Find(key) is { } chosen && !chosen.NetOf(productId).IsZero)
                {
                    return chosen;
                }

                issues.Add(new ChainIssue(ChainIssueKind.UnknownChoice, productId, key));
            }

            if (!targets.ContainsKey(productId))
            {
                return null;
            }

            var fallback = catalog.Producers(productId).FirstOrDefault();
            if (fallback is null)
            {
                issues.Add(new ChainIssue(ChainIssueKind.NoProducer, productId, null));
            }

            return fallback;
        }
    }

    // 工程ごとの台数．計算できなければ null
    private static Rational[]? FindMachines(List<Node> nodes, Dictionary<string, Rational> demands)
    {
        // 割り当てた製品ごとの収支の式: (工程の番号, 1 台あたりの差し引き)
        var rows = new Dictionary<string, List<(int Column, Rational Net)>>(StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            foreach (var id in node.Assigned)
            {
                rows[id] = [];
            }
        }

        foreach (var node in nodes)
        {
            foreach (var id in node.Process.ProductIds)
            {
                if (rows.TryGetValue(id, out var row) && node.Process.NetOf(id) is { IsZero: false } net)
                {
                    row.Add((node.Index, net));
                }
            }
        }

        var drivers = nodes.Select(_ => 0).ToArray();   // Assigned の中の番号．最初は全部の工程を動かす
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var limit = 50 + nodes.Count * 4;

        // 同じ組み合わせに戻ったら，そこから先は同じことの繰り返しなので，上限を待たずにやめる
        for (var round = 0; round < limit && seen.Add(string.Join(',', drivers)); round++)
        {
            if (SolveDrivers(nodes, drivers, rows, demands) is not { } machines)
            {
                return null;    // 方程式が特異
            }

            // 台数が負の工程は要らない（副産物で足りている）．いちばん負の 1 つを外して，解き直す
            var negative = Removed;
            for (var i = 0; i < machines.Length; i++)
            {
                if (machines[i].Sign < 0 && (negative < 0 || machines[i] < machines[negative]))
                {
                    negative = i;
                }
            }

            if (negative >= 0)
            {
                drivers[negative] = Removed;
                continue;
            }

            // 条件の破れた製品を決め手にする．先に動いている工程の決め手を替え，それが無ければ外した工程を戻す
            var worst = WorstViolation(nodes.Where(node => drivers[node.Index] != Removed), rows, demands, machines)
                ?? WorstViolation(nodes.Where(node => drivers[node.Index] == Removed), rows, demands, machines);
            if (worst is not { } swap)
            {
                return machines;
            }

            drivers[swap.Index] = swap.Driver;
        }

        return null;
    }

    // 条件を満たすのに足りない台数がいちばん多いもの（工程の番号と，Assigned の中の番号）．破れていなければ null
    private static (int Index, int Driver)? WorstViolation(IEnumerable<Node> nodes,
        Dictionary<string, List<(int Column, Rational Net)>> rows, Dictionary<string, Rational> demands, Rational[] machines)
    {
        (int Index, int Driver)? worst = null;
        var most = Rational.Zero;
        foreach (var node in nodes)
        {
            for (var driver = 0; driver < node.Assigned.Count; driver++)
            {
                var id = node.Assigned[driver];
                var balance = -demands.GetValueOrDefault(id);
                foreach (var (column, net) in rows[id])
                {
                    balance += net * machines[column];
                }

                // この工程をあと何台動かせば 0 になるか．正なら条件が破れている
                // （作る製品は差し引きが正で収支が負，処理する製品はその逆）
                var needed = -balance / node.Process.NetOf(id);
                if (needed > most)
                {
                    most = needed;
                    worst = (node.Index, driver);
                }
            }
        }

        return worst;
    }

    // 決め手の収支を 0 にする連立方程式を，ガウスの消去法で正確に解く．外した工程は 0 台．特異なら null
    private static Rational[]? SolveDrivers(List<Node> nodes, int[] drivers,
        Dictionary<string, List<(int Column, Rational Net)>> rows, Dictionary<string, Rational> demands)
    {
        var active = nodes.Where(node => drivers[node.Index] != Removed).ToList();
        var positions = new int[nodes.Count];   // 工程の番号 → 方程式の中の番号
        Array.Fill(positions, Removed);
        for (var i = 0; i < active.Count; i++)
        {
            positions[active[i].Index] = i;
        }

        // 係数は，0 でないものだけを持つ．工程の鎖では，ほとんどが 0 になる
        var matrix = new Dictionary<int, Rational>[active.Count];
        var right = new Rational[active.Count];
        for (var i = 0; i < active.Count; i++)
        {
            var id = active[i].Assigned[drivers[active[i].Index]];
            matrix[i] = rows[id].Where(term => positions[term.Column] != Removed)
                .ToDictionary(term => positions[term.Column], term => term.Net);
            right[i] = demands.GetValueOrDefault(id);
        }

        for (var k = 0; k < active.Count; k++)
        {
            // 列 k を持つ行のうち，項の少ない行を軸にする（埋まる項を減らす）
            var pivot = Removed;
            for (var i = k; i < active.Count; i++)
            {
                if (matrix[i].ContainsKey(k) && (pivot < 0 || matrix[i].Count < matrix[pivot].Count))
                {
                    pivot = i;
                }
            }

            if (pivot < 0)
            {
                return null;
            }

            (matrix[k], matrix[pivot]) = (matrix[pivot], matrix[k]);
            (right[k], right[pivot]) = (right[pivot], right[k]);
            for (var i = k + 1; i < active.Count; i++)
            {
                if (!matrix[i].Remove(k, out var lead))
                {
                    continue;
                }

                var factor = lead / matrix[k][k];
                foreach (var (column, value) in matrix[k])
                {
                    if (column == k)
                    {
                        continue;
                    }

                    var next = matrix[i].GetValueOrDefault(column) - factor * value;
                    if (next.IsZero)
                    {
                        matrix[i].Remove(column);
                    }
                    else
                    {
                        matrix[i][column] = next;
                    }
                }

                right[i] -= factor * right[k];
            }
        }

        // 後退代入．行 k に残る項は，列 k 以降だけ
        var solved = new Rational[active.Count];
        for (var k = active.Count - 1; k >= 0; k--)
        {
            var rest = right[k];
            foreach (var (column, value) in matrix[k])
            {
                if (column != k)
                {
                    rest -= value * solved[column];
                }
            }

            solved[k] = rest / matrix[k][k];
        }

        var machines = new Rational[nodes.Count];
        for (var i = 0; i < active.Count; i++)
        {
            machines[active[i].Index] = solved[i];
        }

        return machines;
    }

    // 深さ: 目標と供給の工程を 0 として，入力・出力の先の工程は +1．いちばん深い値をとる．
    // 循環は，最初にたどった道を残して，戻る向きの矢印を捨てる
    private static int[] Depths(List<Node> nodes)
    {
        var finished = new List<Node>();    // 深さ優先で，たどり終えた順
        var state = new int[nodes.Count];   // 0: まだ，1: たどっている途中，2: 終わった
        var forward = new List<(int From, int To)>[nodes.Count];
        foreach (var node in nodes)
        {
            Walk(node);
        }

        var depths = new int[nodes.Count];
        for (var i = finished.Count - 1; i >= 0; i--)    // 逆順にたどると，矢印の元が必ず先になる
        {
            foreach (var (from, to) in forward[finished[i].Index])
            {
                depths[to] = Math.Max(depths[to], depths[from] + 1);
            }
        }

        return depths;

        void Walk(Node node)
        {
            if (state[node.Index] != 0)
            {
                return;
            }

            state[node.Index] = 1;
            forward[node.Index] = [];
            foreach (var next in node.Next)
            {
                if (state[next.Index] == 1)
                {
                    continue;   // 戻る向き
                }

                Walk(next);
                forward[node.Index].Add((node.Index, next.Index));
            }

            state[node.Index] = 2;
            finished.Add(node);
        }
    }

    private static ChainStep ToStep(Node node, Rational machines, int depth) => new(
        node.Process,
        machines,
        Clamp(ChainRounding.Built(machines)),
        depth,
        [.. node.Assigned],
        [.. node.Process.Inputs.Select(rate => new ChainFlow(rate.ProductId, rate.PerMachine * machines))],
        [.. node.Process.Outputs.Select(rate => new ChainFlow(rate.ProductId, rate.PerMachine * machines))]);

    // 量が正のものだけを，大きい順（同じなら製品の ID の順）に並べる
    private static ImmutableArray<ChainFlow> Ranked(IEnumerable<ChainFlow> flows) =>
        [.. flows.Where(flow => flow.PerMonth.Sign > 0)
            .OrderByDescending(flow => flow.PerMonth)
            .ThenBy(flow => flow.ProductId, StringComparer.Ordinal)];

    // 労働者と建設コストは建てる数，電力は小数の台数で数える
    private static ChainTotals CountTotals(ImmutableArray<ChainStep> steps)
    {
        // 桁外れの量でもあふれないように，足すたびに long の上限で止める
        long built = 0;
        long workers = 0;
        long unknown = 0;
        var consumed = Rational.Zero;
        var generated = Rational.Zero;
        var quantities = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var step in steps)
        {
            built = Clamp((BigInteger)built + step.Built);
            workers = Clamp(workers + (BigInteger)(step.Process.Workers ?? 0) * step.Built);
            consumed += Electricity(step.Inputs);
            generated += Electricity(step.Outputs);
            if (step.Process.BuildCost is not { } cost)
            {
                unknown = Clamp((BigInteger)unknown + step.Built);
                continue;
            }

            foreach (var item in cost)
            {
                quantities[item.ProductId] =
                    Clamp(quantities.GetValueOrDefault(item.ProductId) + (BigInteger)item.Quantity * step.Built);
            }
        }

        var costRows = quantities.Where(pair => pair.Value > 0)
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new BuildCostRow(pair.Key, pair.Value));
        return new ChainTotals(built, workers, consumed, generated, new BuildCostTotal([.. costRows], unknown));
    }

    private static Rational Electricity(ImmutableArray<ChainFlow> flows) =>
        flows.Where(flow => flow.ProductId == ChainProducts.Electricity)
            .Aggregate(Rational.Zero, (total, flow) => total + flow.PerMonth);

    private static long Clamp(BigInteger value) => (long)BigInteger.Min(value, long.MaxValue);

    // 工程の集まりの 1 つ．Index はたどった順
    private sealed class Node(int index, ChainProcess process)
    {
        public int Index { get; } = index;

        public ChainProcess Process { get; } = process;

        // この工程に割り当てた製品（たどった順）
        public List<string> Assigned { get; } = [];

        // 入力と出力の製品が割り当てられた，ほかの工程
        public List<Node> Next { get; } = [];
    }
}
