using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using YuukaDev.FactoryPlanner.App.Themes;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>色と部品の見た目（<c>Themes/</c>）と，XAML の書き方の決まりのテスト．</summary>
public sealed class ThemeTests
{
    // ダーク（既定）の色の表．指示書の値．控えめな字（MutedBrush）だけ，1.2.1 で明るくした
    private static readonly (string Key, string Color)[] Palette =
    [
        ("BgBrush", "#15181c"), ("PanelBrush", "#1e2329"), ("BarBrush", "#1a1e24"), ("CardBrush", "#272d35"),
        ("Card2Brush", "#313842"), ("ManualCardBrush", "#222830"), ("PopupBrush", "#20262d"), ("FieldBrush", "#14171b"),
        ("LineBrush", "#3b434e"), ("TextBrush", "#e8ebef"), ("MutedBrush", "#b0b9c6"), ("AccentBrush", "#5aa9e6"),
        ("WarnBrush", "#ff7a6b"), ("OkBrush", "#62d394"), ("DumpBrush", "#d2b55b"), ("OnAccentBrush", "#0d1116"),
        ("CanvasBrush", "#171b20"), ("CanvasDotBrush", "#2a313a"), ("WireBrush", "#7f8a99"), ("DotBrush", "#8b95a3"),
        ("WireLabelBrush", "#0f1215"), ("WireLabelEdgeBrush", "#56606d"),
        ("WarnSoftBrush", "#29ff7a6b"), ("WarnEdgeBrush", "#80ff7a6b"),
        ("OkSoftBrush", "#2162d394"), ("OkEdgeBrush", "#6662d394"),
        ("AccentSoftBrush", "#215aa9e6"), ("AccentEdgeBrush", "#665aa9e6"),
        ("DumpSoftBrush", "#21d2b55b"), ("DumpEdgeBrush", "#66d2b55b"),
    ];

