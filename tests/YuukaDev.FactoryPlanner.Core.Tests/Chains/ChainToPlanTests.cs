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
        Machine("Vat", "Yeast:2", "Yeast:5"),
        Machine("Flush", "Acid:20", "Resin:10, Water:50"),
        Machine("Washer", "Grit:2", "Gas:1, Sludge:2"),
        Machine("Digger", "", "Ore:10"),
        Machine("Grower", "Seed:2", "Crop:10"),
        Machine("Seeder", "Crop:1", "Seed:4"));

    private static Building Machine(string id, string inputs, string outputs, int electricityKw = 0, int generatedKw = 0) =>
        TestData.MakeBuilding(id, 0,
            TestData.MakeRecipe(id, 600, inputs, outputs, electricityKw: electricityKw, generatedKw: generatedKw));

    private static ProcessCatalog Catalog => ProcessCatalog.FromDataset(Data, unlockedOnly: true);

    private static ChainResult Solve(string product, int amount, params (string Product, string Building)[] choices) =>
        ChainSolver.Solve(Catalog, new ChainInput([new ChainTarget(product, amount)],
            choices.ToImmutableSortedDictionary(c => c.Product, c => new ProcessKey(c.Building, c.Building), StringComparer.Ordinal)));

    private static PlanLink Link(string from, string to, string product) =>
        new(new PortRef(from, product), new PortRef(to, product));

    // 箱の建物と位置
    private static (string, double, double)[] Places(Plan plan) =>
        [.. plan.Nodes.Cast<MachineNode>().Select(node => (node.BuildingId, node.X, node.Y))];

    // 工程は機械の箱（台数は建てる数）．入力を作る工程から線を引く．作る側を左に置く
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

    // 出す箱と使う箱の両方がある製品は全部つなぐ: 副産物の箱からも引くので，入口 1 つに 2 本入る
    [Fact]
    public void Byproducts_AreLinkedToTheirUsers()
    {
        var result = Solve("Resin", 10, ("Acid", "Acidifier"), ("Water", "Pump"));

        var plan = ChainToPlan.Append(Plan.Empty, result);

        Assert.Equal(["Reactor", "Acidifier", "Pump"], plan.Nodes.Cast<MachineNode>().Select(node => node.BuildingId));
        Assert.Equal([1, 2, 2], plan.Nodes.Cast<MachineNode>().Select(node => node.Count));
        // 順は，使う側の箱 → その入力の製品 → 出す側の箱
        Assert.Equal([Link("n2", "n1", "Acid"), Link("n1", "n2", "Water"), Link("n3", "n2", "Water")], plan.Links);

        var calculated = PlanCalculator.Calculate(plan, Data);
        Assert.Empty(calculated.Balance.Shortages);
        Assert.Equal(["Salt"], calculated.Balance.External.Select(row => row.ProductId));
    }

    // 副産物で足りていて 0 台の工程は箱にしない．使い手には，副産物の箱から線が来る
    [Fact]
    public void ZeroMachines_AreSkipped_AndTheByproductSupplies()
    {
        var result = Solve("Resin", 10, ("Acid", "Acidifier"), ("Water", "Pump"));
        var flushed = ChainSolver.Solve(Catalog, new ChainInput([new ChainTarget("Resin", 10)],
            ChainInput.Empty.Choices.Add("Acid", new ProcessKey("Acidifier", "Acidifier"))
                .Add("Water", new ProcessKey("Pump", "Pump"))
                .Add("Resin", new ProcessKey("Flush", "Flush"))));
        Assert.Equal(0, flushed.Steps.Single(step => step.Process.Key.BuildingId == "Pump").Built);

        var plan = ChainToPlan.Append(Plan.Empty, flushed);

        Assert.Equal(["Flush", "Acidifier"], plan.Nodes.Cast<MachineNode>().Select(node => node.BuildingId));
        Assert.Equal([Link("n2", "n1", "Acid"), Link("n1", "n2", "Water")], plan.Links);
        var calculated = PlanCalculator.Calculate(plan, Data);
        Assert.Empty(calculated.Balance.Shortages);
        Assert.Equal(["Salt"], calculated.Balance.External.Select(row => row.ProductId));
        Assert.Equal(3, result.Steps.Length);
    }

    // 水に選択が無くても，出す箱と使う箱があれば線を引く
    [Fact]
    public void ByproductWithoutAChoice_IsLinked()
    {
        var plan = ChainToPlan.Append(Plan.Empty, Solve("Resin", 10, ("Acid", "Acidifier")));

        Assert.Equal([Link("n2", "n1", "Acid"), Link("n1", "n2", "Water")], plan.Links);
    }

    // 「処理する」の箱には，その製品を出す箱の全部から入る
    [Fact]
    public void Processing_TakesFromEveryProducer()
    {
        var input = new ChainInput([new ChainTarget("Fuel", 20), new ChainTarget("Gas", 4)],     // Sludge は 8 + 8．処理は 2 台ちょうど
            ChainInput.Empty.Choices.Add("Sludge", new ProcessKey("Burner", "Burner")));

        var plan = ChainToPlan.Append(Plan.Empty, ChainSolver.Solve(Catalog, input));

        Assert.Equal(["Refinery", "Washer", "Burner"], plan.Nodes.Cast<MachineNode>().Select(node => node.BuildingId));
        Assert.Equal([Link("n1", "n3", "Sludge"), Link("n2", "n3", "Sludge")], plan.Links);
        Assert.Empty(PlanCalculator.Calculate(plan, Data).Balance.Shortages);
    }

    // 「処理する」は，余りの出口から処理の入口へ
    [Fact]
    public void Processing_LinksFromTheSurplus()
    {
        var plan = ChainToPlan.Append(Plan.Empty, Solve("Fuel", 20, ("Sludge", "Burner")));

        Assert.Equal([Link("n1", "n2", "Sludge")], plan.Links);
        // 処理の工程は，元の工程より右
        Assert.Equal([("Refinery", -340d, 0d), ("Burner", 0d, 0d)], Places(plan));
    }

    // 3 段の鎖は，原料から順に左から並ぶ
    [Fact]
    public void Chain_GoesFromLeftToRight()
    {
        var plan = ChainToPlan.Append(Plan.Empty, Solve("Cap", 10, ("Sheet", "Roller"), ("Ore", "Digger")));

        Assert.Equal([("Press", 0d, 0d), ("Roller", -340d, 0d), ("Digger", -680d, 0d)], Places(plan));
    }

    // 副産物を別の工程が使うときは，使う側が右
    [Fact]
    public void ByproductUser_IsToTheRight()
    {
        var input = new ChainInput([new ChainTarget("Heat", 1), new ChainTarget("Fuel", 20)], ChainInput.Empty.Choices);

        var plan = ChainToPlan.Append(Plan.Empty, ChainSolver.Solve(Catalog, input));

        Assert.Equal([("Burner", 0d, 0d), ("Refinery", -340d, 0d)], Places(plan));
        Assert.Equal([Link("n2", "n1", "Sludge")], plan.Links);
    }

    // 目標を作る箱は，ほかの長い鎖に合わせて右へ寄せる（処理の箱があれば，その分だけ手前）．同じ列は下へ並ぶ
    [Fact]
    public void Targets_AreAsFarRightAsPossible()
    {
        var input = new ChainInput([new ChainTarget("Cap", 10), new ChainTarget("Fuel", 20), new ChainTarget("Water", 10)],
            ChainInput.Empty.Choices.Add("Sheet", new ProcessKey("Roller", "Roller"))
                .Add("Ore", new ProcessKey("Digger", "Digger"))
                .Add("Sludge", new ProcessKey("Burner", "Burner")));

        var plan = ChainToPlan.Append(Plan.Empty, ChainSolver.Solve(Catalog, input));

        Assert.Equal(
            [("Press", 0d, 0d), ("Refinery", -340d, 0d), ("Pump", 0d, 220d), ("Roller", -340d, 220d), ("Burner", 0d, 440d),
                ("Digger", -680d, 0d)],
            Places(plan));
    }

    // 輪になっていても終わる．目標の側が右で，戻る線は 1 本だけ
    [Fact]
    public void Cycle_Terminates_WithOneBackwardLink()
    {
        var result = Solve("Crop", 19, ("Seed", "Seeder"));

        var plan = ChainToPlan.Append(Plan.Empty, result);

        Assert.Equal([("Grower", 0d, 0d), ("Seeder", -340d, 0d)], Places(plan));
        Assert.Equal([Link("n2", "n1", "Seed"), Link("n1", "n2", "Crop")], plan.Links);
    }

    // 3 つの輪でも，戻る線は 1 本だけ
    [Fact]
    public void LongerCycle_HasOneBackwardLink()
    {
        var catalog = ProcessCatalog.FromDataset(TestData.MakeDataset(
            Machine("A", "Cee:1", "Aye:10"), Machine("B", "Aye:1", "Bee:10"), Machine("C", "Bee:1", "Cee:10")), unlockedOnly: true);
        var input = new ChainInput([new ChainTarget("Aye", 100)],
            ChainInput.Empty.Choices.Add("Cee", new ProcessKey("C", "C")).Add("Bee", new ProcessKey("B", "B")));

        var plan = ChainToPlan.Append(Plan.Empty, ChainSolver.Solve(catalog, input));

        Assert.Equal([("A", 0d, 0d), ("C", -340d, 0d), ("B", -680d, 0d)], Places(plan));
        var x = plan.Nodes.ToDictionary(node => node.Id, node => node.X);
        Assert.Equal([Link("n1", "n3", "Aye")], plan.Links.Where(link => x[link.From.NodeId] >= x[link.To.NodeId]));
    }

    // 同じ入力なら，同じ結果
    [Fact]
    public void SameInput_SameLayout()
    {
        var result = Solve("Resin", 10, ("Acid", "Acidifier"), ("Water", "Pump"));

        var first = ChainToPlan.Append(Plan.Empty, result);
        var second = ChainToPlan.Append(Plan.Empty, result);

        Assert.Equal(first.Nodes, second.Nodes);
        Assert.Equal(first.Links, second.Links);
        // 反応炉 ⇄ 酸の輪は，目標の反応炉から出る副産物の線が戻る向き
        Assert.Equal([("Reactor", 0d, 0d), ("Acidifier", -340d, 0d), ("Pump", -680d, 0d)], Places(first));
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
    [InlineData(true, "Named Field/Reed")]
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
            hasTitle ? key => $"Named {key.BuildingId}/{key.RecipeId}" : null);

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
