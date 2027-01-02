using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Shell;

namespace YuukaDev.FactoryPlanner.App.Tests;

// ファイルの窓の絞り込み（file.filter）を，訳の形が違っても止まらないように選ぶ
public sealed class FileDialogFilterTests
{
    private const string English = "Plan (*.fplan)|*.fplan|All files (*.*)|*.*";

    // 区切りの数かパターンが英語と違う訳は，英語にする
    [Theory]
    [InlineData("a|*.fplan|b")]
    [InlineData("a|*.txt|b|*.*")]
    [InlineData("")]
    [InlineData("a|*.fplan|b|*.*|c|*.*")]
    [InlineData("a|*.fplan|b|*.* ")]
    [InlineData("a|*.FPLAN|b|*.*")]
    [InlineData("a|*.*|b|*.fplan")]
    [InlineData("a*.fplan")]
    public void Choose_DifferentShape_UsesEnglish(string translated) =>
        Assert.Equal(English, FileDialogFilter.Choose(translated, English));

    // 形が同じ訳は，そのまま
    [Fact]
    public void Choose_SameShape_KeepsTranslation()
    {
        const string translated = "Plan (*.fplan)|*.fplan|Alle Dateien (*.*)|*.*";

        Assert.Same(translated, FileDialogFilter.Choose(translated, English));
    }

    // 画面の言語の訳が壊れていれば，本物の英語の文言にする
    [Fact]
    public void For_BrokenTranslation_UsesEnglishText()
    {
        var loc = new Loc(UiLanguage.FromCode("de")!, (_, _) => "a|*.fplan|b");

        Assert.Equal(Texts.Get(UiLanguage.English, "file.filter"), FileDialogFilter.For(loc));
    }

    // 入っている訳は，どれも形が合っていて，そのまま使う
    [Fact]
    public void For_EveryLanguage_UsesItsOwnText() =>
        Assert.All(UiLanguage.All, language =>
            Assert.Equal(Texts.Get(language, "file.filter"), FileDialogFilter.For(new Loc(language))));
}
