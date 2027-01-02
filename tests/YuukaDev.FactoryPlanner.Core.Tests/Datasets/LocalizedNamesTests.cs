namespace YuukaDev.FactoryPlanner.Core.Tests;

public class LocalizedNamesTests
{
    private static LocalizedNames Names(params (string Language, string Name)[] names) =>
        new(names.Select(pair => KeyValuePair.Create(pair.Language, pair.Name)));

    // 選んだ言語の名前を出す
    [Fact]
    public void Resolve_PrefersRequestedLanguage()
    {
        var names = Names(("ja-JP", "鉄"), ("en-US", "Iron"));

        Assert.Equal("鉄", names.Resolve("ja-JP", "X"));
        Assert.Equal("Iron", names.Resolve("en-US", "X"));
    }

    // 選んだ言語が無ければ，ほかの言語の名前を出す
    [Fact]
    public void Resolve_FallsBackToOtherLanguage() =>
        Assert.Equal("Iron", Names(("en-US", "Iron")).Resolve("ja-JP", "X"));

    // 名前が 1 つも無ければ，ID を出す
    [Fact]
    public void Resolve_FallsBackToId() =>
        Assert.Equal("X", LocalizedNames.Empty.Resolve("ja-JP", "X"));

    // 空文字の名前は「無い」として扱う
    [Fact]
    public void Resolve_TreatsEmptyNameAsMissing() =>
        Assert.Equal("Iron", Names(("ja-JP", ""), ("en-US", "Iron")).Resolve("ja-JP", "X"));

    // 鍵がそのまま無くても，画面の言語に合う言語の名前を出す．合うものが無ければ，英語（en-US）
    [Theory]
    [InlineData("de", "Eisen")]
    [InlineData("ja", "Iron")]
    [InlineData("ja-JP", "Iron")]
    [InlineData("en-GB", "Iron")]
    public void Resolve_MatchesLanguage_ThenEnglish(string language, string expected) =>
        Assert.Equal(expected, Names(("de-DE", "Eisen"), ("en-US", "Iron")).Resolve(language, "X"));

    // 合う言語も英語も無ければ，ある名前を出す
    [Fact]
    public void Resolve_NoMatchAndNoEnglish_UsesAvailableName() =>
        Assert.Equal("鉄", Names(("ja-JP", "鉄")).Resolve("de", "X"));

    // 言語が合っても，空の名前は選ばない
    [Fact]
    public void Resolve_MatchedNameIsEmpty_FallsBackToEnglish() =>
        Assert.Equal("Iron", Names(("de-DE", ""), ("en-US", "Iron")).Resolve("de", "X"));

    // 英語の名前が空なら，無いと同じ
    [Fact]
    public void Resolve_EnglishNameIsEmpty_UsesAvailableName() =>
        Assert.Equal("Eisen", Names(("de-DE", "Eisen"), ("en-US", "")).Resolve("ja", "X"));

    // 中国語は，文字の種類が合うものだけを選ぶ
    [Theory]
    [InlineData("zh-Hans", "铁")]
    [InlineData("zh-Hant", "Iron")]
    public void Resolve_Chinese_MatchesScript(string language, string expected) =>
        Assert.Equal(expected, Names(("zh-CN", "铁"), ("en-US", "Iron")).Resolve(language, "X"));

    // 名前が 1 つも無ければ，言語を合わせる段を通っても ID を出す
    [Fact]
    public void Resolve_NoNames_ReturnsId() =>
        Assert.Equal("Product_Iron", LocalizedNames.Empty.Resolve("de", "Product_Iron"));

    // ほかの言語は，言語コードの順（Ordinal）で最初のもの（渡した順ではない）
    [Fact]
    public void Resolve_OtherLanguage_IsFirstInOrdinalOrder() =>
        Assert.Equal("Eisen", Names(("fr-FR", "Fer"), ("de-DE", "Eisen")).Resolve("ja-JP", "X"));
}
