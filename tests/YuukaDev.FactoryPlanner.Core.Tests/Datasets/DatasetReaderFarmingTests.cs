namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>農場・作物・肥料・畜産（<c>farming</c>）の読み込み（架空のデータ）．</summary>
public class DatasetReaderFarmingTests
{
    // 全部の項目が入ったデータ．製品・名前・数はすべて架空
    private const string Full = """
        { "formatVersion": 1,
          "products": [ { "id": "Water" }, { "id": "Grain" }, { "id": "Plate" }, { "id": "Manure" }, { "id": "Feed" }, { "id": "Egg" }, { "id": "Meat" } ],
          "farming": {
            "crops": [
              { "id": "Fallow", "names": { "ja-JP": "休ませる" }, "mod": "m1", "isUnlocked": true, "daysToGrow": 30, "minFertilityPercent": 0, "requiresGreenhouse": false },
              { "id": "GrainCrop", "names": { "ja-JP": "穀物" }, "icon": "GrainCrop.png", "mod": "m1", "isUnlocked": false,
                "product": "Grain", "daysToGrow": 60, "minFertilityPercent": 20, "requiresGreenhouse": true } ],
            "farms": [
              { "id": "Field", "names": { "ja-JP": "畑" }, "icon": "Field.png", "mod": "m1", "isUnlocked": true, "workers": 12,
                "buildCost": [ { "product": "Plate", "quantity": 40 } ],
                "isGreenhouse": true, "hasIrrigationAndFertilizer": true,
                "fertilityReplenishPercentPerDay": 1.5, "yieldMultiplierPercent": 125, "demandsMultiplierPercent": 110,
                "waterProduct": "Water", "rainWaterPerDay": 0.5, "evaporationPerDay": 0.2,
                "crops": [ { "crop": "GrainCrop", "yield": 12.5, "waterPerDay": 1.2, "fertilityPercentPerDay": 0.4 } ] } ],
            "fertilizers": [ { "product": "Manure", "fertilityPercentPerQuantity": 2.5, "maxFertilityPercent": 140 } ],
            "animalFarms": [
              { "id": "Coop", "names": { "ja-JP": "小屋" }, "icon": "Coop.png", "mod": "m1", "isUnlocked": true, "workers": 3,
                "buildCost": [], "capacity": 500,
                "food": { "product": "Feed", "perAnimalPerMonth": 0.03 },
                "water": { "product": "Water", "perAnimalPerMonth": 0.04 },
                "produced": { "product": "Egg", "perAnimalPerMonth": 0.02 },
                "carcass": { "product": "Meat", "perAnimal": 1.5 },
                "bornPer100PerMonth": 2 } ],
            "sameCropFertilityPenaltyPercent": 50,
            "replenishAbove100Percent": 200,
            "cropDemandAbove100Percent": 150,
            "cropSlots": 4,
            "yieldMultiplierPercent": 90,
            "waterMultiplierPercent": 120 } }
        """;

    // 使える作物・農場の行・畜産の形（テストで，一部だけを差し替える）
    private const string GoodFarmNumbers = """
        "fertilityReplenishPercentPerDay": 1, "yieldMultiplierPercent": 100, "demandsMultiplierPercent": 100,
        "rainWaterPerDay": 0, "evaporationPerDay": 0
        """;

    private const string GoodAnimal = """
        "capacity": 10, "food": { "product": "Feed", "perAnimalPerMonth": 1 }, "water": { "product": "Water", "perAnimalPerMonth": 1 },
        "carcass": { "product": "Meat", "perAnimal": 1 }, "bornPer100PerMonth": 1
        """;

    // farming の中身（body）だけを差し替えたデータを読む．製品は，決まった架空のもの
    private static Dataset Parse(string body) => DatasetReader.Parse($$"""
        { "formatVersion": 1,
          "products": [ { "id": "Water" }, { "id": "Grain" }, { "id": "Plate" }, { "id": "Feed" }, { "id": "Meat" } ],
          "farming": { {{body}} } }
        """);

