using System.Collections.Immutable;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Candidates;
using YuukaDev.FactoryPlanner.Core.Datasets;

namespace YuukaDev.FactoryPlanner.App.Panels;

/// <summary>左の一覧の 1 行．</summary>
internal sealed class RecipeRow
{
    /// <summary>建物とレシピの組から，いまのデータと言語で作る．</summary>
    public RecipeRow(BuildingRecipe entry, PlannerState state)
    {
        var (building, recipe) = entry;
        BuildingId = building.Id;
        RecipeId = recipe.Id;
        Title = state.BuildingName(building.Id);
        IconPath = state.BuildingIconPath(building.Id);
        Inputs = DisplayText.RecipeItems(recipe, PortDirection.Input, state);
        Outputs = DisplayText.RecipeItems(recipe, PortDirection.Output, state);
        Detail = DisplayText.RecipeDetail(recipe, state);
        IsLocked = DisplayText.IsLocked(building, recipe);
    }

    /// <summary>建物の ID．</summary>
    public string BuildingId { get; }

    /// <summary>レシピの ID．</summary>
    public string RecipeId { get; }

    /// <summary>建物の名前．</summary>
    public string Title { get; }

    /// <summary>建物の絵のファイルの場所．無ければ null．</summary>
    public string? IconPath { get; }

    /// <summary>入力（量は 1 台・月あたり）．</summary>
    public ImmutableArray<RecipeItemView> Inputs { get; }

    /// <summary>出力（量は 1 台・月あたり）．</summary>
    public ImmutableArray<RecipeItemView> Outputs { get; }

    /// <summary>全部の入出力と量の文字（ツールチップ用）．</summary>
    public string Detail { get; }

    /// <summary>建物かレシピが，解放されていないと分かっているか．</summary>
    public bool IsLocked { get; }
}

/// <summary>左の欄（レシピ・素材・建物の一覧）の裏側．</summary>
internal sealed class RecipeListViewModel : ObservableObject
{
    private readonly PlannerState _state;

    // 検索する前の全部の行と，その検索の対象の文字．1 文字打つたびに作り直さないように覚える．
    // レシピは，素材で絞り込むときに入出力を見るので，レシピそのものも持つ．
    private ImmutableArray<(RecipeRow Row, Recipe Recipe, string Haystack)> _all;
    private ImmutableArray<(ProductRow Row, string Haystack)> _allProducts;
    private ImmutableArray<(BuildingRow Row, string Haystack)> _allBuildings;

    private string _searchText = "";
    private LeftTab _tab = LeftTab.Recipes;
    private RecipeFocus? _focus;

    /// <summary>一覧を作る．addMachine（建物の ID，レシピの ID）と addManual は，編集面の操作につなぐ．</summary>
    public RecipeListViewModel(PlannerState state, Action<string, string> addMachine, Action addManual)
    {
        _state = state;
        AddCommand = new RelayCommand<RecipeRow>(row =>
        {
            if (row is not null)
            {
                addMachine(row.BuildingId, row.RecipeId);
            }
        });
        AddManualCommand = new RelayCommand(addManual);
        OpenProductCommand = new RelayCommand<ProductRow>(row =>
        {
            if (row is not null)
            {
                Open(FocusKind.Product, row.ProductId);
            }
        });
        OpenBuildingCommand = new RelayCommand<BuildingRow>(row =>
        {
            if (row is not null)
            {
                Open(FocusKind.Building, row.BuildingId);
            }
        });
        ClearFocusCommand = new RelayCommand(ClearFocus);

        Rebuild();
        state.Refreshed += OnRefreshed;
    }

