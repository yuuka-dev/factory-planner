namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PortLookupTests
{
    private static readonly Dataset Data = TestData.MakeDataset(
        TestData.MakeBuilding("Smelter", 6, TestData.MakeRecipe("Smelt", 300, "Ore:12, Fuel:3", "Melt:9, Dross:3, Fume:6")),
        TestData.MakeBuilding("Bench", 4, TestData.MakeRecipe("Slow", 700, "Plate:5", "Part:3")),
        TestData.MakeBuilding("Turbine", 1, TestData.MakeRecipe("Spin", 100, "Steam:4", "Torque:500!")),
        TestData.MakeBuilding("Mixer", 2, TestData.MakeRecipe("Mix", 240, "Water:10", "Gel:6, Lump:?")),
        TestData.MakeBuilding("Vent", 0, TestData.MakeRecipe("VentFume", 200, "Fume:15", "Haze:5", disposal: true)),
        TestData.MakeBuilding("Twice", 1, TestData.MakeRecipe("Dup", 600, "A:1, B:5, A:2", "C:3")),
        TestData.MakeBuilding("Split", 1, TestData.MakeRecipe("Twin", 300, "", "E:2, F:7, E:3")),
        TestData.MakeBuilding("Murky", 1, TestData.MakeRecipe("Half", 600, "G:2, G:?", "H:?, H:1")),
        TestData.MakeBuilding("Sink", 1, TestData.MakeRecipe("Blur", 600, "Gel:?", "")));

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

    // 出口の側の同じ製品も 1 つの口にまとめ，1 台あたりの量と箱の量の両方を足す
    [Fact]
    public void Describe_RecipeWithDuplicateOutput_SumsQuantityAndPerMachine()
    {
        var ports = PortLookup.Describe(Machine("Split", "Twin", 3), Data);
        Assert.Equal(["E", "F"], ports.Outputs.Select(p => p.ProductId));
        Assert.Equal(new PortInfo("E", PortDirection.Output, R(30), R(10), false), ports.Outputs[0]);      // (2 + 3) × 600 ÷ 300 = 10．3 台で 30
    }

    // 入口の側の同じ製品も，1 台あたりの量を足す
    [Fact]
    public void Describe_RecipeWithDuplicateInput_SumsPerMachine()
    {
        var ports = PortLookup.Describe(Machine("Twice", "Dup", 2), Data);
        Assert.Equal(new PortInfo("A", PortDirection.Input, R(6), R(3), false), ports.Inputs[0]);
    }

    // まとめる行の片方の量が決まっていなければ，まとめた口の量も 1 台あたりの量も，決まっていない（行の順は問わない）
    [Fact]
    public void Describe_DuplicateRowWithUnknownQuantity_IsUnknown()
    {
        var ports = PortLookup.Describe(Machine("Murky", "Half", 2), Data);
        Assert.Equal(new PortInfo("G", PortDirection.Input, null, null, false), Assert.Single(ports.Inputs));
        Assert.Equal(new PortInfo("H", PortDirection.Output, null, null, false), Assert.Single(ports.Outputs));
    }

    // RecipePorts は，向きで，レシピの入口の側か出口の側の口を返す（捨てる印は入口にだけ付く）
    [Fact]
    public void RecipePorts_ChoosesTheSideByDirection()
    {
        var recipe = Data.FindBuilding("Vent")!.FindRecipe("VentFume")!;
        Assert.Equal(new PortInfo("Fume", PortDirection.Input, R(45), R(45), true), Assert.Single(PortLookup.RecipePorts(recipe, PortDirection.Input, 1)));
        Assert.Equal(new PortInfo("Haze", PortDirection.Output, R(15), R(15), false), Assert.Single(PortLookup.RecipePorts(recipe, PortDirection.Output, 1)));
    }

    // 台数は Quantity にだけ掛かり，PerMachine は変わらない．同じレシピ・同じ台数の Describe と同じ口になる
    [Fact]
    public void RecipePorts_CountScalesOnlyQuantity_AndMatchesDescribe()
    {
        var recipe = Data.FindBuilding("Smelter")!.FindRecipe("Smelt")!;
        var three = PortLookup.RecipePorts(recipe, PortDirection.Input, 3);
        Assert.Equal(new PortInfo("Ore", PortDirection.Input, R(24), R(24), false), PortLookup.RecipePorts(recipe, PortDirection.Input, 1)[0]);
        Assert.Equal(new PortInfo("Ore", PortDirection.Input, R(72), R(24), false), three[0]);

        var described = PortLookup.Describe(Machine("Smelter", "Smelt", 3), Data);
        Assert.Equal(described.Inputs, three);
        Assert.Equal(described.Outputs, PortLookup.RecipePorts(recipe, PortDirection.Output, 3));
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

    // 入口の側の箱だけが計画に無いときは，箱が無い
    [Fact]
    public void CheckLink_MissingInletNode_IsNodeNotFound()
    {
        var plan = new Plan(ImmutableList.Create<PlanNode>(Machine("Smelter", "Smelt", 1, "s")), ImmutableList<PlanLink>.Empty);
        Assert.Equal(LinkCheck.NodeNotFound, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("zz", "Fume")));
    }

    // 入口の側の箱だけがデータに無い（建物かレシピが無い）ときは，その口が無い
    [Fact]
    public void CheckLink_InletNodeMissingInDataset_IsNoSuchPort()
    {
        var plan = new Plan(ImmutableList.Create<PlanNode>(
            Machine("Smelter", "Smelt", 1, "s"), Machine("Nope", "Nope", 1, "gone"), Machine("Vent", "Nope", 1, "old")),
            ImmutableList<PlanLink>.Empty);

        Assert.Equal(LinkCheck.NoSuchPort, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("gone", "Fume")));
        Assert.Equal(LinkCheck.NoSuchPort, PortLookup.CheckLink(plan, Data, Port("s", "Fume"), Port("old", "Fume")));
    }

    // 入口の量だけが決まっていないときも，つなげない
    [Fact]
    public void CheckLink_UnknownInletQuantity_IsUnknownQuantity()
    {
        var plan = new Plan(ImmutableList.Create<PlanNode>(Machine("Mixer", "Mix", 1, "x"), Machine("Sink", "Blur", 1, "k")),
            ImmutableList<PlanLink>.Empty);
        Assert.Equal(LinkCheck.UnknownQuantity, PortLookup.CheckLink(plan, Data, Port("x", "Gel"), Port("k", "Gel")));
    }
}