    // 色の値は，テーマのファイル（Themes\Dark.xaml など）だけに書く．
    [Fact]
    public void Colors_AreOnlyInThemeFiles()
    {
        var color = new Regex("#(?:[0-9a-fA-F]{8}|[0-9a-fA-F]{6})(?![0-9a-fA-F])");
        var themeFiles = AppTheme.All
            .Select(theme => Path.Combine(RepositoryPaths.AppSource, "Themes", theme.ResourceName + ".xaml"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.All(themeFiles, file => Assert.True(File.Exists(file), file));
        var found = XamlFiles()
            .Where(file => !themeFiles.Contains(file))
            .SelectMany(file => color.Matches(WithoutComments(file)).Select(match => $"{file}: {match.Value}"))
            .ToArray();

        Assert.Empty(found);
    }

    // 色は {DynamicResource 鍵} で引く（{StaticResource 鍵} だと，テーマを替えても古い色のまま残る）．
    [Fact]
    public void Xaml_ReferencesColorsDynamically()
    {
        var staticBrush = new Regex(@"\{StaticResource \w+Brush\}");

        var found = XamlFiles()
            .SelectMany(file => staticBrush.Matches(WithoutComments(file)).Select(match => $"{file}: {match.Value}"))
            .ToArray();

        Assert.Empty(found);
    }

    // 日本語の文言は，XAML に直に書かない（言語の名前の「日本語」だけは許す）．
    [Fact]
    public void Xaml_HasNoHardCodedJapanese()
    {
        var japanese = new Regex(@"[\p{IsHiragana}\p{IsKatakana}\p{IsCJKUnifiedIdeographs}]+");

        var found = XamlFiles()
            .SelectMany(file => japanese.Matches(WithoutComments(file).Replace("日本語", "", StringComparison.Ordinal))
                .Select(match => $"{file}: {match.Value}"))
            .ToArray();

        Assert.Empty(found);
    }

    // Application が無くても読めて，指示書の鍵と，型に付く既定の見た目が全部ある．
    [Fact]
    public void Controls_LoadsWithoutApplication()
    {
        Sta.Run(() =>
        {
            var controls = Load("Controls");

            var missing = Palette.Select(entry => (object)entry.Key)
                .Concat(["AppFont", "IconConverter", "IconBox", "BarButton", "RowButton", "Badge"])
                .Concat(
                [
                    typeof(TextBox), typeof(CheckBox), typeof(ComboBox), typeof(ComboBoxItem), typeof(Menu),
                    typeof(MenuItem), typeof(Separator), typeof(ToolTip), typeof(ScrollBar),
                ])
                .Where(key => !controls.Contains(key))
                .Select(key => key.ToString())
                .ToArray();

            Assert.Empty(missing);
            Assert.Equal("Noto Sans JP, Meiryo UI", Assert.IsType<FontFamily>(controls["AppFont"]).Source);
        });
    }

    // 色は，表の値で，凍らせてある．
    [Fact]
    public void Colors_MatchTheTable()
    {
        Sta.Run(() =>
        {
            var colors = Load("Dark");

            var wrong = new List<string>();
            foreach (var (key, value) in Palette)
            {
                if (colors[key] is not SolidColorBrush brush)
                {
                    wrong.Add($"{key}: 無い");
                }
                else if (brush.Color != (Color)ColorConverter.ConvertFromString(value) || !brush.IsFrozen)
                {
                    wrong.Add($"{key}: {brush.Color} frozen={brush.IsFrozen}");
                }
            }

            Assert.Empty(wrong);
        });
    }

    // どのテーマも，ダークと同じ鍵を，凍らせたブラシで持つ（鍵が欠けると，そのテーマだけ色が抜ける）．
    [Fact]
    public void EveryTheme_HasTheSameKeys()
    {
        Sta.Run(() =>
        {
            var wrong = new List<string>();
            foreach (var theme in AppTheme.All)
            {
                var colors = AppTheme.Load(theme);
                wrong.AddRange(Palette.Where(entry => colors[entry.Key] is not SolidColorBrush { IsFrozen: true })
                    .Select(entry => $"{theme.Id}: {entry.Key} が無いか，凍っていない"));
                wrong.AddRange(colors.Keys.Cast<object>().Select(key => key.ToString()!)
                    .Where(key => Palette.All(entry => entry.Key != key))
                    .Select(key => $"{theme.Id}: 余分な鍵 {key}"));
            }

            Assert.Empty(wrong);
        });
    }

    // どのテーマでも，字が地から読める（WCAG のコントラスト比）．本文 7 以上，控えめな字 5.5 以上，
    // 意味のある色（数字や札の字に使う）は，それが載る地で 4.5 以上．線は編集面から 3 以上．
    [Fact]
    public void EveryTheme_IsReadable()
    {
        Sta.Run(() =>
        {
            string[] surfaces =
                ["BgBrush", "PanelBrush", "BarBrush", "CardBrush", "Card2Brush", "ManualCardBrush", "PopupBrush", "FieldBrush", "CanvasBrush"];
            string[] cards = ["PanelBrush", "CardBrush", "ManualCardBrush", "PopupBrush"];
            var wrong = new List<string>();
            foreach (var theme in AppTheme.All)
            {
                var colors = AppTheme.Load(theme);
                void Check(string text, IEnumerable<string> grounds, double atLeast) => wrong.AddRange(grounds
                    .Select(ground => (ground, ratio: Contrast(ColorOf(colors, text), ColorOf(colors, ground))))
                    .Where(pair => pair.ratio < atLeast)
                    .Select(pair => $"{theme.Id}: {text} / {pair.ground} = {pair.ratio:0.00}（{atLeast} 以上にする）"));

                Check("TextBrush", surfaces, 7);
                Check("MutedBrush", surfaces, 5.5);
                foreach (var signal in new[] { "AccentBrush", "WarnBrush", "OkBrush", "DumpBrush" })
                {
                    Check(signal, cards, 4.5);
                }

                Check("OnAccentBrush", ["AccentBrush"], 4.5);
                Check("TextBrush", ["WireLabelBrush"], 7);
                Check("WireBrush", ["CanvasBrush"], 3);
            }

            Assert.Empty(wrong);
        });
    }

    // ID から探す．知らない ID と null は，既定（ダーク）．大文字・小文字は区別しない．
    [Theory]
    [InlineData("dark", "dark", true)]
    [InlineData("white", "white", true)]
    [InlineData("menhera-pink", "menhera-pink", true)]
    [InlineData("JIRAI", "jirai", true)]
    [InlineData("neon", "dark", false)]
    [InlineData("", "dark", false)]
    [InlineData(null, "dark", false)]
    public void Find_ReturnsTheThemeOrTheDefault(string? id, string expected, bool known)
    {
        Assert.Equal(expected, AppTheme.Find(id).Id);
        Assert.Equal(known, AppTheme.IsKnown(id));
        Assert.Equal(["dark", "white", "menhera-pink", "jirai"], AppTheme.All.Select(theme => theme.Id));
    }

    // テーマを替えると，出ている画面の色がその場で替わる．あとで作る画面も，そのテーマで出る．
    [Fact]
    public void Apply_SwitchesLiveScreens_AndLaterOnes()
    {
        Sta.Run(() =>
        {
            Color Expected(ThemeInfo theme, string key) => ColorOf(AppTheme.Load(theme), key);
            var jirai = AppTheme.Find("jirai");
            var white = AppTheme.Find("white");

            var first = Themed();
            using var host = new ViewHost(first, 100, 40);
            Assert.Equal(AppTheme.Default, AppTheme.Current);
            Assert.Equal(Expected(AppTheme.Default, "BgBrush"), ((SolidColorBrush)first.Background).Color);

            AppTheme.Apply(jirai);
            host.Flush();
            Assert.Equal(jirai, AppTheme.Current);
            Assert.Equal(Expected(jirai, "BgBrush"), ((SolidColorBrush)first.Background).Color);
            Assert.Equal(Expected(jirai, "LineBrush"), ((SolidColorBrush)first.BorderBrush).Color);

            // あとで作った画面も，いまのテーマ
            var second = Themed();
            using var secondHost = new ViewHost(second, 100, 40);
            Assert.Equal(Expected(jirai, "BgBrush"), ((SolidColorBrush)second.Background).Color);

            // もう一度替えると，両方とも替わる（前の色の一覧は残らない）
            AppTheme.Apply(white);
            host.Flush();
            Assert.Equal(Expected(white, "BgBrush"), ((SolidColorBrush)first.Background).Color);
            Assert.Equal(Expected(white, "BgBrush"), ((SolidColorBrush)second.Background).Color);
            var colors = first.Resources.MergedDictionaries.Single().MergedDictionaries.OfType<ThemeColors>().Single();
            Assert.Single(colors.MergedDictionaries);
        });

        // 別のスレッド（別のテスト）には，持ち越さない
        Sta.Run(() => Assert.Equal(AppTheme.Default, AppTheme.Current));
    }

    // Controls.xaml を取り込み，色を動的に引く部品（画面と同じ作り）
    private static Border Themed()
    {
        var border = new Border { BorderThickness = new Thickness(1) };
        border.Resources.MergedDictionaries.Add(Load("Controls"));
        border.SetResourceReference(Border.BackgroundProperty, "BgBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        return border;
    }

    private static Color ColorOf(ResourceDictionary colors, string key) => ((SolidColorBrush)colors[key]).Color;

    // WCAG 2 のコントラスト比（1〜21）
    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        static double Luminance(Color color) =>
            (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));

        var (light, dark) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (light + 0.05) / (dark + 0.05);
    }

    private static ResourceDictionary Load(string name) => (ResourceDictionary)Application.LoadComponent(
        new Uri($"/FactoryPlanner;component/Themes/{name}.xaml", UriKind.Relative));

    private static IEnumerable<string> XamlFiles() =>
        Directory.EnumerateFiles(RepositoryPaths.AppSource, "*.xaml", SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(RepositoryPaths.AppSource, file)
                .Split(Path.DirectorySeparatorChar)
                .Any(part => part is "bin" or "obj"));

    private static string WithoutComments(string file) =>
        Regex.Replace(File.ReadAllText(file), "<!--.*?-->", "", RegexOptions.Singleline);
}
