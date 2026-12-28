namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>農場・作物・肥料・畜産のデータを，書き出し側で組み立てて書き，読み手に通す（架空のデータ）．</summary>
public class FarmingRoundTripTests
{
    private static readonly DateTime ExportedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private static Rational R(decimal value) => Rational.FromDecimal(value);

    private static RawFarming MakeFarming()
    {
        var farming = new RawFarming
        {
            SameCropFertilityPenaltyPercent = 50m, ReplenishAbove100Percent = 200m, CropSlots = 4,
            YieldMultiplierPercent = 110m, WaterMultiplierPercent = 90m,
        };
        farming.Crops.Add(new RawCrop { Id = "Sample_Fallow", ModId = "sample-mod", DaysToGrow = 30 });
        farming.Crops.Add(new RawCrop
        {
            Id = "Sample_GrainCrop", ModId = "sample-mod", Name = "見本の穀物", EnglishName = "Sample grain", IsUnlocked = true,
            IconPath = "Sample/Icons/Crop", ProductId = "Sample_Grain", DaysToGrow = 60, MinFertilityPercent = 20m,
            RequiresGreenhouse = true,
        });

        var farm = new RawFarm
        {
            Building = new RawBuilding
            {
                Id = "Sample_Field", ModId = "sample-mod", Name = "見本の畑", IsUnlocked = true, Workers = 12,
                IconPath = "Sample/Icons/Field",
                BuildCost = [new RawItem { ProductId = "Sample_Brick", Quantity = 40 }],
            },
            IsGreenhouse = true,
            HasIrrigationAndFertilizer = true,
            FertilityReplenishPercentPerDay = 1.5m,
            YieldMultiplierPercent = 125m,
            DemandsMultiplierPercent = 110m,
            WaterProductId = "Sample_Water",
            RainWaterPerDay = 0.5m,
            EvaporationPerDay = 0.2m,
        };
        farm.Crops.Add(new RawFarmCrop { CropId = "Sample_GrainCrop", Yield = 12.5m, WaterPerDay = 1.2m, FertilityPercentPerDay = 0.4m });
        farming.Farms.Add(farm);

        farming.Fertilizers.Add(new RawFertilizer
        {
            ProductId = "Sample_Manure", FertilityPercentPerQuantity = 2.5m, MaxFertilityPercent = 140m,
        });

        // アイコンも建設コストも，とれる製品も無い畜産（建設コストは読めなかった）
        farming.AnimalFarms.Add(new RawAnimalFarm
        {
            Building = new RawBuilding { Id = "Sample_Coop", ModId = "sample-mod", Workers = 3 },
            Capacity = 500,
            FoodProductId = "Sample_Feed", FoodPerAnimalPerMonth = 0.03m,
            WaterProductId = "Sample_Water", WaterPerAnimalPerMonth = 0.04m,
            CarcassProductId = "Sample_Carcass", CarcassPerAnimal = 1m,
            BornPer100PerMonth = 2m,
        });
        farming.AnimalFarms.Add(new RawAnimalFarm
        {
            Building = new RawBuilding { Id = "Sample_Pen", ModId = "sample-mod", BuildCost = [] },
            Capacity = 100,
            FoodProductId = "Sample_Feed", FoodPerAnimalPerMonth = 0.1m,
            WaterProductId = "Sample_Water", WaterPerAnimalPerMonth = 0.2m,
            ProducedProductId = "Sample_Egg", ProducedPerAnimalPerMonth = 0.02m,
            CarcassProductId = "Sample_Carcass", CarcassPerAnimal = 1.5m,
            BornPer100PerMonth = 3m,
        });
        return farming;
    }

    private static RawSnapshot MakeSnapshot()
    {
        var snapshot = new RawSnapshot
        {
            GameName = "見本のゲーム", GameVersion = "1.0", Language = "ja-JP", Farming = MakeFarming(),
        };
        foreach (var id in new[]
                 {
                     "Sample_Brick", "Sample_Carcass", "Sample_Egg", "Sample_Feed", "Sample_Grain", "Sample_Manure", "Sample_Water",
                 })
        {
            snapshot.Products.Add(new RawProduct { Id = id, Kind = "countable", ModId = "sample-mod", Name = id });
        }

        return snapshot;
    }

