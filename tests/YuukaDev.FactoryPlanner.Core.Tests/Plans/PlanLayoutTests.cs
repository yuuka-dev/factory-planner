namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>
/// 箱の並べ方（<see cref="PlanLayout"/>）のテスト．箱の大きさは，断らないかぎり全部 280 × 110
/// （列は 340 おき，列の中の段は 160 おき）．
/// </summary>
public class PlanLayoutTests
{
    // ----- 値で確かめる -----

    // 鎖は，左から右へ，上の端をそろえて 1 列ずつ並ぶ
    [Fact]
    public void Chain_GoesLeftToRight()
    {
        var places = Arrange(Chain());

        Assert.Equal((0, 0), places["a"]);
        Assert.Equal((340, 0), places["b"]);
        Assert.Equal((680, 0), places["c"]);
    }

    // 集まる形は，列の中の順を保ち，短い列を上下のまん中に寄せる
    [Fact]
    public void Merge_CentersTheShortColumn()
    {
        var places = Arrange(Merge());

        Assert.Equal((100, 40), places["a"]);
        Assert.Equal((100, 200), places["c"]);
        Assert.Equal((100, 360), places["b"]);
        Assert.Equal((440, 200), places["d"]);
    }

    // 輪は，1 本を「戻る線」にする（出ていく線の無い箱が無ければ，計画の先の箱からたどる）
    [Fact]
    public void Cycle_CutsOneLine()
    {
        var places = Arrange(Cycle());

        Assert.Equal((0, 0), places["n2"]);
        Assert.Equal((340, 0), places["n1"]);
    }

    // たどり始めるのは，出ていく線の無い箱が先（計画の先の箱が輪の中にあっても）
    [Fact]
    public void Cycle_WalksFromTheSinkFirst()
    {
        var plan = PlanOf([Box("x", 0, 0), Box("y", 0, 0), Box("s", 0, 0)],
            [Link("x", "y"), Link("y", "x"), Link("y", "s")]);

        var places = Arrange(plan);

        Assert.Equal((0, 0), places["x"]);
        Assert.Equal((340, 0), places["y"]);
        Assert.Equal((680, 0), places["s"]);
    }

    // 入る線の無い箱は，使う箱のすぐ左の列まで寄せる
    [Fact]
    public void Source_MovesNextToItsUser()
    {
        var places = Arrange(ShiftRight());

        Assert.Equal(0, places["a"].X);
        Assert.Equal(340, places["b"].X);
        Assert.Equal(680, places["c"].X);
        Assert.Equal(340, places["r"].X);
    }

    // 線の無い箱は，左から右へ並べて，幅を超えたら折り返す
    [Fact]
    public void LooseBoxes_WrapAtTheRowWidth()
    {
        var places = Arrange(Loose());

        Assert.Equal(
            [(0, 0), (340, 0), (680, 0), (1020, 0), (0, 160)],
            new[] { "e1", "e2", "e3", "e4", "e5" }.Select(id => places[id]));
    }

    // かたまりが 1300 より広ければ，線の無い箱の段も，そこまで伸びる（右の端がちょうど同じなら，折り返さない）
    [Fact]
    public void LooseBoxes_UseTheWidthOfTheWidestGroup()
    {
        // 鎖 6 つ（右の端は 1980）と，線の無い箱 7 つ
        var chain = Enumerable.Range(1, 6).Select(i => $"c{i}").ToList();
        var loose = Enumerable.Range(1, 7).Select(i => $"e{i}").ToList();
        var plan = PlanOf([.. chain.Concat(loose).Select(id => Box(id, 0, 0))],
            [.. chain.Zip(chain.Skip(1), (from, to) => Link(from, to))]);

        var places = Arrange(plan);

        // 鎖の下の端は 160．その下に 40 空けた 200 が，線の無い箱の最初の段
        Assert.Equal(
            [(0, 200), (340, 200), (680, 200), (1020, 200), (1360, 200), (1700, 200), (0, 360)],
            loose.Select(id => places[id]));
    }

    // かたまりは，いまの上下の順に縦に並び，線の無い箱はいちばん下
    [Fact]
    public void Groups_StackInTheCurrentOrder()
    {
        var places = Arrange(TwoGroups());

        Assert.Equal((0, 0), places["c"]);
        Assert.Equal((340, 0), places["d"]);
        Assert.Equal((0, 200), places["a"]);
        Assert.Equal((340, 200), places["b"]);
        Assert.Equal((0, 400), places["e"]);
    }

