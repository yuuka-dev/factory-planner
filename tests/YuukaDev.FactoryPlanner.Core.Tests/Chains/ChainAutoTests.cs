using System.Diagnostics;
using YuukaDev.FactoryPlanner.Core.Chains;

namespace YuukaDev.FactoryPlanner.Core.Tests.Chains;

public class ChainAutoTests
{
    private const string Power = ChainProducts.Electricity;

    private static ProcessCatalog Catalog(params Building[] buildings) =>
        ProcessCatalog.FromDataset(TestData.MakeDataset(buildings), unlockedOnly: true);

    private static Building Machine(string id, string inputs, string outputs, int electricityKw = 0, int generatedKw = 0) =>
        TestData.MakeBuilding(id, 0,
            TestData.MakeRecipe(id, 600, inputs, outputs, electricityKw: electricityKw, generatedKw: generatedKw));

    private static ProcessKey Key(string id) => new(id, id);

    private static ChainInput Target(string product, int amount, params (string Product, string Building)[] choices) => new(
        [new ChainTarget(product, amount)],
        choices.ToImmutableSortedDictionary(c => c.Product, c => Key(c.Building), StringComparer.Ordinal));

    private static (string, string)[] Choices(ChainInput input) =>
        [.. input.Choices.Select(pair => (pair.Key, pair.Value.BuildingId))];

    // 3 段の鎖は，原料まで展開される．目標は既定の工程なので，選択に足さない
    [Fact]
    public void ExpandsToTheRawMaterials()
    {
        var catalog = Catalog(Machine("Press", "Sheet:2", "Cap:1"), Machine("Roller", "Ingot:2", "Sheet:1"),
            Machine("Furnace", "Ore:2", "Ingot:1"), Machine("Digger", "", "Ore:10"));
        var input = Target("Cap", 5);

        var made = ChainAuto.MakeAll(catalog, input);

        Assert.Equal([("Ingot", "Furnace"), ("Ore", "Digger"), ("Sheet", "Roller")], Choices(made));
        Assert.Equal(input.Targets, made.Targets);
        Assert.Empty(ChainSolver.Solve(catalog, made).External);
        Assert.Empty(input.Choices);
    }

    // 2 段．作る候補の無い製品は，外からのまま
    [Fact]
    public void ProductWithoutProducer_StaysExternal()
    {
        var catalog = Catalog(Machine("Press", "Sheet:2, Glue:1", "Cap:1"), Machine("Roller", "Ore:2", "Sheet:1"));

        var made = ChainAuto.MakeAll(catalog, Target("Cap", 5));

        Assert.Equal([("Sheet", "Roller")], Choices(made));
        Assert.Equal(["Ore", "Glue"], ChainSolver.Solve(catalog, made).External.Select(f => f.ProductId));
    }

    // 足すと解けなくなる循環は，足さない．量の多い方から足すので，残るのは少ない方
    [Theory]
    [InlineData("Acid:9, Base:1", "Acid", "AcidMaker", "Base")]
    [InlineData("Acid:1, Base:9", "Base", "BaseMaker", "Acid")]
    public void ChoiceThatMakesItUnsolvable_IsNotAdded(string inputs, string chosen, string maker, string left)
    {
        var catalog = Catalog(Machine("Press", inputs, "Cap:1"), Machine("AcidMaker", "Base:20", "Acid:1"),
            Machine("BaseMaker", "Acid:20", "Base:1"));

        var made = ChainAuto.MakeAll(catalog, Target("Cap", 1));

        Assert.Equal([(chosen, maker)], Choices(made));
        var result = ChainSolver.Solve(catalog, made);
        Assert.True(result.IsSolved);
        Assert.Contains(result.External, flow => flow.ProductId == left);
    }

    // もとの入力が解けないときは，そのまま返す
    [Fact]
    public void UnsolvableInput_IsReturnedAsIs()
    {
        var catalog = Catalog(Machine("Maker", "X:2, Ore:1", "Y:1"), Machine("Back", "Y:1", "X:1"), Machine("Digger", "", "Ore:1"));
        var input = Target("Y", 5, ("X", "Back"));

        Assert.Same(input, ChainAuto.MakeAll(catalog, input));
    }

    // 足すものが無いときは，同じ入力を返す
    [Fact]
    public void NothingToAdd_ReturnsSameInstance()
    {
        var catalog = Catalog(Machine("Digger", "", "Ore:1"));
        var input = Target("Ore", 5);

        Assert.Same(input, ChainAuto.MakeAll(catalog, input));
        Assert.Same(ChainInput.Empty, ChainAuto.MakeAll(catalog, ChainInput.Empty));
    }

    // 電力も，発電の候補があれば選ぶ
    [Fact]
    public void Electricity_IsMadeToo()
    {
        var catalog = Catalog(Machine("Smelter", "", "Metal:10", electricityKw: 800),
            Machine("Plant", "Coal:10", "", generatedKw: 1000), Machine("Mine", "", "Coal:20", electricityKw: 400));

        var made = ChainAuto.MakeAll(catalog, Target("Metal", 10));

        Assert.Equal([(Power, "Plant"), ("Coal", "Mine")], Choices(made));
        Assert.Empty(ChainSolver.Solve(catalog, made).External);
    }

    // 使えない選択（データに無い工程，処理する工程）の製品が外から要るときは，作る工程に入れ替える
    [Theory]
    [InlineData("Gone")]
    [InlineData("Drain")]
    public void UnusableChoiceForAShortProduct_IsReplaced(string current)
    {
        var catalog = Catalog(Machine("Press", "Water:2", "Cap:1"), Machine("Drain", "Water:5", ""),
            Machine("Pump", "", "Water:10"));

        var made = ChainAuto.MakeAll(catalog, Target("Cap", 5, ("Water", current)));

        Assert.Equal([("Water", "Pump")], Choices(made));
    }

    // 供給で足りる製品は，足さない
    [Fact]
    public void SuppliedProduct_IsNotMade()
    {
        var catalog = Catalog(Machine("Press", "Water:2, Ore:1", "Cap:1"), Machine("Pump", "", "Water:10"),
            Machine("Digger", "", "Ore:1"));

        var made = ChainAuto.MakeAll(catalog, Target("Cap", 5), [new ChainFlow("Water", 100)]);

        Assert.Equal([("Ore", "Digger")], Choices(made));
    }

    // 工程 100 個の鎖を「全部作る」
    [Fact]
    public void HundredProcesses_WithinOneSecond()
    {
        var catalog = Catalog([.. Enumerable.Range(0, 100).Select(i => Machine($"M{i}", $"P{i + 1}:11", $"P{i}:13"))]);

        var watch = Stopwatch.StartNew();
        var made = ChainAuto.MakeAll(catalog, Target("P0", 1000));
        watch.Stop();

        TestContext.Current.TestOutputHelper!.WriteLine($"make all: {watch.Elapsed.TotalMilliseconds:F1} ms");
        Assert.Equal(99, made.Choices.Count);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"{watch.Elapsed.TotalMilliseconds} ms");
    }
}
