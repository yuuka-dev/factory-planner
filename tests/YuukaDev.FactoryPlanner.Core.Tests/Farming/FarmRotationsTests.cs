using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Farming;

namespace YuukaDev.FactoryPlanner.Core.Tests;

/// <summary>ラインの結果から，農場と肥料の組ごとに作付けを決める（架空のデータ）．</summary>
public class FarmRotationsTests
{
    private static Crop MakeCrop(string id) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, id, DaysToGrow: 30,
            MinFertilityPercent: 0, RequiresGreenhouse: false);

    private static Farm MakeFarm(string id) =>
        new(id, LocalizedNames.Empty, ModId: null, Icon: null, IsUnlocked: true, Workers: 1, BuildCost: null,
            IsGreenhouse: false, HasIrrigationAndFertilizer: true, FertilityReplenishPercentPerDay: 2,
            YieldMultiplierPercent: 100, DemandsMultiplierPercent: 100, "Water", RainWaterPerDay: 0, EvaporationPerDay: 0,
            [new FarmCrop("Grain", 50, 1, 1), new FarmCrop("Herb", 10, 1, 1)]);

    private static readonly Dataset Data =
        new(folderPath: null, formatVersion: DatasetFields.CurrentFormatVersion, exportedAtUtc: null, gameName: "test",
            gameVersion: null, languages: [], mods: [], products: [], warnings: [],
            buildings: [TestData.MakeBuilding("Mill", 1, TestData.MakeRecipe("Mill", 600, "Grain:10", "Flour:5"))])
        {
            Farming = new FarmingData(
                [MakeCrop("Grain"), MakeCrop("Herb")],
                [MakeFarm("North"), MakeFarm("South")],
                [new Fertilizer("Ash", 4, 90), new Fertilizer("Compost", 4, 100)],
                AnimalFarms: [],
                SameCropFertilityPenaltyPercent: 50, ReplenishAbove100Percent: null, CropSlots: 4,
                YieldMultiplierPercent: 100, WaterMultiplierPercent: 100),
        };

    private static ChainResult Solve(params (string Product, int PerMonth, string Building, string Recipe)[] targets)
    {
        var input = new ChainInput(
            [.. targets.Select(t => new ChainTarget(t.Product, t.PerMonth))],
            targets.ToImmutableSortedDictionary(t => t.Product, t => new ProcessKey(t.Building, t.Recipe), StringComparer.Ordinal));
        return ChainSolver.Solve(ProcessCatalog.FromDataset(Data, unlockedOnly: true), input);
    }

    // 農場の作物の工程を，農場と肥料の組でまとめる．並びは，農場の ID → 肥料（なしが先）．需要は工程の出力
    [Fact]
    public void FromChain_GroupsByFarmAndFertilizer()
    {
        var chain = Solve(
            ("Grain", 90, "South", "crop:Grain+fert:Compost"),
            ("Herb", 10, "North", "crop:Herb+fert:Compost"),
            ("Flour", 10, "Mill", "Mill"));
        var herbOnly = Solve(("Herb", 18, "North", "crop:Herb+fert:Ash"), ("Grain", 50, "North", "crop:Grain"));

        var groups = FarmRotations.FromChain(Data, chain);
        var others = FarmRotations.FromChain(Data, herbOnly);

        // Flour の機械が使う Grain 20 は，South の工程の出力に足される（90 は目標，20 は加工の分）
        Assert.Equal([("North", "Compost"), ("South", "Compost")],
            groups.Select(group => (group.Farm.Id, group.Fertilizer?.ProductId)));
        var south = Assert.Single(groups[1].Rotation.Crops);
        Assert.Equal(("Grain", (Rational)110), (south.CropId, south.Demand));
        Assert.True(groups[1].Rotation.IsSatisfied);
        Assert.Equal(("Herb", (Rational)10), (groups[0].Rotation.Crops[0].CropId, groups[0].Rotation.Crops[0].Demand));

        Assert.Equal([("North", null), ("North", "Ash")],
            others.Select(group => (group.Farm.Id, group.Fertilizer?.ProductId)));
        // 需要から出した必要な面数は，ラインの工程の台数と同じ
        Assert.Equal(herbOnly.Steps.Single(step => step.Process.Key.RecipeId == "crop:Grain").Machines,
            Assert.Single(others[0].Rotation.Crops).FieldsNeeded);
    }

    // 同じ農場と肥料の作物は，1 つの組にまとめて，面の中で混ぜる
    [Fact]
    public void FromChain_MixesCropsOfTheSameGroup()
    {
        var chain = Solve(("Grain", 50, "North", "crop:Grain+fert:Compost"), ("Herb", 10, "North", "crop:Herb+fert:Compost"));

        var group = Assert.Single(FarmRotations.FromChain(Data, chain));

        Assert.Equal(["Grain", "Herb"], group.Rotation.Crops.Select(row => row.CropId));
        Assert.All(group.Rotation.Fields, field => Assert.Equal(["Grain", "Herb"], field.CropIds));
        Assert.Equal(2, group.Rotation.Fields.Length);
        Assert.True(group.Rotation.IsSatisfied);
    }

    // 作物の工程が無い結果と，農場の情報の無いデータは空
    [Fact]
    public void FromChain_WithoutCropSteps_IsEmpty()
    {
        Assert.Empty(FarmRotations.FromChain(Data, ChainResult.Empty));
        Assert.Empty(FarmRotations.FromChain(Data, Solve(("Flour", 10, "Mill", "Mill"))));
        Assert.Empty(FarmRotations.FromChain(TestData.MakeDataset(), Solve(("Grain", 50, "North", "crop:Grain"))));
    }
}