    // 箱の大きさが違うときは，列の間と段の間を刻みへ切り上げ，まん中に寄せる分は刻みへ切り捨てる
    [Fact]
    public void DifferentSizes_AreRoundedToTheGrid()
    {
        var plan = PlanOf([Box("a", 0, 0), Box("b", 0, 100), Box("c", 0, 0)], [Link("a", "c"), Link("b", "c")]);

        var places = PlanLayout.Arrange(plan, node => node.Id switch
        {
            "a" => (250, 100),
            "b" => (200, 150),
            _ => (280, 70),
        });

        Assert.Equal((0, 0), places["a"]);
        Assert.Equal((0, 140), places["b"]);      // Ceil(100 + 40) = 140
        Assert.Equal((320, 100), places["c"]);    // x = Ceil(250) + 60．y = (340 - 120) / 2 = 110 を切り捨てて 100
    }

    // 全体の左上は，並べる前の左上を刻みに合わせた所
    [Fact]
    public void TopLeft_IsKept()
    {
        var plan = PlanOf([Box("a", 130, 400), Box("b", 500, 50)], [Link("a", "b")]);

        var places = Arrange(plan);

        Assert.Equal(140, places.Values.Min(place => place.X));
        Assert.Equal(60, places.Values.Min(place => place.Y));
    }

    [Fact]
    public void NoBoxes_ReturnsEmpty() => Assert.Empty(Arrange(Plan.Empty));

    // 箱が 1 個なら，刻みに合わせるだけ
    [Fact]
    public void OneBox_SnapsToTheGrid()
    {
        var places = Arrange(PlanOf([Box("a", 33, 47)], []));

        Assert.Equal((40, 40), Assert.Single(places).Value);
    }

    // 2 本の鎖が別のかたまりなら，それぞれが横にまっすぐになる
    [Fact]
    public void Crossing_TwoChains_BecomeStraight()
    {
        var plan = PlanOf([Box("a", 0, 0), Box("b", 0, 200), Box("c", 400, 200), Box("d", 400, 0)],
            [Link("a", "c"), Link("b", "d")]);

        var places = Arrange(plan);

        Assert.Equal(places["a"].Y, places["c"].Y);
        Assert.Equal(places["b"].Y, places["d"].Y);
    }

    // 1 つのかたまりの中の交わりは，列の中の順を入れ替えてほどく
    [Fact]
    public void Crossing_InsideOneGroup_IsUntangled()
    {
        var places = Arrange(Crossed());

        Assert.Equal(places["a"].Y, places["c"].Y);
        Assert.Equal(places["b"].Y, places["d"].Y);
        Assert.True(places["d"].Y < places["c"].Y);    // 右の列は，いまの順のまま（左の列が合わせる）
    }

    // ----- 性質で確かめる -----

    [Theory]
    [InlineData("chain")]
    [InlineData("merge")]
    [InlineData("cycle")]
    [InlineData("shiftRight")]
    [InlineData("loose")]
    [InlineData("twoGroups")]
    [InlineData("crossed")]
    [InlineData("mixed")]
    public void Properties_Hold(string name)
    {
        var (plan, back) = Sample(name);

        AssertGoodLayout(plan, back);
    }

    // 2 回呼んで同じ結果で，引数の計画は変わらない
    [Fact]
    public void Arrange_IsRepeatableAndDoesNotChangeThePlan()
    {
        var (plan, _) = Sample("mixed");
        var nodes = plan.Nodes.ToList();
        var links = plan.Links.ToList();

        var first = Arrange(plan);
        var second = Arrange(plan);

        AssertSamePlaces(first, second);
        Assert.Equal(nodes, plan.Nodes);
        Assert.Equal(links, plan.Links);
        Assert.Equal(12, first.Count);
    }

    // ----- 壊れた値と，端の形 -----

    [Fact]
    public void NonFinitePositions_AreTreatedAsZero()
    {
        var plan = PlanOf([Box("a", double.NaN, 15), Box("b", 7, double.PositiveInfinity)], [Link("a", "b")]);

        var places = Arrange(plan);

        // a は (0, 15)，b は (7, 0) として扱う．左上は (0, 0)
        Assert.Equal((0, 0), places["a"]);
        Assert.Equal((340, 0), places["b"]);
        AssertOnGrid(places);
        AssertGoodLayout(plan, []);
    }

    // 無い箱への線と，自分への線は，無いのと同じ
    [Fact]
    public void DanglingAndSelfLines_AreIgnored()
    {
        List<PlanNode> nodes = [Box("a", 33, 47), Box("b", 500, 500), Box("c", 900, 500)];
        var plan = PlanOf(nodes, [Link("a", "zz"), Link("zz", "a"), Link("a", "a"), Link("b", "c")]);
        var clean = PlanOf(nodes, [Link("b", "c")]);

        AssertSamePlaces(Arrange(clean), Arrange(plan));
    }