    // 書き出したものが，警告なしで読めて，値が合う
    [Fact]
    public void Farming_SurvivesExportAndRead()
    {
        var assembled = DatasetAssembler.Assemble(MakeSnapshot(), ExportedAt);
        Assert.Empty(assembled.Notes);

        var dataset = DatasetReader.Parse(DatasetJsonWriter.Write(assembled.Dataset));

        Assert.Empty(dataset.Warnings);
        var data = Assert.IsType<FarmingData>(dataset.Farming);

        Assert.Equal(["Sample_Fallow", "Sample_GrainCrop"], data.Crops.Select(crop => crop.Id));
        Assert.Null(data.Crops[0].ProductId);
        Assert.Null(data.Crops[0].Icon);
        var crop = data.Crops[1];
        Assert.Equal("Sample grain", crop.Names.Resolve("en-US", crop.Id));
        Assert.Equal(("Sample_GrainCrop.png", "Sample_Grain", 60), (crop.Icon, crop.ProductId, crop.DaysToGrow));
        Assert.Equal((Rational)20, crop.MinFertilityPercent);
        Assert.True(crop.RequiresGreenhouse);
        Assert.True(crop.IsUnlocked);

        var farm = Assert.Single(data.Farms);
        Assert.Equal(("Sample_Field", "sample-mod", "Sample_Field.png", true, 12),
            (farm.Id, farm.ModId, farm.Icon, farm.IsUnlocked, farm.Workers));
        Assert.Equal([new BuildCostItem("Sample_Brick", 40)], farm.BuildCost!.Value);
        Assert.True(farm.IsGreenhouse);
        Assert.True(farm.HasIrrigationAndFertilizer);
        Assert.Equal((R(1.5m), R(125), R(110)),
            (farm.FertilityReplenishPercentPerDay, farm.YieldMultiplierPercent, farm.DemandsMultiplierPercent));
        Assert.Equal(("Sample_Water", R(0.5m), R(0.2m)), (farm.WaterProductId, farm.RainWaterPerDay, farm.EvaporationPerDay));
        Assert.Equal(new FarmCrop("Sample_GrainCrop", R(12.5m), R(1.2m), R(0.4m)), Assert.Single(farm.Crops));

        Assert.Equal(new Fertilizer("Sample_Manure", R(2.5m), 140), Assert.Single(data.Fertilizers));

        Assert.Equal(["Sample_Coop", "Sample_Pen"], data.AnimalFarms.Select(animal => animal.Id));
        var coop = data.AnimalFarms[0];
        Assert.Null(coop.Icon);
        Assert.Null(coop.BuildCost);
        Assert.Null(coop.Produced);
        Assert.Equal(500, coop.Capacity);
        Assert.Equal(new AnimalFlow("Sample_Feed", R(0.03m)), coop.Food);
        Assert.Equal(new AnimalFlow("Sample_Water", R(0.04m)), coop.Water);
        Assert.Equal(new AnimalFlow("Sample_Carcass", 1), coop.Carcass);
        Assert.Equal((Rational)2, coop.BornPer100PerMonth);
        var pen = data.AnimalFarms[1];
        Assert.Empty(pen.BuildCost!.Value);
        Assert.Equal(new AnimalFlow("Sample_Egg", R(0.02m)), pen.Produced);

        Assert.Equal((Rational)50, data.SameCropFertilityPenaltyPercent);
        Assert.Equal((Rational)200, data.ReplenishAbove100Percent);
        Assert.Equal(4, data.CropSlots);
        Assert.Equal((Rational)110, data.YieldMultiplierPercent);
        Assert.Equal((Rational)90, data.WaterMultiplierPercent);
    }
}
