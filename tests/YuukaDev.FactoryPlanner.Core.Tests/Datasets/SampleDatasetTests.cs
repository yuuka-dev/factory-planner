using YuukaDev.FactoryPlanner.Core.Chains;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class SampleDatasetTests
{
    // テストの出力へ写された見本（csproj の設定）
    private static Dataset Load() => DatasetReader.Read(Path.Combine(AppContext.BaseDirectory, "sample"));

    // 見本は，読み飛ばすもの無しで全部読める
    [Fact]
    public void Sample_ReadsWithoutWarnings()
    {
        var dataset = Load();

        Assert.Equal("見本の工場", dataset.GameName);
        Assert.Equal(1, dataset.ThirdPartyModCount);
        Assert.Equal(9, dataset.Buildings.Length);
        Assert.Equal(26, dataset.Products.Length);
        Assert.Equal(["ja-JP", "en-US"], dataset.Languages);
        Assert.Empty(dataset.Warnings);
    }

    // 見本には，特別な扱いが要るものが一通り入っている
    [Fact]
    public void Sample_CoversTheSpecialCases()
    {
        var dataset = Load();
        var recipes = dataset.Buildings.SelectMany(building => building.Recipes).ToDictionary(recipe => recipe.Id);

        Assert.True(recipes["SampleVentFume"].IsDisposal);
        Assert.Equal((Rational)450, recipes["SampleGenerate"].GeneratedKw);
        Assert.Contains(recipes["SampleMixGel"].Outputs, item => item.ProductId == "Sample_Lump" && item.Quantity is null);
        Assert.False(recipes["SampleSmeltOreRich"].IsUnlocked);
        Assert.Contains(recipes["SampleSpin"].Outputs, item => item.IsRate);

        var lump = dataset.FindProduct("Sample_Lump");
        Assert.NotNull(lump);
        Assert.DoesNotContain("en-US", lump.Names.ByLanguage.Keys);
        Assert.Equal("見本のかたまり", lump.Names.Resolve("en-US", "Sample_Lump"));

        var mixer = dataset.FindBuilding("SampleMixer");
        Assert.NotNull(mixer);
        Assert.Null(mixer.Icon);
    }

    // 見本の建設コスト（作り物）が読める．不明の建物と，ただで建つ建物も 1 つずつ入っている
    [Fact]
    public void Sample_BuildCosts()
    {
        var dataset = Load();

        Assert.Equal([new BuildCostItem("Sample_Plate", 40), new BuildCostItem("Sample_Part", 10)],
            dataset.FindBuilding("SampleSmelter")!.BuildCost!.Value);
        Assert.Null(dataset.FindBuilding("SampleMixer")!.BuildCost);
        Assert.Empty(dataset.FindBuilding("SampleVent")!.BuildCost!.Value);
        Assert.Equal(8, dataset.Buildings.Count(building => building.BuildCost is not null));
    }

    // 見本の集落（作り物）が読めて，一通りの要素が入っている
    [Fact]
    public void Sample_Settlement()
    {
        var dataset = Load();
        var data = Assert.IsType<SettlementData>(dataset.Settlement);

        Assert.Equal(
            ["SampleNeedFood", "SampleNeedGoods", "SampleNeedHealth", "SampleNeedPower", "SampleNeedWater"],
            data.Needs.Select(need => need.Id));
        Assert.Contains(data.Needs, need => need.Kind == PopNeedKind.Food);
        Assert.Contains(data.Needs, need => need.Kind == PopNeedKind.Healthcare);
        Assert.Contains(data.Needs, need => need.ConsumptionMultiplier != Rational.One);

        Assert.Equal(2, data.FoodCategories.Length);
        Assert.Equal(3, data.Foods.Length);
        Assert.Contains(data.Foods.GroupBy(food => food.CategoryId), group => group.Count() == 2);

        Assert.Equal(3, data.Modules.Length);
        Assert.Contains(data.Modules, module => module.Output is not null);
        Assert.Contains(data.Modules, module => module.Input is null && !module.ElectricityKwPerPop.IsZero);
        Assert.Equal(2, Assert.Single(data.Hospitals).SupplyProductIds.Length);
        Assert.Equal(2, data.Housing.Length);
        Assert.Contains(data.Housing, house => !house.NeedsIncreases.IsEmpty);

        Assert.NotNull(data.LandfillProductId);
        Assert.NotNull(data.LandfillPerPopPerMonth);

        // 集落で使う製品は，どれも製品の一覧にある
        var products = data.Foods.Select(food => food.ProductId)
            .Concat(data.Modules.Select(module => module.Input?.ProductId).OfType<string>())
            .Concat(data.Modules.Select(module => module.Output?.ProductId).OfType<string>())
            .Concat(data.Hospitals.SelectMany(hospital => hospital.SupplyProductIds))
            .Append(data.LandfillProductId!);
        Assert.All(products, id => Assert.NotNull(dataset.FindProduct(id)));
    }

    // 見本の農場（作り物）が読めて，一通りの要素が入っている
    [Fact]
    public void Sample_Farming()
    {
        var dataset = Load();
        var data = Assert.IsType<FarmingData>(dataset.Farming);

        Assert.Equal(4, data.Crops.Length);
        Assert.Single(data.Crops, crop => crop.ProductId is null);
        Assert.Single(data.Crops, crop => crop.RequiresGreenhouse);

        Assert.Equal(["SampleField", "SampleGreenhouse"], data.Farms.Select(farm => farm.Id));
        Assert.Equal([false, true], data.Farms.Select(farm => farm.IsGreenhouse));
        var greenhouseOnly = data.Crops.Single(crop => crop.RequiresGreenhouse).Id;
        Assert.DoesNotContain(data.Farms[0].Crops, row => row.CropId == greenhouseOnly);
        Assert.Contains(data.Farms[1].Crops, row => row.CropId == greenhouseOnly);
        Assert.All(data.Farms, farm => Assert.NotNull(farm.BuildCost));

        Assert.Equal(2, data.Fertilizers.Length);
        Assert.NotNull(Assert.Single(data.AnimalFarms).Produced);

        Assert.NotNull(data.SameCropFertilityPenaltyPercent);
        Assert.NotNull(data.ReplenishAbove100Percent);
        Assert.NotNull(data.CropSlots);
        Assert.NotEqual((Rational)100, data.YieldMultiplierPercent);
        Assert.NotEqual((Rational)100, data.WaterMultiplierPercent);

        // 農場の情報で使う製品は，どれも製品の一覧にある
        var products = data.Crops.Select(crop => crop.ProductId).OfType<string>()
            .Concat(data.Farms.Select(farm => farm.WaterProductId).OfType<string>())
            .Concat(data.Fertilizers.Select(fertilizer => fertilizer.ProductId))
            .Concat(data.AnimalFarms.SelectMany(farm =>
                new[] { farm.Food.ProductId, farm.Water.ProductId, farm.Produced!.ProductId, farm.Carcass.ProductId }));
        Assert.All(products, id => Assert.NotNull(dataset.FindProduct(id)));
    }

    // 見本の農場と畜産から，自動で組む工程ができる（製品の無い作物と，畑に行の無い温室の作物は出ない）
    [Fact]
    public void Sample_FarmProcesses()
    {
        var keys = FarmProcesses.Build(Load()).Select(process => (process.Key.BuildingId, process.Key.RecipeId)).ToList();

        // 畑 2 作物 × 3（肥料なし・2 種），温室 3 作物 × 3，畜産 1
        Assert.Equal(16, keys.Count);
        Assert.Contains(("SampleField", "crop:SampleCropGrain"), keys);
        Assert.Contains(("SampleGreenhouse", "crop:SampleCropRoot+fert:Sample_Mineral"), keys);
        Assert.Contains(("SampleCoop", "animals"), keys);
        Assert.DoesNotContain(keys, key => key.RecipeId.Contains("SampleCropFallow"));
        Assert.DoesNotContain(keys, key => key.BuildingId == "SampleField" && key.RecipeId.Contains("SampleCropRoot"));
    }

    // アイコンは，置いてあるものは場所が引け，わざと置かないものは引けない
    [Fact]
    public void Sample_IconsResolve()
    {
        var dataset = Load();

        var ore = dataset.ResolveIconPath("Sample_Ore.png");
        Assert.NotNull(ore);
        Assert.True(File.Exists(ore));
        Assert.Null(dataset.ResolveIconPath("SampleLab.png"));

        var products = dataset.Products.Where(product => product.Icon is not null).ToList();
        Assert.Equal(12, products.Count);
        Assert.All(products, product => Assert.NotNull(dataset.ResolveIconPath(product.Icon)));
    }

    // レシピの入出力の製品は，どれも製品の一覧にある
    [Fact]
    public void Sample_AllRecipeProductsAreListed()
    {
        var dataset = Load();

        var items = dataset.Buildings
            .SelectMany(building => building.Recipes)
            .SelectMany(recipe => recipe.Inputs.Concat(recipe.Outputs))
            .ToList();

        Assert.NotEmpty(items);
        Assert.All(items, item => Assert.NotNull(dataset.FindProduct(item.ProductId)));
    }
}
