namespace YuukaDev.FactoryPlanner.Core.Tests;

public class RecipeUsageTests
{
    // 素材の並び（出てきた順）: Ore, Melt, Fume, Flux, Water, Gel, Slag
    private static readonly Dataset Data = TestData.MakeDataset(
        TestData.MakeBuilding("Smelter", 6,
            TestData.MakeRecipe("Smelt", 300, "Ore:12", "Melt:9, Fume:6"),
            TestData.MakeRecipe("SmeltRich", 200, "Ore:9, Flux:1", "Melt:10", unlocked: false),
            TestData.MakeRecipe("SmeltMaybe", 600, "Ore:1", "Melt:1", unlocked: null)),
        TestData.MakeBuilding("Vent", 0, TestData.MakeRecipe("VentFume", 200, "Fume:15", "", disposal: true)),
        TestData.MakeBuilding("Mixer", 2, TestData.MakeRecipe("Mix", 240, "Water:10, Gel:0", "Melt:?, Gel:6")),
        TestData.MakeBuilding("Idle", 1, TestData.MakeRecipe("IdleOnly", 100, "Ore:1", "Slag:1", unlocked: false)),
        TestData.MakeBuilding("Lab", 5, TestData.MakeRecipe("Refine", 600, "Melt:2", "Gel:1")) with { IsUnlocked = false });

    private static (string, int, int)[] Rows(ImmutableArray<ProductUsage> rows) =>
        rows.Select(row => (row.Product.Id, row.MadeBy, row.UsedBy)).ToArray();

    private static (string, int)[] Rows(ImmutableArray<BuildingUsage> rows) =>
        rows.Select(row => (row.Building.Id, row.RecipeCount)).ToArray();

    private static Dataset Sample() => DatasetReader.Read(Path.Combine(AppContext.BaseDirectory, "sample"));

    // 量が決まっていない出力（Melt:?）と，量が 0 の入力（Gel:0）も「ある」．ID は大文字・小文字を区別する．
    [Fact]
    public void MakesAndUses_IgnoreQuantity()
    {
        var mix = Data.FindBuilding("Mixer")!.Recipes[0];
        Assert.True(RecipeUsage.Makes(mix, "Melt"));
        Assert.True(RecipeUsage.Uses(mix, "Gel"));
        Assert.True(RecipeUsage.Makes(mix, "Gel"));
        Assert.False(RecipeUsage.Makes(mix, "Water"));
        Assert.False(RecipeUsage.Uses(mix, "Melt"));
        Assert.False(RecipeUsage.Makes(mix, "melt"));
    }

    // 解放済みだけ: 未解放のレシピと建物を数えない（不明は数える）．どちらも 0 の素材（Flux, Slag）は出さない．
    [Fact]
    public void Products_UnlockedOnly()
    {
        Assert.Equal(
            [("Ore", 0, 2), ("Melt", 3, 0), ("Fume", 1, 1), ("Water", 0, 1), ("Gel", 1, 1)],
            Rows(RecipeUsage.Products(Data, unlockedOnly: true)));
    }

    // 絞らないとき: 全部の素材を，全部のレシピで数える．
    [Fact]
    public void Products_All()
    {
        Assert.Equal(
            [("Ore", 0, 4), ("Melt", 4, 1), ("Fume", 1, 1), ("Flux", 0, 1), ("Water", 0, 1), ("Gel", 2, 1), ("Slag", 1, 0)],
            Rows(RecipeUsage.Products(Data, unlockedOnly: false)));
    }

    // 同じ素材を作って使うレシピ（Mix の Gel）は，両方に 1 ずつ入る．同じ側に 2 回あっても 1 と数える．
    [Fact]
    public void Products_RecipeThatMakesAndUses_CountsBoth()
    {
        var data = TestData.MakeDataset(TestData.MakeBuilding("Loop", 1,
            TestData.MakeRecipe("Regrow", 100, "Gel:1", "Gel:2"),
            TestData.MakeRecipe("Twice", 100, "", "Gel:1, Gel:2")));

        Assert.Equal([("Gel", 2, 1)], Rows(RecipeUsage.Products(data, unlockedOnly: true)));
    }

