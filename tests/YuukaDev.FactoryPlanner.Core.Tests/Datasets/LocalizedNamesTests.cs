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

    // ほかの言語は，言語コードの順（Ordinal）で最初のもの（渡した順ではない）
    [Fact]
    public void Resolve_OtherLanguage_IsFirstInOrdinalOrder() =>
        Assert.Equal("Eisen", Names(("fr-FR", "Fer"), ("de-DE", "Eisen")).Resolve("ja-JP", "X"));
}
