using YuukaDev.FactoryPlanner.Core.Chains;

namespace YuukaDev.FactoryPlanner.Core.Tests.Chains;

/// <summary>農場と畜産を，自動で組む工程にする（架空のデータ）．</summary>
public class FarmProcessesTests
{
    private static Rational R(decimal value) => Rational.FromDecimal(value);

    private static Crop MakeCrop(string id, string? product, bool unlocked = true) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, unlocked, product, DaysToGrow: 30,
            MinFertilityPercent: 0, RequiresGreenhouse: false);

    private static FarmCrop Row(string crop, decimal yield, decimal water, decimal fertility) =>
        new(crop, R(yield), R(water), R(fertility));

    private static readonly ImmutableArray<BuildCostItem> Cost = [new BuildCostItem("Plank", 3)];

    private static Farm MakeFarm(string id, bool irrigation, bool unlocked, params FarmCrop[] rows) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, unlocked, Workers: 5, Cost, IsGreenhouse: false, irrigation,
            FertilityReplenishPercentPerDay: 2, YieldMultiplierPercent: 100, DemandsMultiplierPercent: 100,
            "Water", RainWaterPerDay: 1, EvaporationPerDay: 1, [.. rows]);

    private static AnimalFarm Coop(bool unlocked = true, decimal born = 5, AnimalFlow? produced = null) =>
        new("Coop", LocalizedNames.Empty, ModId: null, Icon: null, unlocked, Workers: 2, Cost, Capacity: 100,
            new AnimalFlow("Grain", R(0.5m)), new AnimalFlow("Water", R(0.2m)), produced, new AnimalFlow("Meat", 2), R(born));

    private static FarmingData Farming() => new(
        [
            MakeCrop("Grain", "Grain"), MakeCrop("Herb", "Herb", unlocked: false), MakeCrop("Fallow", null),
            MakeCrop("Dust", "Dust"), MakeCrop("Berry", "Berry"),
        ],
        [
            MakeFarm("Field", irrigation: true, unlocked: true,
                Row("Dust", 0, 1, 1), Row("Fallow", 10, 0, 0), Row("Grain", 50, 0.4m, 1.0m), Row("Herb", 10, 0.1m, 0.5m)),
            MakeFarm("Dry", irrigation: false, unlocked: true, Row("Grain", 50, 0.4m, 1.0m)),
            MakeFarm("Glass", irrigation: true, unlocked: false, Row("Berry", 20, 0.2m, 0.5m), Row("Grain", 80, 0.4m, 1.0m)),
        ],
        [new Fertilizer("Compost", 4, 90), new Fertilizer("Useless", 0, 90)],
        [Coop(produced: new AnimalFlow("Egg", R(0.1m)))],
        SameCropFertilityPenaltyPercent: 50, ReplenishAbove100Percent: null, CropSlots: 4,
        YieldMultiplierPercent: 100, WaterMultiplierPercent: 100);

    private static Dataset MakeDataset(FarmingData? farming, params Building[] buildings) =>
        new(folderPath: null, formatVersion: DatasetFields.CurrentFormatVersion, exportedAtUtc: null, gameName: "test",
            gameVersion: null, languages: [], mods: [], products: [], buildings: [.. buildings], warnings: [])
        {
            Farming = farming,
        };

    // 穀物を粉にする機械と，水をくむ機械（600 tick = 1 か月）
    private static readonly Building Mill =
        TestData.MakeBuilding("Mill", 3, TestData.MakeRecipe("Mill", 600, "Grain:10", "Flour:5"));

    private static readonly Building Pump = TestData.MakeBuilding("Pump", 1, TestData.MakeRecipe("Pump", 600, "", "Water:100"));

    private static Dataset Data => MakeDataset(Farming(), Mill, Pump);

    private static ImmutableArray<ChainProcess> Processes => FarmProcesses.Build(Data);

    private static ChainProcess Find(string building, string recipe) =>
        Processes.Single(process => process.Key == new ProcessKey(building, recipe));

    private static ProcessKey Key(string building, string crop, string? fertilizer = null) =>
        new(building, FarmProcesses.CropRecipeId(crop, fertilizer));

    // レシピの ID は "crop:X" か "crop:X+fert:Y"
    [Fact]
    public void CropRecipeId_RoundTrips()
    {
        Assert.Equal("crop:Grain", FarmProcesses.CropRecipeId("Grain", null));
        Assert.Equal("crop:Grain+fert:Compost", FarmProcesses.CropRecipeId("Grain", "Compost"));

        Assert.True(FarmProcesses.TryParseCrop("crop:Grain", out var crop, out var fertilizer));
        Assert.Equal(("Grain", null), (crop, fertilizer));
        Assert.True(FarmProcesses.TryParseCrop("crop:Grain+fert:Compost", out crop, out fertilizer));
        Assert.Equal(("Grain", "Compost"), (crop, fertilizer));
    }

    // 作物の工程でない ID は false
    [Theory]
    [InlineData("animals")]
    [InlineData("Mill")]
    [InlineData("")]
    [InlineData("crop:")]
    [InlineData("crop:+fert:Compost")]
    [InlineData("crop:Grain+fert:")]
    [InlineData("Crop:Grain")]
    public void TryParseCrop_RejectsOthers(string recipeId) =>
        Assert.False(FarmProcesses.TryParseCrop(recipeId, out _, out _));

    // 農場の順 → 作物の順 → 肥料なし → 肥料の順，続けて畜産．製品の無い作物，収量 0，使えない肥料，肥料に対応しない農場の肥料は作らない
    [Fact]
    public void Build_ListsUsableCombinationsInDataOrder()
    {
        Assert.Equal(
            [
                Key("Field", "Grain"), Key("Field", "Grain", "Compost"), Key("Field", "Herb"), Key("Field", "Herb", "Compost"),
                Key("Dry", "Grain"),
                Key("Glass", "Grain"), Key("Glass", "Grain", "Compost"), Key("Glass", "Berry"), Key("Glass", "Berry", "Compost"),
                new ProcessKey("Coop", FarmProcesses.AnimalsRecipeId),
            ],
            Processes.Select(process => process.Key));
        Assert.All(Processes, process => Assert.False(process.IsMachineRecipe));
    }

    // 1 面あたり月あたりの量．同じ作物が続く増加は数えない（数えれば，収量は 25 にならない）
    [Fact]
    public void CropProcess_UsesOneFieldWithoutSameCropPenalty()
    {
        var none = Find("Field", "crop:Grain");
        Assert.Equal([new ChainRate("Water", 12)], none.Inputs);
        Assert.Equal([new ChainRate("Grain", 25)], none.Outputs);
        Assert.Equal(5, none.Workers);
        Assert.Equal(Cost, none.BuildCost!.Value);
        Assert.True(none.IsUnlocked);

        // 目標は肥料の上限 90．要る肥沃度 = 1 − 10 × 2 ÷ 100 = 0.8，量 = 0.8 × 30 ÷ 4
        var fertilized = Find("Field", "crop:Grain+fert:Compost");
        Assert.Equal([new ChainRate("Water", 12), new ChainRate("Compost", 6)], fertilized.Inputs);
        Assert.Equal([new ChainRate("Grain", 45)], fertilized.Outputs);
    }

    // 水やりに対応しない農場は，水が入力に無い
    [Fact]
    public void CropProcess_WithoutIrrigation_HasNoInputs()
    {
        var dry = Find("Dry", "crop:Grain");

        Assert.Empty(dry.Inputs);
        Assert.Equal([new ChainRate("Grain", 25)], dry.Outputs);
    }

    // 農場か作物が未解放なら，工程は未解放
    [Fact]
    public void CropProcess_Unlocked_NeedsBothFarmAndCrop()
    {
        Assert.False(Find("Field", "crop:Herb").IsUnlocked);
        Assert.False(Find("Glass", "crop:Grain").IsUnlocked);
        Assert.True(Find("Field", "crop:Grain").IsUnlocked);
    }

    // 畜産: えさと水は飼える数の分．と畜は，生まれた分だけ
    [Fact]
    public void AnimalProcess_IsFullCapacity()
    {
        var coop = Find("Coop", "animals");

        Assert.Equal([new ChainRate("Grain", 50), new ChainRate("Water", 20)], coop.Inputs);
        Assert.Equal([new ChainRate("Meat", 10), new ChainRate("Egg", 10)], coop.Outputs);
        Assert.Equal(2, coop.Workers);
        Assert.Equal(Cost, coop.BuildCost!.Value);
        Assert.True(coop.IsUnlocked);
    }

    // とれる製品が無い畜産は，と畜だけ．何も出ない畜産は，工程にしない．未解放はそのまま
    [Fact]
    public void AnimalProcess_Variants()
    {
        var plain = FarmProcesses.Build(MakeDataset(Farming() with { AnimalFarms = [Coop(unlocked: false)] }));
        var coop = plain.Single(process => process.Key.BuildingId == "Coop");
        Assert.Equal(["Meat"], coop.Outputs.Select(rate => rate.ProductId));
        Assert.False(coop.IsUnlocked);

        var nothing = FarmProcesses.Build(MakeDataset(Farming() with { AnimalFarms = [Coop(born: 0)] }));
        Assert.DoesNotContain(nothing, process => process.Key.BuildingId == "Coop");
    }

    // 農場の情報が無ければ空
    [Fact]
    public void Build_WithoutFarming_IsEmpty() => Assert.Empty(FarmProcesses.Build(MakeDataset(null, Mill)));

    // 一覧には農場の工程も入る．既定は，解放済みで，1 面あたりの量が多いもの
    [Fact]
    public void Catalog_IncludesFarmProcesses()
    {
        var catalog = ProcessCatalog.FromDataset(Data, unlockedOnly: true);

        Assert.Equal([Key("Field", "Grain", "Compost"), Key("Field", "Grain"), Key("Dry", "Grain")],
            catalog.Producers("Grain").Select(process => process.Key));
        Assert.Empty(catalog.Producers("Herb"));
        Assert.Contains(catalog.Consumers("Water"), process => process.Key == Key("Field", "Grain"));
        Assert.NotNull(catalog.Find(Key("Glass", "Berry")));
        Assert.Equal(new ProcessKey("Coop", "animals"), Assert.Single(catalog.Producers("Egg")).Key);

        var all = ProcessCatalog.FromDataset(Data, unlockedOnly: false);
        Assert.Equal(
            [Key("Field", "Grain", "Compost"), Key("Field", "Grain"), Key("Dry", "Grain"),
                Key("Glass", "Grain", "Compost"), Key("Glass", "Grain")],
            all.Producers("Grain").Select(process => process.Key));
    }

    // 1 台あたりの量が同じなら，機械の工程が農場より先
    [Fact]
    public void Catalog_MachinesComeBeforeFarms()
    {
        var maker = TestData.MakeBuilding("Maker", 0, TestData.MakeRecipe("Maker", 600, "", "Grain:25"));
        var catalog = ProcessCatalog.FromDataset(MakeDataset(Farming(), maker), unlockedOnly: true);

        Assert.Equal(
            [Key("Field", "Grain", "Compost"), new ProcessKey("Maker", "Maker"), Key("Field", "Grain"), Key("Dry", "Grain")],
            catalog.Producers("Grain").Select(process => process.Key));
    }

    private static ChainInput Input(params (string Product, ProcessKey Key)[] choices) =>
        new([new ChainTarget("Flour", 10)],
            choices.ToImmutableSortedDictionary(c => c.Product, c => c.Key, StringComparer.Ordinal));

    // 作物 → 加工の機械の鎖が解けて，計画では農場が手入力の箱になる
    [Fact]
    public void Chain_FromCropToMachine()
    {
        var catalog = ProcessCatalog.FromDataset(Data, unlockedOnly: true);
        var input = Input(("Grain", Key("Field", "Grain", "Compost")));

        var result = ChainSolver.Solve(catalog, input);

        Assert.True(result.IsSolved);
        Assert.Empty(result.Issues);
        Assert.Equal([new ProcessKey("Mill", "Mill"), Key("Field", "Grain", "Compost")], result.Steps.Select(s => s.Process.Key));
        Assert.Equal(new Rational(4, 9), result.Steps[1].Machines);
        Assert.Equal(1, result.Steps[1].Built);
        Assert.Equal([new ChainFlow("Water", new Rational(16, 3)), new ChainFlow("Compost", new Rational(8, 3))], result.External);
        Assert.Equal(11, result.Totals.Workers);

        var plan = ChainToPlan.Append(Plan.Empty, result, key => "農場 " + key.BuildingId);

        var manual = Assert.IsType<ManualNode>(plan.FindNode("n2"));
        Assert.Equal("農場 Field", manual.Title);
        Assert.Equal(["Water", "Compost"], manual.Inputs.Select(row => row.ProductId));
        Assert.Equal([new ManualItem("Grain", 20)], manual.Outputs);
        Assert.IsType<MachineNode>(plan.FindNode("n1"));
        Assert.Equal([new PlanLink(new PortRef("n2", "Grain"), new PortRef("n1", "Grain"))], plan.Links);
    }

    // 農場を替える: その作物がある農場だけ入れ替わる．ほかの選択と目標は変わらない
    [Fact]
    public void ReplaceFarm_ChangesFarmOfCropChoices()
    {
        var input = Input(("Grain", Key("Field", "Grain")), ("Herb", Key("Field", "Herb")),
            ("Flour", new ProcessKey("Mill", "Mill")), ("Meat", new ProcessKey("Coop", "animals")));

        var replaced = FarmProcesses.ReplaceFarm(input, Data, "Glass", fertilizerChange: false, fertilizerProductId: null);

        Assert.Equal(Key("Glass", "Grain"), replaced.Choices["Grain"]);
        Assert.Equal(Key("Field", "Herb"), replaced.Choices["Herb"]);
        Assert.Equal(new ProcessKey("Mill", "Mill"), replaced.Choices["Flour"]);
        Assert.Equal(new ProcessKey("Coop", "animals"), replaced.Choices["Meat"]);
        Assert.Equal(input.Targets, replaced.Targets);
    }

    // 肥料を替える・外す
    [Fact]
    public void ReplaceFarm_ChangesFertilizer()
    {
        var input = Input(("Grain", Key("Field", "Grain")), ("Herb", Key("Field", "Herb")));

        var added = FarmProcesses.ReplaceFarm(input, Data, null, fertilizerChange: true, "Compost");
        Assert.Equal(Key("Field", "Grain", "Compost"), added.Choices["Grain"]);
        Assert.Equal(Key("Field", "Herb", "Compost"), added.Choices["Herb"]);

        var removed = FarmProcesses.ReplaceFarm(added, Data, null, fertilizerChange: true, null);
        Assert.Equal(input, removed);

        // fertilizerChange が偽なら，肥料はそのままで農場だけ替わる
        var moved = FarmProcesses.ReplaceFarm(added, Data, "Glass", fertilizerChange: false, null);
        Assert.Equal(Key("Glass", "Grain", "Compost"), moved.Choices["Grain"]);
    }

    // 組が無いもの（肥料に対応しない農場，データに無い農場や肥料）は，そのまま．変わらなければ同じインスタンス
    [Theory]
    [InlineData("Dry", true, "Compost")]
    [InlineData("Gone", false, null)]
    [InlineData(null, true, "Gone")]
    [InlineData(null, false, "Compost")]
    [InlineData("Field", false, null)]
    public void ReplaceFarm_WithoutSuchProcess_KeepsInput(string? farm, bool fertilizerChange, string? fertilizer)
    {
        var input = Input(("Grain", Key("Field", "Grain")));

        Assert.Same(input, FarmProcesses.ReplaceFarm(input, Data, farm, fertilizerChange, fertilizer));
    }

    // 水を処理する選択は，水を使わない農場へは替えない
    [Fact]
    public void ReplaceFarm_KeepsChoiceWhenNewProcessDoesNotHandleTheProduct()
    {
        var input = Input(("Water", Key("Field", "Grain")));

        Assert.Same(input, FarmProcesses.ReplaceFarm(input, Data, "Dry", fertilizerChange: false, null));
    }

    // 農場の情報が無ければ，そのまま
    [Fact]
    public void ReplaceFarm_WithoutFarming_KeepsInput()
    {
        var input = Input(("Grain", Key("Field", "Grain")));

        Assert.Same(input, FarmProcesses.ReplaceFarm(input, MakeDataset(null, Mill), "Glass", false, null));
    }
}
