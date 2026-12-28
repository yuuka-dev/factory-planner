using System.ComponentModel.Design;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using YuukaDev.FactoryPlanner.App.Localization;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class LocTests
{
    // 表の全部の鍵に，日本語と英語の両方の文言がある．
    [Fact]
    public void Texts_EveryKeyHasBothLanguages_NonEmpty()
    {
        Assert.NotEmpty(Texts.Keys);
        Assert.All(Texts.Keys, key =>
        {
            Assert.False(string.IsNullOrWhiteSpace(Texts.Get(UiLanguage.Japanese, key)), key);
            Assert.False(string.IsNullOrWhiteSpace(Texts.Get(UiLanguage.English, key)), key);
        });
    }

    // 差し込みの番号の集まりは，鍵ごとに，日本語と英語で同じ．
    [Fact]
    public void Texts_PlaceholdersMatchBetweenLanguages()
    {
        Assert.All(Texts.Keys, key => Assert.Equal(
            (key, Placeholders(Texts.Get(UiLanguage.Japanese, key))),
            (key, Placeholders(Texts.Get(UiLanguage.English, key)))));
    }

    // 日本語の句読点は「，」「．」で，「、」「。」は使わない．
    [Fact]
    public void Texts_JapaneseUsesFullWidthCommaAndPeriod()
    {
        Assert.All(Texts.Keys, key =>
        {
            var text = Texts.Get(UiLanguage.Japanese, key);
            Assert.DoesNotContain("、", text, StringComparison.Ordinal);
            Assert.DoesNotContain("。", text, StringComparison.Ordinal);
        });
    }

    // 無い鍵は，鍵そのものが返る（画面を止めない）．
    [Fact]
    public void Texts_UnknownKey_ReturnsKey()
    {
        Assert.Equal("no.such", Texts.Get(UiLanguage.Japanese, "no.such"));
    }

    // 添字は，いまの言語の文言を返す．
    [Fact]
    public void Indexer_FollowsLanguage()
    {
        var loc = new Loc();
        Assert.Equal("ファイル", loc["menu.file"]);

        loc.Language = UiLanguage.English;

        Assert.Equal("File", loc["menu.file"]);
    }

    // 言語を変えると，添字と言語の知らせ，そのあと LanguageChanged が，1 回ずつ上がる．同じ言語を入れても，何も上がらない．
    [Fact]
    public void Language_Change_RaisesItemAndLanguageChanged_Once()
    {
        var loc = new Loc();
        var events = new List<string?>();
        loc.PropertyChanged += (_, e) => events.Add(e.PropertyName);
        loc.LanguageChanged += () => events.Add("LanguageChanged");

        loc.Language = UiLanguage.English;

        Assert.Equal(["Item[]", "Language", "LanguageChanged"], events);

        loc.Language = UiLanguage.English;

        Assert.Equal(["Item[]", "Language", "LanguageChanged"], events);
    }

    // 差し込みを埋める．不足の札の負の記号は U+2212．
    [Fact]
    public void Format_FillsPlaceholders()
    {
        var loc = new Loc();

        Assert.Equal("不足 \u22126", loc.Format("badge.shortage", "6"));
    }

    // データセットの名前を引く言語コード．
    [Fact]
    public void DataLanguage_MapsToCodes()
    {
        Assert.Equal("ja-JP", new Loc(UiLanguage.Japanese).DataLanguage);
        Assert.Equal("en-US", new Loc(UiLanguage.English).DataLanguage);
    }

    // 言語が ja なら日本語，ほかは英語（名前の無い文化は InvariantCulture）．
    [Theory]
    [InlineData("ja-JP", UiLanguage.Japanese)]
    [InlineData("en-US", UiLanguage.English)]
    [InlineData("fr-FR", UiLanguage.English)]
    [InlineData("", UiLanguage.English)]
    public void FromCulture_JaIsJapanese_OthersEnglish(string culture, UiLanguage expected)
    {
        Assert.Equal(expected, Loc.FromCulture(CultureInfo.GetCultureInfo(culture)));
    }

    // 設定に書くコードは，読み戻すと同じ言語になる．知らないコードは null．
    [Fact]
    public void Codes_RoundTrip_AndRejectUnknown()
    {
        Assert.Equal("ja", Loc.ToCode(UiLanguage.Japanese));
        Assert.Equal("en", Loc.ToCode(UiLanguage.English));
        Assert.All(Enum.GetValues<UiLanguage>(),
            language => Assert.Equal(language, Loc.FromCode(Loc.ToCode(language))));
        Assert.Null(Loc.FromCode("fr"));
        Assert.Null(Loc.FromCode(null));
        Assert.Null(Loc.FromCode(""));
    }

    // 結び付けを返すので，言語を変えると，その場で文字が変わる．
    [Fact]
    public void TextExtension_UpdatesWhenLanguageChanges()
    {
        Sta.Run(() =>
        {
            try
            {
                Loc.Instance.Language = UiLanguage.Japanese;
                var text = new TextBlock();
                // 何も持たないサービスの入れ物を渡すと，結び付け（Binding）そのものが返る．
                var binding = Assert.IsType<Binding>(
                    new TextExtension("menu.file").ProvideValue(new ServiceContainer()));
                Assert.Equal(BindingMode.OneWay, binding.Mode);

                text.SetBinding(TextBlock.TextProperty, binding);
                Assert.Equal("ファイル", text.Text);

                Loc.Instance.Language = UiLanguage.English;

                Assert.Equal("File", text.Text);
            }
            finally
            {
                Loc.Instance.Language = UiLanguage.Japanese;
            }
        });
    }

    // XAML に書いた {l:Text menu.file}（点を含む鍵）も，言語に追従する．
    [Fact]
    public void TextExtension_InXaml_FollowsLanguage()
    {
        Sta.Run(() =>
        {
            try
            {
                Loc.Instance.Language = UiLanguage.Japanese;
                var text = (TextBlock)XamlReader.Parse(
                    """
                    <TextBlock xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                               xmlns:l="clr-namespace:YuukaDev.FactoryPlanner.App.Localization;assembly=FactoryPlanner"
                               Text="{l:Text menu.file}" />
                    """);
                Assert.Equal("ファイル", text.Text);

                Loc.Instance.Language = UiLanguage.English;

                Assert.Equal("File", text.Text);
            }
            finally
            {
                Loc.Instance.Language = UiLanguage.Japanese;
            }
        });
    }

    private static string Placeholders(string text) =>
        string.Join(",", Regex.Matches(text, @"\{\d+\}").Select(match => match.Value).Distinct().Order(StringComparer.Ordinal));
}
