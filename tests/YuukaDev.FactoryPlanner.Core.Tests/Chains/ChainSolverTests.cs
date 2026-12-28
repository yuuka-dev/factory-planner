using System.Diagnostics;
using YuukaDev.FactoryPlanner.Core.Chains;

namespace YuukaDev.FactoryPlanner.Core.Tests.Chains;

public class ChainSolverTests
{
    private const string Power = ChainProducts.Electricity;

    private static Rational R(long n, long d = 1) => new(n, d);

    private static ProcessCatalog Catalog(params Building[] buildings) =>
        ProcessCatalog.FromDataset(TestData.MakeDataset(buildings), unlockedOnly: true);

    // 建物 1 つにレシピ 1 つ．建物の ID とレシピの ID は同じ．600 ティックなので，書いた量がそのまま月あたりになる
    private static Building Machine(string id, string inputs, string outputs, int workers = 0,
        int electricityKw = 0, int generatedKw = 0) =>
        TestData.MakeBuilding(id, workers,
            TestData.MakeRecipe(id, 600, inputs, outputs, electricityKw: electricityKw, generatedKw: generatedKw));

    private static ProcessKey Key(string id) => new(id, id);

    // targets は "Cap:10, Dust:5"．choices は (製品, 建物)
    private static ChainInput Input(string targets, params (string Product, string Building)[] choices) => new(
        [.. targets.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(text => text.Split(':'))
            .Select(parts => new ChainTarget(parts[0], Rational.FromDecimal(decimal.Parse(parts[1], CultureInfo.InvariantCulture))))],
        choices.ToImmutableSortedDictionary(c => c.Product, c => Key(c.Building), StringComparer.Ordinal));

    private static (string, Rational)[] Machines(ChainResult result) =>
        [.. result.Steps.Select(step => (step.Process.Key.BuildingId, step.Machines))];

    private static (string, Rational)[] Flows(ImmutableArray<ChainFlow> flows) =>
        [.. flows.Select(flow => (flow.ProductId, flow.PerMonth))];

    private static void AssertNothingComputed(ChainResult result)
    {
        Assert.False(result.IsSolved);
        Assert.Contains(new ChainIssue(ChainIssueKind.Unsolvable, null, null), result.Issues);
        Assert.Empty(result.Steps);
        Assert.Empty(result.External);
        Assert.Empty(result.Surplus);
        Assert.Equal(0, result.Totals.Built);
        Assert.Equal(0, result.Totals.Workers);
        Assert.Equal(Rational.Zero, result.Totals.ElectricityConsumedKw);
        Assert.Equal(Rational.Zero, result.Totals.ElectricityGeneratedKw);
        Assert.Empty(result.Totals.BuildCost.Rows);
        Assert.Equal(0, result.Totals.BuildCost.UnknownMachines);
    }

    // 入力が空
    [Fact]
    public void Empty()
    {
        var result = ChainSolver.Solve(Catalog(), ChainInput.Empty);

        Assert.True(result.IsSolved);
        Assert.Empty(result.Steps);
        Assert.Empty(result.External);
        Assert.Empty(result.Surplus);
        Assert.Empty(result.Issues);
        Assert.Empty(ChainResult.Empty.Steps);
        Assert.True(ChainResult.Empty.IsSolved);
    }

    // 建てる数は，0.1% までの端数なら切り上げない（ゲームの値の固定小数の端数）．それより大きければ切り上げる．少なくとも 1
    [Theory]
    [InlineData("20.004", 2)]
    [InlineData("20.02", 2)]
    [InlineData("20.03", 3)]
    [InlineData("20", 2)]
    [InlineData("0.001", 1)]
    public void Built_IgnoresTinyFractions(string amount, long built)
    {
        var result = ChainSolver.Solve(Catalog(Machine("Press", "Sheet:20", "Cap:10")), Input("Cap:" + amount));

        Assert.Equal(built, Assert.Single(result.Steps).Built);
    }

