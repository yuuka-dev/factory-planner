namespace YuukaDev.FactoryPlanner.Core.Tests;

public class RecipeCandidatesTests
{
    private static readonly Dataset Data = TestData.MakeDataset(
        TestData.MakeBuilding("Smelter", 6,
            TestData.MakeRecipe("Smelt", 300, "Ore:12", "Melt:9, Fume:6"),
            TestData.MakeRecipe("SmeltRich", 200, "Ore:9", "Melt:10", unlocked: false),
            TestData.MakeRecipe("SmeltMaybe", 600, "Ore:1", "Melt:1", unlocked: null)),
        TestData.MakeBuilding("Vent", 0, TestData.MakeRecipe("VentFume", 200, "Fume:15", "Haze:5", disposal: true)),
        TestData.MakeBuilding("Mixer", 2, TestData.MakeRecipe("Mix", 240, "Water:10", "Melt:?, Gel:6")),
        TestData.MakeBuilding("Turbine", 1, TestData.MakeRecipe("Spin", 100, "Steam:4", "Torque:500!")),
        TestData.MakeBuilding("Lab", 5, TestData.MakeRecipe("Refine", 600, "Melt:2", "Gel:1")) with { IsUnlocked = false });

    private static Rational R(long n, long d = 1) => new(n, d);
    private static string[] Ids(ImmutableArray<RecipeCandidate> candidates) => candidates.Select(c => $"{c.Building.Id}/{c.Recipe.Id}").ToArray();
    private static string[] Ids(ImmutableArray<BuildingRecipe> all) => all.Select(c => $"{c.Building.Id}/{c.Recipe.Id}").ToArray();

    // テストの出力へ写された見本（csproj の設定）
    private static Dataset Sample() => DatasetReader.Read(Path.Combine(AppContext.BaseDirectory, "sample"));

    // 作るレシピ: 解放済みだけ．不明（null）は残す．量が決まっていないものは入れない
    [Fact]
    public void Producers_UnlockedOnly()
    {
        var found = RecipeCandidates.Producers(Data, "Melt", unlockedOnly: true);
        Assert.Equal(["Smelter/Smelt", "Smelter/SmeltMaybe"], Ids(found));
        Assert.Equal(R(18), found[0].PerMachine);
        Assert.Equal(R(1), found[1].PerMachine);
    }

    // 解放済みに絞らないとき
    [Fact]
    public void Producers_All()
    {
        var found = RecipeCandidates.Producers(Data, "Melt", unlockedOnly: false);
        Assert.Equal(["Smelter/Smelt", "Smelter/SmeltRich", "Smelter/SmeltMaybe"], Ids(found));
        Assert.Equal(R(30), found[1].PerMachine);
    }

    // 使うレシピ: 捨てるレシピも入る．解放されていない建物のレシピは，絞ると外れる
    [Fact]
    public void Consumers()
    {
        Assert.Equal(["Vent/VentFume"], Ids(RecipeCandidates.Consumers(Data, "Fume", unlockedOnly: true)));
        Assert.Equal(R(45), RecipeCandidates.Consumers(Data, "Fume", unlockedOnly: true)[0].PerMachine);
        Assert.Empty(RecipeCandidates.Consumers(Data, "Melt", unlockedOnly: true));
        Assert.Equal(["Lab/Refine"], Ids(RecipeCandidates.Consumers(Data, "Melt", unlockedOnly: false)));
    }

    // isRate の量は，そのまま
    [Fact]
    public void Producers_RateItem() => Assert.Equal(R(500), RecipeCandidates.Producers(Data, "Torque", unlockedOnly: true)[0].PerMachine);

    // 無い製品
    [Fact]
    public void UnknownProduct_HasNoCandidates()
    {
        Assert.Empty(RecipeCandidates.Producers(Data, "Nope", unlockedOnly: false));
        Assert.Empty(RecipeCandidates.Consumers(Data, "Nope", unlockedOnly: false));
    }

    // 同じ側に 2 回出る製品は，量を足して数える（箱の口の量と同じになる）．片方でも不明なら，入れない
    [Fact]
    public void SameProductTwice_IsSummed()
    {
        var data = TestData.MakeDataset(TestData.MakeBuilding("Press", 1,
            TestData.MakeRecipe("Twin", 300, "A:2, A:3", "B:1, B:5!"),
            TestData.MakeRecipe("Vague", 300, "A:2, A:?", "B:?, B:1")));

        var consumer = Assert.Single(RecipeCandidates.Consumers(data, "A", unlockedOnly: false));
        var producer = Assert.Single(RecipeCandidates.Producers(data, "B", unlockedOnly: false));
        Assert.Equal("Twin", consumer.Recipe.Id);
        Assert.Equal("Twin", producer.Recipe.Id);
        Assert.Equal(R(10), consumer.PerMachine);   // (2 + 3) × 600 ÷ 300
        Assert.Equal(R(7), producer.PerMachine);    // 1 × 600 ÷ 300 + 5（isRate はそのまま）

        var ports = PortLookup.Describe(new MachineNode("n1", "Press", "Twin", 1, 0, 0), data);
        Assert.Equal(ports.Find(PortDirection.Input, "A")!.PerMachine, consumer.PerMachine);
        Assert.Equal(ports.Find(PortDirection.Output, "B")!.PerMachine, producer.PerMachine);
    }

