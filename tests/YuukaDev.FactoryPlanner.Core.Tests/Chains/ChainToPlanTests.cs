using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.Core.Tests.Chains;

public class ChainToPlanTests
{
    private static readonly Dataset Data = TestData.MakeDataset(
        Machine("Press", "Sheet:20", "Cap:10", electricityKw: 100),
        Machine("Roller", "Ore:30", "Sheet:15"),
        Machine("Reactor", "Acid:20", "Resin:10, Water:5"),
        Machine("Acidifier", "Water:10, Salt:4", "Acid:10"),
        Machine("Pump", "", "Water:10"),
        Machine("Refinery", "Crude:10", "Fuel:10, Sludge:4"),
        Machine("Burner", "Sludge:8", "Heat:1"),
        Machine("Plant", "Coal:10", "", generatedKw: 1000),
        Machine("Vat", "Yeast:2", "Yeast:5"));

    private static Building Machine(string id, string inputs, string outputs, int electricityKw = 0, int generatedKw = 0) =>
        TestData.MakeBuilding(id, 0,
            TestData.MakeRecipe(id, 600, inputs, outputs, electricityKw: electricityKw, generatedKw: generatedKw));

    private static ProcessCatalog Catalog => ProcessCatalog.FromDataset(Data, unlockedOnly: true);

    private static ChainResult Solve(string product, int amount, params (string Product, string Building)[] choices) =>
        ChainSolver.Solve(Catalog, new ChainInput([new ChainTarget(product, amount)],
            choices.ToImmutableSortedDictionary(c => c.Product, c => new ProcessKey(c.Building, c.Building), StringComparer.Ordinal)));

    private static PlanLink Link(string from, string to, string product) =>
        new(new PortRef(from, product), new PortRef(to, product));

    // 工程は機械の箱（台数は建てる数）．入力を作る工程から線を引く．深いほど左に置く
    [Fact]
    public void Steps_BecomeMachinesAndLinks()
    {
        var result = Solve("Cap", 25, ("Sheet", "Roller"));

        var plan = ChainToPlan.Append(Plan.Empty, result);

        Assert.Equal(
            [new MachineNode("n1", "Press", "Press", 3, 0, 0), new MachineNode("n2", "Roller", "Roller", 4, -340, 0)],
            plan.Nodes);
        Assert.Equal([Link("n2", "n1", "Sheet")], plan.Links);

        var calculated = PlanCalculator.Calculate(plan, Data);
        Assert.Empty(calculated.Balance.Shortages);
        Assert.Equal(["Ore"], calculated.Balance.External.Select(row => row.ProductId));
    }

    // いまある箱のいちばん下 + 300 から，同じ深さは 220 ずつ下へ．もとの中身は残る
    [Fact]
    public void NewNodes_GoBelowTheExistingOnes()
    {
        var (before, _) = PlanEdits.AddMachineNode(Plan.Empty, "Pump", "Pump", 1, 50, 400);
        (before, _) = PlanEdits.AddMachineNode(before, "Pump", "Pump", 1, 60, -20);
        before = before with { Settlement = SettlementInput.Empty with { Population = 7 } };
        var input = new ChainInput([new ChainTarget("Cap", 10), new ChainTarget("Fuel", 10)], ChainInput.Empty.Choices);
        before = before with { Chain = input };

        var plan = ChainToPlan.Append(before, ChainSolver.Solve(Catalog, input));

        Assert.Equal(before.Nodes, plan.Nodes.Take(2));
        Assert.Equal([(0d, 700d), (0d, 920d)], plan.Nodes.Skip(2).Select(node => (node.X, node.Y)));
        Assert.Equal(["n3", "n4"], plan.Nodes.Skip(2).Select(node => node.Id));
        Assert.Equal(before.Settlement, plan.Settlement);
        Assert.Equal(input, plan.Chain);
    }

    // 副産物が足りていて 0 台の工程は，箱にしない．作る工程の無い入力には線が無い
    [Fact]
    public void ZeroMachines_AreSkipped()
    {
        var result = Solve("Resin", 10, ("Acid", "Acidifier"), ("Water", "Pump"));

        var plan = ChainToPlan.Append(Plan.Empty, result);

        Assert.Equal(["Reactor", "Acidifier", "Pump"], plan.Nodes.Cast<MachineNode>().Select(node => node.BuildingId));
        Assert.Equal([1, 2, 2], plan.Nodes.Cast<MachineNode>().Select(node => node.Count));
        Assert.Equal([Link("n2", "n1", "Acid"), Link("n3", "n2", "Water")], plan.Links);

        var steps = result.Steps.Select(step => step.Process.Key.BuildingId == "Pump"
            ? step with { Machines = Rational.Zero, Built = 0 }
            : step).ToImmutableArray();
        var without = ChainToPlan.Append(Plan.Empty, result with { Steps = steps });
        Assert.Equal(2, without.Nodes.Count);
        Assert.Equal([Link("n2", "n1", "Acid")], without.Links);
    }