    // 1 段: 目標だけ．選択の無い目標は既定の工程を使い，入力は外から．入力の Choices には書き戻さない
    [Fact]
    public void SingleStep_UsesDefault_AndInputsAreExternal()
    {
        var input = Input("Cap:25");

        var result = ChainSolver.Solve(Catalog(Machine("Press", "Sheet:20", "Cap:10")), input);

        var step = Assert.Single(result.Steps);
        Assert.Equal(Key("Press"), step.Process.Key);
        Assert.Equal(R(5, 2), step.Machines);
        Assert.Equal(3, step.Built);
        Assert.Equal(0, step.Depth);
        Assert.Equal(["Cap"], step.AssignedProductIds);
        Assert.Equal([("Sheet", R(50))], Flows(step.Inputs));
        Assert.Equal([("Cap", R(25))], Flows(step.Outputs));
        Assert.Equal([("Sheet", R(50))], Flows(result.External));
        Assert.Empty(result.Surplus);
        Assert.Empty(input.Choices);
    }

    // 2 段: 入力を「作る」．深さは目標が 0，その先が 1
    [Fact]
    public void TwoSteps()
    {
        var catalog = Catalog(Machine("Press", "Sheet:20", "Cap:10"), Machine("Roller", "Ore:30", "Sheet:15"));

        var result = ChainSolver.Solve(catalog, Input("Cap:10", ("Sheet", "Roller")));

        Assert.Equal([("Press", R(1)), ("Roller", R(4, 3))], Machines(result));
        Assert.Equal([0, 1], result.Steps.Select(s => s.Depth));
        Assert.Equal([("Ore", R(40))], Flows(result.External));
        Assert.Empty(result.Surplus);
    }

    private static readonly Building Reactor = Machine("Reactor", "Acid:20", "Resin:10, Water:5");
    private static readonly Building Acidifier = Machine("Acidifier", "Water:10, Salt:4", "Acid:10");
    private static readonly Building Pump = Machine("Pump", "", "Water:10");

    // 副産物が，ほかの工程の入力を減らす
    [Fact]
    public void Byproduct_ReducesProduction()
    {
        var result = ChainSolver.Solve(Catalog(Reactor, Acidifier, Pump),
            Input("Resin:10", ("Acid", "Acidifier"), ("Water", "Pump")));

        Assert.Equal([("Reactor", R(1)), ("Acidifier", R(2)), ("Pump", R(3, 2))], Machines(result));
        Assert.Equal([0, 1, 2], result.Steps.Select(s => s.Depth));
        Assert.Equal([("Salt", R(8))], Flows(result.External));
        Assert.Empty(result.Surplus);
    }

    // 副産物が需要より多い: その製品の工程は 0 台（負にならない）で，余りが出る
    [Fact]
    public void Byproduct_ExceedsDemand_ProcessIsZero()
    {
        var reactor = Machine("Reactor", "Acid:20", "Resin:10, Water:50");

        var result = ChainSolver.Solve(Catalog(reactor, Acidifier, Pump),
            Input("Resin:10", ("Acid", "Acidifier"), ("Water", "Pump")));

        Assert.Equal([("Reactor", R(1)), ("Acidifier", R(2)), ("Pump", R(0))], Machines(result));
        var pump = result.Steps[2];
        Assert.Equal(0, pump.Built);
        Assert.Equal([("Water", R(0))], Flows(pump.Outputs));
        Assert.Equal(["Water"], pump.AssignedProductIds);
        Assert.Equal([("Water", R(30))], Flows(result.Surplus));
        Assert.Equal([("Salt", R(8))], Flows(result.External));
    }

    // 1 つの工程に 2 つの製品: 台数は多いほうに合い，もう片方は余る
    [Theory]
    [InlineData("Gas:10, Oil:16", 5, "Oil", 24)]
    [InlineData("Gas:2, Oil:40", 5, "Gas", 8)]
    [InlineData("Oil:40, Gas:2", 5, "Gas", 8)]
    public void OneProcess_TwoProducts_TakesTheLarger(string targets, int machines, string surplus, int amount)
    {
        var catalog = Catalog(Machine("Cracker", "Crude:10", "Gas:2, Oil:8"));

        var result = ChainSolver.Solve(catalog, Input(targets, ("Gas", "Cracker"), ("Oil", "Cracker")));

        var step = Assert.Single(result.Steps);
        Assert.Equal(R(machines), step.Machines);
        Assert.Equal(2, step.AssignedProductIds.Length);
        Assert.Equal([(surplus, R(amount))], Flows(result.Surplus));
        Assert.Equal([("Crude", R(50))], Flows(result.External));
    }

