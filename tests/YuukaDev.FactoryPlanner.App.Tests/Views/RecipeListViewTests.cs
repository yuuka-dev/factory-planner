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

    // 型 T の行のボタンのうち，見えているもの
    private static List<Button> VisibleRows<T>(RecipeListView view) =>
        VisualTree.Descendants<Button>(view).Where(button => button.DataContext is T && button.IsVisible).ToList();

    private static object?[] TabLabels(RecipeListView view) =>
        [view.RecipesTab.Content, view.ProductsTab.Content, view.BuildingsTab.Content];

    // タブが 3 つ出て，素材のタブを押すと，素材の行に替わる．
    [Fact]
    public void ProductsTab_ShowsProductRows()
    {
        OnScreen(screen =>
        {
            Assert.Equal(["レシピ", "素材", "建物"], TabLabels(screen.View));
            Assert.True(screen.View.RecipesTab.IsChecked);

            screen.View.ProductsTab.IsChecked = true;
            screen.Flush();

            Assert.Equal(LeftTab.Products, screen.ViewModel.Tab);
            Assert.False(screen.View.RecipesTab.IsChecked);
            Assert.Equal(13, VisibleRows<ProductRow>(screen.View).Count);
            Assert.Empty(VisibleRows<RecipeRow>(screen.View));
            Assert.Contains("見本の鉱石", screen.Texts);
            Assert.Contains("作る 0・使う 2", screen.Texts);
            Assert.Contains("押すと，その素材を作る・使うレシピを出す．", screen.Texts);
            Assert.False(VisualTree.Descendants<Button>(screen.View).Single(found => Equals(found.Content, "＋ 手入力の箱")).IsVisible);
            Assert.Equal(26, VisualTree.Descendants<Image>(VisibleRows<ProductRow>(screen.View)[0]).First().ActualWidth);
            Assert.Empty(screen.Watch.Messages);
            WindowShot.Save(screen.View, "left-products");
        }, height: 900);
    }

    // 素材の行を押すと，レシピのタブに戻り，絞り込みの札が出る．札はレシピのタブのときだけ見え，× でやめる．
    [Fact]
    public void ProductRowClick_FocusesRecipes_AndChipClears()
    {
        OnScreen(screen =>
        {
            Assert.False(screen.View.FocusChip.IsVisible);
            screen.View.ProductsTab.IsChecked = true;
            screen.Flush();
            var plate = VisibleRows<ProductRow>(screen.View).Single(row => ((ProductRow)row.DataContext).ProductId == "Sample_Plate");

            plate.Command.Execute(plate.CommandParameter);
            screen.Flush();

            Assert.True(screen.View.RecipesTab.IsChecked);
            Assert.False(screen.View.ProductsTab.IsChecked);
            Assert.True(screen.View.FocusChip.IsVisible);
            Assert.Contains("見本の板", VisualTree.Descendants<TextBlock>(screen.View.FocusChip).Select(text => text.Text));
            Assert.Equal(2, VisibleRows<RecipeRow>(screen.View).Count);
            WindowShot.Save(screen.View, "left-focus");

            screen.View.BuildingsTab.IsChecked = true;
            screen.Flush();
            Assert.False(screen.View.FocusChip.IsVisible);
            screen.View.RecipesTab.IsChecked = true;
            screen.Flush();
            Assert.True(screen.View.FocusChip.IsVisible);

            screen.View.ClearFocusButton.Command.Execute(screen.View.ClearFocusButton.CommandParameter);
            screen.Flush();

            Assert.False(screen.View.FocusChip.IsVisible);
            Assert.Equal(8, screen.ViewModel.Rows.Length);
            Assert.True(VisibleRows<RecipeRow>(screen.View).Count > 2);
            Assert.Empty(screen.Watch.Messages);
        }, height: 900);
    }

    // 建物のタブ: 行に「レシピ N」が出る．「解放済みだけ」を外すと，未解放の建物に印が付く．行を押すと，その建物のレシピになる．
    [Fact]
    public void BuildingsTab_ShowsCounts_LockedMark_AndOpens()
    {
        OnScreen(screen =>
        {
            screen.View.BuildingsTab.IsChecked = true;
            screen.Flush();

            Assert.Equal(8, VisibleRows<BuildingRow>(screen.View).Count);
            Assert.Contains("見本の炉", screen.Texts);
            Assert.Contains("レシピ 1", screen.Texts);
            Assert.DoesNotContain("未解放", screen.Texts);
            Assert.Contains("押すと，その建物のレシピを出す．", screen.Texts);

            VisualTree.Descendants<CheckBox>(screen.View).Single().IsChecked = false;
            screen.Flush();

            Assert.Equal(9, VisibleRows<BuildingRow>(screen.View).Count);
            Assert.Contains("レシピ 2", screen.Texts);
            Assert.Contains("未解放", screen.Texts);
            WindowShot.Save(screen.View, "left-buildings");

            var smelter = VisibleRows<BuildingRow>(screen.View)[0];
            smelter.Command.Execute(smelter.CommandParameter);
            screen.Flush();

            Assert.True(screen.View.RecipesTab.IsChecked);
            Assert.Equal(2, VisibleRows<RecipeRow>(screen.View).Count);
            Assert.Contains("見本の炉", VisualTree.Descendants<TextBlock>(screen.View.FocusChip).Select(text => text.Text));
            Assert.Empty(screen.Watch.Messages);
        }, height: 900);
    }

    // 素材と建物のタブでも，当てはまる行が無ければ，その旨を出す．
    [Fact]
    public void EmptyText_FollowsTab()
    {
        OnScreen(screen =>
        {
            screen.View.SearchBox.Text = "zzz";
            screen.View.ProductsTab.IsChecked = true;
            screen.Flush();
            Assert.Contains("当てはまる素材がありません．", screen.Texts);

            screen.View.BuildingsTab.IsChecked = true;
            screen.Flush();
            Assert.Contains("当てはまる建物がありません．", screen.Texts);
            Assert.DoesNotContain("当てはまる素材がありません．", screen.Texts);
        });
    }

    // 建物が多くても，見える分しか作らない．
    [Fact]
    public void ManyBuildingRows_AreVirtualized()
    {
        OnScreen(screen =>
        {
            screen.View.BuildingsTab.IsChecked = true;
            screen.Flush();

            Assert.Equal(600, screen.ViewModel.BuildingRows.Length);
            Assert.InRange(VisibleRows<BuildingRow>(screen.View).Count, 1, 99);
        }, ManyBuildings(600), height: 600);
    }

    // 行が差し替わったら（素材を開く，検索する），一覧は先頭に戻る．前の位置が残ると，新しい行の先頭（作るレシピ）が隠れる．
    [Fact]
    public void NewRows_ScrollBackToTop()
    {
        OnScreen(screen =>
        {
            var recipes = VisualTree.Descendants<ScrollViewer>(screen.View.RecipeRowsList).First();
            recipes.ScrollToVerticalOffset(5000);
            screen.Flush();
            Assert.True(recipes.VerticalOffset > 1000);

            // 素材のタブから開く．行は 600 のままなので，戻さなければ位置がそのまま残る
            screen.View.ProductsTab.IsChecked = true;
            screen.Flush();
            var ore = VisibleRows<ProductRow>(screen.View)[0];
            ore.Command.Execute(ore.CommandParameter);
            screen.Flush();

            Assert.True(screen.View.RecipesTab.IsChecked);
            Assert.Equal(600, screen.ViewModel.Rows.Length);
            Assert.Equal(0, recipes.VerticalOffset);

            // 検索で行が減るとき
            recipes.ScrollToVerticalOffset(5000);
            screen.Flush();
            Assert.True(recipes.VerticalOffset > 1000);
            screen.View.SearchBox.Text = "building00";
            screen.Flush();

            Assert.Equal(10, screen.ViewModel.Rows.Length);
            Assert.Equal(0, recipes.VerticalOffset);

            // 建物の一覧も同じ
            screen.View.SearchBox.Text = "";
            screen.View.BuildingsTab.IsChecked = true;
            screen.Flush();
            var buildings = VisualTree.Descendants<ScrollViewer>(screen.View.BuildingRowsList).First();
            buildings.ScrollToVerticalOffset(5000);
            screen.Flush();
            Assert.True(buildings.VerticalOffset > 1000);
            screen.View.SearchBox.Text = "building01";
            screen.Flush();

            Assert.Equal(10, screen.ViewModel.BuildingRows.Length);
            Assert.Equal(0, buildings.VerticalOffset);
            Assert.Empty(screen.Watch.Messages);
        }, ManyBuildings(600), height: 600);
    }

    // 英語でも，タブと行が出る．
    [Fact]
    public void English_TabsAndProductRows()
    {
        OnScreen(screen =>
        {
            Loc.Instance.Language = UiLanguage.English;
            screen.View.ProductsTab.IsChecked = true;
            screen.Flush();

            Assert.Equal(["Recipes", "Products", "Buildings"], TabLabels(screen.View));
            Assert.Contains("Made by 0 · Used by 2", screen.Texts);
            Assert.Contains("Click to list the recipes that make or use it.", screen.Texts);
            Assert.Empty(screen.Watch.Messages);
            WindowShot.Save(screen.View, "left-products-en");
        }, height: 900);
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
