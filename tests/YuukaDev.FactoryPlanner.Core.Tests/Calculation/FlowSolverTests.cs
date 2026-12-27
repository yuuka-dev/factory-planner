namespace YuukaDev.FactoryPlanner.Core.Tests;

public class FlowSolverTests
{
    private static FlowOutlet M(string id, long quantity) => new(id, quantity, IsManual: false);     // 機械の出口
    private static FlowOutlet H(string id, long quantity) => new(id, quantity, IsManual: true);      // 手入力の出口
    private static FlowInlet N(string id, long demand) => new(id, demand, IsDisposal: false);        // ふつうの入口
    private static FlowInlet D(string id, long demand) => new(id, demand, IsDisposal: true);         // 捨てる入口
    private static Rational R(long n, long d = 1) => new(n, d);

    private static IReadOnlyDictionary<(string Outlet, string Inlet), Rational> Solve(FlowOutlet[] outlets, FlowInlet[] inlets, params (string, string)[] links) =>
        FlowSolver.Solve(outlets, inlets, links);

    // 設計書の例 1: 出口 60 → 入口 30 と 90: 15 と 45
    [Fact]
    public void Example1_OneOutletTwoInlets_SplitsByDemand()
    {
        var f = Solve([M("o", 60)], [N("a", 30), N("b", 90)], ("o", "a"), ("o", "b"));
        Assert.Equal(R(15), f[("o", "a")]);
        Assert.Equal(R(45), f[("o", "b")]);
    }

    // 設計書の例 2: 出口 60 と 60 → 入口 100: 50 と 50
    [Fact]
    public void Example2_TwoEqualOutletsOneInlet()
    {
        var f = Solve([M("o1", 60), M("o2", 60)], [N("a", 100)], ("o1", "a"), ("o2", "a"));
        Assert.Equal(R(50), f[("o1", "a")]);
        Assert.Equal(R(50), f[("o2", "a")]);
    }

    // 設計書の例 3: 出口 60 と 30 → 入口 60: 40 と 20
    [Fact]
    public void Example3_TwoUnequalOutletsOneInlet()
    {
        var f = Solve([M("o1", 60), M("o2", 30)], [N("a", 60)], ("o1", "a"), ("o2", "a"));
        Assert.Equal(R(40), f[("o1", "a")]);
        Assert.Equal(R(20), f[("o2", "a")]);
    }

    // 出口は，出せる量の全部を差し出して，その比で分け合う: 出口 90 と 30 → 入口 60: 45 と 15
    [Fact]
    public void OutletsShareAnInletInProportionToWhatTheyOffer()
    {
        var f = Solve([M("o1", 90), M("o2", 30)], [N("a", 60)], ("o1", "a"), ("o2", "a"));
        Assert.Equal(R(45), f[("o1", "a")]);
        Assert.Equal(R(15), f[("o2", "a")]);
    }

    // 設計書の例 4: A(100) → X(100)・Y(100)，B(100) → Y だけ: A→X 100，B→Y 100，A→Y 0
    [Fact]
    public void Example4_ReroutesSoThatNothingIsShort()
    {
        var f = Solve([M("A", 100), M("B", 100)], [N("X", 100), N("Y", 100)], ("A", "X"), ("A", "Y"), ("B", "Y"));
        Assert.Equal(R(100), f[("A", "X")]);
        Assert.Equal(R(0), f[("A", "Y")]);
        Assert.Equal(R(100), f[("B", "Y")]);
    }

    // 設計書の例 5: A(100) → X(100)・Y(100)，B(50) → Y だけ: A→X 50，A→Y 50，B→Y 50（足り具合は揃えない）
    [Fact]
    public void Example5_DoesNotEqualizeFillRates()
    {
        var f = Solve([M("A", 100), M("B", 50)], [N("X", 100), N("Y", 100)], ("A", "X"), ("A", "Y"), ("B", "Y"));
        Assert.Equal(R(50), f[("A", "X")]);
        Assert.Equal(R(50), f[("A", "Y")]);
        Assert.Equal(R(50), f[("B", "Y")]);
    }

    // 設計書の例 6: 出口 48 を，ふつうの入口（48）と捨てる入口（60）につなぐ: 48 と 0
    [Fact]
    public void Example6_DisposalTakesOnlyTheRemainder()
    {
        var f = Solve([M("o", 48)], [N("n", 48), D("d", 60)], ("o", "n"), ("o", "d"));
        Assert.Equal(R(48), f[("o", "n")]);
        Assert.Equal(R(0), f[("o", "d")]);
    }

    // 残りがあれば，捨てる入口が受ける: 出口 100 → ふつう 48，捨てる 60: 48 と 52
    [Fact]
    public void DisposalTakesTheRemainder_WhenThereIsOne()
    {
        var f = Solve([M("o", 100)], [N("n", 48), D("d", 60)], ("o", "n"), ("o", "d"));
        Assert.Equal(R(48), f[("o", "n")]);
        Assert.Equal(R(52), f[("o", "d")]);
    }

