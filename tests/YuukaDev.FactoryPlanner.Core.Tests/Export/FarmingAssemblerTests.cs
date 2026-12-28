namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>農場・作物・肥料・畜産のデータの組み立て（架空のデータ）．</summary>
public class FarmingAssemblerTests
{
    private const string Power = "Sample_Power";

    private static readonly DateTime ExportedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private static readonly string[] ProductIds =
        ["Sample_Brick", "Sample_Carcass", "Sample_Egg", "Sample_Feed", "Sample_Grain", "Sample_Manure", "Sample_Water"];

    // 農場の情報だけの読み取りの結果．製品は見本の 7 つと，電力
    private static RawSnapshot MakeSnapshot(RawFarming? farming)
    {
        var snapshot = new RawSnapshot { GameName = "見本のゲーム", GameVersion = "1.0", Language = "ja-JP", Farming = farming };
        foreach (var id in ProductIds)
        {
            snapshot.Products.Add(new RawProduct { Id = id, Kind = "countable", ModId = "sample-mod", Name = id });
        }

        snapshot.Products.Add(new RawProduct { Id = Power, IsElectricity = true });
        return snapshot;
    }

    private static RawCrop Crop(string id = "Sample_GrainCrop", string? productId = "Sample_Grain", int days = 60) =>
        new() { Id = id, ModId = "sample-mod", ProductId = productId, DaysToGrow = days };

    private static RawBuilding Building(string id) => new() { Id = id, ModId = "sample-mod", IsUnlocked = true, Workers = 4 };

    private static RawFarm Farm(string id = "Sample_Field", params RawFarmCrop[] crops)
    {
        var farm = new RawFarm { Building = Building(id), WaterProductId = "Sample_Water" };
        farm.Crops.AddRange(crops);
        return farm;
    }

    private static RawFarmCrop Row(string cropId = "Sample_GrainCrop", decimal yield = 10m, decimal water = 1m, decimal fertility = 0.5m) =>
        new() { CropId = cropId, Yield = yield, WaterPerDay = water, FertilityPercentPerDay = fertility };

    private static RawFertilizer Fertilizer(string productId = "Sample_Manure", decimal perQuantity = 2m) =>
        new() { ProductId = productId, FertilityPercentPerQuantity = perQuantity, MaxFertilityPercent = 140m };

    private static RawAnimalFarm AnimalFarm(string id = "Sample_Coop") => new()
    {
        Building = Building(id),
        Capacity = 500,
        FoodProductId = "Sample_Feed",
        FoodPerAnimalPerMonth = 0.03m,
        WaterProductId = "Sample_Water",
        WaterPerAnimalPerMonth = 0.04m,
        CarcassProductId = "Sample_Carcass",
        CarcassPerAnimal = 1m,
        BornPer100PerMonth = 2m,
    };

    private static AssembledDataset Assemble(RawSnapshot snapshot) => DatasetAssembler.Assemble(snapshot, ExportedAt);

    private static (FarmingDto Farming, AssembledDataset Result) AssembleFarming(RawFarming farming)
    {
        var result = Assemble(MakeSnapshot(farming));
        Assert.NotNull(result.Dataset.Farming);
        return (result.Dataset.Farming, result);
    }

    private static IEnumerable<string> ProductsOf(AssembledDataset result) => result.Dataset.Products.Select(product => product.Id);

    // 農場の情報が読めていなければ，項目を作らない
    [Fact]
    public void Farming_NotRead_IsNull() => Assert.Null(Assemble(MakeSnapshot(null)).Dataset.Farming);

    // 全部読めずに中身が空なら，項目を作らない（定数と倍率だけでは，作らない）
    [Fact]
    public void Farming_Empty_IsNull()
    {
        var result = Assemble(MakeSnapshot(new RawFarming { CropSlots = 4, YieldMultiplierPercent = 110m }));

        Assert.Null(result.Dataset.Farming);
        Assert.Empty(result.Notes);
    }