    // 「処理する」は，余りの出口から処理の入口へ
    [Fact]
    public void Processing_LinksFromTheSurplus()
    {
        var plan = ChainToPlan.Append(Plan.Empty, Solve("Fuel", 20, ("Sludge", "Burner")));

        Assert.Equal([Link("n1", "n2", "Sludge")], plan.Links);
        Assert.Equal([(0d, 0d), (-340d, 0d)], plan.Nodes.Select(node => (node.X, node.Y)));
    }

    // 自分の出力を自分の入力にする工程に，線は引かない
    [Fact]
    public void NoLinkToItself()
    {
        var plan = ChainToPlan.Append(Plan.Empty, Solve("Yeast", 9));

        Assert.Single(plan.Nodes);
        Assert.Empty(plan.Links);
    }

    // 電力は，箱にも線にもしない
    [Fact]
    public void Electricity_HasNoLink()
    {
        var plan = ChainToPlan.Append(Plan.Empty, Solve("Cap", 10, (ChainProducts.Electricity, "Plant")));

        Assert.Equal(2, plan.Nodes.Count);
        Assert.Empty(plan.Links);
    }

    // 機械のレシピでない工程は，手入力の箱（量は月あたり．割り切れなければ小数 6 桁．電力は入れない）
    [Theory]
    [InlineData(true, "Named Field")]
    [InlineData(false, "Field")]
    public void OtherProcesses_BecomeManualNodes(bool hasTitle, string title)
    {
        var field = new ChainProcess(new ProcessKey("Field", "Reed"),
            [new ChainRate("Water", 3), new ChainRate(ChainProducts.Electricity, 5)],
            [new ChainRate("Reed", 3)], 1, null, true, IsMachineRecipe: false);
        var catalog = Catalog.With([field]);
        var input = new ChainInput([new ChainTarget("Reed", 10)],
            ChainInput.Empty.Choices.Add("Water", new ProcessKey("Pump", "Pump")));

        var plan = ChainToPlan.Append(Plan.Empty, ChainSolver.Solve(catalog, input),
            hasTitle ? id => "Named " + id : null);

        var manual = Assert.IsType<ManualNode>(plan.Nodes[0]);
        Assert.Equal(title, manual.Title);
        Assert.Equal([new ManualItem("Water", 10m)], manual.Inputs);
        Assert.Equal([new ManualItem("Reed", 10m)], manual.Outputs);
        Assert.Equal([Link("n2", "n1", "Water")], plan.Links);

        var third = ChainToPlan.Append(Plan.Empty, ChainSolver.Solve(catalog, input with { Targets = [new ChainTarget("Reed", new Rational(1, 3))] }));
        Assert.Equal(0.333333m, Assert.IsType<ManualNode>(third.Nodes[0]).Outputs[0].PerMonth);
    }

    // 台数にできないほど多い数は，int の上限で止める
    [Fact]
    public void HugeCount_IsClamped()
    {
        var plan = ChainToPlan.Append(Plan.Empty, Solve("Water", int.MaxValue));
        Assert.Equal(214_748_365, Assert.IsType<MachineNode>(Assert.Single(plan.Nodes)).Count);

        var huge = ChainSolver.Solve(Catalog,
            new ChainInput([new ChainTarget("Water", Rational.FromDecimal(decimal.MaxValue))], ChainInput.Empty.Choices));
        Assert.Equal(int.MaxValue, Assert.IsType<MachineNode>(Assert.Single(ChainToPlan.Append(Plan.Empty, huge).Nodes)).Count);
    }

    // 解けていない結果と，建てる工程の無い結果は，同じ計画を返す
    [Fact]
    public void UnsolvedOrEmpty_ReturnsSamePlan()
    {
        var (plan, _) = PlanEdits.AddMachineNode(Plan.Empty, "Pump", "Pump", 1, 0, 0);
        var solved = Solve("Cap", 10);
        var unsolved = solved with { Issues = [new ChainIssue(ChainIssueKind.Unsolvable, null, null)] };

        Assert.Same(plan, ChainToPlan.Append(plan, unsolved));
        Assert.Same(plan, ChainToPlan.Append(plan, ChainResult.Empty));
    }
}
