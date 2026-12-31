using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanEditsTests
{
    private static PortRef Port(string node, string product) => new(node, product);

    // 箱 n1（機械）→ n2（機械）→ n3（機械）を，製品 P と Q でつないだ計画
    private static Plan Chain()
    {
        var plan = Plan.Empty;
        (plan, _) = PlanEdits.AddMachineNode(plan, "B1", "R1", 1, 0, 0);
        (plan, _) = PlanEdits.AddMachineNode(plan, "B2", "R2", 2, 100, 0);
        (plan, _) = PlanEdits.AddMachineNode(plan, "B3", "R3", 3, 200, 0);
        plan = PlanEdits.AddLink(plan, Port("n1", "P"), Port("n2", "P"));
        plan = PlanEdits.AddLink(plan, Port("n2", "Q"), Port("n3", "Q"));
        return plan;
    }

    // 新しい ID は「n + いまの最大の数字 + 1」
    [Fact]
    public void NewNodeId_IsOneAboveTheLargestNumber()
    {
        Assert.Equal("n1", PlanEdits.NewNodeId(Plan.Empty));
        var plan = new Plan(ImmutableList.Create<PlanNode>(
            new MachineNode("n1", "B", "R", 1, 0, 0), new MachineNode("n7", "B", "R", 1, 0, 0),
            new MachineNode("x3", "B", "R", 1, 0, 0), new MachineNode("n12a", "B", "R", 1, 0, 0)), ImmutableList<PlanLink>.Empty);
        Assert.Equal("n8", PlanEdits.NewNodeId(plan));
    }

    // 先の箱が無い線が指す ID は，新しい箱に使わない
    [Fact]
    public void NewNodeId_SkipsIdsReferencedByDanglingLinks()
    {
        var dangling = new PlanLink(Port("n7", "P"), Port("n1", "P"));
        var plan = new Plan(ImmutableList.Create<PlanNode>(new MachineNode("n1", "B", "R", 1, 0, 0)), ImmutableList.Create(dangling));
        Assert.Equal("n8", PlanEdits.NewNodeId(plan));

        var (_, machineId) = PlanEdits.AddMachineNode(plan, "B", "R", 1, 0, 0);
        Assert.Equal("n8", machineId);

        var (added, producerId) = PlanEdits.AddProducerFor(plan, Port("n1", "P"), "B0", "R0", 1, 0, 0);
        Assert.Equal("n8", producerId);
        Assert.Contains(new PlanLink(Port("n8", "P"), Port("n1", "P")), added.Links);
        Assert.Contains(dangling, added.Links);
        Assert.Equal(2, added.Links.Count);
    }

    // 先の箱が無い線の，入口の側だけが指す ID も，新しい箱に使わない
    [Fact]
    public void NewNodeId_SkipsIdsReferencedOnlyByTheInputEnd()
    {
        var dangling = new PlanLink(Port("n1", "P"), Port("n7", "P"));
        var plan = new Plan(ImmutableList.Create<PlanNode>(new MachineNode("n1", "B", "R", 1, 0, 0)), ImmutableList.Create(dangling));
        Assert.Equal("n8", PlanEdits.NewNodeId(plan));
    }

    // 機械の箱を足す．元の計画は変わらない
    [Fact]
    public void AddMachineNode_AddsNodeAndLeavesOriginalUntouched()
    {
        var (plan, id) = PlanEdits.AddMachineNode(Plan.Empty, "B1", "R1", 2, 10, 20);
        Assert.Equal("n1", id);
        Assert.Equal(new MachineNode("n1", "B1", "R1", 2, 10, 20), Assert.Single(plan.Nodes));
        Assert.Empty(Plan.Empty.Nodes);
    }

    // 台数は 1 以上
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddMachineNode_CountBelowOne_Throws(int count) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanEdits.AddMachineNode(Plan.Empty, "B", "R", count, 0, 0));

    // 手入力の箱を足す．負の量は入れられない
    [Fact]
    public void AddManualNode_AddsRows()
    {
        var (plan, id) = PlanEdits.AddManualNode(Plan.Empty, "鉱山", [], [new ManualItem("Ore", 60m)], 1, 2);
        var node = Assert.IsType<ManualNode>(plan.FindNode(id));
        Assert.Equal("鉱山", node.Title);
        Assert.Empty(node.Inputs);
        Assert.Equal(new ManualItem("Ore", 60m), Assert.Single(node.Outputs));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanEdits.AddManualNode(Plan.Empty, "x", [new ManualItem("Ore", -1m)], [], 0, 0));
    }

    // 線を足せる条件
    [Fact]
    public void CanAddLink_ChecksStructure()
    {
        var plan = Chain();
        Assert.True(PlanEdits.CanAddLink(plan, Port("n1", "X"), Port("n3", "X")));
        Assert.False(PlanEdits.CanAddLink(plan, Port("n1", "P"), Port("n2", "P")));      // 同じ線がもうある
        Assert.False(PlanEdits.CanAddLink(plan, Port("n1", "X"), Port("n3", "Y")));      // 製品が違う
        Assert.False(PlanEdits.CanAddLink(plan, Port("n1", "X"), Port("n1", "X")));      // 同じ箱
        Assert.False(PlanEdits.CanAddLink(plan, Port("n9", "X"), Port("n3", "X")));      // 箱が無い
        Assert.False(PlanEdits.CanAddLink(plan, Port("n1", "X"), Port("n9", "X")));
        Assert.Throws<ArgumentException>(() => PlanEdits.AddLink(plan, Port("n1", "P"), Port("n2", "P")));
    }

    // ID の大文字と小文字は区別する（箱の ID も，製品の ID も）
    [Fact]
    public void CanAddLink_IsCaseSensitive()
    {
        var plan = Chain();
        Assert.False(PlanEdits.CanAddLink(plan, Port("n1", "x"), Port("n3", "X")));      // 製品が違う
        Assert.False(PlanEdits.CanAddLink(plan, Port("N1", "X"), Port("n3", "X")));      // 箱が無い
        Assert.False(PlanEdits.CanAddLink(plan, Port("n1", "X"), Port("N3", "X")));
        Assert.True(PlanEdits.CanAddLink(plan, Port("n1", "p"), Port("n2", "p")));       // n1:P → n2:P とは別の線
    }

    // 箱を消すと，つながっていた線も消える．ほかは残る
    [Fact]
    public void RemoveNodes_AlsoRemovesAttachedLinks()
    {
        var plan = PlanEdits.RemoveNodes(Chain(), ["n2", "no-such"]);
        Assert.Equal(["n1", "n3"], plan.Nodes.Select(n => n.Id));
        Assert.Empty(plan.Links);

        var plan2 = PlanEdits.RemoveNodes(Chain(), ["n3"]);
        Assert.Equal(new PlanLink(Port("n1", "P"), Port("n2", "P")), Assert.Single(plan2.Links));
    }

    // 消す ID に計画に無いものが混ざっていても，その ID を指す線は残る
    [Fact]
    public void RemoveNodes_UnknownId_KeepsLinksPointingToIt()
    {
        var chain = Chain();
        var dangling = new PlanLink(Port("n1", "P"), Port("gone", "P"));
        var plan = chain with { Links = chain.Links.Add(dangling) };

        var removed = PlanEdits.RemoveNodes(plan, ["n3", "gone"]);

        Assert.Equal([new PlanLink(Port("n1", "P"), Port("n2", "P")), dangling], removed.Links);
    }

    // いまと同じ位置へ動かしても，何も変わらない（同じインスタンスを返す）
    [Fact]
    public void MoveNodes_ToTheSamePosition_ReturnsTheSameInstance()
    {
        var plan = Chain();
        Assert.Same(plan, PlanEdits.MoveNodes(plan, new Dictionary<string, (double, double)> { ["n2"] = (100, 0) }));
    }

    // 手入力の箱を同じ中身に書き換えても（行のリストが別のインスタンスでも），同じインスタンスを返す
    [Fact]
    public void UpdateManualNode_WithTheSameContent_ReturnsTheSameInstance()
    {
        var (plan, m) = PlanEdits.AddManualNode(Chain(), "外", [new ManualItem("Q", 5m)], [new ManualItem("P", 10m)], 0, 0);
        Assert.Same(plan, PlanEdits.UpdateManualNode(plan, m, "外", [new ManualItem("Q", 5m)], [new ManualItem("P", 10m)]));
    }

    // 手入力の箱の書き換えでも，手入力の箱で入れるときも，負の量は断る
    [Fact]
    public void UpdateManualNodeAndAddManualSourceFor_NegativeQuantity_Throw()
    {
        var (plan, m) = PlanEdits.AddManualNode(Chain(), "外", [], [], 0, 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanEdits.UpdateManualNode(plan, m, "外", [new ManualItem("Q", -1m)], []));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanEdits.UpdateManualNode(plan, m, "外", [], [new ManualItem("P", -1m)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanEdits.AddManualSourceFor(plan, Port("n1", "A"), "外から", -1m, 0, 0));
    }

    // 何も変わらないときは，同じインスタンスを返す
    [Fact]
    public void Edits_ThatChangeNothing_ReturnTheSameInstance()
    {
        var plan = Chain();
        Assert.Same(plan, PlanEdits.RemoveNodes(plan, ["no-such"]));
        Assert.Same(plan, PlanEdits.MoveNodes(plan, new Dictionary<string, (double, double)> { ["no-such"] = (1, 1) }));
        Assert.Same(plan, PlanEdits.RemoveLinks(plan, [new PlanLink(Port("n1", "Z"), Port("n2", "Z"))]));
        Assert.Same(plan, PlanEdits.SetCount(plan, "n2", 2));
    }

    // 動かすと，位置だけが変わる
    [Fact]
    public void MoveNodes_ChangesOnlyPositions()
    {
        var plan = PlanEdits.MoveNodes(Chain(), new Dictionary<string, (double, double)> { ["n1"] = (5, 6), ["n3"] = (7, 8) });
        Assert.Equal(new MachineNode("n1", "B1", "R1", 1, 5, 6), plan.FindNode("n1"));
        Assert.Equal(new MachineNode("n2", "B2", "R2", 2, 100, 0), plan.FindNode("n2"));
        Assert.Equal(new MachineNode("n3", "B3", "R3", 3, 7, 8), plan.FindNode("n3"));
        Assert.Equal(2, plan.Links.Count);
    }

    // 台数を変える
    [Fact]
    public void SetCount_ChangesCount()
    {
        var plan = PlanEdits.SetCount(Chain(), "n2", 5);
        Assert.Equal(5, Assert.IsType<MachineNode>(plan.FindNode("n2")).Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanEdits.SetCount(plan, "n2", 0));
        Assert.Throws<ArgumentException>(() => PlanEdits.SetCount(plan, "no-such", 2));
        var (withManual, manualId) = PlanEdits.AddManualNode(plan, "m", [], [], 0, 0);
        Assert.Throws<ArgumentException>(() => PlanEdits.SetCount(withManual, manualId, 2));
    }

    // 手入力の箱を書き換えると，無くなった口の線も消える．残った口の線は残る
    [Fact]
    public void UpdateManualNode_RemovesLinksOfRemovedRows()
    {
        var plan = Chain();
        (plan, var m) = PlanEdits.AddManualNode(plan, "外", [new ManualItem("Q", 5m)], [new ManualItem("P", 10m), new ManualItem("X", 3m)], 0, 0);
        plan = PlanEdits.AddLink(plan, Port(m, "P"), Port("n2", "P"));
        plan = PlanEdits.AddLink(plan, Port(m, "X"), Port("n3", "X"));
        plan = PlanEdits.AddLink(plan, Port("n2", "Q"), Port(m, "Q"));

        var updated = PlanEdits.UpdateManualNode(plan, m, "外 2", [new ManualItem("Q", 6m)], [new ManualItem("P", 12m)]);

        var node = Assert.IsType<ManualNode>(updated.FindNode(m));
        Assert.Equal("外 2", node.Title);
        Assert.Equal(12m, Assert.Single(node.Outputs).PerMonth);
        Assert.Contains(new PlanLink(Port(m, "P"), Port("n2", "P")), updated.Links);
        Assert.Contains(new PlanLink(Port("n2", "Q"), Port(m, "Q")), updated.Links);
        Assert.DoesNotContain(new PlanLink(Port(m, "X"), Port("n3", "X")), updated.Links);
        Assert.Throws<ArgumentException>(() => PlanEdits.UpdateManualNode(plan, "n1", "x", [], []));
    }

    // 線を消す
    [Fact]
    public void RemoveLinks_RemovesOnlyTheGivenLinks()
    {
        var plan = PlanEdits.RemoveLinks(Chain(), [new PlanLink(Port("n1", "P"), Port("n2", "P"))]);
        Assert.Equal(new PlanLink(Port("n2", "Q"), Port("n3", "Q")), Assert.Single(plan.Links));
        Assert.Equal(3, plan.Nodes.Count);
    }

    // 候補から足す: 箱と線が，1 つの計画でいっぺんに足される
    [Fact]
    public void AddProducerFor_AddsNodeAndLinkTogether()
    {
        var (plan, id) = PlanEdits.AddProducerFor(Chain(), Port("n1", "A"), "B0", "R0", 4, -100, 0);
        Assert.Equal("n4", id);
        Assert.Equal(new MachineNode("n4", "B0", "R0", 4, -100, 0), plan.FindNode("n4"));
        Assert.Contains(new PlanLink(Port("n4", "A"), Port("n1", "A")), plan.Links);
        Assert.Equal(3, plan.Links.Count);
        Assert.Throws<ArgumentException>(() => PlanEdits.AddProducerFor(Chain(), Port("no-such", "A"), "B0", "R0", 1, 0, 0));
    }

    // 候補から足す（使う側）: 箱と，出口からその箱の入口への線が足される
    [Fact]
    public void AddConsumerFor_AddsNodeAndLinkTogether()
    {
        var (plan, id) = PlanEdits.AddConsumerFor(Chain(), Port("n3", "Z"), "B9", "R9", 1, 300, 0);
        Assert.Contains(new PlanLink(Port("n3", "Z"), Port(id, "Z")), plan.Links);
        Assert.IsType<MachineNode>(plan.FindNode(id));
    }

    // 手入力の箱で入れる: 出口の行を 1 つ持つ箱と，入口への線が足される
    [Fact]
    public void AddManualSourceFor_AddsManualNodeWithOneOutputAndLink()
    {
        var (plan, id) = PlanEdits.AddManualSourceFor(Chain(), Port("n1", "A"), "外から", 12.5m, -100, 0);
        var node = Assert.IsType<ManualNode>(plan.FindNode(id));
        Assert.Equal("外から", node.Title);
        Assert.Empty(node.Inputs);
        Assert.Equal(new ManualItem("A", 12.5m), Assert.Single(node.Outputs));
        Assert.Contains(new PlanLink(Port(id, "A"), Port("n1", "A")), plan.Links);
    }

    private static SettlementInput Town(long population) => SettlementInput.Empty with
    {
        Population = population,
        FoodProductIds = SettlementInput.Empty.FoodProductIds.Add("Grain"),
    };

    // 集落の入力を変える．箱と線は変わらず，元の計画もそのまま
    [Fact]
    public void SetSettlement_ReplacesInputOnly()
    {
        var plan = Chain();

        var changed = PlanEdits.SetSettlement(plan, Town(100));

        Assert.Equal(Town(100), changed.Settlement);
        Assert.Same(plan.Nodes, changed.Nodes);
        Assert.Same(plan.Links, changed.Links);
        Assert.Equal(SettlementInput.Empty, plan.Settlement);
    }

    // 同じ内容なら，同じ計画を返す（元に戻すの履歴を増やさない）
    [Fact]
    public void SetSettlement_SameContent_ReturnsSameInstance()
    {
        var plan = PlanEdits.SetSettlement(Chain(), Town(100));

        Assert.Same(plan, PlanEdits.SetSettlement(plan, Town(100)));
        Assert.Same(Plan.Empty, PlanEdits.SetSettlement(Plan.Empty, SettlementInput.Empty));
    }

    // 集落の入力も，元に戻す・やり直し・未保存の印に乗る
    [Fact]
    public void SetSettlement_CanBeUndoneThroughHistory()
    {
        var history = new History<Plan>(Plan.Empty);

        history.Apply(PlanEdits.SetSettlement(history.Current, Town(100)));
        Assert.True(history.IsDirty);

        Assert.True(history.Undo());
        Assert.Equal(SettlementInput.Empty, history.Current.Settlement);
        Assert.False(history.IsDirty);

        Assert.True(history.Redo());
        Assert.Equal(Town(100), history.Current.Settlement);
    }

    // ほかの編集で，集落の入力は消えない
    [Fact]
    public void OtherEdits_KeepSettlement()
    {
        var plan = PlanEdits.SetSettlement(Chain(), Town(100));
        var (withManual, id) = PlanEdits.AddManualNode(plan, "T", [new ManualItem("P", 1)], [], 0, 0);

        Assert.Equal(Town(100), PlanEdits.RemoveNodes(plan, ["n1"]).Settlement);
        Assert.Equal(Town(100), PlanEdits.UpdateManualNode(withManual, id, "U", [], []).Settlement);
        Assert.Equal(Town(100), PlanEdits.SetCount(plan, "n1", 5).Settlement);
        Assert.Equal(Town(100), PlanEdits.MoveNodes(plan, new Dictionary<string, (double, double)> { ["n1"] = (1, 2) }).Settlement);
        Assert.Equal(Town(100), PlanEdits.RemoveLinks(plan, plan.Links).Settlement);
    }

    private static ChainInput Line(int amount) =>
        ChainInput.Empty with { Targets = [new ChainTarget("Cap", amount)] };

    // 自動で組む入力を変える．箱と線と集落の入力は変わらず，元の計画もそのまま
    [Fact]
    public void SetChain_ReplacesInputOnly()
    {
        var plan = PlanEdits.SetSettlement(Chain(), Town(100));

        var changed = PlanEdits.SetChain(plan, Line(5));

        Assert.Equal(Line(5), changed.Chain);
        Assert.Same(plan.Nodes, changed.Nodes);
        Assert.Same(plan.Links, changed.Links);
        Assert.Equal(Town(100), changed.Settlement);
        Assert.Equal(ChainInput.Empty, plan.Chain);
        Assert.Equal(Line(5), PlanEdits.SetSettlement(changed, Town(200)).Chain);
    }

    // 同じ内容なら，同じ計画を返す．変えたら，元に戻すの対象になる
    [Fact]
    public void SetChain_SameContent_ReturnsSameInstance_AndCanBeUndone()
    {
        var plan = PlanEdits.SetChain(Chain(), Line(5));
        Assert.Same(plan, PlanEdits.SetChain(plan, Line(5)));
        Assert.Same(Plan.Empty, PlanEdits.SetChain(Plan.Empty, ChainInput.Empty));

        var history = new History<Plan>(Plan.Empty);
        history.Apply(PlanEdits.SetChain(history.Current, Line(5)));
        Assert.True(history.IsDirty);
        Assert.True(history.Undo());
        Assert.Equal(ChainInput.Empty, history.Current.Chain);
        Assert.True(history.Redo());
        Assert.Equal(Line(5), history.Current.Chain);
    }

    // ほかの編集で，自動で組む入力は消えない
    [Fact]
    public void OtherEdits_KeepChain()
    {
        var plan = PlanEdits.SetChain(Chain(), Line(5));
        var (withManual, id) = PlanEdits.AddManualNode(plan, "T", [new ManualItem("P", 1)], [], 0, 0);

        Assert.Equal(Line(5), PlanEdits.RemoveNodes(plan, ["n1"]).Chain);
        Assert.Equal(Line(5), PlanEdits.UpdateManualNode(withManual, id, "U", [], []).Chain);
        Assert.Equal(Line(5), PlanEdits.SetCount(plan, "n1", 5).Chain);
        Assert.Equal(Line(5), PlanEdits.MoveNodes(plan, new Dictionary<string, (double, double)> { ["n1"] = (1, 2) }).Chain);
        Assert.Equal(Line(5), PlanEdits.RemoveLinks(plan, plan.Links).Chain);
        Assert.Equal(Line(5), withManual.Chain);
    }
}