    // 定数と倍率は写す．分からない定数は書かず，倍率は 100
    [Fact]
    public void Constants_AreCopied()
    {
        var raw = new RawFarming
        {
            SameCropFertilityPenaltyPercent = 50m,
            ReplenishAbove100Percent = 200m,
            CropSlots = 4,
            YieldMultiplierPercent = 110m,
            WaterMultiplierPercent = 90m,
        };
        raw.Crops.Add(Crop());

        var (farming, _) = AssembleFarming(raw);

        Assert.Equal(50m, farming.SameCropFertilityPenaltyPercent);
        Assert.Equal(200m, farming.ReplenishAbove100Percent);
        Assert.Equal(4, farming.CropSlots);
        Assert.Equal(110m, farming.YieldMultiplierPercent);
        Assert.Equal(90m, farming.WaterMultiplierPercent);

        var unknown = new RawFarming();
        unknown.Fertilizers.Add(Fertilizer());
        var (bare, result) = AssembleFarming(unknown);
        Assert.Empty(bare.Crops);
        Assert.Null(bare.SameCropFertilityPenaltyPercent);
        Assert.Null(bare.ReplenishAbove100Percent);
        Assert.Null(bare.CropSlots);
        Assert.Equal(100m, bare.YieldMultiplierPercent);
        Assert.Equal(100m, bare.WaterMultiplierPercent);
        Assert.Empty(result.Notes);
    }

    // 作物の値と名前は写し，ID の順にする．製品の無い作物（休ませる枠）も残す
    [Fact]
    public void Crops_AreCopied_SortedById()
    {
        var raw = new RawFarming();
        var grain = Crop();
        grain.Name = "見本の穀物";
        grain.EnglishName = "Sample grain";
        grain.IsUnlocked = true;
        grain.MinFertilityPercent = 20m;
        grain.RequiresGreenhouse = true;
        raw.Crops.Add(grain);
        raw.Crops.Add(Crop("Sample_Fallow", productId: null));

        var (farming, result) = AssembleFarming(raw);

        Assert.Equal(new[] { "Sample_Fallow", "Sample_GrainCrop" }, farming.Crops.Select(crop => crop.Id));
        Assert.Null(farming.Crops[0].Product);
        var crop = farming.Crops[1];
        Assert.Equal("見本の穀物", crop.Names["ja-JP"]);
        Assert.Equal("Sample grain", crop.Names["en-US"]);
        Assert.Equal("sample-mod", crop.Mod);
        Assert.True(crop.IsUnlocked);
        Assert.Equal("Sample_Grain", crop.Product);
        Assert.Equal(60, crop.DaysToGrow);
        Assert.Equal(20m, crop.MinFertilityPercent);
        Assert.True(crop.RequiresGreenhouse);
        Assert.Equal(new[] { "Sample_Grain" }, ProductsOf(result));
        Assert.Empty(result.Notes);
    }

    // 製品が一覧に無い作物と，育つ日数が 0 以下の作物は落とす
    [Theory]
    [InlineData("Sample_Missing", 60)]
    [InlineData(Power, 60)]
    [InlineData("Sample_Grain", 0)]
    [InlineData("Sample_Grain", -1)]
    [InlineData(null, 0)]
    public void Crop_Unusable_IsDropped(string? productId, int days)
    {
        var raw = new RawFarming();
        raw.Crops.Add(Crop(productId: productId, days: days));

        var result = Assemble(MakeSnapshot(raw));

        Assert.Null(result.Dataset.Farming);
        Assert.Contains("Sample_GrainCrop", Assert.Single(result.Notes));
        Assert.Empty(result.Dataset.Products);
    }

    // ID が空の要素は落とし，報告に書く
    [Fact]
    public void EmptyId_IsDropped()
    {
        var raw = new RawFarming();
        raw.Crops.Add(Crop(id: ""));
        raw.Farms.Add(Farm(id: ""));
        raw.Fertilizers.Add(Fertilizer(productId: ""));
        raw.AnimalFarms.Add(AnimalFarm(id: ""));

        var result = Assemble(MakeSnapshot(raw));

        Assert.Null(result.Dataset.Farming);
        Assert.Equal(4, result.Notes.Count);
        Assert.Empty(result.Dataset.Products);
    }

