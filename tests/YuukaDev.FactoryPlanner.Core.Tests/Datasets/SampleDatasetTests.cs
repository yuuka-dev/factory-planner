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
        Assert.Equal(13, dataset.Products.Length);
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
