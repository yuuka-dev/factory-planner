using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class LeftTabsTests
{
    // 素材のタブ: 解放済みだけのとき，13 行がデータの順に並び，作る・使うレシピの数が入る．
    [Fact]
    public void ProductRows_UnlockedOnly_ListsCounts()
    {
        var (_, list) = Create();

        Assert.Equal(
            [
                ("Sample_Ore", 0, 2), ("Sample_Fuel", 0, 2), ("Sample_Melt", 1, 1), ("Sample_Dross", 1, 0),
                ("Sample_Fume", 1, 1), ("Sample_Plate", 1, 1), ("Sample_Part", 1, 0), ("Sample_Haze", 1, 0),
                ("Sample_Water", 0, 2), ("Sample_Steam", 1, 1), ("Sample_Torque", 1, 1), ("Sample_Gel", 1, 0),
                ("Sample_Lump", 1, 0),
            ],
            list.ProductRows.Select(row => (row.ProductId, row.MadeBy, row.UsedBy)).ToArray());
        var first = list.ProductRows[0];
        Assert.Equal(("見本の鉱石", "作る 0・使う 2"), (first.Name, first.Counts));
        Assert.EndsWith("Sample_Ore.png", first.IconPath);
        Assert.Null(list.ProductRows[^1].IconPath);
    }

    // 「解放済みだけ」を外すと，未解放のレシピも数える．
    [Fact]
    public void ProductRows_IncludingLocked_CountsLockedRecipes()
    {
        var (_, list) = Create();

        list.UnlockedOnly = false;

        Assert.Equal(
            [
                ("Sample_Ore", 0, 3), ("Sample_Fuel", 0, 3), ("Sample_Melt", 2, 1), ("Sample_Dross", 1, 0),
                ("Sample_Fume", 2, 1), ("Sample_Plate", 2, 1), ("Sample_Part", 1, 1), ("Sample_Haze", 1, 0),
                ("Sample_Water", 0, 2), ("Sample_Steam", 1, 1), ("Sample_Torque", 1, 1), ("Sample_Bean", 0, 0),
                ("Sample_Grain", 0, 0), ("Sample_Root", 0, 0), ("Sample_Tonic", 0, 0), ("Sample_Salve", 0, 0),
                ("Sample_Goods", 0, 0), ("Sample_Sewage", 0, 0), ("Sample_Trash", 0, 0), ("Sample_Compost", 0, 0),
                ("Sample_Mineral", 0, 0), ("Sample_AnimalFeed", 0, 0), ("Sample_Egg", 0, 0), ("Sample_Meat", 0, 0),
                ("Sample_Gel", 1, 1),
                ("Sample_Lump", 1, 0),
            ],
            list.ProductRows.Select(row => (row.ProductId, row.MadeBy, row.UsedBy)).ToArray());
    }

    // 建物のタブ: 解放済みだけのとき 8 行．外すと 9 行で，未解放の建物に印が付く．
    [Fact]
    public void BuildingRows_FollowUnlockedOnly()
    {
        var (_, list) = Create();

        Assert.Equal(
            [
                "SampleSmelter", "SampleCaster", "SampleBench", "SampleVent",
                "SampleBoiler", "SampleTurbine", "SampleDynamo", "SampleMixer",
            ],
            list.BuildingRows.Select(row => row.BuildingId).ToArray());
        Assert.All(list.BuildingRows, row => Assert.Equal((1, "レシピ 1", false), (row.RecipeCount, row.Counts, row.IsLocked)));
        Assert.Equal("見本の炉", list.BuildingRows[0].Name);
        Assert.EndsWith("SampleSmelter.png", list.BuildingRows[0].IconPath);
        Assert.Null(list.BuildingRows[^1].IconPath);

        list.UnlockedOnly = false;

        Assert.Equal(9, list.BuildingRows.Length);
        Assert.Equal((2, "レシピ 2"), (list.BuildingRows[0].RecipeCount, list.BuildingRows[0].Counts));
        var lab = list.BuildingRows[^1];
        Assert.Equal(("SampleLab", 1, true), (lab.BuildingId, lab.RecipeCount, lab.IsLocked));
    }

    // 建物の行には 1 台あたりの建設コストが個数の多い順に入り，不明と，ただは空になる．
    [Fact]
    public void BuildingRows_ShowBuildCost()
    {
        var (_, list) = Create();
        BuildingRow Row(string id) => list.BuildingRows.Single(row => row.BuildingId == id);

        Assert.Equal(
            [("見本の板", "40"), ("見本の部品", "10")],
            Row("SampleSmelter").Cost.Select(item => (item.Name, item.QuantityText)).ToArray());
        Assert.Empty(Row("SampleVent").Cost);
        Assert.Empty(Row("SampleMixer").Cost);
    }

    // 検索の文字は，3 つの一覧に効く．素材と建物は，名前と ID に当てる．
    [Fact]
    public void Search_FiltersAllThreeLists()
    {
        var (_, list) = Create();

        list.SearchText = "板";
        Assert.Equal(["Sample_Plate"], list.ProductRows.Select(row => row.ProductId).ToArray());
        Assert.Empty(list.BuildingRows);
        Assert.Equal(["SampleCastPlate", "SamplePartFromPlate"], list.Rows.Select(row => row.RecipeId).ToArray());

        list.SearchText = "samplesmelter";
        Assert.Equal(["SampleSmelter"], list.BuildingRows.Select(row => row.BuildingId).ToArray());
        Assert.Empty(list.ProductRows);

        list.SearchText = "sample_pl";
        Assert.Equal(["Sample_Plate"], list.ProductRows.Select(row => row.ProductId).ToArray());
    }

    // 素材の行を開くと，レシピのタブに移り，その素材を作るレシピが先，使うレシピが後に並ぶ．
    [Fact]
    public void OpenProduct_ShowsMakersThenUsers()
    {
        var (_, list) = Create();
        list.UnlockedOnly = false;
        list.Tab = LeftTab.Products;
        var plate = list.ProductRows.Single(row => row.ProductId == "Sample_Plate");

        list.OpenProductCommand.Execute(plate);

        Assert.Equal(LeftTab.Recipes, list.Tab);
        Assert.Equal(new RecipeFocus(FocusKind.Product, "Sample_Plate", "見本の板", plate.IconPath), list.Focus);
        Assert.True(list.HasFocus);
        // データの順は CastPlate，PartFromPlate，RefinePart．作る 2 つが先に来る
        Assert.Equal(["SampleCastPlate", "SampleRefinePart", "SamplePartFromPlate"],
            list.Rows.Select(row => row.RecipeId).ToArray());
    }

    // どの素材も，開いたときの行の数が，行に出した数と合う（見本には，同じ素材を作って使うレシピは無い）．
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OpenProduct_RowCount_MatchesCounts(bool unlockedOnly)
    {
        var (_, list) = Create();
        list.UnlockedOnly = unlockedOnly;

        foreach (var row in list.ProductRows)
        {
            list.OpenProductCommand.Execute(row);
            Assert.Equal(row.MadeBy + row.UsedBy, list.Rows.Length);
        }
    }

    // 同じ素材を作って使うレシピは，作る側に 1 回だけ出る．
    [Fact]
    public void OpenProduct_RecipeThatMakesAndUses_AppearsOnce()
    {
        var (state, list) = Create();
        state.SetDataset(Loop());
        var gel = list.ProductRows.Single(row => row.ProductId == "Sample_Gel");
        Assert.Equal((1, 2), (gel.MadeBy, gel.UsedBy));

        list.OpenProductCommand.Execute(gel);

        Assert.Equal(["Regrow", "UseGel"], list.Rows.Select(row => row.RecipeId).ToArray());
    }

    // 建物の行を開くと，その建物のレシピだけになる．
    [Fact]
    public void OpenBuilding_ShowsOnlyItsRecipes()
    {
        var (_, list) = Create();
        list.UnlockedOnly = false;
        list.Tab = LeftTab.Buildings;
        var smelter = list.BuildingRows[0];

        list.OpenBuildingCommand.Execute(smelter);

        Assert.Equal(LeftTab.Recipes, list.Tab);
        Assert.Equal(new RecipeFocus(FocusKind.Building, "SampleSmelter", "見本の炉", smelter.IconPath), list.Focus);
        Assert.Equal(["SampleSmeltOre", "SampleSmeltOreRich"], list.Rows.Select(row => row.RecipeId).ToArray());
    }

    // 絞り込みと検索は，両方とも効く．絞り込みをやめると，全部の行に戻る．
    [Fact]
    public void Focus_CombinesWithSearch_AndClears()
    {
        var (_, list) = Create();
        list.OpenProductCommand.Execute(list.ProductRows[0]);   // 見本の鉱石: 炉とかくはん機が使う
        Assert.Equal(["SampleSmeltOre", "SampleMixGel"], list.Rows.Select(row => row.RecipeId).ToArray());

        list.SearchText = "かくはん";
        Assert.Equal(["SampleMixGel"], list.Rows.Select(row => row.RecipeId).ToArray());

        list.ClearFocusCommand.Execute(null);
        Assert.Null(list.Focus);
        Assert.False(list.HasFocus);
        list.SearchText = "";
        Assert.Equal(8, list.Rows.Length);
    }

    // 検索の文字を残したまま行を開いても，文字は残り，開いた先の行は消えない．
    [Fact]
    public void Search_StaysWhenOpening()
    {
        var (_, list) = Create();
        list.SearchText = "板";

        list.OpenProductCommand.Execute(list.ProductRows.Single());

        Assert.Equal("板", list.SearchText);
        Assert.Equal(["SampleCastPlate", "SamplePartFromPlate"], list.Rows.Select(row => row.RecipeId).ToArray());
    }

    // 未解放の建物で絞り込んだあと「解放済みだけ」にすると，行は無くなるが，絞り込みは残る．
    [Fact]
    public void Focus_OnLockedBuilding_StaysWhenHidden()
    {
        var (_, list) = Create();
        list.UnlockedOnly = false;
        list.OpenBuildingCommand.Execute(list.BuildingRows[^1]);   // 見本の研究棟
        Assert.Equal(["SampleRefinePart"], list.Rows.Select(row => row.RecipeId).ToArray());

        list.UnlockedOnly = true;

        Assert.Empty(list.Rows);
        Assert.True(list.IsEmpty);
        Assert.Equal("SampleLab", list.Focus?.Id);
    }

    // 言語を変えると，行と絞り込みの名前が出し直される．タブはそのまま．
    [Fact]
    public void Language_Change_RenamesRowsAndFocus()
    {
        var (state, list) = Create();
        list.OpenProductCommand.Execute(list.ProductRows.Single(row => row.ProductId == "Sample_Plate"));
        list.Tab = LeftTab.Products;
        var raised = Watch(list);

        state.Loc.Language = UiLanguage.English;

        // 下の案内と「無い」の文は，言語が変わったと知らせないと，前の言語のまま残る
        foreach (var name in new[] { "Hint", "EmptyText", "Focus", "Rows", "ProductRows", "BuildingRows" })
        {
            Assert.Contains(name, raised);
        }

        Assert.Equal("Sample plate", list.Focus?.Name);
        Assert.Equal(("Sample ore", "Made by 0 · Used by 2"), (list.ProductRows[0].Name, list.ProductRows[0].Counts));
        Assert.Equal(("Sample smelter", "Recipes: 1"), (list.BuildingRows[0].Name, list.BuildingRows[0].Counts));
        Assert.Equal("Click to list the recipes that make or use it.", list.Hint);
        Assert.Equal("No matching products.", list.EmptyText);
        Assert.Equal(LeftTab.Products, list.Tab);
    }

    // 選び直したデータに，絞り込んだ相手があれば保ち，無ければ絞り込みをやめる．
    [Fact]
    public void Dataset_Change_DropsFocusOnlyWhenMissing()
    {
        var (state, list) = Create();
        list.OpenProductCommand.Execute(list.ProductRows.Single(row => row.ProductId == "Sample_Plate"));

        state.SetDataset(SampleData.Load());
        Assert.Equal("Sample_Plate", list.Focus?.Id);

        state.SetDataset(Loop());   // Sample_Plate が無い
        Assert.Null(list.Focus);
        Assert.Equal(2, list.Rows.Length);

        list.OpenBuildingCommand.Execute(list.BuildingRows[0]);   // LoopA
        state.SetDataset(SampleData.Load());
        Assert.Null(list.Focus);
        Assert.Equal(8, list.Rows.Length);
    }

    // 解放が不明（null）の建物は，解放済みだけのときも出て，「未解放」の印は付かない．はっきり未解放（false）なら出ない．
    [Fact]
    public void BuildingRows_UnknownUnlock_IsListedWithoutLockedMark()
    {
        var (state, list) = Create();

        state.SetDataset(Loop(unlockedB: null));
        Assert.Equal([("LoopA", false), ("LoopB", false)],
            list.BuildingRows.Select(row => (row.BuildingId, row.IsLocked)).ToArray());
        Assert.Equal(2, list.Rows.Length);

        state.SetDataset(Loop(unlockedB: false));
        Assert.Equal(["LoopA"], list.BuildingRows.Select(row => row.BuildingId).ToArray());

        list.UnlockedOnly = false;
        Assert.Equal([("LoopA", false), ("LoopB", true)],
            list.BuildingRows.Select(row => (row.BuildingId, row.IsLocked)).ToArray());
    }

    // データを選んでいないときは，3 つの一覧とも空．
    [Fact]
    public void NoDataset_ListsAreEmpty()
    {
        var list = new RecipeListViewModel(new PlannerState(new Loc()), (_, _) => { }, () => { });

        Assert.Empty(list.ProductRows);
        Assert.Empty(list.BuildingRows);
        list.Tab = LeftTab.Products;
        Assert.True(list.IsEmpty);
        list.Tab = LeftTab.Buildings;
        Assert.True(list.IsEmpty);
    }

    // タブを変えると，知らせが上がり，「無い」の文と下の案内が，そのタブのものになる．
    [Fact]
    public void Tab_Change_RaisesAndSwitchesTexts()
    {
        var (_, list) = Create();
        Assert.Equal(LeftTab.Recipes, list.Tab);
        Assert.Equal((true, false, false), (list.IsRecipesTab, list.IsProductsTab, list.IsBuildingsTab));
        Assert.Equal("押すと，箱が 1 つ足される．量は 1 台・月あたり．", list.Hint);
        Assert.Equal("当てはまるレシピがありません．", list.EmptyText);
        var raised = Watch(list);

        list.IsProductsTab = true;

        Assert.Equal(LeftTab.Products, list.Tab);
        Assert.Equal((false, true, false), (list.IsRecipesTab, list.IsProductsTab, list.IsBuildingsTab));
        Assert.Equal("押すと，その素材を作る・使うレシピを出す．", list.Hint);
        Assert.Equal("当てはまる素材がありません．", list.EmptyText);
        foreach (var name in new[] { "Tab", "IsRecipesTab", "IsProductsTab", "IsBuildingsTab", "IsEmpty", "EmptyText", "Hint" })
        {
            Assert.Contains(name, raised);
        }

        list.IsProductsTab = false;   // ラジオボタンが外れたときの false は，何もしない
        Assert.Equal(LeftTab.Products, list.Tab);

        list.Tab = LeftTab.Buildings;
        Assert.Equal("押すと，その建物のレシピを出す．", list.Hint);
        Assert.Equal("当てはまる建物がありません．", list.EmptyText);
    }

    // IsEmpty は，いまのタブの行で決まる．
    [Fact]
    public void IsEmpty_FollowsCurrentTab()
    {
        var (_, list) = Create();
        list.SearchText = "板";   // 素材 1 行，建物 0 行，レシピ 2 行

        Assert.False(list.IsEmpty);
        list.Tab = LeftTab.Buildings;
        Assert.True(list.IsEmpty);
        list.Tab = LeftTab.Products;
        Assert.False(list.IsEmpty);
    }

    // 計画が変わっただけでは，素材と建物の行を作り直さない．
    [Fact]
    public void PlanChange_KeepsRows()
    {
        var (state, list) = Create();
        var products = list.ProductRows;
        var buildings = list.BuildingRows;

        state.Apply(Plans.Machine(state.Plan, "SampleSmelter", "SampleSmeltOre").Plan);

        Assert.True(products == list.ProductRows);   // ImmutableArray の == は，同じ配列かどうか
        Assert.True(buildings == list.BuildingRows);
    }

    // 見本のデータを選んだ状態の一覧を作る（日本語）．
    private static (PlannerState State, RecipeListViewModel List) Create()
    {
        var state = new PlannerState(new Loc());
        state.SetDataset(SampleData.Load());
        return (state, new RecipeListViewModel(state, (_, _) => { }, () => { }));
    }

    // 上がった PropertyChanged の名前を覚える．
    private static List<string?> Watch(RecipeListViewModel list)
    {
        var raised = new List<string?>();
        list.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        return raised;
    }

    // 建物 LoopA に「ゲルを使って鉱石を作る」，LoopB に「ゲルを使ってゲルを増やす」がある，名前なしのデータ
    private static Dataset Loop(bool? unlockedB = true)
    {
        var products = ImmutableArray.Create(
            new Product("Sample_Gel", LocalizedNames.Empty, ProductKind.Fluid, null, null),
            new Product("Sample_Ore", LocalizedNames.Empty, ProductKind.Loose, null, null));
        var one = Rational.FromDecimal(1);
        var useGel = new Recipe("UseGel", LocalizedNames.Empty, true, 100, null, Rational.Zero, Rational.Zero,
            [new RecipeItem("Sample_Gel", one, false)], [new RecipeItem("Sample_Ore", one, false)]);
        var regrow = new Recipe("Regrow", LocalizedNames.Empty, true, 100, null, Rational.Zero, Rational.Zero,
            [new RecipeItem("Sample_Gel", one, false)], [new RecipeItem("Sample_Gel", Rational.FromDecimal(2), false)]);
        ImmutableArray<Building> buildings =
        [
            new Building("LoopA", LocalizedNames.Empty, null, null, true, 1, null, [useGel]),
            new Building("LoopB", LocalizedNames.Empty, null, null, unlockedB, 1, null, [regrow]),
        ];
        return new Dataset(null, DatasetReader.SupportedFormatVersion, null, "輪", null, [], [], products, buildings, []);
    }
}
