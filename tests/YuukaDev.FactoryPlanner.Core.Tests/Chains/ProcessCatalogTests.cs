using YuukaDev.FactoryPlanner.Core.Chains;

namespace YuukaDev.FactoryPlanner.Core.Tests.Chains;

public class ProcessCatalogTests
{
    private static Rational R(long n, long d = 1) => new(n, d);

    private static ProcessCatalog Catalog(bool unlockedOnly, params Building[] buildings) =>
        ProcessCatalog.FromDataset(TestData.MakeDataset(buildings), unlockedOnly);

    private static string[] Ids(ImmutableArray<ChainProcess> processes) =>
        [.. processes.Select(p => $"{p.Key.BuildingId}/{p.Key.RecipeId}")];

    // 1 台あたりの量: 所要時間で月あたりに直す．isRate はそのまま．同じ側の同じ製品は足す
    [Fact]
    public void Rates_ArePerMachinePerMonth()
    {
        var catalog = Catalog(true, TestData.MakeBuilding("Press", 3,
            TestData.MakeRecipe("Stamp", 200, "Sheet:2, Sheet:1", "Cap:4, Spark:7!")));

        var process = catalog.Find(new ProcessKey("Press", "Stamp"))!;

        Assert.Equal([new ChainRate("Sheet", R(9))], process.Inputs);
        Assert.Equal([new ChainRate("Cap", R(12)), new ChainRate("Spark", R(7))], process.Outputs);
        Assert.Equal(3, process.Workers);
        Assert.Null(process.BuildCost);
        Assert.True(process.IsUnlocked);
        Assert.True(process.IsMachineRecipe);
    }

    // 使う電力は入力の末尾，発電は出力の末尾．0 なら足さない
    [Fact]
    public void Electricity_IsAProduct()
    {
        var catalog = Catalog(true, TestData.MakeBuilding("Plant", 1,
            TestData.MakeRecipe("Burn", 600, "Coal:6", "Ash:1", electricityKw: 20, generatedKw: 500),
            TestData.MakeRecipe("Idle", 600, "Coal:1", "Ash:1")));

        var burn = catalog.Find(new ProcessKey("Plant", "Burn"))!;
        Assert.Equal([new ChainRate("Coal", R(6)), new ChainRate(ChainProducts.Electricity, R(20))], burn.Inputs);
        Assert.Equal([new ChainRate("Ash", R(1)), new ChainRate(ChainProducts.Electricity, R(500))], burn.Outputs);

        var idle = catalog.Find(new ProcessKey("Plant", "Idle"))!;
        Assert.Equal([new ChainRate("Coal", R(1))], idle.Inputs);
        Assert.Equal([new ChainRate("Ash", R(1))], idle.Outputs);
    }

    // 建設コストは建物の値
    [Fact]
    public void BuildCost_ComesFromTheBuilding()
    {
        var building = TestData.MakeBuilding("Press", 1, TestData.MakeRecipe("Stamp", 600, "Sheet:1", "Cap:1"))
            with { BuildCost = [new BuildCostItem("Brick", 4)] };

        var process = Catalog(true, building).Find(new ProcessKey("Press", "Stamp"))!;

        Assert.Equal([new BuildCostItem("Brick", 4)], process.BuildCost!.Value);
    }

    // 量の決まっていないレシピは，工程にしない
    [Fact]
    public void UnknownQuantity_IsNotAProcess()
    {
        var catalog = Catalog(false, TestData.MakeBuilding("Press", 1,
            TestData.MakeRecipe("Vague", 600, "Sheet:?", "Cap:1"),
            TestData.MakeRecipe("Vague2", 600, "Sheet:1", "Cap:1, Dust:?")));

        Assert.Null(catalog.Find(new ProcessKey("Press", "Vague")));
        Assert.Null(catalog.Find(new ProcessKey("Press", "Vague2")));
        Assert.Empty(catalog.Producers("Cap"));
        Assert.Empty(catalog.Consumers("Sheet"));
    }

    // 既定の順: 解放済み（不明も含む） → 最初の出力 → 1 台あたりの量が多い → データの中の順
    [Fact]
    public void Producers_DefaultOrder()
    {
        var catalog = Catalog(false,
            TestData.MakeBuilding("A", 1,
                TestData.MakeRecipe("Locked", 600, "", "Cap:100", unlocked: false),
                TestData.MakeRecipe("Side", 600, "", "Dust:1, Cap:50"),
                TestData.MakeRecipe("Small", 600, "", "Cap:5")),
            TestData.MakeBuilding("B", 1,
                TestData.MakeRecipe("Big", 600, "", "Cap:8", unlocked: null),
                TestData.MakeRecipe("Big2", 600, "", "Cap:8")));

        Assert.Equal(["B/Big", "B/Big2", "A/Small", "A/Side", "A/Locked"], Ids(catalog.Producers("Cap")));
    }

