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

    // 表に無い言語の表は空（例外にしない）
    [Fact]
    public void Table_UnknownLanguage_IsEmpty() => Assert.Empty(ModTexts.Table("xx"));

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
