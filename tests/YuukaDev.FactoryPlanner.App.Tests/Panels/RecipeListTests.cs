using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class RecipeListTests
{
    // addMachine に渡された（建物の ID，レシピの ID）の組と，addManual が呼ばれた回数
    private readonly List<(string Building, string Recipe)> _added = [];
    private int _manualRuns;

    // 解放済みだけのとき，8 行がデータセットの中の順に並び，行には名前・絵・入出力・内訳が入る．
    [Fact]
    public void Rows_UnlockedOnly_ListsEightInDatasetOrder()
    {
        var (_, list) = Create();

        Assert.Equal(8, list.Rows.Length);
        Assert.Equal(
            [
                "SampleSmeltOre", "SampleCastPlate", "SamplePartFromPlate", "SampleVentFume",
                "SampleBoil", "SampleSpin", "SampleGenerate", "SampleMixGel",
            ],
            list.Rows.Select(row => row.RecipeId).ToArray());

        var first = list.Rows[0];
        Assert.Equal("見本の炉", first.Title);
        Assert.Equal("SampleSmeltOre", first.RecipeId);
        Assert.EndsWith("SampleSmelter.png", first.IconPath);
        Assert.False(first.IsLocked);
        Assert.Equal(2, first.Inputs.Length);
        Assert.Equal(("見本の鉱石", "24"), (first.Inputs[0].Name, first.Inputs[0].AmountText));
        Assert.Equal(("見本の燃料", "6"), (first.Inputs[1].Name, first.Inputs[1].AmountText));
        Assert.Equal(3, first.Outputs.Length);
        Assert.Equal("見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12", first.Detail);

        var last = list.Rows[^1];
        Assert.Equal("SampleMixer", last.BuildingId);
        Assert.Null(last.IconPath);
    }

    // 解放済みに絞らないと 10 行で，解放されていないレシピと建物の行に印が付き，state にも伝わる．
    [Fact]
    public void Rows_IncludingLocked_ListsTen_AndMarksLocked()
    {
        var (state, list) = Create();

        list.UnlockedOnly = false;

        Assert.Equal(10, list.Rows.Length);
        Assert.Equal("SampleSmeltOreRich", list.Rows[1].RecipeId);
        Assert.True(list.Rows[1].IsLocked);
        Assert.Equal("SampleLab", list.Rows[^1].BuildingId);
        Assert.True(list.Rows[^1].IsLocked);
        Assert.False(list.Rows[0].IsLocked);
        Assert.False(state.UnlockedOnly);
    }

    // state の「解放済みだけ」を変えると，一覧もそろい，知らせが上がって行が作り直される．
    [Fact]
    public void UnlockedOnly_FollowsState()
    {
        var (state, list) = Create();
        var raised = Watch(list);

        state.UnlockedOnly = false;

        Assert.False(list.UnlockedOnly);
        Assert.Contains(nameof(RecipeListViewModel.UnlockedOnly), raised);
        Assert.Equal(10, list.Rows.Length);
    }

    // 建物の名前で探せる．
    [Fact]
    public void Search_ByBuildingName()
    {
        var (_, list) = Create();

        list.SearchText = "炉";

        var row = Assert.Single(list.Rows);
        Assert.Equal("SampleSmelter", row.BuildingId);
    }

    // 製品の名前で，作るレシピと使うレシピが出る．
    [Fact]
    public void Search_ByProductName_FindsMakersAndUsers()
    {
        var (_, list) = Create();

        list.SearchText = "溶湯";

        Assert.Equal(["SampleSmelter", "SampleCaster"], list.Rows.Select(row => row.BuildingId).ToArray());
    }

    // ID は大文字・小文字を区別しない．
    [Fact]
    public void Search_ById_IgnoresCase()
    {
        var (_, list) = Create();

        list.SearchText = "samplespin";

        var row = Assert.Single(list.Rows);
        Assert.Equal("SampleTurbine", row.BuildingId);
    }

    // 製品の ID でも探せる．
    [Fact]
    public void Search_ByProductId()
    {
        var (_, list) = Create();

        list.SearchText = "Sample_Fume";

        Assert.Equal(["SampleSmelter", "SampleVent"], list.Rows.Select(row => row.BuildingId).ToArray());
    }

    // 空白で区切った語は，全部当たる行だけが残る．
    [Fact]
    public void Search_AllWordsMustMatch()
    {
        var (_, list) = Create();

        list.SearchText = "水 鉱石";

        var row = Assert.Single(list.Rows);
        Assert.Equal("SampleMixer", row.BuildingId);
    }

    // 全角の英字と空白でも当たる．
    [Fact]
    public void Search_FullWidthLettersAndSpace()
    {
        var (_, list) = Create();

        list.SearchText = "ＳＡＭＰＬＥ　ｓｐｉｎ";

        var row = Assert.Single(list.Rows);
        Assert.Equal("SampleTurbine", row.BuildingId);
    }

    // 当たるものが無ければ空になる．
    [Fact]
    public void Search_NoMatch_IsEmpty()
    {
        var (_, list) = Create();

        list.SearchText = "zzz";

        Assert.Empty(list.Rows);
        Assert.True(list.IsEmpty);
    }

    // 名前は，いまの言語のもので当てる．英語の名前が無い製品は，ほかの言語の名前で当たる．
    [Fact]
    public void Search_UsesCurrentLanguage()
    {
        var (state, list) = Create();
        state.Loc.Language = UiLanguage.English;

        list.SearchText = "炉";
        Assert.Empty(list.Rows);

        list.SearchText = "smelter";
        Assert.Single(list.Rows);

        list.SearchText = "かたまり";
        var row = Assert.Single(list.Rows);
        Assert.Equal("SampleMixer", row.BuildingId);
    }

    // 検索している途中で言語を変えても，新しい言語の名前で当て直す（古い名前を覚えたままにしない）．
    [Fact]
    public void LanguageChange_WhileSearching_UsesNewNames()
    {
        var (state, list) = Create();
        list.SearchText = "炉";
        Assert.Single(list.Rows);

        state.Loc.Language = UiLanguage.English;

        Assert.Empty(list.Rows);
    }

    // 検索の文字を変えると，Rows の知らせが 1 回上がる．同じ文字を入れ直しても，何も上がらない．
    [Fact]
    public void SearchText_Change_RaisesRowsOnce()
    {
        var (_, list) = Create();
        var raised = Watch(list);

        list.SearchText = "炉";
        Assert.Equal(1, raised.Count(name => name == nameof(RecipeListViewModel.Rows)));

        raised.Clear();
        list.SearchText = "炉";
        Assert.Empty(raised);
    }

    // 足す命令は，行の建物とレシピを addMachine に渡す．
    [Fact]
    public void Add_PassesBuildingAndRecipe()
    {
        var (_, list) = Create();

        list.AddCommand.Execute(list.Rows[1]);

        Assert.Equal([("SampleCaster", "SampleCastPlate")], _added);
    }

    // 手入力の箱を足す命令は，addManual を呼ぶ．
    [Fact]
    public void AddManual_CallsDelegate()
    {
        var (_, list) = Create();

        list.AddManualCommand.Execute(null);

        Assert.Equal(1, _manualRuns);
    }

    // 計画が変わっただけでは，行を作り直さない．
    [Fact]
    public void PlanChange_DoesNotRebuildRows()
    {
        var (state, list) = Create();
        var first = list.Rows[0];
        var raised = Watch(list);

        state.Apply(Plans.Machine(state.Plan, "SampleSmelter", "SampleSmeltOre").Plan);

        Assert.Same(first, list.Rows[0]);
        Assert.Empty(raised);
    }

    // データを外すと空になり，入れ直すと行が作り直される．
    [Fact]
    public void DatasetChange_RebuildsRows()
    {
        var (state, list) = Create();
        var raised = Watch(list);

        state.SetDataset(null);

        Assert.Empty(list.Rows);
        Assert.True(list.IsEmpty);
        Assert.Equal(1, raised.Count(name => name == nameof(RecipeListViewModel.Rows)));

        state.SetDataset(SampleData.Load());

        Assert.Equal(8, list.Rows.Length);
        Assert.False(list.IsEmpty);
    }

    // 言語を変えると，名前が新しい言語になる．
    [Fact]
    public void LanguageChange_UpdatesTitles()
    {
        var (state, list) = Create();

        state.Loc.Language = UiLanguage.English;

        Assert.Equal("Sample smelter", list.Rows[0].Title);
        Assert.Equal("Sample ore", list.Rows[0].Inputs[0].Name);
    }

    // 見本のデータを選んだ状態の一覧を作る（日本語）．
    private (PlannerState State, RecipeListViewModel List) Create()
    {
        var state = new PlannerState(new Loc());
        state.SetDataset(SampleData.Load());
        var list = new RecipeListViewModel(state,
            (building, recipe) => _added.Add((building, recipe)),
            () => _manualRuns++);
        return (state, list);
    }

    // 上がった PropertyChanged の名前を覚える．
    private static List<string?> Watch(RecipeListViewModel list)
    {
        var raised = new List<string?>();
        list.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        return raised;
    }
}
