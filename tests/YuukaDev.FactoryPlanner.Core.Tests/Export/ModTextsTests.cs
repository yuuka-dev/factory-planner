using System.Text.RegularExpressions;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class ModTextsTests
{
    // 表にする前に MOD が出していた文．1 文字も変えない
    [Theory]
    [InlineData("en-US", ModTexts.Button, "Export to Factory Planner")]
    [InlineData("en-US", ModTexts.Exported, "Exported to Factory Planner (machines: {0}, links: {1})")]
    [InlineData("en-US", ModTexts.PartlyUnread, "Some buildings could not be read")]
    [InlineData("en-US", ModTexts.Truncated, "Reading stopped at the limit")]
    [InlineData("en-US", ModTexts.Separator, ". ")]
    [InlineData("en-US", ModTexts.NoMachines, "No machine with a recipe in the selected area")]
    [InlineData("en-US", ModTexts.Failed, "Export to Factory Planner failed. See the game log.")]
    [InlineData("ja-JP", ModTexts.Button, "Factory Planner へ書き出す")]
    [InlineData("ja-JP", ModTexts.Exported, "機械 {0} 台・線 {1} 本を書き出しました")]
    [InlineData("ja-JP", ModTexts.PartlyUnread, "一部の建物を読めませんでした")]
    [InlineData("ja-JP", ModTexts.Truncated, "上限で打ち切りました")]
    [InlineData("ja-JP", ModTexts.Separator, "．")]
    [InlineData("ja-JP", ModTexts.NoMachines, "箱にできる機械がありません")]
    [InlineData("ja-JP", ModTexts.Failed, "Factory Planner への書き出しに失敗しました．ゲームのログを見てください．")]
    public void Get_EnglishAndJapanese_AreUnchanged(string cultureId, string key, string expected) =>
        Assert.Equal(expected, ModTexts.Get(cultureId, key));

    // 成功の知らせは，欠けがあれば後ろに足す
    [Theory]
    [InlineData("en-US", false, false, "Exported to Factory Planner (machines: 3, links: 2)")]
    [InlineData("en-US", true, false,
        "Exported to Factory Planner (machines: 3, links: 2). Some buildings could not be read")]
    [InlineData("en-US", false, true,
        "Exported to Factory Planner (machines: 3, links: 2). Reading stopped at the limit")]
    [InlineData("en-US", true, true,
        "Exported to Factory Planner (machines: 3, links: 2). Some buildings could not be read. Reading stopped at the limit")]
    [InlineData("ja-JP", false, false, "機械 3 台・線 2 本を書き出しました")]
    [InlineData("ja-JP", true, false, "機械 3 台・線 2 本を書き出しました．一部の建物を読めませんでした")]
    [InlineData("ja-JP", false, true, "機械 3 台・線 2 本を書き出しました．上限で打ち切りました")]
    [InlineData("ja-JP", true, true, "機械 3 台・線 2 本を書き出しました．一部の建物を読めませんでした．上限で打ち切りました")]
    public void ExportedNotice_JoinsSentences(string cultureId, bool partlyUnread, bool truncated, string expected) =>
        Assert.Equal(expected, ModTexts.ExportedNotice(cultureId, 3, 2, partlyUnread, truncated));

    // ゲームの言語が日本語でなく，表にも無いときは英語
    [Theory]
    [InlineData("ja", "Factory Planner へ書き出す")]
    [InlineData("ja_JP", "Factory Planner へ書き出す")]
    [InlineData("JA-jp", "Factory Planner へ書き出す")]
    [InlineData("en-US", "Export to Factory Planner")]
    [InlineData("fi-FI", "Export to Factory Planner")]
    [InlineData("", "Export to Factory Planner")]
    [InlineData("???", "Export to Factory Planner")]
    [InlineData(null, "Export to Factory Planner")]
    public void Get_PicksTheLanguage(string? cultureId, string expected) =>
        Assert.Equal(expected, ModTexts.Get(cultureId, ModTexts.Button));

    // 知らない鍵は，鍵そのもの
    [Fact]
    public void UnknownKey_IsReturnedAsIs()
    {
        Assert.All(ModTexts.Languages, language =>
        {
            Assert.Equal("no.such", ModTexts.Get(language, "no.such"));
            Assert.Equal("no.such", ModTexts.Format(language, "no.such", 1));
        });
    }

    // 差し込みが足りなければ，例外を出さず，鍵を返す
    [Fact]
    public void Format_TooFewArguments_ReturnsKey() =>
        Assert.Equal(ModTexts.Exported, ModTexts.Format("ja-JP", ModTexts.Exported, 1));

    // その言語の文への差し込みで例外が出たら，英語の文に差し込む
    [Fact]
    public void Format_Failure_UsesEnglish() =>
        Assert.Equal(
            "Exported to Factory Planner (machines: once, links: 2)",
            ModTexts.Format("ja-JP", ModTexts.Exported, new ThrowsOnce(), 2));

    // 鍵は 7 つで，英語の表は全部を持つ
    [Fact]
    public void Keys_AreAllInEnglish()
    {
        Assert.Equal(
            ["button", "exported", "partlyUnread", "truncated", "separator", "noMachines", "failed"],
            ModTexts.Keys);
        Assert.Equal(ModTexts.Keys.Order(StringComparer.Ordinal), ModTexts.Table("en").Keys.Order(StringComparer.Ordinal));
    }

    // どの言語も，鍵が英語にあり，差し込みの番号の集まりが英語と同じ
    [Fact]
    public void Tables_UseEnglishKeys_AndPlaceholders()
    {
        var english = ModTexts.Table("en");

        Assert.All(ModTexts.Languages, language => Assert.All(ModTexts.Table(language), pair =>
        {
            Assert.True(english.ContainsKey(pair.Key), $"{language} {pair.Key}");
            Assert.Equal(
                (language, pair.Key, Placeholders(english[pair.Key])),
                (language, pair.Key, Placeholders(pair.Value)));
        }));
    }

    // アプリと同じ 22 言語
    [Fact]
    public void Languages_AreThe22OfTheGame() =>
        Assert.Equal(
            [
                "en", "en-GB", "ca", "cs", "de", "es", "et", "fr", "hu", "it", "ja", "ko", "nb", "nl", "pl", "pt-BR",
                "ru", "sv", "tr", "uk", "zh-Hans", "zh-Hant",
            ],
            ModTexts.Languages);

    // en-GB は英語と違う文言が無く，ほかの言語は全部の鍵を持つ
    [Fact]
    public void Tables_ExceptBritishEnglish_HaveEveryKey()
    {
        Assert.Empty(ModTexts.Table("en-GB"));
        Assert.All(ModTexts.Languages.Where(language => language != "en-GB"), language => Assert.Equal(
            (language, Joined(ModTexts.Keys)),
            (language, Joined(ModTexts.Table(language).Keys))));

        static string Joined(IEnumerable<string> keys) => string.Join(" ", keys.Order(StringComparer.Ordinal));
    }

    // 空の文言は無く，前後に空白が無い（文と文の間に置くものは，空白を含んでよい）．改行の数は英語と同じで，
    // アプリ名はそのまま．差し込みのある文は string.Format に通る
    [Fact]
    public void Tables_AreWellFormed()
    {
        var english = ModTexts.Table("en");

        Assert.All(ModTexts.Languages, language => Assert.All(ModTexts.Table(language), pair =>
        {
            var where = $"{language} {pair.Key}";
            Assert.NotEmpty(pair.Value);
            if (pair.Key != ModTexts.Separator)
            {
                Assert.False(string.IsNullOrWhiteSpace(pair.Value), where);
                Assert.Equal(pair.Value.Trim(), pair.Value);
            }

            Assert.Equal((where, Count(english[pair.Key], "\n")), (where, Count(pair.Value, "\n")));
            // 日本語の「書き出せた」の文は，表にする前からアプリ名を含まないので，そのまま
            if ((language, pair.Key) != ("ja", ModTexts.Exported))
            {
                Assert.Equal(
                    (where, Count(english[pair.Key], "Factory Planner")),
                    (where, Count(pair.Value, "Factory Planner")));
            }

            var error = Record.Exception(() => string.Format(CultureInfo.InvariantCulture, pair.Value, 3, 2));
            Assert.True(error is null, $"{where}: {error?.Message}");
        }));
    }

    // ゲームの言語の書き方（地域つき）から，その言語の表を引く
    [Theory]
    [InlineData("de-DE", "de")]
    [InlineData("fr-FR", "fr")]
    [InlineData("ko-KR", "ko")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-PT", "pt-BR")]
    [InlineData("nb-NO", "nb")]
    [InlineData("no", "nb")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("zh-TW", "zh-Hant")]
    [InlineData("uk-UA", "uk")]
    public void Get_UsesTheTableOfTheGameLanguage(string cultureId, string language)
    {
        var expected = ModTexts.Table(language)[ModTexts.Failed];

        Assert.NotEqual(ModTexts.Table("en")[ModTexts.Failed], expected);
        Assert.Equal(expected, ModTexts.Get(cultureId, ModTexts.Failed));
    }

    // en-GB は表が空なので，英語で出る
    [Fact]
    public void Get_BritishEnglish_UsesEnglish() =>
        Assert.All(ModTexts.Keys, key => Assert.Equal(ModTexts.Table("en")[key], ModTexts.Get("en-GB", key)));

    // どの言語でも，知らせは，その言語の文と区切りだけで組み立てる
    [Fact]
    public void ExportedNotice_JoinsWithTheSeparatorOfTheLanguage()
    {
        Assert.All(ModTexts.Languages.Where(language => language != "en-GB"), language =>
        {
            var table = ModTexts.Table(language);
            var expected = string.Format(CultureInfo.InvariantCulture, table[ModTexts.Exported], 3, 2)
                + table[ModTexts.Separator] + table[ModTexts.PartlyUnread]
                + table[ModTexts.Separator] + table[ModTexts.Truncated];

            Assert.Equal(expected, ModTexts.ExportedNotice(language, 3, 2, partlyUnread: true, truncated: true));
        });
    }

    // 表に無い言語の表は空（例外にしない）
    [Fact]
    public void Table_UnknownLanguage_IsEmpty() => Assert.Empty(ModTexts.Table("xx"));

    // text の中に part が出てくる回数
    private static int Count(string text, string part) => text.Split(part, StringSplitOptions.None).Length - 1;

    // 差し込みの番号の集まり（{{ は差し込みではない）
    private static string Placeholders(string text)
    {
        var bare = text.Replace("{{", "", StringComparison.Ordinal).Replace("}}", "", StringComparison.Ordinal);
        return string.Join(",", Regex.Matches(bare, @"\{(\d+)(?:,[^{}:]*)?(?::[^{}]*)?\}")
            .Select(match => match.Groups[1].Value).Distinct().Order(StringComparer.Ordinal));
    }

    // 1 回目の文字列化だけ失敗する差し込みの値（訳の差し込みの失敗の代わり）
    private sealed class ThrowsOnce
    {
        private bool _thrown;

        public override string ToString()
        {
            if (!_thrown)
            {
                _thrown = true;
                throw new FormatException("1 回目");
            }

            return "once";
        }
    }
}
