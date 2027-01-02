namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>集落のデータの組み立て（架空のデータ）．</summary>
public class SettlementAssemblerTests
{
    private const string Power = "Sample_Power";

    private static readonly DateTime ExportedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private static readonly string[] ProductIds =
        ["Sample_Bread", "Sample_Potato", "Sample_Water", "Sample_Waste", "Sample_Pill", "Sample_Syrup", "Sample_Trash"];

    // 集落だけの読み取りの結果．製品は見本の 7 つと，電力
    private static RawSnapshot MakeSnapshot(RawSettlement? settlement)
    {
        var snapshot = new RawSnapshot { GameName = "見本のゲーム", GameVersion = "1.0", Language = "ja-JP", Settlement = settlement };
        foreach (var id in ProductIds)
        {
            snapshot.Products.Add(new RawProduct { Id = id, Kind = "countable", ModId = "sample-mod", Name = id });
        }

        snapshot.Products.Add(new RawProduct { Id = Power, IsElectricity = true });
        return snapshot;
    }

    // 需要 2 つと区分 1 つだけの集落．要素は，テストごとに足す
    private static RawSettlement BaseSettlement()
    {
        var settlement = new RawSettlement();
        settlement.Needs.Add(new RawPopNeed { Id = "Sample_FoodNeed", Kind = "food" });
        settlement.Needs.Add(new RawPopNeed { Id = "Sample_WaterNeed", Kind = "other" });
        settlement.FoodCategories.Add(new RawFoodCategory { Id = "Sample_Carb" });
        return settlement;
    }

    private static RawFood Food(string productId = "Sample_Bread", string categoryId = "Sample_Carb", decimal amount = 3m) =>
        new() { ProductId = productId, CategoryId = categoryId, PerHundredPopsPerMonth = amount, Unity = 0.5m };

    private static RawSettlementModule Module(string id = "Sample_Pump", string needId = "Sample_WaterNeed") => new()
    {
        Id = id,
        ModId = "sample-mod",
        NeedId = needId,
        InputProductId = "Sample_Water",
        InputPerPopPerMonth = 0.05m,
    };

    private static RawHospital Hospital(string id = "Sample_Clinic", params string[] supplies)
    {
        var hospital = new RawHospital { Id = id, ModId = "sample-mod", NeedId = "Sample_WaterNeed", PerHundredPopsPerMonth = 0.5m };
        hospital.SupplyProductIds.AddRange(supplies.Length > 0 ? supplies : ["Sample_Pill"]);
        return hospital;
    }

    private static AssembledDataset Assemble(RawSnapshot snapshot) => DatasetAssembler.Assemble(snapshot, ExportedAt);

    private static (SettlementDto Settlement, AssembledDataset Result) AssembleSettlement(RawSettlement settlement)
    {
        var result = Assemble(MakeSnapshot(settlement));
        Assert.NotNull(result.Dataset.Settlement);
        return (result.Dataset.Settlement, result);
    }

    private static IEnumerable<string> ProductsOf(AssembledDataset result) => result.Dataset.Products.Select(product => product.Id);

    // 集落が読めていなければ，項目を作らない
    [Fact]
    public void Settlement_NotRead_IsNull() => Assert.Null(Assemble(MakeSnapshot(null)).Dataset.Settlement);

    // 全部読めずに中身が空なら，項目を作らない（区分やごみの量だけでは，作らない）
    [Fact]
    public void Settlement_Empty_IsNull()
    {
        var raw = new RawSettlement { LandfillProductId = "Sample_Trash", LandfillPerPopPerMonth = 0.03m };
        raw.FoodCategories.Add(new RawFoodCategory { Id = "Sample_Carb" });
        raw.Needs.Add(new RawPopNeed { Id = "" });

        var result = Assemble(MakeSnapshot(raw));

        Assert.Null(result.Dataset.Settlement);
        Assert.Empty(result.Dataset.Products);
        Assert.Single(result.Notes);
        Assert.Null(Assemble(MakeSnapshot(new RawSettlement())).Dataset.Settlement);
    }