    /// <summary>検索の欄の文字（3 つの一覧で共通）．変えると，行を絞り直す．</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value))
            {
                Filter();
            }
        }
    }

    /// <summary>解放済みだけを出すか（<see cref="PlannerState.UnlockedOnly"/> と同じ値）．</summary>
    public bool UnlockedOnly
    {
        get => _state.UnlockedOnly;
        set => _state.UnlockedOnly = value;
    }

    /// <summary>開いているタブ．最初はレシピ．</summary>
    public LeftTab Tab
    {
        get => _tab;
        set
        {
            if (Set(ref _tab, value))
            {
                Raise(nameof(IsRecipesTab));
                Raise(nameof(IsProductsTab));
                Raise(nameof(IsBuildingsTab));
                Raise(nameof(IsEmpty));
                Raise(nameof(EmptyText));
                Raise(nameof(Hint));
            }
        }
    }

    /// <summary>レシピのタブを開いているか．true を入れると，そのタブにする（false は何もしない）．</summary>
    public bool IsRecipesTab
    {
        get => Tab == LeftTab.Recipes;
        set => SelectTab(LeftTab.Recipes, value);
    }

    /// <summary>素材のタブを開いているか．決まりは <see cref="IsRecipesTab"/> と同じ．</summary>
    public bool IsProductsTab
    {
        get => Tab == LeftTab.Products;
        set => SelectTab(LeftTab.Products, value);
    }

    /// <summary>建物のタブを開いているか．決まりは <see cref="IsRecipesTab"/> と同じ．</summary>
    public bool IsBuildingsTab
    {
        get => Tab == LeftTab.Buildings;
        set => SelectTab(LeftTab.Buildings, value);
    }

    /// <summary>レシピのタブに出す行．作り直すたびに，丸ごと差し替える．</summary>
    public ImmutableArray<RecipeRow> Rows { get; private set; }

    /// <summary>素材のタブに出す行．</summary>
    public ImmutableArray<ProductRow> ProductRows { get; private set; }

    /// <summary>建物のタブに出す行．</summary>
    public ImmutableArray<BuildingRow> BuildingRows { get; private set; }

    /// <summary>レシピの一覧の絞り込み．無ければ null．</summary>
    public RecipeFocus? Focus => _focus;

    /// <summary>絞り込んでいるか．</summary>
    public bool HasFocus => Focus is not null;

    /// <summary>いまのタブに出す行が無いか．</summary>
    public bool IsEmpty => Tab switch
    {
        LeftTab.Products => ProductRows.IsEmpty,
        LeftTab.Buildings => BuildingRows.IsEmpty,
        _ => Rows.IsEmpty,
    };

    /// <summary>行が無いときに出す文（いまのタブのもの）．</summary>
    public string EmptyText => _state.Loc[Tab switch
    {
        LeftTab.Products => "left.empty.products",
        LeftTab.Buildings => "left.empty.buildings",
        _ => "left.empty",
    }];

    /// <summary>下の案内（いまのタブのもの）．</summary>
    public string Hint => _state.Loc[Tab switch
    {
        LeftTab.Products => "left.hint.products",
        LeftTab.Buildings => "left.hint.buildings",
        _ => "left.hint",
    }];

    /// <summary>行の箱を足す．引数は <see cref="RecipeRow"/>．</summary>
    public ICommand AddCommand { get; }

    /// <summary>手入力の箱を足す．</summary>
    public ICommand AddManualCommand { get; }

    /// <summary>その素材を作る・使うレシピに絞って，レシピのタブに移る．引数は <see cref="ProductRow"/>．</summary>
    public ICommand OpenProductCommand { get; }

    /// <summary>その建物のレシピに絞って，レシピのタブに移る．引数は <see cref="BuildingRow"/>．</summary>
    public ICommand OpenBuildingCommand { get; }

    /// <summary>絞り込みをやめる．</summary>
    public ICommand ClearFocusCommand { get; }

    // 計画が変わっただけでは作り直さない（箱を足すたびに一覧が動かないように）．
    private void OnRefreshed(RefreshReason reason)
    {
        if ((reason & (RefreshReason.Dataset | RefreshReason.Language | RefreshReason.Filter)) == 0)
        {
            return;
        }

        Rebuild();
        if (reason.HasFlag(RefreshReason.Filter))
        {
            Raise(nameof(UnlockedOnly));
        }

        if (reason.HasFlag(RefreshReason.Language))
        {
            Raise(nameof(EmptyText));
            Raise(nameof(Hint));
        }
    }

    // データ・言語・「解放済みだけ」から，全部の行と検索の対象の文字を作り直し，絞り込みの相手を引き直す．
    private void Rebuild()
    {
        _all =
        [
            .. RecipeCandidates.All(_state.Dataset, _state.UnlockedOnly).Select(entry =>
                (new RecipeRow(entry, _state), entry.Recipe,
                    RecipeSearch.Haystack(entry.Building, entry.Recipe, _state))),
        ];
        _allProducts = [.. RecipeUsage.Products(_state.Dataset, _state.UnlockedOnly).Select(ProductEntry)];
        _allBuildings = [.. RecipeUsage.Buildings(_state.Dataset, _state.UnlockedOnly).Select(BuildingEntry)];
        if (Focus is { } focus)
        {
            SetFocus(Resolve(focus.Kind, focus.Id));
        }

        Filter();
    }

    // 素材の行と，その検索の対象の文字（いまの言語の名前と ID）．
    private (ProductRow Row, string Haystack) ProductEntry(ProductUsage usage)
    {
        var id = usage.Product.Id;
        var name = _state.ProductName(id);
        var counts = _state.Loc.Format("left.product.counts", usage.MadeBy, usage.UsedBy);
        return (new ProductRow(id, name, _state.ProductIconPath(id), usage.MadeBy, usage.UsedBy, counts), $"{name}\n{id}");
    }

    // 建物の行と，その検索の対象の文字（いまの言語の名前と ID）．
    private (BuildingRow Row, string Haystack) BuildingEntry(BuildingUsage usage)
    {
        var id = usage.Building.Id;
        var name = _state.BuildingName(id);
        var counts = _state.Loc.Format("left.building.recipes", usage.RecipeCount);
        var cost = DisplayText.BuildCostItems(
            (usage.Building.BuildCost ?? []).Select(item => (item.ProductId, item.Quantity)), _state);
        var row = new BuildingRow(id, name, _state.BuildingIconPath(id), usage.RecipeCount, counts,
            IsLocked: usage.Building.IsUnlocked == false, cost);
        return (row, $"{name}\n{id}");
    }

    // いまの検索の文字で絞って，3 つの一覧を差し替える．
    private void Filter()
    {
        var words = RecipeSearch.Words(_searchText);
        ProductRows = Matching(_allProducts, words);
        BuildingRows = Matching(_allBuildings, words);
        Raise(nameof(ProductRows));
        Raise(nameof(BuildingRows));
        FilterRecipes();
    }

    // いまの絞り込みと検索の文字で，Rows だけを差し替える（素材と建物の一覧は，絞り込みで変わらない）．
    private void FilterRecipes()
    {
        Rows = Matching(Focused(), RecipeSearch.Words(_searchText));
        Raise(nameof(Rows));
        Raise(nameof(IsEmpty));
    }

    // words の全部に当たる行を，順のまま残す．
    private static ImmutableArray<TRow> Matching<TRow>(IEnumerable<(TRow Row, string Haystack)> entries,
        ImmutableArray<string> words) =>
        [.. entries.Where(entry => RecipeSearch.Matches(entry.Haystack, words)).Select(entry => entry.Row)];

    // 絞り込みに当てはまる組．素材のときは，作る組を先に，使うだけの組を後に並べる（それぞれの中はデータの順）．
    private IEnumerable<(RecipeRow Row, string Haystack)> Focused()
    {
        var entries = Focus switch
        {
            { Kind: FocusKind.Product, Id: var id } => _all
                .Where(entry => RecipeUsage.Makes(entry.Recipe, id))
                .Concat(_all.Where(entry => RecipeUsage.Uses(entry.Recipe, id) && !RecipeUsage.Makes(entry.Recipe, id))),
            { Kind: FocusKind.Building, Id: var id } => _all.Where(entry => entry.Row.BuildingId == id),
            _ => _all,
        };
        return entries.Select(entry => (entry.Row, entry.Haystack));
    }

    // 素材か建物で絞り込んで，レシピのタブに移る．検索の文字は変えない．
    private void Open(FocusKind kind, string id)
    {
        SetFocus(Resolve(kind, id));
        FilterRecipes();
        Tab = LeftTab.Recipes;
    }

    private void ClearFocus()
    {
        if (SetFocus(null))
        {
            FilterRecipes();
        }
    }

    // 絞り込みの相手を，いまのデータと言語で引く．データに無ければ null（絞り込まない）．
    private RecipeFocus? Resolve(FocusKind kind, string id) => kind switch
    {
        FocusKind.Product when _state.Dataset.FindProduct(id) is not null =>
            new RecipeFocus(kind, id, _state.ProductName(id), _state.ProductIconPath(id)),
        FocusKind.Building when _state.Dataset.FindBuilding(id) is not null =>
            new RecipeFocus(kind, id, _state.BuildingName(id), _state.BuildingIconPath(id)),
        _ => null,
    };

    // 絞り込みを入れ替えて知らせる．同じ値なら，何もせず false．
    private bool SetFocus(RecipeFocus? focus)
    {
        if (!Set(ref _focus, focus, nameof(Focus)))
        {
            return false;
        }

        Raise(nameof(HasFocus));
        return true;
    }

    // ラジオボタンが選ばれたときの true だけを受ける．グループのほかが選ばれて外れたときの false は，何もしない．
    private void SelectTab(LeftTab tab, bool selected)
    {
        if (selected)
        {
            Tab = tab;
        }
    }
}