    private static FarmingData Data(Dataset dataset) => Assert.IsType<FarmingData>(dataset.Farming);

    // 肥沃度の消費が負の行（肥沃度を戻す作物）は，警告なしで読む
    [Fact]
    public void FarmCrop_NegativeFertility_IsRead()
    {
        var dataset = Parse($$"""
            "crops": [ { "id": "Fallow", "daysToGrow": 30, "minFertilityPercent": 0, "requiresGreenhouse": false } ],
            "farms": [ { "id": "Field", "isGreenhouse": false, "hasIrrigationAndFertilizer": false, {{GoodFarmNumbers}},
                         "crops": [ { "crop": "Fallow", "yield": 0, "waterPerDay": 0.5, "fertilityPercentPerDay": -0.25 } ] } ]
            """);

        var row = Assert.Single(Assert.Single(Data(dataset).Farms).Crops);
        Assert.Equal(Rational.FromDecimal(-0.25m), row.FertilityPercentPerDay);
        Assert.Empty(dataset.Warnings);
    }

    // 100% を超えたときの消費の倍率は，あれば読み，無ければ null
    [Fact]
    public void CropDemandAbove100_IsRead_OrNull()
    {
        Assert.Equal(Rational.FromDecimal(150m), Data(DatasetReader.Parse(Full)).CropDemandAbove100Percent);
        Assert.Null(Data(Parse("\"crops\": []")).CropDemandAbove100Percent);
    }

    // farming が無ければ null で，警告も無い
    [Fact]
    public void NoFarming_IsNull()
    {
        var dataset = DatasetReader.Parse("""{ "formatVersion": 1 }""");

        Assert.Null(dataset.Farming);
        Assert.Empty(dataset.Warnings);
    }

    // farming がオブジェクトでなければ，情報なしにして警告する
    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    public void FarmingNotObject_IsNullWithWarning(string value)
    {
        var dataset = DatasetReader.Parse($$"""{ "formatVersion": 1, "farming": {{value}} }""");

        Assert.Null(dataset.Farming);
        Assert.Single(dataset.Warnings);
    }

    // 中身が空なら，配列は空，定数は不明，倍率は 100（警告なし）
    [Fact]
    public void EmptyFarming_UsesDefaults()
    {
        var dataset = DatasetReader.Parse("""{ "formatVersion": 1, "farming": {} }""");

        Assert.Empty(dataset.Warnings);
        var data = Data(dataset);
        Assert.Empty(data.Crops);
        Assert.Empty(data.Farms);
        Assert.Empty(data.Fertilizers);
        Assert.Empty(data.AnimalFarms);
        Assert.Null(data.SameCropFertilityPenaltyPercent);
        Assert.Null(data.ReplenishAbove100Percent);
        Assert.Null(data.CropSlots);
        Assert.Equal((Rational)100, data.YieldMultiplierPercent);
        Assert.Equal((Rational)100, data.WaterMultiplierPercent);
    }

