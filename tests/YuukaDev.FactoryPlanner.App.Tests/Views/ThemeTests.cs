using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>色と部品の見た目（<c>Themes/</c>）と，XAML の書き方の決まりのテスト．</summary>
public sealed class ThemeTests
{
    // 指示書の色の表
    private static readonly (string Key, string Color)[] Palette =
    [
        ("BgBrush", "#15181c"), ("PanelBrush", "#1e2329"), ("BarBrush", "#1a1e24"), ("CardBrush", "#272d35"),
        ("Card2Brush", "#313842"), ("ManualCardBrush", "#222830"), ("PopupBrush", "#20262d"), ("FieldBrush", "#14171b"),
        ("LineBrush", "#3b434e"), ("TextBrush", "#e8ebef"), ("MutedBrush", "#98a2b0"), ("AccentBrush", "#5aa9e6"),
        ("WarnBrush", "#ff7a6b"), ("OkBrush", "#62d394"), ("DumpBrush", "#d2b55b"), ("OnAccentBrush", "#0d1116"),
        ("CanvasBrush", "#171b20"), ("CanvasDotBrush", "#2a313a"), ("WireBrush", "#7f8a99"), ("DotBrush", "#8b95a3"),
        ("WireLabelBrush", "#0f1215"), ("WireLabelEdgeBrush", "#56606d"),
        ("WarnSoftBrush", "#29ff7a6b"), ("WarnEdgeBrush", "#80ff7a6b"),
        ("OkSoftBrush", "#2162d394"), ("OkEdgeBrush", "#6662d394"),
        ("AccentSoftBrush", "#215aa9e6"), ("AccentEdgeBrush", "#665aa9e6"),
        ("DumpSoftBrush", "#21d2b55b"), ("DumpEdgeBrush", "#66d2b55b"),
    ];

    // 色の値は Themes\Colors.xaml だけに書く．
    [Fact]
    public void Colors_AreOnlyInColorsXaml()
    {
        var color = new Regex("#(?:[0-9a-fA-F]{8}|[0-9a-fA-F]{6})(?![0-9a-fA-F])");
        var colorsFile = Path.Combine(RepositoryPaths.AppSource, "Themes", "Colors.xaml");

        var found = XamlFiles()
            .Where(file => !string.Equals(file, colorsFile, StringComparison.OrdinalIgnoreCase))
            .SelectMany(file => color.Matches(WithoutComments(file)).Select(match => $"{file}: {match.Value}"))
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
            var colors = Load("Colors");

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
