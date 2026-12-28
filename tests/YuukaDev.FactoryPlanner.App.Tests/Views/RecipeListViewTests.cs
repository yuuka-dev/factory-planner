using System.Windows.Controls;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.App.Views;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>左の一覧の画面のテスト．幅は窓の中と同じ 252．</summary>
public sealed class RecipeListViewTests
{
    private sealed record Screen(RecipeListViewModel ViewModel, RecipeListView View, ViewHost Host,
        BindingErrorWatch Watch, List<(string Building, string Recipe)> Added, List<string> Manual)
    {
        public void Flush() => Host.Flush();

        public List<Button> Rows => VisualTree.Descendants<Button>(View).Where(button => button.DataContext is RecipeRow).ToList();

        public List<string> Texts =>
            VisualTree.Descendants<TextBlock>(View).Where(text => text.IsVisible).Select(text => text.Text).ToList();
    }

    private static void OnScreen(Action<Screen> body, Dataset? dataset = null, double height = 640) => Sta.Run(() =>
    {
        Loc.Instance.Language = UiLanguage.Japanese;
        try
        {
            using var watch = new BindingErrorWatch();
            var state = new PlannerState(Loc.Instance);
            state.SetDataset(dataset ?? SampleData.Load());
            var added = new List<(string, string)>();
            var manual = new List<string>();
            var viewModel = new RecipeListViewModel(state, (building, recipe) => added.Add((building, recipe)),
                () => manual.Add("manual"));
            var view = new RecipeListView { DataContext = viewModel };
            using var host = new ViewHost(view, 252, height);
            body(new Screen(viewModel, view, host, watch, added, manual));
        }
        finally
        {
            Loc.Instance.Language = UiLanguage.Japanese;
        }
    });

    // 行に，建物の名前と入出力の文字と絵が出る．
    [Fact]
    public void Rows_Render_WithIconsAndTexts()
    {
        OnScreen(screen =>
        {
            Assert.Empty(screen.Watch.Messages);
            var texts = screen.Texts;
            Assert.Contains("見本の炉", texts);
            Assert.Contains("見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12", texts);
            Assert.Contains("押すと，箱が 1 つ足される．量は 1 台・月あたり．", texts);
            var first = screen.Rows[0];
            Assert.Equal(34, VisualTree.Descendants<Image>(first).First().ActualWidth);
        });
    }

    // 検索の欄に打つと，行が絞られる．
    [Fact]
    public void Search_TypingFiltersRows()
    {
        OnScreen(screen =>
        {
            screen.View.SearchBox.Text = "鋳型";
            screen.Flush();

            Assert.Equal("鋳型", screen.ViewModel.SearchText);
            Assert.Single(screen.Rows);
            Assert.DoesNotContain("検索", screen.Texts);
        });
    }

    // 行を押すと，その建物とレシピの箱を足す．
    [Fact]
    public void RowClick_AddsMachine()
    {
        OnScreen(screen =>
        {
            var first = screen.Rows[0];

            first.Command.Execute(first.CommandParameter);

            Assert.Equal([("SampleSmelter", "SampleSmeltOre")], screen.Added);
        });
    }

    // 「＋ 手入力の箱」は，手入力の箱を足す．
    [Fact]
    public void AddManualButton_AddsManualBox()
    {
        OnScreen(screen =>
        {
            var button = VisualTree.Descendants<Button>(screen.View).Single(found => Equals(found.Content, "＋ 手入力の箱"));

            button.Command.Execute(button.CommandParameter);

            Assert.Single(screen.Manual);
        });
    }

    // 「解放済みだけ」を外すと，未解放の行が「未解放」付きで出る．
    [Fact]
    public void UncheckingUnlockedOnly_ShowsLockedRows()
    {
        OnScreen(screen =>
        {
            // 一覧は見える分しか作らないので，検索で絞ってから確かめる
            screen.View.SearchBox.Text = "研究";
            screen.Flush();
            Assert.DoesNotContain("見本の研究棟", screen.Texts);
            var check = VisualTree.Descendants<CheckBox>(screen.View).Single();
            Assert.True(check.IsChecked);

            check.IsChecked = false;
            screen.Flush();

            Assert.False(screen.ViewModel.UnlockedOnly);
            Assert.Contains("見本の研究棟", screen.Texts);
            Assert.Contains("未解放", screen.Texts);
        });
    }

    // 行が無ければ，その旨を出す．
    [Fact]
    public void NoRows_ShowsEmptyText()
    {
        OnScreen(screen =>
        {
            screen.View.SearchBox.Text = "zzz";
            screen.Flush();

            Assert.Empty(screen.Rows);
            Assert.Contains("当てはまるレシピがありません．", screen.Texts);
        });
    }

    // 行が多くても，見える分しか作らない．
    [Fact]
    public void ManyRows_AreVirtualized()
    {
        OnScreen(screen =>
        {
            Assert.Equal(600, screen.ViewModel.Rows.Length);
            Assert.InRange(screen.Rows.Count, 1, 99);
        }, ManyBuildings(600), height: 600);
    }

    // レシピ 1 つの建物を count 個持つデータ
    private static Dataset ManyBuildings(int count)
    {
        var products = ImmutableArray.Create(
            new Product("Sample_Ore", LocalizedNames.Empty, ProductKind.Loose, null, null),
            new Product("Sample_Plate", LocalizedNames.Empty, ProductKind.Countable, null, null));
        var recipe = new Recipe("Make", LocalizedNames.Empty, true, 100, "General", Rational.Zero, Rational.Zero,
            [new RecipeItem("Sample_Ore", Rational.FromDecimal(1), false)],
            [new RecipeItem("Sample_Plate", Rational.FromDecimal(1), false)]);
        var buildings = Enumerable.Range(0, count)
            .Select(index => new Building($"Building{index:000}", LocalizedNames.Empty, null, null, true, 1, [recipe]))
            .ToImmutableArray();
        return new Dataset(null, DatasetReader.SupportedFormatVersion, null, "多い", null, [], [], products, buildings, []);
    }
}
