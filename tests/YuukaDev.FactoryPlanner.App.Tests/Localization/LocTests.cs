using System.ComponentModel.Design;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.Services;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class LocTests
{
    // コード，一覧に出す名前，フォントの並び（一覧の順）
    private static readonly (string Code, string NativeName, string FontFamily)[] Expected =
    [
        ("en", "English", "Segoe UI"),
        ("en-GB", "English (UK)", "Segoe UI"),
        ("ca", "Català", "Segoe UI"),
        ("cs", "Čeština", "Segoe UI"),
        ("de", "Deutsch", "Segoe UI"),
        ("es", "Español", "Segoe UI"),
        ("et", "Eesti", "Segoe UI"),
        ("fr", "Français", "Segoe UI"),
        ("hu", "Magyar", "Segoe UI"),
        ("it", "Italiano", "Segoe UI"),
        ("ja", "日本語", "Noto Sans JP, Meiryo UI"),
        ("ko", "한국어", "Malgun Gothic, Segoe UI"),
        ("nb", "Norsk bokmål", "Segoe UI"),
        ("nl", "Nederlands", "Segoe UI"),
        ("pl", "Polski", "Segoe UI"),
        ("pt-BR", "Português (Brasil)", "Segoe UI"),
        ("ru", "Русский", "Segoe UI"),
        ("sv", "Svenska", "Segoe UI"),
        ("tr", "Türkçe", "Segoe UI"),
        ("uk", "Українська", "Segoe UI"),
        ("zh-Hans", "简体中文", "Microsoft YaHei UI, Segoe UI"),
        ("zh-Hant", "繁體中文", "Microsoft JhengHei UI, Segoe UI"),
    ];

    private static UiLanguage Language(string code) => UiLanguage.FromCode(code)!;

    // ----- 言語の一覧 -----

    // 言語は 22 個で，順・名前・フォントは決めたとおり．どのコードも，文化として読める．
    [Fact]
    public void All_Has22Languages_InOrder()
    {
        Assert.Equal(22, UiLanguage.All.Count);
        Assert.Equal(Expected,
            UiLanguage.All.Select(language => (language.Code, language.NativeName, language.FontFamily)).ToArray());
        Assert.All(UiLanguage.All, language =>
        {
            Assert.Equal(language.Code, CultureInfo.GetCultureInfo(language.Code).Name);
            Assert.False(string.IsNullOrWhiteSpace(language.NativeName), language.Code);
            Assert.False(string.IsNullOrWhiteSpace(language.FontFamily), language.Code);
        });
        Assert.Same(UiLanguage.English, UiLanguage.All[0]);
        Assert.Same(UiLanguage.Japanese, Language("ja"));
    }

    // コードから引くと，同じ実体が返る．大文字・小文字は区別しない．
    [Fact]
    public void FromCode_RoundTrips_AndRejectsUnknown()
    {
        Assert.All(UiLanguage.All, language =>
        {
            Assert.Same(language, UiLanguage.FromCode(language.Code));
            Assert.Same(language, Loc.FromCode(Loc.ToCode(language)));
        });
        Assert.Same(UiLanguage.Japanese, UiLanguage.FromCode("JA"));
        Assert.Equal("ja", Loc.ToCode(UiLanguage.Japanese));
        Assert.Equal("en", Loc.ToCode(UiLanguage.English));
        Assert.Null(UiLanguage.FromCode("xx"));
        Assert.Null(UiLanguage.FromCode(""));
        Assert.Null(UiLanguage.FromCode(null));
        Assert.Null(UiLanguage.FromCode("zh_Hans"));
        Assert.Null(Loc.FromCode("xx"));
    }

    // 文化の名前から選ぶ．合うものが無ければ英語（名前の無い文化も）．
    [Theory]
    [InlineData("ja-JP", "ja")]
    [InlineData("de-AT", "de")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("zh-TW", "zh-Hant")]
    [InlineData("pt-PT", "pt-BR")]
    [InlineData("nn-NO", "nb")]
    [InlineData("en-GB", "en-GB")]
    [InlineData("en-AU", "en")]
    [InlineData("fi-FI", "en")]
    [InlineData("", "en")]
    public void FromCulture_PicksTheLanguage(string culture, string expected)
    {
        Assert.Same(Language(expected), UiLanguage.FromCulture(culture));
        Assert.Same(Language(expected), Loc.FromCulture(CultureInfo.GetCultureInfo(culture)));
    }

    [Fact]
    public void FromCulture_Null_IsEnglish() => Assert.Same(UiLanguage.English, UiLanguage.FromCulture(null));

    // ----- 文言のファイル -----

    // en-GB（英語と違う文言だけを持つ）のほかの言語は，英語の鍵を全部持つ．順も同じ．
    [Fact]
    public void Tables_ExceptBritishEnglish_HaveEveryKey()
    {
        Assert.NotEmpty(Texts.Keys);
        Assert.All(UiLanguage.All.Where(language => language.Code != "en-GB"), language =>
        {
            var table = Texts.Table(language);
            Assert.Equal((language.Code, string.Join(" ", Texts.Keys)), (language.Code, string.Join(" ", table.Keys)));
        });
    }

    // 言語の一覧と，EXE に入っている文言のファイルは，1 対 1．
    [Fact]
    public void EmbeddedFiles_MatchLanguages_OneToOne()
    {
        var expected = UiLanguage.All.Select(language => $"strings/{language.Code}.json")
            .Order(StringComparer.Ordinal);

        var embedded = typeof(Texts).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("strings/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(expected, embedded);
    }

    // 改行の数は，英語と同じ．
    [Fact]
    public void Tables_LineBreaksMatchEnglish()
    {
        var english = Texts.Table(UiLanguage.English);

        Assert.All(UiLanguage.All, language => Assert.All(Texts.Table(language), pair => Assert.Equal(
            (language.Code, pair.Key, Count(english[pair.Key], "\n")),
            (language.Code, pair.Key, Count(pair.Value, "\n")))));
    }

    // 訳さない名前（アプリ名・拡張子・スクリプト・MOD の名前）は，英語と同じ回数だけ出てくる．
    [Theory]
    [InlineData("Factory Planner")]
    [InlineData(".fplan")]
    [InlineData(@"tools\install.ps1")]
    [InlineData("FactoryPlannerExport")]
    public void Tables_KeepNamesAsInEnglish(string name)
    {
        var english = Texts.Table(UiLanguage.English);

        // 見落とし（名前の打ち間違い）で素通りしないように，英語に 1 つはあることを先に確かめる
        Assert.Contains(english.Values, value => value.Contains(name, StringComparison.Ordinal));
        Assert.All(UiLanguage.All, language => Assert.All(Texts.Table(language), pair => Assert.Equal(
            (language.Code, pair.Key, Count(english[pair.Key], name)),
            (language.Code, pair.Key, Count(pair.Value, name)))));
    }

    // 波かっこのある文言は，どれも string.Format に通る（対になっていない { や } を見つける）．
    [Fact]
    public void Tables_FormatWithDummyArguments()
    {
        var english = Texts.Table(UiLanguage.English);
        object[] args = [.. Enumerable.Range(0, 10).Select(number => (object)number)];

        Assert.All(UiLanguage.All, language => Assert.All(
            Texts.Table(language).Where(pair => (pair.Value + english[pair.Key]).AsSpan().IndexOfAny('{', '}') >= 0),
            pair =>
            {
                var error = Record.Exception(() => string.Format(CultureInfo.InvariantCulture, pair.Value, args));
                Assert.True(error is null, $"{language.Code} {pair.Key}: {error?.Message}");
            }));
    }

    // ファイルの窓の絞り込みは，どの言語も，区切りの数とパターン（偶数番目）が英語と同じ．
    [Fact]
    public void Tables_FileFilterKeepsShape()
    {
        var english = Texts.Table(UiLanguage.English)["file.filter"].Split('|');
        Assert.Equal(["*.fplan", "*.*"], english.Where((_, index) => index % 2 == 1));

        Assert.All(UiLanguage.All, language =>
        {
            if (!Texts.Table(language).TryGetValue("file.filter", out var filter))
            {
                return;
            }

            var parts = filter.Split('|');
            Assert.Equal((language.Code, english.Length), (language.Code, parts.Length));
            Assert.Equal(english.Where((_, index) => index % 2 == 1), parts.Where((_, index) => index % 2 == 1));
        });
    }

    // 読めなかったファイルは，無い．
    [Fact]
    public void LoadErrors_IsEmpty() => Assert.Empty(Texts.LoadErrors);

    // フォルダにあるファイルは，どれも言語のコードの名前で，EXE に入っている（名前の打ち間違いは，黙って使われないため）．
    [Fact]
    public void Files_AreNamedByLanguageCode_AndEmbedded()
    {
        var files = Directory.GetFiles(Path.Combine(RepositoryPaths.AppSource, "Localization", "Strings"));
        var resources = typeof(Texts).Assembly.GetManifestResourceNames();

        Assert.All(files, file =>
        {
            var code = Path.GetFileNameWithoutExtension(file);
            Assert.Contains(UiLanguage.All, language => language.Code == code);
            Assert.Equal(".json", Path.GetExtension(file));
            Assert.Contains($"strings/{code}.json", resources);
            // en-GB は，英語と違う文言だけを持つので，空でもよい
            Assert.True(code == "en-GB" || Texts.Table(Language(code)).Count > 0, code);
        });
    }

    // どの言語の鍵も英語にあり，順も英語と同じ．値は空でなく，前後に空白が無い．
    [Fact]
    public void Tables_UseEnglishKeys_InOrder_WithoutEmptyOrPaddedValues()
    {
        Assert.All(UiLanguage.All, language =>
        {
            var table = Texts.Table(language);
            Assert.Equal(Texts.Keys.Where(table.ContainsKey), table.Keys);
            Assert.All(table, pair =>
            {
                Assert.False(string.IsNullOrWhiteSpace(pair.Value), $"{language.Code} {pair.Key}");
                Assert.Equal(pair.Value.Trim(), pair.Value);
            });
        });
    }

    // 差し込みの番号の集まりは，鍵ごとに，英語と同じ．
    [Fact]
    public void Tables_PlaceholdersMatchEnglish()
    {
        var english = Texts.Table(UiLanguage.English);

        Assert.All(UiLanguage.All, language => Assert.All(Texts.Table(language), pair => Assert.Equal(
            (language.Code, pair.Key, Placeholders(english[pair.Key])),
            (language.Code, pair.Key, Placeholders(pair.Value)))));
    }

    // 日本語の句読点は「，」「．」で，「、」「。」は使わない．
    [Fact]
    public void Texts_JapaneseUsesFullWidthCommaAndPeriod()
    {
        Assert.All(Texts.Table(UiLanguage.Japanese), pair =>
        {
            Assert.DoesNotContain("、", pair.Value, StringComparison.Ordinal);
            Assert.DoesNotContain("。", pair.Value, StringComparison.Ordinal);
        });
    }

    // 言語ごとの文言．ファイルに無い言語は，英語で出る．
    [Fact]
    public void Get_FallsBackToEnglish()
    {
        Assert.Equal("File", Texts.Get(UiLanguage.English, "menu.file"));
        Assert.Equal("ファイル", Texts.Get(UiLanguage.Japanese, "menu.file"));

        // en-GB は英語と違う文言だけを持つので，ほかの鍵は英語で出る
        var british = Language("en-GB");
        Assert.False(Texts.Table(british).ContainsKey("menu.file"));
        Assert.Equal("File", Texts.Get(british, "menu.file"));
        Assert.Equal("Datei", Texts.Get(Language("de"), "menu.file"));
    }

    // 引く順は，その言語 → 英語 → 鍵．空文字は，無いと同じ．
    [Fact]
    public void Lookup_TreatsEmptyAsMissing()
    {
        var table = new Dictionary<string, string> { ["a"] = "A", ["b"] = "", ["d"] = "" };
        var english = new Dictionary<string, string> { ["a"] = "en-a", ["b"] = "en-b", ["c"] = "en-c", ["d"] = "" };

        Assert.Equal("A", Texts.Lookup(table, english, "a"));
        Assert.Equal("en-b", Texts.Lookup(table, english, "b"));
        Assert.Equal("en-c", Texts.Lookup(table, english, "c"));
        Assert.Equal("d", Texts.Lookup(table, english, "d"));
        Assert.Equal("e", Texts.Lookup(table, english, "e"));
    }

    // 無い鍵は，鍵そのものが返る（画面を止めない）．
    [Fact]
    public void Texts_UnknownKey_ReturnsKey()
    {
        Assert.All(UiLanguage.All, language => Assert.Equal("no.such", Texts.Get(language, "no.such")));
    }

    // 形の正しいファイルは，鍵の順のまま読む．
    [Fact]
    public void Parse_ReadsFlatObject_InOrder()
    {
        var pair = Assert.Single(Texts.Parse("""{"a":"b"}"""));
        Assert.Equal(("a", "b"), (pair.Key, pair.Value));
        Assert.Equal(["z", "a", "m"], Texts.Parse("""{"z":"1","a":"2","m":""}""").Keys);
        Assert.Empty(Texts.Parse("{}"));
    }

    // 壊れたファイルの言語は空の表になり（英語で出る），ファイルの名前が入った 1 行が残る．
    [Fact]
    public void Load_BrokenFile_EmptyTable_EnglishShown_OneError()
    {
        var catalog = Texts.Load(name => name switch
        {
            "strings/en.json" => Utf8Stream("""{"a":"en-a"}"""),
            "strings/de.json" => Utf8Stream("{"),
            "strings/fr.json" => Utf8Stream("""{"a":"fr-a"}"""),
            _ => null,
        });

        var german = catalog.Tables[UiLanguage.FromCode("de")!];
        Assert.Empty(german);
        Assert.Equal("en-a", Texts.Lookup(german, catalog.Tables[UiLanguage.English], "a"));
        Assert.Equal("fr-a", catalog.Tables[UiLanguage.FromCode("fr")!]["a"]);
        Assert.StartsWith("strings/de.json: ", Assert.Single(catalog.Errors), StringComparison.Ordinal);
        Assert.Equal(["a"], catalog.Keys);
    }

    // ファイルが無い言語は空の表で，失敗には数えない．
    [Fact]
    public void Load_MissingFile_EmptyTable_NoError()
    {
        var catalog = Texts.Load(name => name == "strings/en.json" ? Utf8Stream("""{"a":"en-a"}""") : null);

        Assert.Empty(catalog.Tables[UiLanguage.Japanese]);
        Assert.Equal(UiLanguage.All.Count, catalog.Tables.Count);
        Assert.Empty(catalog.Errors);
    }

    // 起動のときに，読めなかったファイルの行をログに残す．
    [Fact]
    public void LogLoadErrors_WritesEachLine()
    {
        using var temp = new TempFolder();
        var log = new AppLog(new AppPaths(temp.Path));

        MainViewModel.LogLoadErrors(log, ["strings/de.json: x", "strings/fr.json: y"]);

        var lines = File.ReadAllLines(log.CurrentFile);
        Assert.Equal(2, lines.Length);
        Assert.Contains("[ERROR] 言語のファイルが読めません: strings/de.json: x", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("strings/fr.json: y", lines[1], StringComparison.Ordinal);
    }

    private static MemoryStream Utf8Stream(string text) => new(System.Text.Encoding.UTF8.GetBytes(text));

    // 形の違うファイルは，FormatException．
    [Theory]
    [InlineData("[]")]
    [InlineData("\"a\"")]
    [InlineData("""{"a":1}""")]
    [InlineData("""{"a":null}""")]
    [InlineData("""{"a":{"b":"c"}}""")]
    [InlineData("""{"a":"b","a":"c"}""")]
    [InlineData("{")]
    [InlineData("")]
    [InlineData("""{"a":"b",}""")]
    [InlineData("""{"a":"\ud800"}""")]
    public void Parse_RejectsBadShape(string json)
    {
        Assert.Throws<FormatException>(() => Texts.Parse(json));
    }

    // ----- Loc -----

    // 添字は，いまの言語の文言を返す．
    [Fact]
    public void Indexer_FollowsLanguage()
    {
        var loc = new Loc();
        Assert.Same(UiLanguage.Japanese, loc.Language);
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

    // 訳の差し込みが壊れていても，例外を出さず，英語の文言で出す．
    [Theory]
    [InlineData("{0")]
    [InlineData("0}")]
    [InlineData("{1}")]
    [InlineData("{0} {2}")]
    [InlineData("{name}")]
    [InlineData("{0:Q}")]
    public void Format_BrokenTranslation_UsesEnglish(string broken)
    {
        var loc = new Loc(Language("de"), (language, _) => language == UiLanguage.English ? "n = {0}" : broken);

        Assert.Equal("n = 6", loc.Format("any.key", 6));
    }

    // 英語まで壊れていれば，鍵を返す．
    [Fact]
    public void Format_BrokenEnglish_ReturnsKey()
    {
        var loc = new Loc(Language("de"), (_, _) => "{0");

        Assert.Equal("any.key", loc.Format("any.key", 6));
    }

    // データセットの言語が分からない間は，日本語は ja-JP，ほかは en-US．
    [Theory]
    [InlineData("ja", "ja-JP")]
    [InlineData("en", "en-US")]
    [InlineData("en-GB", "en-US")]
    [InlineData("de", "en-US")]
    [InlineData("zh-Hans", "en-US")]
    public void DataLanguage_WithoutDataset(string code, string expected)
    {
        var loc = new Loc(Language(code));

        Assert.Equal(expected, loc.DataLanguage);

        loc.SetDatasetLanguages(["de-DE", "en-US"]);
        loc.SetDatasetLanguages([]);

        Assert.Equal(expected, loc.DataLanguage);
    }

    // データセットに画面の言語があれば，その書き方のコード（名前がそのまま当たる）．無ければ en-US．
    [Theory]
    [InlineData("de", "de-DE, en-US", "de-DE")]
    [InlineData("ja", "de-DE, en-US", "en-US")]
    [InlineData("en-GB", "de-DE, en-US", "en-US")]
    [InlineData("en", "de-DE, en-US", "en-US")]
    [InlineData("ja", "ja-JP, en-US", "ja-JP")]
    [InlineData("zh-Hans", "zh-CN, en-US", "zh-CN")]
    [InlineData("zh-Hant", "zh-CN, en-US", "en-US")]
    [InlineData("de", "de-DE", "de-DE")]
    public void DataLanguage_FollowsDatasetLanguages(string code, string languages, string expected)
    {
        var loc = new Loc(Language(code));

        loc.SetDatasetLanguages(languages.Split(", "));

        Assert.Equal(expected, loc.DataLanguage);
    }

    // 言語を変えても，データセットを入れ替えても，付いてくる．知らせを受けた時点で，新しい値になっている．
    [Fact]
    public void DataLanguage_StaysCurrent()
    {
        var loc = new Loc();
        var seen = new List<string>();
        loc.LanguageChanged += () => seen.Add(loc.DataLanguage);
        loc.SetDatasetLanguages(["de-DE", "en-US"]);
        Assert.Equal("en-US", loc.DataLanguage);

        loc.Language = Language("de");
        Assert.Equal("de-DE", loc.DataLanguage);
        Assert.Equal("de-DE", loc.DataCulture.Name);

        loc.SetDatasetLanguages(["fr-FR", "en-US"]);
        Assert.Equal("en-US", loc.DataLanguage);

        loc.Language = Language("fr");
        Assert.Equal("fr-FR", loc.DataLanguage);
        Assert.Equal(["de-DE", "fr-FR"], seen);
    }

    // データセットの言語の書き方がおかしくても，並べ替えの文化は作れる（不変の文化になる）．
    [Theory]
    [InlineData("de-!!")]
    [InlineData("de-DE-!")]
    [InlineData("de-D E")]
    [InlineData("de-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void DataCulture_InvalidName_IsInvariant(string language)
    {
        var loc = new Loc(Language("de"));

        loc.SetDatasetLanguages([language, "en-US"]);

        Assert.Equal(language, loc.DataLanguage);
        var culture = loc.DataCulture;
        Assert.True(culture.Equals(CultureInfo.InvariantCulture) || culture.Name.StartsWith("de", StringComparison.Ordinal),
            culture.Name);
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

    // text の中に part が出てくる回数
    private static int Count(string text, string part) => text.Split(part, StringSplitOptions.None).Length - 1;

    // 差し込みの番号の集まり（{{ は差し込みではない）
    private static string Placeholders(string text)
    {
        var bare = text.Replace("{{", "", StringComparison.Ordinal).Replace("}}", "", StringComparison.Ordinal);
        return string.Join(",", Regex.Matches(bare, @"\{(\d+)(?:,[^{}:]*)?(?::[^{}]*)?\}")
            .Select(match => match.Groups[1].Value).Distinct().Order(StringComparer.Ordinal));
    }
}