    // 同じ ID の 2 つ目からあとは落とし，報告に書く
    [Fact]
    public void DuplicateId_KeepsFirst()
    {
        var raw = new RawFarming();
        raw.Crops.Add(Crop(days: 30));
        raw.Crops.Add(Crop(days: 90));
        raw.Farms.Add(Farm("Sample_Field", Row(yield: 1m), Row(yield: 2m)));
        raw.Farms.Add(Farm("Sample_Field"));
        raw.Fertilizers.Add(Fertilizer(perQuantity: 1m));
        raw.Fertilizers.Add(Fertilizer(perQuantity: 3m));
        raw.AnimalFarms.Add(AnimalFarm());
        raw.AnimalFarms.Add(AnimalFarm());

        var (farming, result) = AssembleFarming(raw);

        Assert.Equal(30, Assert.Single(farming.Crops).DaysToGrow);
        Assert.Equal(1m, Assert.Single(Assert.Single(farming.Farms).Crops).Yield);
        Assert.Equal(1m, Assert.Single(farming.Fertilizers).FertilityPercentPerQuantity);
        Assert.Single(farming.AnimalFarms);
        Assert.Equal(5, result.Notes.Count);
    }

    // 農場の値は写し，ID の順にする．中の作物は作物の ID の順
    [Fact]
    public void Farms_AreCopied_SortedById()
    {
        var raw = new RawFarming();
        raw.Crops.Add(Crop("Sample_B"));
        raw.Crops.Add(Crop("Sample_A"));
        var farm = Farm("Sample_Greenhouse", Row("Sample_B", 12.5m, 1.2m, 0.4m), Row("Sample_A", 0m, 0m, 0m));
        farm.Building.Name = "見本の温室";
        farm.IsGreenhouse = true;
        farm.HasIrrigationAndFertilizer = true;
        farm.FertilityReplenishPercentPerDay = 1.5m;
        farm.YieldMultiplierPercent = 125m;
        farm.DemandsMultiplierPercent = 110m;
        farm.RainWaterPerDay = 0.5m;
        farm.EvaporationPerDay = 0.2m;
        raw.Farms.Add(farm);
        raw.Farms.Add(Farm("Sample_Field"));

        var (farming, result) = AssembleFarming(raw);

        Assert.Equal(new[] { "Sample_Field", "Sample_Greenhouse" }, farming.Farms.Select(item => item.Id));
        var greenhouse = farming.Farms[1];
        Assert.Equal("見本の温室", greenhouse.Names["ja-JP"]);
        Assert.Equal("sample-mod", greenhouse.Mod);
        Assert.True(greenhouse.IsUnlocked);
        Assert.Equal(4, greenhouse.Workers);
        Assert.Null(greenhouse.BuildCost);
        Assert.True(greenhouse.IsGreenhouse);
        Assert.True(greenhouse.HasIrrigationAndFertilizer);
        Assert.Equal(1.5m, greenhouse.FertilityReplenishPercentPerDay);
        Assert.Equal(125m, greenhouse.YieldMultiplierPercent);
        Assert.Equal(110m, greenhouse.DemandsMultiplierPercent);
        Assert.Equal("Sample_Water", greenhouse.WaterProduct);
        Assert.Equal(0.5m, greenhouse.RainWaterPerDay);
        Assert.Equal(0.2m, greenhouse.EvaporationPerDay);
        Assert.Equal(new[] { ("Sample_A", 0m, 0m, 0m), ("Sample_B", 12.5m, 1.2m, 0.4m) },
            greenhouse.Crops.Select(row => (row.Crop, row.Yield, row.WaterPerDay, row.FertilityPercentPerDay)));
        // レシピを持つ建物の一覧には入れない
        Assert.Empty(result.Dataset.Buildings);
        Assert.Empty(result.Notes);
    }

    // 肥沃度の消費が負の行（肥沃度を戻す作物）は，そのまま残す
    [Fact]
    public void FarmCrop_NegativeFertility_IsKept()
    {
        var raw = new RawFarming();
        raw.Crops.Add(Crop());
        raw.Farms.Add(Farm("Sample_Field", Row("Sample_GrainCrop", 0, 1, -1)));

        var (farming, result) = AssembleFarming(raw);

        Assert.Equal(-1m, Assert.Single(Assert.Single(farming.Farms).Crops).FertilityPercentPerDay);
        Assert.Empty(result.Notes);
    }