    // 一度外した工程を，決め手が替わって需要が増えたら戻す
    [Fact]
    public void RemovedProcess_IsRestored()
    {
        var catalog = Catalog(
            Machine("Dryer", "", "Chip:10, Steam:30"),
            Machine("Cracker", "Steam:10", "Gas:2, Oil:8"),
            Machine("Boiler", "", "Steam:10"));

        var result = ChainSolver.Solve(catalog,
            Input("Gas:2, Chip:10, Oil:80", ("Gas", "Cracker"), ("Oil", "Cracker"), ("Steam", "Boiler")));

        Assert.True(result.IsSolved);
        Assert.Equal([("Cracker", R(10)), ("Dryer", R(1)), ("Boiler", R(7))], Machines(result));
        Assert.Equal([("Gas", R(18))], Flows(result.Surplus));
        Assert.Empty(result.External);
    }

    // 循環（一部を戻す）: 答えが出る
    [Fact]
    public void Cycle_Solvable()
    {
        var catalog = Catalog(Machine("Grower", "Seed:2", "Crop:10"), Machine("Seeder", "Crop:1", "Seed:4"));

        var result = ChainSolver.Solve(catalog, Input("Crop:19", ("Seed", "Seeder")));

        Assert.Equal([("Grower", R(2)), ("Seeder", R(1))], Machines(result));
        Assert.Equal([0, 1], result.Steps.Select(s => s.Depth));
        Assert.Empty(result.External);
        Assert.Empty(result.Surplus);
    }

    // 増えない循環（方程式が特異）と，回すほど減る循環（台数が負）は，計算できない
    [Theory]
    [InlineData("X:1")]
    [InlineData("X:2")]
    public void Cycle_Unsolvable(string inputOfMaker)
    {
        var catalog = Catalog(Machine("Maker", inputOfMaker, "Y:1"), Machine("Back", "Y:1", "X:1"));

        var result = ChainSolver.Solve(catalog, Input("Y:5", ("X", "Back")));

        AssertNothingComputed(result);
    }

    // 「処理する」: 余りを使い切る
    [Fact]
    public void Processing_UsesUpTheSurplus()
    {
        var catalog = Catalog(Machine("Refinery", "Crude:10", "Fuel:10, Sludge:4"), Machine("Burner", "Sludge:8", "Heat:1"));

        var result = ChainSolver.Solve(catalog, Input("Fuel:20", ("Sludge", "Burner")));

        Assert.Equal([("Refinery", R(2)), ("Burner", R(1))], Machines(result));
        Assert.Equal([0, 1], result.Steps.Select(s => s.Depth));
        Assert.Equal(["Sludge"], result.Steps[1].AssignedProductIds);
        Assert.Equal([("Heat", R(1))], Flows(result.Surplus));
        Assert.Equal([("Crude", R(20))], Flows(result.External));
    }

    // 余りが無い製品の「処理する」は 0 台
    [Fact]
    public void Processing_WithoutSurplus_IsZero()
    {
        var catalog = Catalog(Machine("Refinery", "Water:10", "Fuel:10"), Machine("Drain", "Water:5", ""));

        var result = ChainSolver.Solve(catalog, Input("Fuel:20", ("Water", "Drain")));

        Assert.Equal([("Refinery", R(2)), ("Drain", R(0))], Machines(result));
        Assert.Equal([("Water", R(20))], Flows(result.External));
        Assert.Empty(result.Surplus);
    }

    // 供給は，選択があれば処理し，無ければそのまま余る．供給から始まる工程の深さは 0
    [Fact]
    public void Supplies_AreProcessedOnlyWithAChoice()
    {
        var catalog = Catalog(Machine("Treater", "Sewage:10", "Water:6"));
        ChainFlow[] supplies = [new("Sewage", R(20)), new("Sewage", R(10)), new("Junk", R(4)), new("Nil", R(0))];

        var treated = ChainSolver.Solve(catalog, Input("", ("Sewage", "Treater")), supplies);
        Assert.Equal([("Treater", R(3))], Machines(treated));
        Assert.Equal(0, treated.Steps[0].Depth);
        Assert.Equal([("Water", R(18)), ("Junk", R(4))], Flows(treated.Surplus));
        Assert.Empty(treated.External);

        var left = ChainSolver.Solve(catalog, ChainInput.Empty, supplies);
        Assert.Empty(left.Steps);
        Assert.Equal([("Sewage", R(30)), ("Junk", R(4))], Flows(left.Surplus));
    }