    // 値と名前は写す．知らない種類は other にする
    [Fact]
    public void Needs_AreCopied_UnknownKindBecomesOther()
    {
        var raw = new RawSettlement();
        raw.Needs.Add(new RawPopNeed
        {
            Id = "Sample_B", Name = "見本の需要", EnglishName = "Sample need", Kind = "sample-unknown",
            Unity = 1.5m, ConsumptionMultiplier = 0.8m, UnityMultiplier = 1.25m,
        });
        raw.Needs.Add(new RawPopNeed { Id = "Sample_A", Kind = "healthcare" });
        raw.Needs.Add(new RawPopNeed { Id = "Sample_C", Kind = "food" });

        var needs = AssembleSettlement(raw).Settlement.Needs;

        Assert.Equal(new[] { "Sample_A", "Sample_B", "Sample_C" }, needs.Select(need => need.Id));
        Assert.Equal(new[] { "healthcare", "other", "food" }, needs.Select(need => need.Kind));
        Assert.Equal("見本の需要", needs[1].Names["ja-JP"]);
        Assert.Equal("Sample need", needs[1].Names["en-US"]);
        Assert.Equal(1.5m, needs[1].Unity);
        Assert.Equal(0.8m, needs[1].ConsumptionMultiplier);
        Assert.Equal(1.25m, needs[1].UnityMultiplier);
    }

    // 区分と食料の値は写し，食料は製品の ID の順にする
    [Fact]
    public void Foods_AreCopied_SortedByProduct()
    {
        var raw = BaseSettlement();
        raw.FoodCategories[0].Name = "見本の区分";
        raw.FoodCategories[0].HasHealthBenefit = true;
        raw.Foods.Add(Food("Sample_Potato"));
        raw.Foods.Add(Food("Sample_Bread", amount: 4.2m));

        var settlement = AssembleSettlement(raw).Settlement;

        var category = Assert.Single(settlement.FoodCategories);
        Assert.Equal("見本の区分", category.Names["ja-JP"]);
        Assert.True(category.HasHealthBenefit);
        Assert.Equal(new[] { "Sample_Bread", "Sample_Potato" }, settlement.Foods.Select(food => food.Product));
        Assert.Equal("Sample_Carb", settlement.Foods[0].Category);
        Assert.Equal(4.2m, settlement.Foods[0].PerHundredPopsPerMonth);
        Assert.Equal(0.5m, settlement.Foods[0].Unity);
    }

    // ID が空の要素は落とし，報告に書く
    [Fact]
    public void EmptyId_IsDropped()
    {
        var raw = BaseSettlement();
        raw.Needs.Add(new RawPopNeed { Id = "", Name = "無名の需要" });
        raw.FoodCategories.Add(new RawFoodCategory { Id = "" });
        raw.Foods.Add(Food(productId: ""));
        raw.Modules.Add(Module(id: ""));
        raw.Hospitals.Add(Hospital(id: ""));
        raw.Housing.Add(new RawHousing { Id = "" });

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Equal(2, settlement.Needs.Count);
        Assert.Single(settlement.FoodCategories);
        Assert.Empty(settlement.Foods);
        Assert.Empty(settlement.Modules);
        Assert.Empty(settlement.Hospitals);
        Assert.Empty(settlement.Housing);
        Assert.Equal(6, result.Notes.Count);
    }

    // 同じ ID の 2 つ目からあとは落とし，報告に書く
    [Fact]
    public void DuplicateId_KeepsFirst()
    {
        var raw = BaseSettlement();
        raw.Needs.Add(new RawPopNeed { Id = "Sample_FoodNeed", Kind = "other" });
        raw.FoodCategories.Add(new RawFoodCategory { Id = "Sample_Carb", HasHealthBenefit = true });
        raw.Foods.Add(Food(amount: 1m));
        raw.Foods.Add(Food(amount: 2m));
        raw.Modules.Add(Module());
        raw.Modules.Add(Module());
        raw.Hospitals.Add(Hospital());
        raw.Hospitals.Add(Hospital());
        raw.Housing.Add(new RawHousing { Id = "Sample_House", Capacity = 10 });
        raw.Housing.Add(new RawHousing { Id = "Sample_House", Capacity = 20 });

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Equal("food", settlement.Needs.Single(need => need.Id == "Sample_FoodNeed").Kind);
        Assert.False(Assert.Single(settlement.FoodCategories).HasHealthBenefit);
        Assert.Equal(1m, Assert.Single(settlement.Foods).PerHundredPopsPerMonth);
        Assert.Single(settlement.Modules);
        Assert.Single(settlement.Hospitals);
        Assert.Equal(10, Assert.Single(settlement.Housing).Capacity);
        Assert.Equal(6, result.Notes.Count);
    }