    // 作物が無い（落とした）行と，収量か水が負の行は外して，農場は残す
    [Theory]
    [InlineData("Sample_Unknown", 1, 1, 1)]
    [InlineData("Sample_Dropped", 1, 1, 1)]
    [InlineData("Sample_GrainCrop", -1, 1, 1)]
    [InlineData("Sample_GrainCrop", 1, -1, 1)]
    public void FarmCrop_Unusable_IsRemoved(string cropId, int yield, int water, int fertility)
    {
        var raw = new RawFarming();
        raw.Crops.Add(Crop());
        raw.Crops.Add(Crop("Sample_Dropped", productId: "Sample_Missing"));
        raw.Farms.Add(Farm("Sample_Field", Row(cropId, yield, water, fertility)));

        var (farming, result) = AssembleFarming(raw);

        Assert.Empty(Assert.Single(farming.Farms).Crops);
        Assert.Contains(result.Notes, note => note.Contains("Sample_Field") && note.Contains(cropId));
    }

    // 水の製品が一覧に無ければ，waterProduct だけを外す．無いだけなら，報告しない
    [Theory]
    [InlineData("Sample_Missing", 1)]
    [InlineData(Power, 1)]
    [InlineData(null, 0)]
    public void Farm_UnknownWaterProduct_IsOmitted(string? productId, int notes)
    {
        var raw = new RawFarming();
        var farm = Farm();
        farm.WaterProductId = productId;
        raw.Farms.Add(farm);

        var (farming, result) = AssembleFarming(raw);

        Assert.Null(Assert.Single(farming.Farms).WaterProduct);
        Assert.Equal(notes, result.Notes.Count);
        Assert.Empty(result.Dataset.Products);
    }

    // 建設コストは，建物と同じ作り方．資材の製品は products に入る
    [Fact]
    public void BuildCost_IsSortedMerged_AndCountsAsProduct()
    {
        var raw = new RawFarming();
        var farm = Farm();
        farm.Building.BuildCost =
        [
            new() { ProductId = "Sample_Grain", Quantity = 3 }, new() { ProductId = "Sample_Brick", Quantity = 5 },
            new() { ProductId = "Sample_Grain", Quantity = 4 },
        ];
        raw.Farms.Add(farm);
        var coop = AnimalFarm();
        coop.Building.BuildCost = [];
        raw.AnimalFarms.Add(coop);

        var (farming, result) = AssembleFarming(raw);

        Assert.Equal(new[] { ("Sample_Brick", 5L), ("Sample_Grain", 7L) },
            Assert.Single(farming.Farms).BuildCost!.Select(item => (item.Product, item.Quantity)));
        Assert.Empty(Assert.Single(farming.AnimalFarms).BuildCost!);
        Assert.Contains("Sample_Brick", ProductsOf(result));
        Assert.Contains("Sample_Grain", ProductsOf(result));
    }

    // おかしい建設コストは不明にして，建物は残す
    [Fact]
    public void BuildCost_Unusable_BecomesUnknown()
    {
        var raw = new RawFarming();
        var farm = Farm();
        farm.Building.BuildCost = [new() { ProductId = "Sample_Missing", Quantity = 1 }];
        raw.Farms.Add(farm);
        var coop = AnimalFarm();
        coop.Building.BuildCost = [new() { ProductId = "Sample_Brick", Quantity = 0 }];
        raw.AnimalFarms.Add(coop);

        var (farming, result) = AssembleFarming(raw);

        Assert.Null(Assert.Single(farming.Farms).BuildCost);
        Assert.Null(Assert.Single(farming.AnimalFarms).BuildCost);
        Assert.Equal(2, result.Notes.Count);
        Assert.DoesNotContain("Sample_Brick", ProductsOf(result));
    }

    // 肥料は製品の ID の順にする．上がる肥沃度が 0 以下か，製品が一覧に無ければ落とす
    [Fact]
    public void Fertilizers_AreSorted_UnusableAreDropped()
    {
        var raw = new RawFarming();
        raw.Fertilizers.Add(Fertilizer("Sample_Manure", 2.5m));
        raw.Fertilizers.Add(Fertilizer("Sample_Brick"));
        raw.Fertilizers.Add(Fertilizer("Sample_Egg", 0m));
        raw.Fertilizers.Add(Fertilizer("Sample_Feed", -1m));
        raw.Fertilizers.Add(Fertilizer("Sample_Missing"));

        var (farming, result) = AssembleFarming(raw);

        Assert.Equal(new[] { "Sample_Brick", "Sample_Manure" }, farming.Fertilizers.Select(item => item.Product));
        Assert.Equal(2.5m, farming.Fertilizers[1].FertilityPercentPerQuantity);
        Assert.Equal(140m, farming.Fertilizers[1].MaxFertilityPercent);
        Assert.Equal(3, result.Notes.Count);
        Assert.Equal(new[] { "Sample_Brick", "Sample_Manure" }, ProductsOf(result));
    }

