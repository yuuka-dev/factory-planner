using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class DisplayTextTests
{
    // 量は Core と同じ出し方．ただし，0 より大きいのに 0.0 になる量は <0.1，決まっていない量は ?．
    [Theory]
    [InlineData(24, 1, "24")]
    [InlineData(30, 7, "4.3")]
    [InlineData(0, 1, "0")]
    [InlineData(1, 40, "<0.1")]
    [InlineData(1, 20, "0.1")]
    [InlineData(null, null, "?")]
    public void Amount_FormatsLikeCore_ExceptTiny(int? numerator, int? denominator, string expected)
    {
        Rational? value = numerator is { } top ? new Rational(top, denominator!.Value) : null;

        Assert.Equal(expected, DisplayText.Amount(value));
    }

    // 丸めて 0.0 になる負の量は，0 より大きくないので <0.1 にしない．
    [Fact]
    public void Amount_NegativeNearZero_IsNotTiny()
    {
        Assert.Equal("0.0", DisplayText.Amount(new Rational(-1, 40)));
    }

    // 要約は，入力の先頭 2 つと，出力の先頭 1 つ．
    [Fact]
    public void Summary_TakesTwoInputsAndFirstOutput()
    {
        var state = Sample();

        Assert.Equal("見本の鉱石 + 見本の燃料 → 見本の溶湯",
            DisplayText.RecipeSummary(Find(state, "SampleSmeltOre"), state));
    }

    // 入力が 3 つあっても，要約に出すのは 2 つまで．
    [Fact]
    public void Summary_DropsThirdInput()
    {
        var state = Sample();
        var recipe = Made(["Sample_Ore", "Sample_Fuel", "Sample_Water"], ["Sample_Melt"]);

        Assert.Equal("見本の鉱石 + 見本の燃料 → 見本の溶湯", DisplayText.RecipeSummary(recipe, state));
    }

    // 捨てるレシピの要約には「（捨てる）」が付く．
    [Fact]
    public void Summary_Disposal_IsMarked()
    {
        var state = Sample();

        Assert.Equal("見本の煙 → 見本のもや（捨てる）",
            DisplayText.RecipeSummary(Find(state, "SampleVentFume"), state));
    }

    // 発電するレシピは，出力に電力が出る．
    [Fact]
    public void Summary_Generator_ShowsPower()
    {
        var state = Sample();

        Assert.Equal("見本の回転力 → 電力", DisplayText.RecipeSummary(Find(state, "SampleGenerate"), state));
    }

    // 製品も出して発電するレシピは，要約でも，先頭の製品のあとに電力を足す．
    [Fact]
    public void Summary_GeneratorWithProduct_AddsPowerAfterFirstOutput()
    {
        var state = Sample();
        var recipe = Made(["Sample_Fuel"], ["Sample_Steam", "Sample_Dross"], generatedKw: 100);

        Assert.Equal("見本の燃料 → 見本の蒸気 + 電力", DisplayText.RecipeSummary(recipe, state));
    }

    // 言語を英語にすると，名前と「（捨てる）」も英語になる．
    [Fact]
    public void Summary_English()
    {
        var state = Sample();
        state.Loc.Language = UiLanguage.English;

        Assert.Equal("Sample ore + Sample fuel → Sample melt",
            DisplayText.RecipeSummary(Find(state, "SampleSmeltOre"), state));
        Assert.Equal("Sample fume → Sample haze (disposal)",
            DisplayText.RecipeSummary(Find(state, "SampleVentFume"), state));
    }

    // 詳しいほうは，全部の入出力と，1 台・月あたりの量．
    [Fact]
    public void Detail_ListsEverythingPerMachine()
    {
        var state = Sample();

        Assert.Equal("見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12",
            DisplayText.RecipeDetail(Find(state, "SampleSmeltOre"), state));
    }

    // 並べる形は，名前・絵の場所・量の組．絵が無ければ null，発電は最後に電力が入る．
    [Fact]
    public void Items_CarryNameIconAndAmount()
    {
        var state = Sample();

        Assert.Collection(
            DisplayText.RecipeItems(Find(state, "SampleSmeltOre"), PortDirection.Input, state),
            item => AssertItem(item, "見本の鉱石", @"icons\Sample_Ore.png", "24"),
            item => AssertItem(item, "見本の燃料", @"icons\Sample_Fuel.png", "6"));
        Assert.Collection(
            DisplayText.RecipeItems(Find(state, "SampleMixGel"), PortDirection.Output, state),
            item => AssertItem(item, "見本のゲル", "Sample_Gel.png", "15"),
            item => AssertItem(item, "見本のかたまり", null, "?"));
        Assert.Collection(
            DisplayText.RecipeItems(Find(state, "SampleGenerate"), PortDirection.Output, state),
            item => AssertItem(item, "電力", null, "450 kW"));
        Assert.Collection(
            DisplayText.RecipeItems(Find(state, "SampleGenerate"), PortDirection.Input, state),
            item => AssertItem(item, "見本の回転力", "Sample_Torque.png", "500"));
    }

    // 端数・決まっていない量・電力・割らない量の出し方．
    [Theory]
    [InlineData("SamplePartFromPlate", "見本の板 4.3 → 見本の部品 2.6")]
    [InlineData("SampleMixGel", "見本の水 25 + 見本の鉱石 5 → 見本のゲル 15 + 見本のかたまり ?")]
    [InlineData("SampleGenerate", "見本の回転力 500 → 電力 450 kW")]
    [InlineData("SampleSpin", "見本の蒸気 24 → 見本の回転力 500")]
    public void Detail_Fractions_UnknownAndPower(string recipeId, string expected)
    {
        var state = Sample();

        Assert.Equal(expected, DisplayText.RecipeDetail(Find(state, recipeId), state));
    }

    // 入力か出力が無いレシピは，矢印の外に空白を残さない．
    [Fact]
    public void Text_WithoutInputsOrOutputs_HasNoStraySpace()
    {
        var state = Sample();
        var source = Made([], ["Sample_Water"]);
        var sink = Made(["Sample_Water"], []);

        Assert.Equal("→ 見本の水", DisplayText.RecipeSummary(source, state));
        Assert.Equal("見本の水 →", DisplayText.RecipeSummary(sink, state));
        Assert.Equal("→ 見本の水 1", DisplayText.RecipeDetail(source, state));
        Assert.Equal("見本の水 1 →", DisplayText.RecipeDetail(sink, state));
    }

    private static PlannerState Sample()
    {
        var state = new PlannerState(new Loc());
        state.SetDataset(SampleData.Load());
        return state;
    }

    private static Recipe Find(PlannerState state, string recipeId) =>
        state.Dataset.Buildings.SelectMany(building => building.Recipes).Single(recipe => recipe.Id == recipeId);

    private static void AssertItem(RecipeItemView item, string name, string? iconEnd, string amount)
    {
        Assert.Equal(name, item.Name);
        if (iconEnd is null)
        {
            Assert.Null(item.IconPath);
        }
        else
        {
            Assert.NotNull(item.IconPath);
            Assert.EndsWith(iconEnd, item.IconPath, StringComparison.Ordinal);
        }

        Assert.Equal(amount, item.AmountText);
    }

    // 見本に無い形を作るための，架空のレシピ（所要時間が 1 か月なので，どの量も月あたり 1）．
    private static Recipe Made(string[] inputs, string[] outputs, Rational? generatedKw = null) =>
        new("Sample_Made", LocalizedNames.Empty, IsUnlocked: true, PortLookup.TicksPerMonth, DestroyReason: null,
            ElectricityKw: null, generatedKw, Items(inputs), Items(outputs));

    private static ImmutableArray<RecipeItem> Items(string[] productIds) =>
        [.. productIds.Select(id => new RecipeItem(id, Rational.One, IsRate: false))];
}