    // 並びは ID の順ではなく，データセットの中の順．建物が解放済みかどうか不明（null）でも，外さない
    [Fact]
    public void Order_FollowsTheDataset_AndUnknownBuildingIsKept()
    {
        var data = TestData.MakeDataset(
            TestData.MakeBuilding("Zeta", 1, TestData.MakeRecipe("Z2", 600, "", "X:1"), TestData.MakeRecipe("Z1", 600, "", "X:1"))
                with { IsUnlocked = null },
            TestData.MakeBuilding("Alpha", 1, TestData.MakeRecipe("A1", 600, "", "X:1")));

        Assert.Equal(["Zeta/Z2", "Zeta/Z1", "Alpha/A1"], Ids(RecipeCandidates.Producers(data, "X", unlockedOnly: true)));
    }

    // 対象の製品の量が 0 のレシピは，作る側にも使う側にも入れない．同じ建物の，量が正のレシピは入る
    [Fact]
    public void ZeroAmount_IsNotACandidate()
    {
        var data = TestData.MakeDataset(TestData.MakeBuilding("Press", 1,
            TestData.MakeRecipe("Empty", 300, "A:0", "B:0"),
            TestData.MakeRecipe("Full", 300, "A:2", "B:1")));

        Assert.Equal(["Press/Full"], Ids(RecipeCandidates.Consumers(data, "A", unlockedOnly: false)));
        Assert.Equal(["Press/Full"], Ids(RecipeCandidates.Producers(data, "B", unlockedOnly: false)));
    }

    // 解放済みだけ: 解放されていないと分かっている建物とレシピを外す．並びはデータセットの中の順
    [Fact]
    public void All_UnlockedOnly_SkipsLockedBuildingsAndRecipes()
    {
        var all = RecipeCandidates.All(Sample(), unlockedOnly: true);

        Assert.Equal(
            [
                "SampleSmelter/SampleSmeltOre",
                "SampleCaster/SampleCastPlate",
                "SampleBench/SamplePartFromPlate",
                "SampleVent/SampleVentFume",
                "SampleBoiler/SampleBoil",
                "SampleTurbine/SampleSpin",
                "SampleDynamo/SampleGenerate",
                "SampleMixer/SampleMixGel",
            ],
            Ids(all));
    }

    // 解放済みに絞らないときは，全部の組がデータセットの中の順で出る
    [Fact]
    public void All_IncludingLocked_ListsEverythingInDatasetOrder()
    {
        var all = RecipeCandidates.All(Sample(), unlockedOnly: false);

        Assert.Equal(
            [
                "SampleSmelter/SampleSmeltOre",
                "SampleSmelter/SampleSmeltOreRich",
                "SampleCaster/SampleCastPlate",
                "SampleBench/SamplePartFromPlate",
                "SampleVent/SampleVentFume",
                "SampleBoiler/SampleBoil",
                "SampleTurbine/SampleSpin",
                "SampleDynamo/SampleGenerate",
                "SampleMixer/SampleMixGel",
                "SampleLab/SampleRefinePart",
            ],
            Ids(all));
    }

    // 建物が解放されていないと分かっているときは，中のレシピが解放済みでも外す
    [Fact]
    public void All_UnlockedOnly_SkipsLockedBuildingEvenIfItsRecipeIsUnlocked()
    {
        var data = TestData.MakeDataset(
            TestData.MakeBuilding("Lab", 1, TestData.MakeRecipe("Open", 600, "", "X:1")) with { IsUnlocked = false },
            TestData.MakeBuilding("Shop", 1, TestData.MakeRecipe("Also", 600, "", "X:1")));

        Assert.Equal(["Shop/Also"], Ids(RecipeCandidates.All(data, unlockedOnly: true)));
        Assert.Equal(["Lab/Open", "Shop/Also"], Ids(RecipeCandidates.All(data, unlockedOnly: false)));
    }

    // 解放されたかどうかが書いていない（不明の）建物とレシピは，絞っても外さない
    [Fact]
    public void All_UnknownUnlockState_IsKept()
    {
        var data = TestData.MakeDataset(
            TestData.MakeBuilding("Zeta", 1,
                    TestData.MakeRecipe("Z2", 600, "", "X:1", unlocked: null),
                    TestData.MakeRecipe("Z1", 600, "", "X:1"))
                with { IsUnlocked = null },
            TestData.MakeBuilding("Alpha", 1, TestData.MakeRecipe("A1", 600, "", "X:1", unlocked: null)));

        Assert.Equal(["Zeta/Z2", "Zeta/Z1", "Alpha/A1"], Ids(RecipeCandidates.All(data, unlockedOnly: true)));
    }
}