    // 設計書の例 7: 入口 60 に，機械の出口 48 と手入力の出口 60: 機械から 48，手入力から 12
    [Fact]
    public void Example7_ManualGivesOnlyTheShortfall()
    {
        var f = Solve([M("m", 48), H("h", 60)], [N("a", 60)], ("m", "a"), ("h", "a"));
        Assert.Equal(R(48), f[("m", "a")]);
        Assert.Equal(R(12), f[("h", "a")]);
    }

    // 第 2 段の付け替え: A(機械 100) → X(100)・Y(100)，H(手入力 100) → Y だけ: A→X 100，A→Y 0，H→Y 100
    [Fact]
    public void Stage2_ReroutesMachineFlowSoThatManualCanFillTheRest()
    {
        var f = Solve([M("A", 100), H("H", 100)], [N("X", 100), N("Y", 100)], ("A", "X"), ("A", "Y"), ("H", "Y"));
        Assert.Equal(R(100), f[("A", "X")]);
        Assert.Equal(R(0), f[("A", "Y")]);
        Assert.Equal(R(100), f[("H", "Y")]);
    }

    // 第 3 段の付け替え: A(100) → X(ふつう 100)・Dz(捨てる 100)，B(100) → X だけ: B→X 100，A→X 0，A→Dz 100
    [Fact]
    public void Stage3_ReroutesSoThatDisposalGetsAsMuchAsPossible()
    {
        var f = Solve([M("A", 100), M("B", 100)], [N("X", 100), D("Dz", 100)], ("A", "X"), ("A", "Dz"), ("B", "X"));
        Assert.Equal(R(0), f[("A", "X")]);
        Assert.Equal(R(100), f[("B", "X")]);
        Assert.Equal(R(100), f[("A", "Dz")]);
    }

    // 手入力の出口から，捨てる入口へは流さない
    [Fact]
    public void ManualNeverFlowsIntoDisposal()
    {
        var f = Solve([M("m", 10), H("h", 50)], [D("d", 60)], ("m", "d"), ("h", "d"));
        Assert.Equal(R(10), f[("m", "d")]);
        Assert.Equal(R(0), f[("h", "d")]);
    }

    // 第 1 段は，段の開始時点の必要量の比で配る: A(30) → X，B(60) → X・Y（X も Y も 60）なら 30・30・30
    [Fact]
    public void Stage1_DistributesByTheDemandAtTheStartOfTheStage()
    {
        var f = Solve([M("A", 30), M("B", 60)], [N("X", 60), N("Y", 60)], ("A", "X"), ("B", "X"), ("B", "Y"));
        Assert.Equal(R(30), f[("A", "X")]);
        Assert.Equal(R(30), f[("B", "X")]);
        Assert.Equal(R(30), f[("B", "Y")]);
    }

    // 第 2 段も比例で配る: 手入力の出口 60 と 30 → 入口 60: 40 と 20
    [Fact]
    public void Stage2_DistributesInProportion()
    {
        var f = Solve([H("h1", 60), H("h2", 30)], [N("a", 60)], ("h1", "a"), ("h2", "a"));
        Assert.Equal(R(40), f[("h1", "a")]);
        Assert.Equal(R(20), f[("h2", "a")]);
    }

    // 第 3 段も比例で配る: 機械の出口 60 → 捨てる入口 60 と 30: 40 と 20
    [Fact]
    public void Stage3_DistributesInProportion()
    {
        var f = Solve([M("o", 60)], [D("a", 60), D("b", 30)], ("o", "a"), ("o", "b"));
        Assert.Equal(R(40), f[("o", "a")]);
        Assert.Equal(R(20), f[("o", "b")]);
    }

    // 割り切れない量: 出口 100 → 入口 100 が 3 つ: 100/3 ずつ．合計はちょうど 100
    [Fact]
    public void NonDivisibleAmounts_AreExact()
    {
        var f = Solve([M("o", 100)], [N("a", 100), N("b", 100), N("c", 100)], ("o", "a"), ("o", "b"), ("o", "c"));
        Assert.Equal(R(100, 3), f[("o", "a")]);
        Assert.Equal(R(100), f[("o", "a")] + f[("o", "b")] + f[("o", "c")]);
    }

    // 量が 0 の出口・入口，線の無い網
    [Fact]
    public void ZeroAndEmpty()
    {
        Assert.Empty(Solve([M("o", 60)], [N("a", 30)]));
        var f = Solve([M("o", 0)], [N("a", 30), N("b", 0)], ("o", "a"), ("o", "b"));
        Assert.Equal(R(0), f[("o", "a")]);
        Assert.Equal(R(0), f[("o", "b")]);
    }

