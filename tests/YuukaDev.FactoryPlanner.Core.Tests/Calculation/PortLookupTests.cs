namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PortLookupTests
{
    private static readonly Dataset Data = TestData.MakeDataset(
        TestData.MakeBuilding("Smelter", 6, TestData.MakeRecipe("Smelt", 300, "Ore:12, Fuel:3", "Melt:9, Dross:3, Fume:6")),
        TestData.MakeBuilding("Bench", 4, TestData.MakeRecipe("Slow", 700, "Plate:5", "Part:3")),
        TestData.MakeBuilding("Turbine", 1, TestData.MakeRecipe("Spin", 100, "Steam:4", "Torque:500!")),
        TestData.MakeBuilding("Mixer", 2, TestData.MakeRecipe("Mix", 240, "Water:10", "Gel:6, Lump:?")),
        TestData.MakeBuilding("Vent", 0, TestData.MakeRecipe("VentFume", 200, "Fume:15", "Haze:5", disposal: true)),
        TestData.MakeBuilding("Twice", 1, TestData.MakeRecipe("Dup", 600, "A:1, B:5, A:2", "C:3")));

    private static Rational R(long n, long d = 1) => new(n, d);
    private static MachineNode Machine(string building, string recipe, int count = 1, string id = "n1") => new(id, building, recipe, count, 0, 0);
    private static PortRef Port(string node, string product) => new(node, product);

    // 1 台あたり = 量 × 600 ÷ 所要ティック．箱の量 = 1 台あたり × 台数．口はレシピの順
    [Fact]
    public void Describe_Machine_MultipliesByMonthAndCount()
    {
        var ports = PortLookup.Describe(Machine("Smelter", "Smelt", 2), Data);
        Assert.Equal(NodeStatus.Ok, ports.Status);
        Assert.Equal(["Ore", "Fuel"], ports.Inputs.Select(p => p.ProductId));
        Assert.Equal(["Melt", "Dross", "Fume"], ports.Outputs.Select(p => p.ProductId));
        Assert.Equal(new PortInfo("Ore", PortDirection.Input, R(48), R(24), false), ports.Inputs[0]);
        Assert.Equal(new PortInfo("Fuel", PortDirection.Input, R(12), R(6), false), ports.Inputs[1]);
        Assert.Equal(new PortInfo("Melt", PortDirection.Output, R(36), R(18), false), ports.Outputs[0]);
        Assert.Equal(R(24), ports.Find(PortDirection.Output, "Fume")!.Quantity);
        Assert.Null(ports.Find(PortDirection.Input, "Melt"));
    }

    // 割り切れない量も，正確に持つ
    [Fact]
    public void Describe_NonDivisibleDuration_IsExact()
    {
        var ports = PortLookup.Describe(Machine("Bench", "Slow"), Data);
        Assert.Equal(R(30, 7), ports.Inputs[0].Quantity);
        Assert.Equal(R(18, 7), ports.Outputs[0].Quantity);
    }

    // isRate の量は，所要時間で割らずに，そのまま台数を掛ける
    [Fact]
    public void Describe_RateItem_IsNotNormalized()
    {
        var ports = PortLookup.Describe(Machine("Turbine", "Spin", 3), Data);
        Assert.Equal(R(72), ports.Inputs[0].Quantity);            // 4 × 6 × 3
        Assert.Equal(R(1500), ports.Outputs[0].Quantity);         // 500 × 3
        Assert.Equal(R(500), ports.Outputs[0].PerMachine);
    }

    // 量が決まっていない出口
    [Fact]
    public void Describe_UnknownQuantity_IsNull()
    {
        var lump = PortLookup.Describe(Machine("Mixer", "Mix", 2), Data).Find(PortDirection.Output, "Lump")!;
        Assert.Null(lump.Quantity);
        Assert.Null(lump.PerMachine);
    }

    // 捨てるレシピでは，入口だけに印が付く
    [Fact]
    public void Describe_DisposalRecipe_MarksInputsOnly()
    {
        var ports = PortLookup.Describe(Machine("Vent", "VentFume"), Data);
        Assert.True(ports.Inputs[0].IsDisposal);
        Assert.False(ports.Outputs[0].IsDisposal);
        Assert.Equal(R(45), ports.Inputs[0].Quantity);
        Assert.Equal(R(15), ports.Outputs[0].Quantity);
    }

    // データに無い建物・レシピの箱，知らない kind の箱には，口が無い
    [Fact]
    public void Describe_MissingOrUnknown_HasNoPorts()
    {
        var noBuilding = PortLookup.Describe(Machine("Nope", "Smelt"), Data);
        var noRecipe = PortLookup.Describe(Machine("Smelter", "Nope"), Data);
        var unknown = PortLookup.Describe(new UnknownNode("g", "group", "{}", 0, 0), Data);
        Assert.Equal(NodeStatus.MissingInDataset, noBuilding.Status);
        Assert.Equal(NodeStatus.MissingInDataset, noRecipe.Status);
        Assert.Equal(NodeStatus.UnknownKind, unknown.Status);
        Assert.Empty(noBuilding.Inputs);
        Assert.Empty(noRecipe.Outputs);
        Assert.Empty(unknown.Inputs);
    }

    // 手入力の箱は，入れた量そのまま
    [Fact]
    public void Describe_ManualNode_UsesRowsAsIs()
    {
        var node = new ManualNode("m", "鉱山", ImmutableList.Create(new ManualItem("Part", 2.5m)), ImmutableList.Create(new ManualItem("Ore", 60m)), 0, 0);
        var ports = PortLookup.Describe(node, Data);
        Assert.Equal(NodeStatus.Ok, ports.Status);
        Assert.Equal(new PortInfo("Part", PortDirection.Input, R(5, 2), null, false), Assert.Single(ports.Inputs));
        Assert.Equal(new PortInfo("Ore", PortDirection.Output, R(60), null, false), Assert.Single(ports.Outputs));
    }

    // 手入力の箱に同じ製品の行が 2 つあれば，足して 1 つの口にする
    [Fact]
    public void Describe_ManualNodeWithDuplicateRows_MergesThem()
    {
        var node = new ManualNode("m", "", ImmutableList<ManualItem>.Empty,
            ImmutableList.Create(new ManualItem("Ore", 10m), new ManualItem("Fuel", 1m), new ManualItem("Ore", 2.5m)), 0, 0);
        var ports = PortLookup.Describe(node, Data);
        Assert.Equal(["Ore", "Fuel"], ports.Outputs.Select(p => p.ProductId));
        Assert.Equal(R(25, 2), ports.Outputs[0].Quantity);
    }

    // レシピの同じ側に同じ製品が 2 回出てきても，1 つの口にまとめる
    [Fact]
    public void Describe_RecipeWithDuplicateProduct_MergesThem()
    {
        var ports = PortLookup.Describe(Machine("Twice", "Dup"), Data);
        Assert.Equal(["A", "B"], ports.Inputs.Select(p => p.ProductId));
        Assert.Equal(R(3), ports.Inputs[0].Quantity);
    }

    // つなげるかの判定
    [Fact]
    public void CheckLink_ReportsTheFirstProblem()
    {
        var plan = new Plan(ImmutableList.Create<PlanNode>(
            Machine("Smelter", "Smelt", 1, "s"), Machine("Vent", "VentFume", 1, "v"), Machine("Mixer", "Mix", 1, "x"),
            Machine("Nope", "Nope", 1, "gone"),
            new ManualNode("m", "", ImmutableList.Create(new ManualItem("Lump", 1m), new ManualItem("Fume", 1m)), ImmutableList<ManualItem>.Empty, 0, 0)),
            ImmutableList.Create(new PlanLink(Port("s", "Fume"), Port("v", "Fume"))));

        Assert.Equal(LinkCheck.Ok, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("m", "Fume")));
        Assert.Equal(LinkCheck.NodeNotFound, PortLookup.CheckLink(plan, Data, Port("zz", "Fume"), Port("v", "Fume")));
        Assert.Equal(LinkCheck.SameNode, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("s", "Fume")));
        Assert.Equal(LinkCheck.DifferentProduct, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("v", "Haze")));
        Assert.Equal(LinkCheck.NoSuchPort, PortLookup.CheckLink(plan, Data, Port("s", "Ore"), Port("m", "Ore")));        // Ore は s の入口で，出口ではない
        Assert.Equal(LinkCheck.NoSuchPort, PortLookup.CheckLink(plan, Data, Port("s", "Melt"), Port("v", "Melt")));      // v に Melt の入口は無い
        Assert.Equal(LinkCheck.NoSuchPort, PortLookup.CheckLink(plan, Data, Port("gone", "Fume"), Port("v", "Fume")));   // データに無い箱
        Assert.Equal(LinkCheck.UnknownQuantity, PortLookup.CheckLink(plan, Data, Port("x", "Lump"), Port("m", "Lump")));
        Assert.Equal(LinkCheck.AlreadyLinked, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("v", "Fume")));
    }
}