    // 畜産の値は写し，ID の順にする
    [Fact]
    public void AnimalFarms_AreCopied_SortedById()
    {
        var raw = new RawFarming();
        var coop = AnimalFarm();
        coop.Building.Name = "見本の鶏舎";
        coop.ProducedProductId = "Sample_Egg";
        coop.ProducedPerAnimalPerMonth = 0.02m;
        raw.AnimalFarms.Add(coop);
        raw.AnimalFarms.Add(AnimalFarm("Sample_Barn"));

        var (farming, result) = AssembleFarming(raw);

        Assert.Equal(new[] { "Sample_Barn", "Sample_Coop" }, farming.AnimalFarms.Select(item => item.Id));
        Assert.Null(farming.AnimalFarms[0].Produced);
        var assembled = farming.AnimalFarms[1];
        Assert.Equal("見本の鶏舎", assembled.Names["ja-JP"]);
        Assert.Equal(4, assembled.Workers);
        Assert.Equal(500, assembled.Capacity);
        Assert.Equal(("Sample_Feed", 0.03m), (assembled.Food.Product, assembled.Food.PerAnimalPerMonth));
        Assert.Equal(("Sample_Water", 0.04m), (assembled.Water.Product, assembled.Water.PerAnimalPerMonth));
        Assert.Equal(("Sample_Egg", 0.02m), (assembled.Produced!.Product, assembled.Produced.PerAnimalPerMonth));
        Assert.Equal(("Sample_Carcass", 1m), (assembled.Carcass.Product, assembled.Carcass.PerAnimal));
        Assert.Equal(2m, assembled.BornPer100PerMonth);
        Assert.Equal(new[] { "Sample_Carcass", "Sample_Egg", "Sample_Feed", "Sample_Water" }, ProductsOf(result));
        Assert.Empty(result.Dataset.Buildings);
        Assert.Empty(result.Notes);
    }

    // 飼える数が 0 以下，えさ・水・と畜の製品が一覧に無い，量が負の畜産は落とす
    [Theory]
    [InlineData("capacity", "0")]
    [InlineData("capacity", "-1")]
    [InlineData("foodProduct", "Sample_Missing")]
    [InlineData("waterProduct", Power)]
    [InlineData("carcassProduct", "Sample_Missing")]
    [InlineData("food", "-1")]
    [InlineData("water", "-1")]
    [InlineData("carcass", "-1")]
    [InlineData("born", "-1")]
    public void AnimalFarm_Unusable_IsDropped(string field, string value)
    {
        var coop = AnimalFarm();
        decimal Number() => decimal.Parse(value, CultureInfo.InvariantCulture);
        switch (field)
        {
            case "capacity": coop.Capacity = (int)Number(); break;
            case "foodProduct": coop.FoodProductId = value; break;
            case "waterProduct": coop.WaterProductId = value; break;
            case "carcassProduct": coop.CarcassProductId = value; break;
            case "food": coop.FoodPerAnimalPerMonth = Number(); break;
            case "water": coop.WaterPerAnimalPerMonth = Number(); break;
            case "carcass": coop.CarcassPerAnimal = Number(); break;
            default: coop.BornPer100PerMonth = Number(); break;
        }

        var raw = new RawFarming();
        raw.AnimalFarms.Add(coop);

        var result = Assemble(MakeSnapshot(raw));

        Assert.Null(result.Dataset.Farming);
        Assert.Contains("Sample_Coop", Assert.Single(result.Notes));
        Assert.Empty(result.Dataset.Products);
    }

    // えさ・水・と畜・生まれる数の 0 は残す
    [Fact]
    public void AnimalFarm_ZeroAmounts_AreKept()
    {
        var coop = AnimalFarm();
        coop.FoodPerAnimalPerMonth = 0m;
        coop.WaterPerAnimalPerMonth = 0m;
        coop.CarcassPerAnimal = 0m;
        coop.BornPer100PerMonth = 0m;
        var raw = new RawFarming();
        raw.AnimalFarms.Add(coop);

        var (farming, result) = AssembleFarming(raw);

        Assert.Single(farming.AnimalFarms);
        Assert.Empty(result.Notes);
    }