    // 使う工程は，データの中の順
    [Fact]
    public void Consumers_DatasetOrder()
    {
        var catalog = Catalog(true,
            TestData.MakeBuilding("Z", 1, TestData.MakeRecipe("Z1", 600, "Dust:1", ""), TestData.MakeRecipe("Z2", 600, "Dust:9", "")),
            TestData.MakeBuilding("A", 1, TestData.MakeRecipe("A1", 600, "Dust:5", "")));

        Assert.Equal(["Z/Z1", "Z/Z2", "A/A1"], Ids(catalog.Consumers("Dust")));
    }

    // 「解放済みだけ」は，建物かレシピが未解放のものを候補から外す．Find では見つかる
    [Fact]
    public void UnlockedOnly_HidesCandidates_ButFindKeepsThem()
    {
        var lockedBuilding = TestData.MakeBuilding("Lab", 1, TestData.MakeRecipe("Mix", 600, "Dust:1", "Cap:1"))
            with { IsUnlocked = false };
        var open = TestData.MakeBuilding("Press", 1,
            TestData.MakeRecipe("Stamp", 600, "Dust:1", "Cap:1", unlocked: false),
            TestData.MakeRecipe("Maybe", 600, "Dust:1", "Cap:1", unlocked: null));

        var catalog = Catalog(true, lockedBuilding, open);

        Assert.Equal(["Press/Maybe"], Ids(catalog.Producers("Cap")));
        Assert.Equal(["Press/Maybe"], Ids(catalog.Consumers("Dust")));
        Assert.False(catalog.Find(new ProcessKey("Lab", "Mix"))!.IsUnlocked);
        Assert.False(catalog.Find(new ProcessKey("Press", "Stamp"))!.IsUnlocked);
        Assert.Null(catalog.Find(new ProcessKey("Press", "Maybe"))!.IsUnlocked);
    }

    // 入力と出力の両方にある製品は，差し引きの向きの側だけ．0 ならどちらにも入れない
    [Fact]
    public void SameProductOnBothSides_UsesTheNet()
    {
        var catalog = Catalog(true, TestData.MakeBuilding("Vat", 1,
            TestData.MakeRecipe("Grow", 600, "Yeast:2", "Yeast:5"),
            TestData.MakeRecipe("Shrink", 600, "Yeast:5", "Yeast:2"),
            TestData.MakeRecipe("Keep", 600, "Yeast:3", "Yeast:3")));

        Assert.Equal(["Vat/Grow"], Ids(catalog.Producers("Yeast")));
        Assert.Equal(["Vat/Shrink"], Ids(catalog.Consumers("Yeast")));
    }

    // With で工程を足す．「解放済みだけ」は足した分にも効く．同じ名前は，先にある方が勝つ．元の一覧は変わらない
    [Fact]
    public void With_AddsProcesses()
    {
        var catalog = Catalog(true, TestData.MakeBuilding("Press", 1, TestData.MakeRecipe("Stamp", 600, "", "Cap:2")));
        var field = new ChainProcess(new ProcessKey("Field", "Reed"), [], [new ChainRate("Cap", R(9))], 1, null, true, false);
        var locked = field with { Key = new ProcessKey("Field", "Moss"), IsUnlocked = false };
        var clash = field with { Key = new ProcessKey("Press", "Stamp") };

        var more = catalog.With([field, locked, clash]);

        Assert.Equal(["Field/Reed", "Press/Stamp"], Ids(more.Producers("Cap")));
        Assert.Same(locked, more.Find(locked.Key));
        Assert.True(more.Find(clash.Key)!.IsMachineRecipe);
        Assert.Equal(["Press/Stamp"], Ids(catalog.Producers("Cap")));
        Assert.Null(catalog.Find(field.Key));
    }

    // 無い製品・無い工程
    [Fact]
    public void Unknown_IsEmpty()
    {
        var catalog = Catalog(true);

        Assert.Empty(catalog.Producers("Nope"));
        Assert.Empty(catalog.Consumers("Nope"));
        Assert.Null(catalog.Find(new ProcessKey("Nope", "Nope")));
    }
}
