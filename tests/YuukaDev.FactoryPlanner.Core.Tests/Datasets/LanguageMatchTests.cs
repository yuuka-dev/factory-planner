namespace YuukaDev.FactoryPlanner.Core.Tests;

public class LanguageMatchTests
{
    /// <summary>ゲームが対応する 22 言語のコード．</summary>
    private const string GameLanguages =
        "en, en-GB, ca, cs, de, es, et, fr, hu, it, ja, ko, nb, nl, pl, pt-BR, ru, sv, tr, uk, zh-Hans, zh-Hant";

    /// <summary>「, 」で区切った一覧を，候補にする．空文字は，候補なし．</summary>
    private static string[] Candidates(string list) =>
        list.Split(", ", StringSplitOptions.RemoveEmptyEntries);

    [Theory]
    // そのまま一致（「_」と「-」，大文字と小文字は区別しない）
    [InlineData("de", "en, de, ja", "de")]
    [InlineData("de-AT", "en, de", "de")]
    [InlineData("de_DE", "de", "de")]
    [InlineData("DE-de", "de", "de")]
    // 中国語は，文字の種類（書いていなければ地域から決める）で合わせる
    [InlineData("zh-CN", "zh-Hans, zh-Hant, en", "zh-Hans")]
    [InlineData("zh-SG", "zh-Hans, zh-Hant", "zh-Hans")]
    [InlineData("zh", "zh-Hant, zh-Hans", "zh-Hans")]
    [InlineData("zh-TW", "zh-Hans, zh-Hant", "zh-Hant")]
    [InlineData("zh-HK", "zh-Hans, zh-Hant", "zh-Hant")]
    [InlineData("zh-MO", "zh-Hans, zh-Hant", "zh-Hant")]
    [InlineData("zh-Hant-HK", "zh-Hans, zh-Hant", "zh-Hant")]
    [InlineData("zh-Hans", "zh-CN, en-US", "zh-CN")]
    [InlineData("zh-Hant", "zh-CN, en-US", null)]
    [InlineData("zh_Hans", "zh-Hans", "zh-Hans")]
    // 言語の部分が同じものを選ぶ
    [InlineData("pt-PT", "pt-BR, en", "pt-BR")]
    // 言語の別名
    [InlineData("nn-NO", "nb, en", "nb")]
    [InlineData("no", "nb, en", "nb")]
    [InlineData("nb-NO", "nb, en", "nb")]
    [InlineData("nb", "nb-NO, en-US", "nb-NO")]
    // 別名は，候補の側にも当てる（返すのは，候補の書き方のまま）
    [InlineData("nb", "no-NO, en-US", "no-NO")]
    [InlineData("no", "no", "no")]
    [InlineData("nn-NO", "nn, en", "nn")]
    [InlineData("nb", "nn-NO, en", "nn-NO")]
    // 地域を落とす順と，地域の無い候補の優先
    [InlineData("en-GB", "en, en-GB", "en-GB")]
    [InlineData("en-AU", "en, en-GB", "en")]
    [InlineData("en-US", "en, en-GB", "en")]
    [InlineData("en", "en-US, ja-JP", "en-US")]
    [InlineData("en-GB", "en-US, ja-JP", "en-US")]
    [InlineData("en-AU", "en-GB, en-US", "en-GB")]
    [InlineData("ja", "en-US, ja-JP", "ja-JP")]
    // 合うものが無い
    [InlineData("fi-FI", GameLanguages, null)]
    [InlineData(null, "en", null)]
    [InlineData("", "en", null)]
    [InlineData("???", "en", null)]
    [InlineData("-", "en", null)]
    [InlineData("de", "", null)]
    // 言語として読めない候補は，飛ばす
    [InlineData("de", "???, de", "de")]
    public void Pick_ChoosesBestCandidate(string? wanted, string candidates, string? expected) =>
        Assert.Equal(expected, LanguageMatch.Pick(wanted, Candidates(candidates)));

    // 返すのは候補の文字列そのもの（書き方を直さない）
    [Fact]
    public void Pick_ReturnsCandidateAsWritten() =>
        Assert.Equal("DE_de", LanguageMatch.Pick("de-DE", ["DE_de"]));

    // 22 言語の一覧は，それぞれ自分自身を選ぶ
    [Fact]
    public void Pick_EveryGameLanguage_PicksItself()
    {
        var all = Candidates(GameLanguages);

        Assert.Equal(22, all.Length);
        Assert.All(all, code => Assert.Equal(code, LanguageMatch.Pick(code, all)));
    }
}