    // 全部そろった例は，どの値も読める
    [Fact]
    public void Full_ReadsEveryField()
    {
        var dataset = DatasetReader.Parse(Full);

        Assert.Empty(dataset.Warnings);
        var data = Data(dataset);

        var fallow = data.Crops[0];
        Assert.Equal("Fallow", fallow.Id);
        Assert.Null(fallow.ProductId);
        Assert.Null(fallow.Icon);
        var crop = data.Crops[1];
        Assert.Equal("穀物", crop.Names.Resolve("ja-JP", crop.Id));
        Assert.Equal(("m1", "GrainCrop.png", false, "Grain", 60), (crop.ModId, crop.Icon, crop.IsUnlocked, crop.ProductId, crop.DaysToGrow));
        Assert.Equal((Rational)20, crop.MinFertilityPercent);
        Assert.True(crop.RequiresGreenhouse);

        var farm = Assert.Single(data.Farms);
        Assert.Equal("畑", farm.Names.Resolve("ja-JP", farm.Id));
        Assert.Equal(("Field", "m1", "Field.png", true, 12), (farm.Id, farm.ModId, farm.Icon, farm.IsUnlocked, farm.Workers));
        Assert.Equal([new BuildCostItem("Plate", 40)], farm.BuildCost!.Value);
        Assert.True(farm.IsGreenhouse);
        Assert.True(farm.HasIrrigationAndFertilizer);
        Assert.Equal(new Rational(3, 2), farm.FertilityReplenishPercentPerDay);
        Assert.Equal((Rational)125, farm.YieldMultiplierPercent);
        Assert.Equal((Rational)110, farm.DemandsMultiplierPercent);
        Assert.Equal("Water", farm.WaterProductId);
        Assert.Equal(new Rational(1, 2), farm.RainWaterPerDay);
        Assert.Equal(new Rational(1, 5), farm.EvaporationPerDay);
        Assert.Equal(new FarmCrop("GrainCrop", new Rational(25, 2), new Rational(6, 5), new Rational(2, 5)), Assert.Single(farm.Crops));

        Assert.Equal(new Fertilizer("Manure", new Rational(5, 2), 140), Assert.Single(data.Fertilizers));

        var animal = Assert.Single(data.AnimalFarms);
        Assert.Equal("小屋", animal.Names.Resolve("ja-JP", animal.Id));
        Assert.Equal(("Coop", "m1", "Coop.png", true, 3), (animal.Id, animal.ModId, animal.Icon, animal.IsUnlocked, animal.Workers));
        Assert.Empty(animal.BuildCost!.Value);
        Assert.Equal(500, animal.Capacity);
        Assert.Equal(new AnimalFlow("Feed", new Rational(3, 100)), animal.Food);
        Assert.Equal(new AnimalFlow("Water", new Rational(1, 25)), animal.Water);
        Assert.Equal(new AnimalFlow("Egg", new Rational(1, 50)), animal.Produced);
        Assert.Equal(new AnimalFlow("Meat", new Rational(3, 2)), animal.Carcass);
        Assert.Equal((Rational)2, animal.BornPer100PerMonth);

        Assert.Equal((Rational)50, data.SameCropFertilityPenaltyPercent);
        Assert.Equal((Rational)200, data.ReplenishAbove100Percent);
        Assert.Equal(4, data.CropSlots);
        Assert.Equal((Rational)90, data.YieldMultiplierPercent);
        Assert.Equal((Rational)120, data.WaterMultiplierPercent);
    }

    // icon は，項目が無くても null でも，アイコン無しとして読む
    [Theory]
    [InlineData("")]
    [InlineData(""" "icon": null, """)]
    public void Icon_MissingOrNull_IsNoIcon(string icon)
    {
        var dataset = Parse($$"""
            "crops": [ { "id": "C", {{icon}} "daysToGrow": 1, "minFertilityPercent": 0 } ],
            "farms": [ { "id": "F", {{icon}} {{GoodFarmNumbers}} } ],
            "animalFarms": [ { "id": "A", {{icon}} {{GoodAnimal}} } ]
            """);

        Assert.Empty(dataset.Warnings);
        var data = Data(dataset);
        Assert.Null(Assert.Single(data.Crops).Icon);
        var farm = Assert.Single(data.Farms);
        Assert.Null(farm.Icon);
        Assert.Null(farm.BuildCost);
        Assert.Null(farm.Workers);
        Assert.Null(farm.WaterProductId);
        Assert.Empty(farm.Crops);
        var animal = Assert.Single(data.AnimalFarms);
        Assert.Null(animal.Icon);
        Assert.Null(animal.Produced);
    }