    // 製品が一覧に無い食料と，区分が無い食料は落とす
    [Theory]
    [InlineData("Sample_Missing", "Sample_Carb")]
    [InlineData(Power, "Sample_Carb")]
    [InlineData("Sample_Bread", "Sample_NoCategory")]
    public void Food_WithUnknownReference_IsDropped(string productId, string categoryId)
    {
        var raw = BaseSettlement();
        raw.Foods.Add(Food(productId, categoryId));

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Empty(settlement.Foods);
        Assert.Contains(productId, Assert.Single(result.Notes));
        Assert.Empty(result.Dataset.Products);
    }

    // 量が 0 以下の食料・病院は落とす
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void FoodAndHospital_WithNonPositiveAmount_AreDropped(int amount)
    {
        var raw = BaseSettlement();
        raw.Foods.Add(Food(amount: amount));
        var hospital = Hospital();
        hospital.PerHundredPopsPerMonth = amount;
        raw.Hospitals.Add(hospital);

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Empty(settlement.Foods);
        Assert.Empty(settlement.Hospitals);
        Assert.Equal(2, result.Notes.Count);
        Assert.Empty(result.Dataset.Products);
    }

    // 施設の値と名前は写し，ID の順にする．出す製品が無ければ output は無い
    [Fact]
    public void Modules_AreCopied_SortedById()
    {
        var raw = BaseSettlement();
        var withOutput = Module("Sample_B");
        withOutput.Name = "見本の給水施設";
        withOutput.IsUnlocked = true;
        withOutput.OutputProductId = "Sample_Waste";
        withOutput.OutputPerPopPerMonth = 0.04m;
        raw.Modules.Add(withOutput);
        raw.Modules.Add(Module("Sample_A"));

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Equal(new[] { "Sample_A", "Sample_B" }, settlement.Modules.Select(module => module.Id));
        Assert.Null(settlement.Modules[0].Output);
        var module = settlement.Modules[1];
        Assert.Equal("見本の給水施設", module.Names["ja-JP"]);
        Assert.Equal("sample-mod", module.Mod);
        Assert.True(module.IsUnlocked);
        Assert.Equal("Sample_WaterNeed", module.Need);
        Assert.Equal("Sample_Water", module.Input!.Product);
        Assert.Equal(0.05m, module.Input.PerPopPerMonth);
        Assert.Equal("Sample_Waste", module.Output!.Product);
        Assert.Equal(0.04m, module.Output.PerPopPerMonth);
        Assert.Equal(0m, module.ElectricityKwPerPop);
        Assert.Empty(result.Notes);
    }

    // 電力の施設は input を作らず，電力の量に入れる．入れる製品は，一覧に無くてもよい
    [Theory]
    [InlineData(Power)]
    [InlineData("Sample_NotListedPower")]
    public void Module_Electricity_GoesToElectricityKw(string inputProductId)
    {
        var raw = BaseSettlement();
        var module = Module();
        module.InputProductId = inputProductId;
        module.InputIsElectricity = true;
        module.InputPerPopPerMonth = 0.27m;
        raw.Modules.Add(module);

        var (settlement, result) = AssembleSettlement(raw);

        var assembled = Assert.Single(settlement.Modules);
        Assert.Null(assembled.Input);
        Assert.Equal(0.27m, assembled.ElectricityKwPerPop);
        Assert.Empty(result.Dataset.Products);
        Assert.Empty(result.Notes);
    }

    // 製品が一覧に無い施設（入れる・出す）と，需要が無い施設は落とす
    [Theory]
    [InlineData("Sample_Missing", null, "Sample_WaterNeed")]
    [InlineData("Sample_Water", "Sample_Missing", "Sample_WaterNeed")]
    [InlineData("Sample_Water", null, "Sample_NoNeed")]
    public void Module_WithUnknownReference_IsDropped(string input, string? output, string needId)
    {
        var raw = BaseSettlement();
        var module = Module(needId: needId);
        module.InputProductId = input;
        module.OutputProductId = output;
        module.OutputPerPopPerMonth = 0.04m;
        raw.Modules.Add(module);

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Empty(settlement.Modules);
        Assert.Contains("Sample_Pump", Assert.Single(result.Notes));
        Assert.Empty(result.Dataset.Products);
    }