    // 供給は，目標の製品を作る量を減らす
    [Theory]
    [InlineData(12, 4, 5, 0)]
    [InlineData(50, 0, 1, 30)]
    public void Supplies_ReduceProduction(int supplied, int numerator, int denominator, int surplus)
    {
        var result = ChainSolver.Solve(Catalog(Pump), Input("Water:20"), [new ChainFlow("Water", supplied)]);

        Assert.Equal(R(numerator, denominator), Assert.Single(result.Steps).Machines);
        Assert.Equal(surplus == 0 ? [] : [("Water", R(surplus))], Flows(result.Surplus));
        Assert.Empty(result.External);
    }

    private static readonly Building Smelter = Machine("Smelter", "Ore:10", "Metal:10", electricityKw: 800);
    private static readonly Building Plant = Machine("Plant", "Coal:10", "", generatedKw: 1000);
    private static readonly Building Mine = Machine("Mine", "", "Coal:20", electricityKw: 400);

    // 電力を「作る」: 炭鉱が使う分も，発電でまかなう．合計は差し引かない
    [Fact]
    public void Electricity_CanBeProduced()
    {
        var result = ChainSolver.Solve(Catalog(Smelter, Plant, Mine),
            Input("Metal:10", (Power, "Plant"), ("Coal", "Mine")));

        Assert.Equal([("Smelter", R(1)), ("Plant", R(1)), ("Mine", R(1, 2))], Machines(result));
        Assert.Equal(R(1000), result.Totals.ElectricityConsumedKw);
        Assert.Equal(R(1000), result.Totals.ElectricityGeneratedKw);
        Assert.Equal([("Ore", R(10))], Flows(result.External));
        Assert.Empty(result.Surplus);
    }

    // 電力を作らないときは，使う分が「外から要る」．電力を目標にすると，既定の発電の工程を使う
    [Fact]
    public void Electricity_ExternalAndTarget()
    {
        var catalog = Catalog(Smelter, Plant, Mine);

        var external = ChainSolver.Solve(catalog, Input("Metal:10"));
        Assert.Equal([(Power, R(800)), ("Ore", R(10))], Flows(external.External));
        Assert.Equal(R(800), external.Totals.ElectricityConsumedKw);
        Assert.Equal(Rational.Zero, external.Totals.ElectricityGeneratedKw);

        var target = ChainSolver.Solve(catalog, Input($"{Power}:1500"));
        Assert.Equal([("Plant", R(3, 2))], Machines(target));
        Assert.Equal([("Coal", R(15))], Flows(target.External));
        Assert.Empty(target.Surplus);
    }

    // 作る候補の無い目標: 気づきを出し，外から要る
    [Fact]
    public void NoProducer()
    {
        var result = ChainSolver.Solve(Catalog(Pump), Input("Ghost:5, Water:10"));

        Assert.True(result.IsSolved);
        Assert.Equal([new ChainIssue(ChainIssueKind.NoProducer, "Ghost", null)], result.Issues);
        Assert.Equal([("Pump", R(1))], Machines(result));
        Assert.Equal([("Ghost", R(5))], Flows(result.External));
    }

    // データに無い工程の選択と，その製品を持たない工程の選択は，選択が無いものとして扱う
    [Theory]
    [InlineData("Gone")]
    [InlineData("Pump")]
    public void UnknownChoice_IsIgnored(string building)
    {
        var catalog = Catalog(Machine("Press", "Sheet:20", "Cap:10"), Machine("Roller", "Ore:30", "Sheet:15"), Pump);

        var onInput = ChainSolver.Solve(catalog, Input("Cap:10", ("Sheet", building)));
        Assert.True(onInput.IsSolved);
        Assert.Equal([new ChainIssue(ChainIssueKind.UnknownChoice, "Sheet", Key(building))], onInput.Issues);
        Assert.Equal([("Press", R(1))], Machines(onInput));
        Assert.Equal([("Sheet", R(20))], Flows(onInput.External));

        // 目標の製品の選択がおかしいときは，既定の工程を使う
        var onTarget = ChainSolver.Solve(catalog, Input("Cap:10", ("Cap", building)));
        Assert.Equal([new ChainIssue(ChainIssueKind.UnknownChoice, "Cap", Key(building))], onTarget.Issues);
        Assert.Equal([("Press", R(1))], Machines(onTarget));
    }

