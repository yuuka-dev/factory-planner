namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>集落のデータを，書き出し側で組み立てて書き，読み手に通す（架空のデータ）．</summary>
public class SettlementRoundTripTests
{
    private const string Power = "Sample_Power";

    private static readonly DateTime ExportedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private static Rational R(decimal value) => Rational.FromDecimal(value);

    private static RawSettlement MakeSettlement()
    {
        var settlement = new RawSettlement
        {
            LandfillProductId = "Sample_Trash", LandfillPerPopPerMonth = 0.03m, CurrentPopulation = 1234,
        };
        settlement.Needs.Add(new RawPopNeed
        {
            Id = "Sample_FoodNeed", Name = "見本の食事", EnglishName = "Sample food", Kind = "food",
            Unity = 1.5m, ConsumptionMultiplier = 0.8m, UnityMultiplier = 1.25m,
        });
        settlement.Needs.Add(new RawPopNeed { Id = "Sample_HealthNeed", Kind = "healthcare" });
        settlement.Needs.Add(new RawPopNeed { Id = "Sample_WaterNeed", Kind = "other" });
        settlement.FoodCategories.Add(new RawFoodCategory { Id = "Sample_Carb", Name = "見本の主食", HasHealthBenefit = true });
        settlement.Foods.Add(new RawFood
        {
            ProductId = "Sample_Bread", CategoryId = "Sample_Carb", PerHundredPopsPerMonth = 4.2m, Unity = 0.5m,
        });

        // 電力の施設（アイコンなし）と，出す製品のある施設（アイコンあり）
        settlement.Modules.Add(new RawSettlementModule
        {
            Id = "Sample_Line", ModId = "sample-mod", NeedId = "Sample_WaterNeed",
            InputProductId = Power, InputIsElectricity = true, InputPerPopPerMonth = 0.27m,
        });
        settlement.Modules.Add(new RawSettlementModule
        {
            Id = "Sample_Pump", ModId = "sample-mod", Name = "見本の給水所", IsUnlocked = true, IconPath = "Sample/Icons/Pump",
            NeedId = "Sample_WaterNeed", InputProductId = "Sample_Water", InputPerPopPerMonth = 0.0576m,
            OutputProductId = "Sample_Waste", OutputPerPopPerMonth = 0.048m,
        });

        var hospital = new RawHospital
        {
            Id = "Sample_Clinic", ModId = "sample-mod", Name = "見本の診療所", IsUnlocked = true, NeedId = "Sample_HealthNeed",
            PerHundredPopsPerMonth = 0.5m,
        };
        hospital.SupplyProductIds.AddRange(["Sample_Syrup", "Sample_Pill"]);
        settlement.Hospitals.Add(hospital);

        var house = new RawHousing { Id = "Sample_House", ModId = "sample-mod", Name = "見本の住宅", Capacity = 80, IsUnlocked = true };
        house.NeedsIncreases.Add(new RawNeedIncrease { NeedId = "Sample_WaterNeed", Percent = 10m });
        var unity = new RawUnityIncrease { Percent = 25m };
        unity.NeedIds.AddRange(["Sample_WaterNeed", "Sample_FoodNeed"]);
        house.UnityIncreases.Add(unity);
        settlement.Housing.Add(house);
        return settlement;
    }

    private static RawSnapshot MakeSnapshot()
    {
        var snapshot = new RawSnapshot
        {
            GameName = "見本のゲーム", GameVersion = "1.0", Language = "ja-JP", Settlement = MakeSettlement(),
        };
        foreach (var id in new[] { "Sample_Bread", "Sample_Water", "Sample_Waste", "Sample_Pill", "Sample_Syrup", "Sample_Trash" })
        {
            snapshot.Products.Add(new RawProduct { Id = id, Kind = "countable", ModId = "sample-mod", Name = id });
        }

        snapshot.Products.Add(new RawProduct { Id = Power, IsElectricity = true });
        return snapshot;
    }