    // おかしな渡し方は受け付けない
    [Fact]
    public void InvalidInput_Throws()
    {
        Assert.Throws<ArgumentException>(() => Solve([M("o", 1), M("o", 2)], [N("a", 1)]));
        Assert.Throws<ArgumentException>(() => Solve([M("o", 1)], [N("a", 1)], ("o", "zz")));
        Assert.Throws<ArgumentException>(() => Solve([M("o", 1)], [N("a", 1)], ("o", "a"), ("o", "a")));
        Assert.Throws<ArgumentException>(() => Solve([M("o", -1)], [N("a", 1)], ("o", "a")));
        Assert.Throws<ArgumentException>(() => Solve([M("o", 1)], [N("a", 1), N("a", 2)]));
        Assert.Throws<ArgumentException>(() => Solve([M("o", 1)], [N("a", -1)], ("o", "a")));
    }

    // 必ず成り立つこと（設計書の a〜e）を，乱数で作った小さな網 300 個で確かめる（種は固定）
    [Fact]
    public void Invariants_HoldOnRandomNets()
    {
        var random = new Random(20261228);
        for (var i = 0; i < 300; i++)
        {
            // 機械の出口 1〜4 個，手入力の出口 0〜2 個，ふつうの入口 1〜4 個，捨てる入口 0〜2 個．量は 1〜100 の整数．
            // 出口と入口の組のそれぞれを，確率 1/2 で線にする．
            var (outlets, inlets, links) = RandomNet(random);
            var f = Solve(outlets, inlets, links);
            var net = $"{i} 番目の網: {Describe(outlets, inlets, f)}";

            // 確かめること（a〜e は，設計書「計算」3 の「必ず成り立つこと」）:
            // a. どの出口も，出る量の合計 ≤ 量．どの入口も，入る量の合計 ≤ 必要量．どの線も 0 以上
            Assert.Equal(links.Length, f.Count);
            Assert.True(links.All(link => f[link].Sign >= 0), $"a（量が負の線がある）: {net}");
            Assert.True(outlets.All(outlet => SentBy(f, outlet.Id) <= outlet.Quantity), $"a（出口の量を超える）: {net}");
            Assert.True(inlets.All(inlet => ReceivedBy(f, inlet.Id) <= inlet.Demand), $"a（入口の必要量を超える）: {net}");

            // b. ふつうの入口に届く量の合計 = 「全部の出口 → ふつうの入口」の最大流
            var normal = inlets.Where(inlet => !inlet.IsDisposal).ToArray();
            var delivered = Sum(normal.Select(inlet => ReceivedBy(f, inlet.Id)));
            Rational most = MaxFlow(outlets, normal, links);
            Assert.True(delivered == most, $"b（ふつうの入口に届くのは {delivered}，最大流は {most}）: {net}");

            // c. 手入力の出口から出る量の合計 = b の値 −「機械の出口だけ → ふつうの入口」の最大流
            var manualSent = Sum(outlets.Where(outlet => outlet.IsManual).Select(outlet => SentBy(f, outlet.Id)));
            var shortfall = most - MaxFlow([.. outlets.Where(outlet => !outlet.IsManual)], normal, links);
            Assert.True(manualSent == shortfall, $"c（手入力から {manualSent}，機械だけで足りない分は {shortfall}）: {net}");

            // d. 同じ網から捨てる入口（と，そこへの線）を除いて解いても，ふつうの入口のそれぞれに届く量の合計が同じ
            var linksToNormal = links.Where(link => normal.Any(inlet => inlet.Id == link.Inlet)).ToArray();
            var without = Solve(outlets, normal, linksToNormal);
            Assert.True(normal.All(inlet => ReceivedBy(f, inlet.Id) == ReceivedBy(without, inlet.Id)), $"d（捨てる入口があると，届く量が変わる）: {net}");

            // e. 出口・入口・線を逆の順に並べて渡しても，線ごとの結果が同じ
            var reversed = Solve([.. outlets.Reverse()], [.. inlets.Reverse()], [.. links.Reverse()]);
            Assert.True(links.All(link => f[link] == reversed[link]), $"e（並べる順で結果が変わる）: {net}");

            // ほかに: 「手入力の出口 → 捨てる入口」の線は，全部 0
            var manualToDisposal = links.Where(link =>
                outlets.Single(outlet => outlet.Id == link.Outlet).IsManual && inlets.Single(inlet => inlet.Id == link.Inlet).IsDisposal);
            Assert.True(manualToDisposal.All(link => f[link].IsZero), $"手入力の出口から捨てる入口へ流れた: {net}");
        }
    }