    // 差し引き 0 の製品は，その工程では作れも使えもしない
    [Fact]
    public void ChoiceWithZeroNet_IsUnknown()
    {
        var catalog = Catalog(Machine("Vat", "Yeast:3", "Yeast:3, Beer:1"));

        var result = ChainSolver.Solve(catalog, Input("Beer:1", ("Yeast", "Vat")));

        Assert.Equal([new ChainIssue(ChainIssueKind.UnknownChoice, "Yeast", Key("Vat"))], result.Issues);
        Assert.Equal([("Vat", R(1))], Machines(result));
        Assert.Empty(result.External);
    }

    // 入力と出力の両方にある製品は，差し引きで数える
    [Fact]
    public void SameProductOnBothSides_UsesTheNet()
    {
        var catalog = Catalog(Machine("Vat", "Yeast:2", "Yeast:5"));

        var result = ChainSolver.Solve(catalog, Input("Yeast:9"));

        Assert.Equal([("Vat", R(3))], Machines(result));
        Assert.Empty(result.External);
        Assert.Empty(result.Surplus);
    }

    // 同じ製品の目標は足す．0 以下の目標は無視する
    [Fact]
    public void Targets_AreSummed_AndNonPositiveIgnored()
    {
        var result = ChainSolver.Solve(Catalog(Pump), Input("Water:10, Water:5, Water:0, Water:-3, Ghost:0"));

        Assert.Equal([("Pump", R(3, 2))], Machines(result));
        Assert.Empty(result.Issues);
        Assert.Empty(result.External);

        var nothing = ChainSolver.Solve(Catalog(Pump), Input("Water:-3"));
        Assert.Empty(nothing.Steps);
        Assert.Empty(nothing.External);
    }

    // とても大きい量: 建てる数などは long の上限で止まる
    [Fact]
    public void HugeAmounts_AreClamped()
    {
        var press = Machine("Press", "", "Cap:1", workers: 30) with { BuildCost = [new BuildCostItem("Brick", long.MaxValue)] };
        var input = new ChainInput([new ChainTarget("Cap", Rational.FromDecimal(decimal.MaxValue))], ChainInput.Empty.Choices);

        var result = ChainSolver.Solve(Catalog(press), input);

        Assert.Equal(long.MaxValue, Assert.Single(result.Steps).Built);
        Assert.Equal(long.MaxValue, result.Totals.Built);
        Assert.Equal(long.MaxValue, result.Totals.Workers);
        Assert.Equal([new BuildCostRow("Brick", long.MaxValue)], result.Totals.BuildCost.Rows);
    }

    // 合計: 労働者と建設コストは建てる数（切り上げ），電力は小数の台数．コストが不明な工程は台数だけ数える
    [Fact]
    public void Totals()
    {
        var press = Machine("Press", "Sheet:20", "Cap:10", workers: 4, electricityKw: 100)
            with { BuildCost = [new BuildCostItem("Brick", 2), new BuildCostItem("Iron", 10)] };
        var roller = Machine("Roller", "Ore:30", "Sheet:15", workers: 2, electricityKw: 30);

        var result = ChainSolver.Solve(Catalog(press, roller), Input("Cap:25", ("Sheet", "Roller")));

        Assert.Equal([3L, 4L], result.Steps.Select(s => s.Built));
        Assert.Equal(7, result.Totals.Built);
        Assert.Equal(20, result.Totals.Workers);
        Assert.Equal(R(350), result.Totals.ElectricityConsumedKw);
        Assert.Equal(Rational.Zero, result.Totals.ElectricityGeneratedKw);
        Assert.Equal([new BuildCostRow("Iron", 30), new BuildCostRow("Brick", 6)], result.Totals.BuildCost.Rows);
        Assert.Equal(4, result.Totals.BuildCost.UnknownMachines);
    }

    // 目標の工程でも，別の工程の先にあれば，いちばん深い値．並びは深さ → たどった順
    [Fact]
    public void Depth_IsTheDeepest()
    {
        var catalog = Catalog(
            Machine("Press", "Sheet:10", "Cap:10"),
            Machine("Roller", "Ore:10", "Sheet:10"),
            Machine("Digger", "", "Ore:10"));

        var result = ChainSolver.Solve(catalog, Input("Sheet:5, Cap:10", ("Ore", "Digger"), ("Sheet", "Roller")));

        Assert.Equal(["Press", "Roller", "Digger"], result.Steps.Select(s => s.Process.Key.BuildingId));
        Assert.Equal([0, 1, 2], result.Steps.Select(s => s.Depth));
        Assert.Equal([("Press", R(1)), ("Roller", R(3, 2)), ("Digger", R(3, 2))], Machines(result));
    }