    // 作物: おかしいものは 1 件につき警告 1 件で読み飛ばし，ほかは残る
    [Theory]
    [InlineData("""{ "daysToGrow": 1, "minFertilityPercent": 0 }""")]
    [InlineData("""{ "id": "", "daysToGrow": 1, "minFertilityPercent": 0 }""")]
    [InlineData("""{ "id": "Ok", "daysToGrow": 9, "minFertilityPercent": 0 }""")]
    [InlineData("""{ "id": "Bad", "product": "Nothing", "daysToGrow": 1, "minFertilityPercent": 0 }""")]
    [InlineData("""{ "id": "Bad", "product": "", "daysToGrow": 1, "minFertilityPercent": 0 }""")]
    [InlineData("""{ "id": "Bad", "product": 5, "daysToGrow": 1, "minFertilityPercent": 0 }""")]
    [InlineData("""{ "id": "Bad", "daysToGrow": 0, "minFertilityPercent": 0 }""")]
    [InlineData("""{ "id": "Bad", "daysToGrow": -1, "minFertilityPercent": 0 }""")]
    [InlineData("""{ "id": "Bad", "daysToGrow": 1.5, "minFertilityPercent": 0 }""")]
    [InlineData("""{ "id": "Bad", "minFertilityPercent": 0 }""")]
    [InlineData("""{ "id": "Bad", "daysToGrow": 1, "minFertilityPercent": -1 }""")]
    [InlineData("""{ "id": "Bad", "daysToGrow": 1 }""")]
    public void BadCrop_IsSkippedWithWarning(string bad)
    {
        var dataset = Parse($$"""
            "crops": [ { "id": "Ok", "product": "Grain", "daysToGrow": 2, "minFertilityPercent": 5 }, {{bad}} ]
            """);

        var crop = Assert.Single(Data(dataset).Crops);
        Assert.Equal(("Ok", "Grain", 2), (crop.Id, crop.ProductId, crop.DaysToGrow));
        Assert.Single(dataset.Warnings);
    }

    // 農場: 値がおかしいものは 1 件につき警告 1 件で読み飛ばし，ほかは残る
    [Theory]
    [InlineData("fertilityReplenishPercentPerDay")]
    [InlineData("yieldMultiplierPercent")]
    [InlineData("demandsMultiplierPercent")]
    [InlineData("rainWaterPerDay")]
    [InlineData("evaporationPerDay")]
    public void Farm_BadNumber_IsSkippedWithWarning(string name)
    {
        var negative = GoodFarmNumbers.Replace($"\"{name}\":", $"\"{name}\": -1, \"ignored\":");
        var missing = GoodFarmNumbers.Replace($"\"{name}\":", "\"ignored\":");

        var dataset = Parse($$"""
            "farms": [ { "id": "Ok", {{GoodFarmNumbers}} }, { "id": "Negative", {{negative}} }, { "id": "Missing", {{missing}} } ]
            """);

        Assert.Equal("Ok", Assert.Single(Data(dataset).Farms).Id);
        Assert.Equal(2, dataset.Warnings.Length);
    }

    // 農場の ID が無いものと 2 つ目の同じ ID は読み飛ばす
    [Fact]
    public void Farm_BadId_IsSkippedWithWarning()
    {
        var dataset = Parse($$"""
            "farms": [ { {{GoodFarmNumbers}} }, { "id": "F", "workers": 1, {{GoodFarmNumbers}} }, { "id": "F", "workers": 2, {{GoodFarmNumbers}} } ]
            """);

        Assert.Equal(1, Assert.Single(Data(dataset).Farms).Workers);
        Assert.Equal(2, dataset.Warnings.Length);
    }