    // 書き出したものが，警告なしで読めて，値が合う
    [Fact]
    public void Settlement_SurvivesExportAndRead()
    {
        var assembled = DatasetAssembler.Assemble(MakeSnapshot(), ExportedAt);
        Assert.Empty(assembled.Notes);

        var dataset = DatasetReader.Parse(DatasetJsonWriter.Write(assembled.Dataset));

        Assert.Empty(dataset.Warnings);
        var data = Assert.IsType<SettlementData>(dataset.Settlement);

        Assert.Equal(["Sample_FoodNeed", "Sample_HealthNeed", "Sample_WaterNeed"], data.Needs.Select(need => need.Id));
        Assert.Equal([PopNeedKind.Food, PopNeedKind.Healthcare, PopNeedKind.Other], data.Needs.Select(need => need.Kind));
        var food = data.Needs[0];
        Assert.Equal("見本の食事", food.Names.Resolve("ja-JP", food.Id));
        Assert.Equal("Sample food", food.Names.Resolve("en-US", food.Id));
        Assert.Equal((R(1.5m), R(0.8m), R(1.25m)), (food.Unity, food.ConsumptionMultiplier, food.UnityMultiplier));

        var category = Assert.Single(data.FoodCategories);
        Assert.Equal("Sample_Carb", category.Id);
        Assert.True(category.HasHealthBenefit);
        Assert.Equal(new Food("Sample_Bread", "Sample_Carb", R(4.2m), R(0.5m)), Assert.Single(data.Foods));

        Assert.Equal(["Sample_Line", "Sample_Pump"], data.Modules.Select(module => module.Id));
        var line = data.Modules[0];
        Assert.Null(line.Input);
        Assert.Null(line.Output);
        Assert.Null(line.Icon);
        Assert.Equal(R(0.27m), line.ElectricityKwPerPop);
        var pump = data.Modules[1];
        Assert.Equal("Sample_Pump.png", pump.Icon);
        Assert.Equal("sample-mod", pump.ModId);
        Assert.True(pump.IsUnlocked);
        Assert.Equal("Sample_WaterNeed", pump.NeedId);
        Assert.Equal(new SettlementFlow("Sample_Water", R(0.0576m)), pump.Input);
        Assert.Equal(new SettlementFlow("Sample_Waste", R(0.048m)), pump.Output);
        Assert.Equal(Rational.Zero, pump.ElectricityKwPerPop);

        var hospital = Assert.Single(data.Hospitals);
        Assert.Equal("Sample_HealthNeed", hospital.NeedId);
        Assert.Equal(["Sample_Pill", "Sample_Syrup"], hospital.SupplyProductIds);
        Assert.Equal(R(0.5m), hospital.PerHundredPopsPerMonth);
        Assert.Null(hospital.Icon);

        var house = Assert.Single(data.Housing);
        Assert.Equal(80, house.Capacity);
        Assert.Null(house.Icon);
        Assert.Equal([new NeedIncrease("Sample_WaterNeed", 10)], house.NeedsIncreases);
        var unity = Assert.Single(house.UnityIncreases);
        Assert.Equal(["Sample_FoodNeed", "Sample_WaterNeed"], unity.NeedIds);
        Assert.Equal((Rational)25, unity.Percent);

        Assert.Equal("Sample_Trash", data.LandfillProductId);
        Assert.Equal(R(0.03m), data.LandfillPerPopPerMonth);
        Assert.Equal(1234L, data.CurrentPopulation);
    }

    // icon は，項目が無くても null でも，アイコン無しとして読む
    [Theory]
    [InlineData("")]
    [InlineData(""" "icon": null, """)]
    public void Icon_MissingOrNull_IsNoIcon(string icon)
    {
        var dataset = DatasetReader.Parse($$"""
            { "formatVersion": 1, "products": [ { "id": "P" } ], "settlement": {
              "needs": [ { "id": "N" } ],
              "modules": [ { "id": "M", {{icon}} "need": "N", "electricityKwPerPop": 1 } ],
              "hospitals": [ { "id": "H", {{icon}} "need": "N", "supplies": [ "P" ], "perHundredPopsPerMonth": 1 } ],
              "housing": [ { "id": "G", {{icon}} "capacity": 1 } ] } }
            """);

        Assert.Empty(dataset.Warnings);
        Assert.Null(Assert.Single(dataset.Settlement!.Modules).Icon);
        Assert.Null(Assert.Single(dataset.Settlement.Hospitals).Icon);
        Assert.Null(Assert.Single(dataset.Settlement.Housing).Icon);
    }
}