    // 乱数で小さな網を作る（大きさと量と線の決め方は，Invariants_HoldOnRandomNets のコメントのとおり）
    private static (FlowOutlet[] Outlets, FlowInlet[] Inlets, (string Outlet, string Inlet)[] Links) RandomNet(Random random)
    {
        var machines = random.Next(1, 5);
        var manuals = random.Next(0, 3);
        var normals = random.Next(1, 5);
        var disposals = random.Next(0, 3);

        FlowOutlet[] outlets = [.. RandomIds(random, machines + manuals)
            .Select((id, index) => index < machines ? M(id, random.Next(1, 101)) : H(id, random.Next(1, 101)))];
        FlowInlet[] inlets = [.. RandomIds(random, normals + disposals)
            .Select((id, index) => index < normals ? N(id, random.Next(1, 101)) : D(id, random.Next(1, 101)))];
        (string Outlet, string Inlet)[] links = [.. outlets
            .SelectMany(outlet => inlets.Select(inlet => (outlet.Id, inlet.Id)))
            .Where(_ => random.Next(2) == 0)];

        return (outlets, inlets, links);
    }

    // ID の順（流し足すときに見る順）が口の種類で偏らないように，毎回まぜる．出口と入口が同じ ID になることもある
    private static string[] RandomIds(Random random, int count)
    {
        string[] pool = [.. Enumerable.Range(0, 10).Select(n => $"n{n}")];
        random.Shuffle(pool);
        return pool[..count];
    }

    // 比べる相手の，整数の素朴な最大流．「始点 → 出口 → 入口 → 終点」の容量の表を作り，
    // 深さ優先で見つけた道に流せるだけ流すのを，道が無くなるまで繰り返す．渡した出口と入口の間の線だけを使う
    private static long MaxFlow(FlowOutlet[] outlets, FlowInlet[] inlets, (string Outlet, string Inlet)[] links)
    {
        const int Source = 0;
        var sink = outlets.Length + inlets.Length + 1;
        var capacity = new long[sink + 1, sink + 1];
        for (var o = 0; o < outlets.Length; o++)
        {
            capacity[Source, 1 + o] = (long)outlets[o].Quantity.Numerator;
            for (var i = 0; i < inlets.Length; i++)
            {
                if (links.Contains((outlets[o].Id, inlets[i].Id)))
                {
                    capacity[1 + o, 1 + outlets.Length + i] = int.MaxValue;   // 線には上限が無い
                }
            }
        }

        for (var i = 0; i < inlets.Length; i++)
        {
            capacity[1 + outlets.Length + i, sink] = (long)inlets[i].Demand.Numerator;
        }

        long total = 0;
        long pushed;
        while ((pushed = Push(capacity, Source, sink, long.MaxValue, new bool[sink + 1])) > 0)
        {
            total += pushed;
        }

        return total;
    }

    // node から sink への道を 1 本見つけて流す．流した量を返す（道が無ければ 0）
    private static long Push(long[,] capacity, int node, int sink, long limit, bool[] visited)
    {
        if (node == sink)
        {
            return limit;
        }

        visited[node] = true;
        for (var next = 0; next <= sink; next++)
        {
            if (visited[next] || capacity[node, next] == 0)
            {
                continue;
            }

            var pushed = Push(capacity, next, sink, Math.Min(limit, capacity[node, next]), visited);
            if (pushed > 0)
            {
                capacity[node, next] -= pushed;
                capacity[next, node] += pushed;
                return pushed;
            }
        }

        return 0;
    }

    private static Rational Sum(IEnumerable<Rational> amounts) => amounts.Aggregate(Rational.Zero, (total, amount) => total + amount);

    private static Rational SentBy(IReadOnlyDictionary<(string Outlet, string Inlet), Rational> flows, string outlet) =>
        Sum(flows.Where(flow => flow.Key.Outlet == outlet).Select(flow => flow.Value));

    private static Rational ReceivedBy(IReadOnlyDictionary<(string Outlet, string Inlet), Rational> flows, string inlet) =>
        Sum(flows.Where(flow => flow.Key.Inlet == inlet).Select(flow => flow.Value));

    // 落ちたときに，どの網でどう流れたかが分かるように書き出す
    private static string Describe(FlowOutlet[] outlets, FlowInlet[] inlets, IReadOnlyDictionary<(string Outlet, string Inlet), Rational> flows) =>
        "出口 " + string.Join(" ", outlets.Select(o => $"{o.Id}{(o.IsManual ? "(手入力)" : "")}={o.Quantity}")) +
        "，入口 " + string.Join(" ", inlets.Select(i => $"{i.Id}{(i.IsDisposal ? "(捨てる)" : "")}={i.Demand}")) +
        "，線と流量 " + string.Join(" ", flows.Select(f => $"{f.Key.Outlet}>{f.Key.Inlet}={f.Value}"));
}