    // 農場の作物の行は，おかしい行だけを外す．農場は残り，警告は農場ごとに 1 件
    [Fact]
    public void Farm_BadCropRows_AreRemovedWithOneWarningPerFarm()
    {
        const string rows = """
            "crops": [
              { "crop": "C", "yield": 1, "waterPerDay": 2, "fertilityPercentPerDay": 3 },
              { "crop": "C", "yield": 9, "waterPerDay": 9, "fertilityPercentPerDay": 9 },
              { "crop": "Nothing", "yield": 1, "waterPerDay": 1, "fertilityPercentPerDay": 1 },
              { "yield": 1, "waterPerDay": 1, "fertilityPercentPerDay": 1 },
              { "crop": "D", "yield": -1, "waterPerDay": 1, "fertilityPercentPerDay": 1 },
              { "crop": "D", "yield": 1, "fertilityPercentPerDay": 1 },
              { "crop": "D", "yield": 1, "waterPerDay": 1, "fertilityPercentPerDay": "1" },
              5 ]
            """;

        var dataset = Parse($$"""
            "crops": [ { "id": "C", "daysToGrow": 1, "minFertilityPercent": 0 }, { "id": "D", "daysToGrow": 1, "minFertilityPercent": 0 } ],
            "farms": [ { "id": "F", {{GoodFarmNumbers}}, {{rows}} }, { "id": "G", {{GoodFarmNumbers}}, {{rows}} } ]
            """);

        var farms = Data(dataset).Farms;
        Assert.Equal(2, farms.Length);
        Assert.All(farms, farm => Assert.Equal(new FarmCrop("C", 1, 2, 3), Assert.Single(farm.Crops)));
        Assert.Equal(2, dataset.Warnings.Length);
    }

    // 水の製品が一覧に無ければ null にして警告する（農場は残す）
    [Theory]
    [InlineData("\"Nothing\"")]
    [InlineData("5")]
    public void Farm_UnknownWaterProduct_IsNull(string value)
    {
        var dataset = Parse($$"""
            "farms": [ { "id": "F", "waterProduct": {{value}}, {{GoodFarmNumbers}} } ]
            """);

        Assert.Null(Assert.Single(Data(dataset).Farms).WaterProductId);
        Assert.Single(dataset.Warnings);
    }

    // 建設コストがおかしければ，不明にして警告する（農場と畜産は残す）
    [Fact]
    public void BadBuildCost_IsUnknownWithWarning()
    {
        const string cost = """ "buildCost": [ { "product": "Nothing", "quantity": 1 } ], """;

        var dataset = Parse($$"""
            "farms": [ { "id": "F", {{cost}} {{GoodFarmNumbers}} } ],
            "animalFarms": [ { "id": "A", {{cost}} {{GoodAnimal}} } ]
            """);

        Assert.Null(Assert.Single(Data(dataset).Farms).BuildCost);
        Assert.Null(Assert.Single(Data(dataset).AnimalFarms).BuildCost);
        Assert.Equal(2, dataset.Warnings.Length);
    }

    // 肥料: おかしいものは 1 件につき警告 1 件で読み飛ばす．上がる肥沃度 0 は，割る数になるので使わない
    [Theory]
    [InlineData("""{ "fertilityPercentPerQuantity": 1, "maxFertilityPercent": 100 }""")]
    [InlineData("""{ "product": "Grain", "fertilityPercentPerQuantity": 9, "maxFertilityPercent": 100 }""")]
    [InlineData("""{ "product": "Nothing", "fertilityPercentPerQuantity": 1, "maxFertilityPercent": 100 }""")]
    [InlineData("""{ "product": "Water", "fertilityPercentPerQuantity": 0, "maxFertilityPercent": 100 }""")]
    [InlineData("""{ "product": "Water", "fertilityPercentPerQuantity": -1, "maxFertilityPercent": 100 }""")]
    [InlineData("""{ "product": "Water", "maxFertilityPercent": 100 }""")]
    [InlineData("""{ "product": "Water", "fertilityPercentPerQuantity": 1, "maxFertilityPercent": -1 }""")]
    [InlineData("""{ "product": "Water", "fertilityPercentPerQuantity": 1 }""")]
    public void BadFertilizer_IsSkippedWithWarning(string bad)
    {
        var dataset = Parse($$"""
            "fertilizers": [ { "product": "Grain", "fertilityPercentPerQuantity": 2, "maxFertilityPercent": 140 }, {{bad}} ]
            """);

        Assert.Equal(new Fertilizer("Grain", 2, 140), Assert.Single(Data(dataset).Fertilizers));
        Assert.Single(dataset.Warnings);
    }