    // 同じ向きの同じ 2 つの箱の線は，製品が違っても 1 本と同じ
    [Fact]
    public void LinesBetweenTheSameBoxes_CountOnce()
    {
        // a→d を本数だけ重く数えると，左の列が入れ替わらなくなる形
        List<PlanNode> nodes = [Box("a", 0, 0), Box("b", 0, 200), Box("d", 400, 0), Box("c", 400, 200)];
        List<PlanLink> single = [Link("a", "c"), Link("b", "d"), Link("a", "d")];
        List<PlanLink> many = [.. single, Link("a", "d", "Sample_Q"), Link("a", "d", "Sample_R")];

        var places = Arrange(PlanOf(nodes, many));

        AssertSamePlaces(Arrange(PlanOf(nodes, single)), places);
        Assert.Equal((0, 160), places["a"]);
        Assert.Equal((0, 0), places["b"]);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, double.NaN)]
    [InlineData(double.PositiveInfinity, -1)]
    public void BrokenSizes_AreTreatedAsZero(double width, double height)
    {
        var (plan, _) = Sample("mixed");

        var places = PlanLayout.Arrange(plan, _ => (width, height));

        AssertOnGrid(places);
        Assert.Equal(12, places.Count);
        AssertSamePlaces(PlanLayout.Arrange(plan, _ => (0, 0)), places);
    }

    [Fact]
    public void AllBoxesAtTheSamePlace_IsStillDeterministic()
    {
        var ids = Enumerable.Range(1, 8).Select(i => $"n{i}").ToList();
        var plan = PlanOf([.. ids.Select(id => Box(id, 0, 0))],
            [Link("n1", "n2"), Link("n2", "n3"), Link("n3", "n4"), Link("n4", "n5")]);

        AssertSamePlaces(Arrange(plan), Arrange(plan));
        AssertGoodLayout(plan, []);
    }

    // 10 列 × 30 段の網．終わって，性質を満たす
    [Fact]
    public void LargePlan_FinishesAndHolds()
    {
        const int columns = 10;
        const int rows = 30;
        var nodes = new List<PlanNode>();
        var links = new List<PlanLink>();
        for (var column = 0; column < columns; column++)
        {
            for (var row = 0; row < rows; row++)
            {
                // いまの上下の順は，ばらばらにする
                nodes.Add(Box($"b{column}_{row}", column * 100, ((row * 7) + (column * 13)) % rows * 100));
                if (column + 1 < columns)
                {
                    links.Add(Link($"b{column}_{row}", $"b{column + 1}_{row}"));
                    links.Add(Link($"b{column}_{row}", $"b{column + 1}_{(row + 1) % rows}"));
                }
            }
        }

        AssertGoodLayout(PlanOf(nodes, links), []);
    }

    // 一列に長くつながる計画．たどる深さが箱の数になっても，スタックを使い切らない．
    // 小さいスタックのスレッドで動かす（機械の既定の大きさに頼らず，箱の数も少なくて済む）
    [Fact]
    public void LongChain_DoesNotOverflowTheStack()
    {
        const int count = 10_000;
        var nodes = Enumerable.Range(0, count).Select(i => (PlanNode)Box($"b{i}", 0, 0)).ToList();
        var links = Enumerable.Range(0, count - 1).Select(i => Link($"b{i}", $"b{i + 1}")).ToList();
        var plan = PlanOf(nodes, links);

        IReadOnlyDictionary<string, (double X, double Y)> result = null!;
        Exception? error = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    result = Arrange(plan);
                }
                catch (Exception e)
                {
                    error = e;
                }
            },
            256 * 1024);
        thread.Start();
        thread.Join();

        Assert.Null(error);
        Assert.Equal(count, result.Count);
        Assert.Equal((0, 0), result["b0"]);
        Assert.Equal((340, 0), result["b1"]);
        Assert.Equal((340.0 * (count - 1), 0), result[$"b{count - 1}"]);
    }

    [Fact]
    public void NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => PlanLayout.Arrange(null!, Size));
        Assert.Throws<ArgumentNullException>(() => PlanLayout.Arrange(Plan.Empty, null!));
    }

    // ----- 補助 -----

    private static MachineNode Box(string id, double x, double y) => new(id, "Sample_B", "Sample_R", 1, x, y);

    private static PlanLink Link(string from, string to, string product = "Sample_P") =>
        new(new PortRef(from, product), new PortRef(to, product));

    private static (double Width, double Height) Size(PlanNode node) => (280, 110);

    private static Plan PlanOf(IEnumerable<PlanNode> nodes, IEnumerable<PlanLink> links) =>
        new(nodes.ToImmutableList(), links.ToImmutableList());

    private static IReadOnlyDictionary<string, (double X, double Y)> Arrange(Plan plan) =>
        PlanLayout.Arrange(plan, Size);

    private static Plan Again(Plan plan) => PlanEdits.MoveNodes(plan, Arrange(plan));

    private static Plan Chain() =>
        PlanOf([Box("a", 0, 0), Box("b", 100, 0), Box("c", 200, 0)], [Link("a", "b"), Link("b", "c")]);

    private static Plan Merge() =>
        PlanOf([Box("a", 100, 40), Box("b", 100, 400), Box("c", 100, 200), Box("d", 100, 300)],
            [Link("a", "d"), Link("b", "d"), Link("c", "d")]);

    private static Plan Cycle() => PlanOf([Box("n1", 0, 0), Box("n2", 0, 0)], [Link("n1", "n2"), Link("n2", "n1")]);

    private static Plan ShiftRight() =>
        PlanOf([Box("a", 0, 0), Box("b", 0, 0), Box("c", 0, 0), Box("r", 0, 0)],
            [Link("a", "b"), Link("b", "c"), Link("r", "c")]);

    private static Plan Loose() => PlanOf([.. Enumerable.Range(1, 5).Select(i => Box($"e{i}", 0, 0))], []);

    private static Plan TwoGroups() =>
        PlanOf([Box("a", 0, 500), Box("b", 300, 520), Box("e", 50, 250), Box("c", 0, 0), Box("d", 300, 20)],
            [Link("a", "b"), Link("c", "d")]);

    // a と b が左の列，c と d が右の列（a は b の上，d は c の上）．e がまとめるので，1 つのかたまり
    private static Plan Crossed() =>
        PlanOf([Box("a", 0, 0), Box("b", 0, 200), Box("c", 400, 200), Box("d", 400, 0), Box("e", 800, 0)],
            [Link("a", "c"), Link("b", "d"), Link("c", "e"), Link("d", "e")]);

    // 枝分かれ・合流（a〜e），輪（f〜h），2 個の鎖（i，j），線の無い箱（k，l）の 12 個
    private static Plan Mixed() =>
        PlanOf(
            [
                Box("a", 900, 700), Box("b", 120, 30), Box("c", 130, 900), Box("d", 0, 0), Box("e", 45, 610),
                Box("f", 700, 100), Box("g", 300, 320), Box("h", 310, 40), Box("i", 60, 1200), Box("j", 61, 1100),
                Box("k", 2000, 5), Box("l", 1500, 5),
            ],
            [
                Link("a", "b"), Link("a", "c"), Link("b", "d"), Link("c", "d"), Link("d", "e"),
                Link("f", "g"), Link("g", "h"), Link("h", "f"), Link("i", "j"),
            ]);

    // 名前から，見本の計画と，その「戻る線」
    private static (Plan Plan, (string From, string To)[] Back) Sample(string name) => name switch
    {
        "chain" => (Chain(), []),
        "merge" => (Merge(), []),
        "cycle" => (Cycle(), [("n1", "n2")]),
        "shiftRight" => (ShiftRight(), []),
        "loose" => (Loose(), []),
        "twoGroups" => (TwoGroups(), []),
        "crossed" => (Crossed(), []),
        "mixed" => (Mixed(), [("f", "g")]),
        _ => throw new ArgumentException($"知らない見本です: {name}", nameof(name)),
    };

    // 左から右・重ならない・刻みの上・2 回目は何も変わらない
    private static void AssertGoodLayout(Plan plan, (string From, string To)[] back)
    {
        var places = Arrange(plan);
        Assert.Equal(plan.Nodes.Select(node => node.Id).Order(), places.Keys.Order());

        foreach (var link in plan.Links)
        {
            var (from, to) = (link.From.NodeId, link.To.NodeId);
            if (!back.Contains((from, to)))
            {
                Assert.True(places[from].X < places[to].X, $"{from} が {to} より左にありません．");
            }
        }

        var all = places.ToList();
        for (var i = 0; i < all.Count; i++)
        {
            for (var k = i + 1; k < all.Count; k++)
            {
                var (one, other) = (all[i].Value, all[k].Value);
                Assert.False(Math.Abs(one.X - other.X) < 280 && Math.Abs(one.Y - other.Y) < 110,
                    $"{all[i].Key} と {all[k].Key} が重なっています．");
            }
        }

        AssertOnGrid(places);

        var again = Again(plan);
        AssertSamePlaces(places, Arrange(again));
        Assert.Same(again, Again(again));
    }

    private static void AssertOnGrid(IReadOnlyDictionary<string, (double X, double Y)> places) =>
        Assert.All(places.Values, place =>
        {
            Assert.Equal(0, place.X % 20);
            Assert.Equal(0, place.Y % 20);
        });

    private static void AssertSamePlaces(IReadOnlyDictionary<string, (double X, double Y)> expected,
        IReadOnlyDictionary<string, (double X, double Y)> actual) =>
        Assert.Equal(expected.OrderBy(pair => pair.Key, StringComparer.Ordinal),
            actual.OrderBy(pair => pair.Key, StringComparer.Ordinal));
}