    // とれる製品が使えなければ，produced だけを外して，畜産は残す
    [Theory]
    [InlineData("Sample_Missing", 1)]
    [InlineData(Power, 1)]
    [InlineData("Sample_Egg", 0)]
    [InlineData("Sample_Egg", -1)]
    public void AnimalFarm_UnusableProduced_LosesOnlyProduced(string productId, int amount)
    {
        var coop = AnimalFarm();
        coop.ProducedProductId = productId;
        coop.ProducedPerAnimalPerMonth = amount;
        var raw = new RawFarming();
        raw.AnimalFarms.Add(coop);

        var (farming, result) = AssembleFarming(raw);

        Assert.Null(Assert.Single(farming.AnimalFarms).Produced);
        Assert.Contains(productId, Assert.Single(result.Notes));
        Assert.DoesNotContain(productId, ProductsOf(result));
    }

    // アイコンは，集落のあとに，作物・農場・畜産の順で割り当てる．絵の無いものには割り当てない
    [Fact]
    public void Icons_AreAllocated_CropsFarmsAnimalFarms()
    {
        var raw = new RawFarming();
        var crop = Crop("sample_grain");   // 製品 Sample_Grain と，大文字・小文字だけが違う
        crop.IconPath = "Sample/Icons/Crop";
        raw.Crops.Add(crop);
        raw.Crops.Add(Crop("Sample_Plain"));
        var farm = Farm();
        farm.Building.IconPath = "Sample/Icons/Field";
        raw.Farms.Add(farm);
        var coop = AnimalFarm();
        coop.Building.IconPath = "Sample/Icons/Coop";
        raw.AnimalFarms.Add(coop);
        var snapshot = MakeSnapshot(raw);
        snapshot.Products.Single(product => product.Id == "Sample_Grain").IconPath = "Sample/Icons/Grain";
        snapshot.Settlement = new RawSettlement();
        snapshot.Settlement.Housing.Add(new RawHousing { Id = "Sample_House", IconPath = "Sample/Icons/House" });

        var result = Assemble(snapshot);

        var farming = result.Dataset.Farming!;
        Assert.Equal(new[] { null, "sample_grain~2.png" }, farming.Crops.Select(item => item.Icon));
        Assert.Equal("Sample_Field.png", Assert.Single(farming.Farms).Icon);
        Assert.Equal("Sample_Coop.png", Assert.Single(farming.AnimalFarms).Icon);
        Assert.Equal(new[] { "Sample_Grain.png", "Sample_House.png", "sample_grain~2.png", "Sample_Field.png", "Sample_Coop.png" },
            result.Icons.Select(icon => icon.FileName));
        Assert.Equal(
            new[] { "Sample/Icons/Grain", "Sample/Icons/House", "Sample/Icons/Crop", "Sample/Icons/Field", "Sample/Icons/Coop" },
            result.Icons.Select(icon => icon.SourcePath));
    }

    // 渡す順が違っても，同じ dataset.json になる
    [Fact]
    public void Farming_IsDeterministic()
    {
        static string Write(bool reversed)
        {
            var raw = new RawFarming();
            raw.Crops.Add(Crop("Sample_B"));
            raw.Crops.Add(Crop("Sample_A", productId: null));
            var field = Farm("Sample_D", Row("Sample_B"), Row("Sample_A"));
            raw.Farms.Add(field);
            raw.Farms.Add(Farm("Sample_C"));
            raw.Fertilizers.Add(Fertilizer("Sample_Manure"));
            raw.Fertilizers.Add(Fertilizer("Sample_Brick"));
            raw.AnimalFarms.Add(AnimalFarm("Sample_F"));
            raw.AnimalFarms.Add(AnimalFarm("Sample_E"));
            if (reversed)
            {
                raw.Crops.Reverse();
                raw.Farms.Reverse();
                raw.Fertilizers.Reverse();
                raw.AnimalFarms.Reverse();
                field.Crops.Reverse();
            }

            return DatasetJsonWriter.Write(Assemble(MakeSnapshot(raw)).Dataset);
        }

        Assert.Equal(Write(reversed: false), Write(reversed: true));
    }
}