    // 入れる量も電力も 0 以下の施設は落とす
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, -1)]
    [InlineData(true, 0)]
    [InlineData(true, -1)]
    public void Module_WithNonPositiveInput_IsDropped(bool isElectricity, int amount)
    {
        var raw = BaseSettlement();
        var module = Module();
        module.InputIsElectricity = isElectricity;
        module.InputPerPopPerMonth = amount;
        raw.Modules.Add(module);

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Empty(settlement.Modules);
        Assert.Single(result.Notes);
    }

    // 出す量が 0 以下なら，output だけを外して，施設は残す
    [Fact]
    public void Module_WithNonPositiveOutput_LosesOnlyOutput()
    {
        var raw = BaseSettlement();
        var module = Module();
        module.OutputProductId = "Sample_Waste";
        module.OutputPerPopPerMonth = 0m;
        raw.Modules.Add(module);

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Null(Assert.Single(settlement.Modules).Output);
        Assert.Contains("Sample_Waste", Assert.Single(result.Notes));
        Assert.Equal(new[] { "Sample_Water" }, ProductsOf(result));
    }

    // 病院の値は写し，医療品は ID の順で重ねない
    [Fact]
    public void Hospitals_AreCopied_SuppliesSorted()
    {
        var raw = BaseSettlement();
        var hospital = Hospital("Sample_Clinic", "Sample_Syrup", "Sample_Pill", "Sample_Syrup");
        hospital.Name = "見本の病院";
        hospital.IsUnlocked = true;
        raw.Hospitals.Add(hospital);
        raw.Hospitals.Add(Hospital("Sample_Annex"));

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Equal(new[] { "Sample_Annex", "Sample_Clinic" }, settlement.Hospitals.Select(item => item.Id));
        var clinic = settlement.Hospitals[1];
        Assert.Equal("見本の病院", clinic.Names["ja-JP"]);
        Assert.Equal("sample-mod", clinic.Mod);
        Assert.True(clinic.IsUnlocked);
        Assert.Equal("Sample_WaterNeed", clinic.Need);
        Assert.Equal(0.5m, clinic.PerHundredPopsPerMonth);
        Assert.Equal(new[] { "Sample_Pill", "Sample_Syrup" }, clinic.Supplies);
        Assert.Empty(result.Notes);
    }

    // 病院の医療品は，一覧に無いものだけを外す
    [Fact]
    public void Hospital_UnknownSupply_IsRemoved()
    {
        var raw = BaseSettlement();
        raw.Hospitals.Add(Hospital("Sample_Clinic", "Sample_Missing", "Sample_Pill"));

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Equal(new[] { "Sample_Pill" }, Assert.Single(settlement.Hospitals).Supplies);
        Assert.Contains("Sample_Missing", Assert.Single(result.Notes));
    }

    // 医療品が 1 つも残らない病院と，需要が無い病院は落とす
    [Fact]
    public void Hospital_WithoutSuppliesOrNeed_IsDropped()
    {
        var raw = BaseSettlement();
        raw.Hospitals.Add(Hospital("Sample_NoSupply", "Sample_Missing"));
        var noNeed = Hospital("Sample_NoNeed");
        noNeed.NeedId = "Sample_Nothing";
        raw.Hospitals.Add(noNeed);

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Empty(settlement.Hospitals);
        Assert.Contains(result.Notes, note => note.Contains("Sample_NoSupply"));
        Assert.Contains(result.Notes, note => note.Contains("Sample_NoNeed"));
        Assert.Empty(result.Dataset.Products);
    }

    // 住宅の増加率は，需要が無い行だけを外して，住宅は残す．並びは需要の ID の順で，負の値も通す
    [Fact]
    public void Housing_UnknownNeedRows_AreRemoved()
    {
        var raw = BaseSettlement();
        var house = new RawHousing { Id = "Sample_House", ModId = "sample-mod", Name = "見本の住宅", Capacity = 80, IsUnlocked = true };
        house.NeedsIncreases.Add(new RawNeedIncrease { NeedId = "Sample_WaterNeed", Percent = -5m });
        house.NeedsIncreases.Add(new RawNeedIncrease { NeedId = "Sample_Nothing", Percent = 10m });
        house.NeedsIncreases.Add(new RawNeedIncrease { NeedId = "Sample_FoodNeed", Percent = 20m });
        var later = new RawUnityIncrease { Percent = -25m };
        later.NeedIds.AddRange(["Sample_WaterNeed", "Sample_FoodNeed"]);
        var broken = new RawUnityIncrease { Percent = 50m };
        broken.NeedIds.AddRange(["Sample_FoodNeed", "Sample_Unknown"]);
        var earlier = new RawUnityIncrease { Percent = 15m };
        earlier.NeedIds.Add("Sample_FoodNeed");
        house.UnityIncreases.AddRange([later, broken, earlier]);
        raw.Housing.Add(house);

        var (settlement, result) = AssembleSettlement(raw);

        var housing = Assert.Single(settlement.Housing);
        Assert.Equal("見本の住宅", housing.Names["ja-JP"]);
        Assert.Equal("sample-mod", housing.Mod);
        Assert.Equal(80, housing.Capacity);
        Assert.True(housing.IsUnlocked);
        Assert.Equal(new[] { ("Sample_FoodNeed", 20m), ("Sample_WaterNeed", -5m) },
            housing.NeedsIncreases.Select(row => (row.Need, row.Percent)));
        Assert.Equal(new[] { 15m, -25m }, housing.UnityIncreases.Select(row => row.Percent));
        Assert.Equal(new[] { "Sample_FoodNeed", "Sample_WaterNeed" }, housing.UnityIncreases[1].Needs);
        Assert.Equal(2, result.Notes.Count);
        Assert.Contains(result.Notes, note => note.Contains("Sample_Nothing"));
        Assert.Contains(result.Notes, note => note.Contains("Sample_Unknown"));
    }

    // ごみは，製品が一覧にあり，量が正のときだけ書く
    [Fact]
    public void Landfill_IsCopied_AndCountsAsProduct()
    {
        var raw = BaseSettlement();
        raw.LandfillProductId = "Sample_Trash";
        raw.LandfillPerPopPerMonth = 0.03m;

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Equal("Sample_Trash", settlement.LandfillProduct);
        Assert.Equal(0.03m, settlement.LandfillPerPopPerMonth);
        Assert.Equal(new[] { "Sample_Trash" }, ProductsOf(result));
        Assert.Empty(result.Notes);
    }

    // ごみの製品が一覧に無ければ，製品は書かず，報告に書く．量はそのまま
    [Theory]
    [InlineData("Sample_Missing")]
    [InlineData(Power)]
    public void Landfill_UnknownProduct_IsOmitted(string productId)
    {
        var raw = BaseSettlement();
        raw.LandfillProductId = productId;
        raw.LandfillPerPopPerMonth = 0.03m;

        var (settlement, result) = AssembleSettlement(raw);

        Assert.Null(settlement.LandfillProduct);
        Assert.Equal(0.03m, settlement.LandfillPerPopPerMonth);
        Assert.Contains(productId, Assert.Single(result.Notes));
        Assert.Empty(result.Dataset.Products);
    }

    // ごみの量は，無いか 0 以下なら書かない
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public void Landfill_NonPositiveAmount_IsOmitted(int? amount)
    {
        var raw = BaseSettlement();
        raw.LandfillPerPopPerMonth = amount;

        Assert.Null(AssembleSettlement(raw).Settlement.LandfillPerPopPerMonth);
    }

    // 人口は，0 以上ならそのまま写し，無いか負なら書かない
    [Theory]
    [InlineData(1234L, 1234L)]
    [InlineData(0L, 0L)]
    [InlineData(null, null)]
    [InlineData(-1L, null)]
    public void CurrentPopulation_IsCopied_WhenNotNegative(long? raw, long? expected)
    {
        var settlement = BaseSettlement();
        settlement.CurrentPopulation = raw;

        Assert.Equal(expected, AssembleSettlement(settlement).Settlement.CurrentPopulation);
    }

    // 集落で使う製品は，名前を付けて products に入れる．レシピと重なっても 1 つ
    [Fact]
    public void SettlementProducts_AreIncluded()
    {
        var raw = BaseSettlement();
        raw.Foods.Add(Food("Sample_Potato"));
        var module = Module();
        module.OutputProductId = "Sample_Waste";
        module.OutputPerPopPerMonth = 0.04m;
        raw.Modules.Add(module);
        raw.Hospitals.Add(Hospital("Sample_Clinic", "Sample_Pill", "Sample_Syrup"));
        var snapshot = MakeSnapshot(raw);
        var recipe = new RawRecipe { Id = "r", DurationTicks = 200 };
        recipe.Outputs.Add(new RawItem { ProductId = "Sample_Water", Quantity = 1 });
        var building = new RawBuilding { Id = "Sample_Well" };
        building.Recipes.Add(recipe);
        snapshot.Buildings.Add(building);

        var result = Assemble(snapshot);

        Assert.Equal(new[] { "Sample_Pill", "Sample_Potato", "Sample_Syrup", "Sample_Waste", "Sample_Water" }, ProductsOf(result));
        Assert.Equal("Sample_Potato", result.Dataset.Products[1].Names["ja-JP"]);
        Assert.Empty(result.Notes);
    }

    // アイコンは，製品・建物のあとに，施設・病院・住宅の順で割り当てる．絵の無いものには割り当てない
    [Fact]
    public void Icons_AreAllocated_ForModulesHospitalsHousing()
    {
        var raw = BaseSettlement();
        var module = Module("sample_water");   // 製品 Sample_Water と，大文字・小文字だけが違う
        module.IconPath = "Sample/Icons/Module";
        raw.Modules.Add(module);
        raw.Modules.Add(Module("Sample_Plain"));
        var hospital = Hospital();
        hospital.IconPath = "Sample/Icons/Hospital";
        raw.Hospitals.Add(hospital);
        raw.Housing.Add(new RawHousing { Id = "Sample_House", IconPath = "Sample/Icons/House" });
        var snapshot = MakeSnapshot(raw);
        snapshot.Products.Single(product => product.Id == "Sample_Water").IconPath = "Sample/Icons/Water";

        var result = Assemble(snapshot);

        var settlement = result.Dataset.Settlement!;
        Assert.Equal(new[] { null, "sample_water~2.png" }, settlement.Modules.Select(item => item.Icon));
        Assert.Equal("Sample_Clinic.png", Assert.Single(settlement.Hospitals).Icon);
        Assert.Equal("Sample_House.png", Assert.Single(settlement.Housing).Icon);
        Assert.Equal(new[] { "Sample_Water.png", "sample_water~2.png", "Sample_Clinic.png", "Sample_House.png" },
            result.Icons.Select(icon => icon.FileName));
        Assert.Equal(new[] { "Sample/Icons/Water", "Sample/Icons/Module", "Sample/Icons/Hospital", "Sample/Icons/House" },
            result.Icons.Select(icon => icon.SourcePath));
    }

    // 渡す順が違っても，同じ dataset.json になる
    [Fact]
    public void Settlement_IsDeterministic()
    {
        static string Write(bool reversed)
        {
            var raw = BaseSettlement();
            raw.FoodCategories.Add(new RawFoodCategory { Id = "Sample_Meat" });
            raw.Foods.Add(Food("Sample_Potato"));
            raw.Foods.Add(Food("Sample_Bread", "Sample_Meat"));
            raw.Modules.Add(Module("Sample_B"));
            raw.Modules.Add(Module("Sample_A"));
            raw.Hospitals.Add(Hospital("Sample_D", "Sample_Syrup", "Sample_Pill"));
            raw.Hospitals.Add(Hospital("Sample_C"));
            var first = new RawUnityIncrease { Percent = 10m };
            first.NeedIds.AddRange(["Sample_WaterNeed", "Sample_FoodNeed"]);
            var second = new RawUnityIncrease { Percent = 20m };
            second.NeedIds.Add("Sample_FoodNeed");
            var house = new RawHousing { Id = "Sample_F" };
            house.UnityIncreases.AddRange([first, second]);
            raw.Housing.Add(house);
            raw.Housing.Add(new RawHousing { Id = "Sample_E" });
            if (reversed)
            {
                raw.Needs.Reverse();
                raw.FoodCategories.Reverse();
                raw.Foods.Reverse();
                raw.Modules.Reverse();
                raw.Hospitals.Reverse();
                raw.Housing.Reverse();
                house.UnityIncreases.Reverse();
            }

            return DatasetJsonWriter.Write(Assemble(MakeSnapshot(raw)).Dataset);
        }

        Assert.Equal(Write(reversed: false), Write(reversed: true));
    }
}
