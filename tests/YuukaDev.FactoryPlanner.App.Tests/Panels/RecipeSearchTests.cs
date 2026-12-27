using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class RecipeSearchTests
{
    // 語は空白で区切る．全角の英数字と空白は半角にする．空の語は入れない．
    [Theory]
    [InlineData("炉 溶湯", new[] { "炉", "溶湯" })]
    [InlineData("炉　溶湯", new[] { "炉", "溶湯" })]
    [InlineData("  ", new string[0])]
    [InlineData(null, new string[0])]
    [InlineData("ＳＰＩＮ", new[] { "SPIN" })]
    public void Words_SplitOnSpaces_Normalized(string? text, string[] expected)
    {
        Assert.Equal(expected, RecipeSearch.Words(text).ToArray());
    }

    // 語の全部が含まれるとき当たる．大文字・小文字と，全角・半角は区別しない．語が無ければ当たる．
    [Theory]
    [InlineData("見本の炉\nSampleSmelter", new string[0], true)]
    [InlineData("見本の炉\nSampleSmelter", new[] { "smelter" }, true)]
    [InlineData("見本の炉\nSampleSmelter", new[] { "炉", "SAMPLE" }, true)]
    [InlineData("見本の炉\nSampleSmelter", new[] { "炉", "鋳型" }, false)]
    [InlineData("ＡＢＣ", new[] { "abc" }, true)]
    public void Matches_AllWords_IgnoringCaseAndWidth(string haystack, string[] words, bool expected)
    {
        Assert.Equal(expected, RecipeSearch.Matches(haystack, [.. words]));
    }

    // 貼り付けなどで半端なサロゲートが入っても，例外を出さずに当たり外れを返す．
    [Fact]
    public void LoneSurrogate_DoesNotThrow()
    {
        var words = RecipeSearch.Words("炉 \uD800");

        Assert.Equal(2, words.Length);
        Assert.False(RecipeSearch.Matches("見本の炉", words));
        Assert.True(RecipeSearch.Matches("見本の炉 \uDC00", RecipeSearch.Words("炉")));
    }

    // 検索の対象には，建物の名前と ID，レシピの ID，入出力の製品の名前と ID が，いまの言語で入る．
    [Fact]
    public void Haystack_HasNamesAndIds()
    {
        var loc = new Loc();
        var state = new PlannerState(loc);
        var dataset = SampleData.Load();
        state.SetDataset(dataset);
        var building = dataset.FindBuilding("SampleSmelter")!;
        var recipe = building.FindRecipe("SampleSmeltOre")!;

        var japanese = RecipeSearch.Haystack(building, recipe, state);

        Assert.Contains("見本の炉", japanese);
        Assert.Contains("SampleSmelter", japanese);
        Assert.Contains("SampleSmeltOre", japanese);
        Assert.Contains("見本の鉱石", japanese);
        Assert.Contains("Sample_Ore", japanese);
        Assert.Contains("見本の煙", japanese);
        Assert.Contains("Sample_Fume", japanese);

        loc.Language = UiLanguage.English;
        var english = RecipeSearch.Haystack(building, recipe, state);

        Assert.Contains("Sample smelter", english);
        Assert.DoesNotContain("見本の炉", english);
    }
}