    // 畜産: おかしいものは 1 件につき警告 1 件で読み飛ばし，ほかは残る．GoodAnimal の 1 か所だけを壊す
    [Theory]
    [InlineData("\"capacity\": 10", "\"capacity\": 0")]
    [InlineData("\"capacity\": 10", "\"capacity\": -1")]
    [InlineData("\"capacity\": 10", "\"capacity\": 1.5")]
    [InlineData("\"capacity\": 10", "\"ignored\": 10")]
    [InlineData("\"product\": \"Feed\"", "\"product\": \"Nothing\"")]
    [InlineData("\"food\":", "\"ignored\":")]
    [InlineData("\"product\": \"Water\", \"perAnimalPerMonth\": 1", "\"product\": \"Water\", \"perAnimalPerMonth\": -1")]
    [InlineData("\"water\":", "\"ignored\":")]
    [InlineData("\"product\": \"Meat\"", "\"product\": \"Nothing\"")]
    [InlineData("\"perAnimal\": 1", "\"perAnimal\": -1")]
    [InlineData("\"bornPer100PerMonth\": 1", "\"bornPer100PerMonth\": -1")]
    [InlineData("\"bornPer100PerMonth\": 1", "\"ignored\": 1")]
    public void BadAnimalFarm_IsSkippedWithWarning(string good, string bad)
    {
        Assert.Contains(good, GoodAnimal);
        var broken = GoodAnimal.Replace(good, bad);

        var dataset = Parse($$"""
            "animalFarms": [ { "id": "Ok", {{GoodAnimal}} }, { "id": "Bad", {{broken}} } ]
            """);

        Assert.Equal("Ok", Assert.Single(Data(dataset).AnimalFarms).Id);
        Assert.Single(dataset.Warnings);
    }

    // とれる製品だけがおかしい畜産は，produced なしで残す
    [Theory]
    [InlineData("""{ "product": "Nothing", "perAnimalPerMonth": 1 }""")]
    [InlineData("""{ "product": "Grain", "perAnimalPerMonth": -1 }""")]
    [InlineData("""{ "product": "Grain" }""")]
    [InlineData("5")]
    public void AnimalFarm_BadProduced_IsNullWithWarning(string produced)
    {
        var dataset = Parse($$"""
            "animalFarms": [ { "id": "A", "produced": {{produced}}, {{GoodAnimal}} } ]
            """);

        Assert.Null(Assert.Single(Data(dataset).AnimalFarms).Produced);
        Assert.Single(dataset.Warnings);
    }

    // 倍率は，おかしければ 100．定数は，おかしければ null．どちらも警告する
    [Fact]
    public void BadTopLevelValues_FallBackWithWarnings()
    {
        var dataset = Parse("""
            "sameCropFertilityPenaltyPercent": -1, "replenishAbove100Percent": "200", "cropSlots": 0,
            "yieldMultiplierPercent": -5, "waterMultiplierPercent": "x"
            """);

        var data = Data(dataset);
        Assert.Null(data.SameCropFertilityPenaltyPercent);
        Assert.Null(data.ReplenishAbove100Percent);
        Assert.Null(data.CropSlots);
        Assert.Equal((Rational)100, data.YieldMultiplierPercent);
        Assert.Equal((Rational)100, data.WaterMultiplierPercent);
        Assert.Equal(5, dataset.Warnings.Length);
    }
}