    // 「解放済みだけ」でも，選んだ未解放の工程は使う
    [Fact]
    public void ChosenLockedProcess_IsUsed()
    {
        var locked = Machine("Roller", "Ore:30", "Sheet:15") with { IsUnlocked = false };
        var catalog = Catalog(Machine("Press", "Sheet:20", "Cap:10"), locked);

        var result = ChainSolver.Solve(catalog, Input("Cap:10", ("Sheet", "Roller")));

        Assert.Equal(2, result.Steps.Length);
        Assert.Empty(result.Issues);
    }

    // 中身が同じ入力は等しい
    [Fact]
    public void ChainInput_EqualsByContent()
    {
        var a = Input("Cap:10, Water:5", ("Sheet", "Roller"), ("Ore", "Digger"));
        var b = Input("Cap:10, Water:5", ("Ore", "Digger"), ("Sheet", "Roller"));
        var loose = a with { Choices = a.Choices.WithComparers(StringComparer.OrdinalIgnoreCase) };

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.Equal(a, loose);
        Assert.NotEqual(a, Input("Water:5, Cap:10", ("Sheet", "Roller"), ("Ore", "Digger")));
        Assert.NotEqual(a, Input("Cap:10, Water:5", ("Sheet", "Roller")));
        Assert.NotEqual(a, Input("Cap:10, Water:5", ("Sheet", "Roller"), ("Ore", "Pump")));
        Assert.False(a.Equals(null));
        Assert.True(ChainInput.Empty.IsEmpty);
        Assert.False(a.IsEmpty);
        Assert.False(Input("", ("Ore", "Digger")).IsEmpty);
        Assert.Equal(ChainInput.Empty, Input(""));
    }

    // 工程 100 個の鎖．last は，いちばん奥の工程の入力（P0 に戻すと循環になる）
    private static (ProcessCatalog Catalog, ChainInput Input) LongChain(string last)
    {
        var buildings = Enumerable.Range(0, 100)
            .Select(i => Machine($"M{i}", i == 99 ? last : $"P{i + 1}:11", $"P{i}:13"))
            .ToArray();
        var choices = Enumerable.Range(1, 99).Select(i => ($"P{i}", $"M{i}")).ToArray();
        return (Catalog(buildings), Input("P0:1000", choices));
    }

    // 工程 100 個が 1 秒以内: 一直線の鎖，戻りのある循環，計算できない循環
    [Theory]
    [InlineData("Raw:11", true)]
    [InlineData("P0:1", true)]
    [InlineData("P0:9000000000", false)]
    public void HundredProcesses_WithinOneSecond(string last, bool solvable)
    {
        var (catalog, input) = LongChain(last);

        var watch = Stopwatch.StartNew();
        var result = ChainSolver.Solve(catalog, input);
        watch.Stop();

        TestContext.Current.TestOutputHelper!.WriteLine($"{last}: {watch.Elapsed.TotalMilliseconds:F1} ms");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"{watch.Elapsed.TotalMilliseconds} ms");
        Assert.Equal(solvable, result.IsSolved);
        Assert.Equal(solvable ? 100 : 0, result.Steps.Length);
    }

    // 解き直しがいちばん多くなる形: どの製品も供給で足りていて，100 個を 1 つずつ外す
    [Fact]
    public void HundredProcesses_AllRemoved_WithinOneSecond()
    {
        var (catalog, input) = LongChain("Raw:11");
        var supplies = Enumerable.Range(0, 100).Select(i => new ChainFlow($"P{i}", 1_000_000)).ToList();

        var watch = Stopwatch.StartNew();
        var result = ChainSolver.Solve(catalog, input, supplies);
        watch.Stop();

        TestContext.Current.TestOutputHelper!.WriteLine($"all removed: {watch.Elapsed.TotalMilliseconds:F1} ms");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"{watch.Elapsed.TotalMilliseconds} ms");
        Assert.True(result.IsSolved);
        Assert.Equal(100, result.Steps.Length);
        Assert.All(result.Steps, step => Assert.Equal(Rational.Zero, step.Machines));
    }
}