    // どのレシピにも出てこない素材は，絞らないときだけ，0 と 0 で出る．
    [Fact]
    public void Products_Unused_ListedOnlyWhenNotFiltering()
    {
        var orphan = new Product("Orphan", LocalizedNames.Empty, ProductKind.Unknown, ModId: null, Icon: null);
        var data = new Dataset(null, Data.FormatVersion, null, "test", null, [], [], [.. Data.Products, orphan], Data.Buildings, []);

        Assert.Equal(("Orphan", 0, 0), Rows(RecipeUsage.Products(data, unlockedOnly: false))[^1]);
        Assert.DoesNotContain(RecipeUsage.Products(data, unlockedOnly: true), row => row.Product.Id == "Orphan");
    }

    // 建物: 解放済みだけのときは未解放の建物を出さず，解放済みのレシピだけを数える．レシピが 0 でも建物は出す．
    [Fact]
    public void Buildings_FollowUnlockedOnly()
    {
        Assert.Equal(
            [("Smelter", 2), ("Vent", 1), ("Mixer", 1), ("Idle", 0)],
            Rows(RecipeUsage.Buildings(Data, unlockedOnly: true)));
        Assert.Equal(
            [("Smelter", 3), ("Vent", 1), ("Mixer", 1), ("Idle", 1), ("Lab", 1)],
            Rows(RecipeUsage.Buildings(Data, unlockedOnly: false)));
    }

    // 解放が不明（null）の建物は，解放済みだけのときも出し，そのレシピも数える．はっきり未解放（false）の建物だけを外す．
    [Fact]
    public void Buildings_UnknownUnlock_IsListed()
    {
        var data = TestData.MakeDataset(
            TestData.MakeBuilding("Maybe", 1, TestData.MakeRecipe("Hum", 100, "", "X:1")) with { IsUnlocked = null },
            TestData.MakeBuilding("Locked", 1, TestData.MakeRecipe("Buzz", 100, "", "X:1")) with { IsUnlocked = false });

        Assert.Equal([("Maybe", 1)], Rows(RecipeUsage.Buildings(data, unlockedOnly: true)));
        Assert.Equal([("X", 1, 0)], Rows(RecipeUsage.Products(data, unlockedOnly: true)));
        Assert.Equal([("Maybe", 1), ("Locked", 1)], Rows(RecipeUsage.Buildings(data, unlockedOnly: false)));
        Assert.Equal([("X", 2, 0)], Rows(RecipeUsage.Products(data, unlockedOnly: false)));
    }

    // 建物ごとの数の合計は，レシピの一覧の行の数と同じ．
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Buildings_Sum_EqualsAllPairs(bool unlockedOnly)
    {
        foreach (var data in new[] { Data, Sample() })
        {
            Assert.Equal(RecipeCandidates.All(data, unlockedOnly).Length,
                RecipeUsage.Buildings(data, unlockedOnly).Sum(row => row.RecipeCount));
        }
    }

    // 見本のデータ（解放済みだけ）．
    [Fact]
    public void Sample_UnlockedOnly()
    {
        Assert.Equal(
            [
                ("Sample_Ore", 0, 2), ("Sample_Fuel", 0, 2), ("Sample_Melt", 1, 1), ("Sample_Dross", 1, 0),
                ("Sample_Fume", 1, 1), ("Sample_Plate", 1, 1), ("Sample_Part", 1, 0), ("Sample_Haze", 1, 0),
                ("Sample_Water", 0, 2), ("Sample_Steam", 1, 1), ("Sample_Torque", 1, 1), ("Sample_Gel", 1, 0),
                ("Sample_Lump", 1, 0),
            ],
            Rows(RecipeUsage.Products(Sample(), unlockedOnly: true)));
        Assert.Equal(8, RecipeUsage.Buildings(Sample(), unlockedOnly: true).Length);
    }
}
