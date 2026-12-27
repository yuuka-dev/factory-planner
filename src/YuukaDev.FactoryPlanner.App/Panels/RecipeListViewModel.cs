using System.Collections.Immutable;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Candidates;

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
        IsLocked = building.IsUnlocked == false || recipe.IsUnlocked == false;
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

/// <summary>左の一覧（レシピの検索と，箱を足す）の裏側．</summary>
internal sealed class RecipeListViewModel : ObservableObject
{
    private readonly PlannerState _state;

    // 検索する前の全部の行と，その検索の対象の文字．1 文字打つたびに作り直さないように覚える．
    private ImmutableArray<(RecipeRow Row, string Haystack)> _all;

    private string _searchText = "";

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

        Rebuild();
        state.Refreshed += OnRefreshed;
    }

    /// <summary>検索の欄の文字．変えると，行を絞り直す．</summary>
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

    /// <summary>出す行．作り直すたびに，丸ごと差し替える．</summary>
    public ImmutableArray<RecipeRow> Rows { get; private set; }

    /// <summary>出す行が無いか．</summary>
    public bool IsEmpty => Rows.IsEmpty;

    /// <summary>行の箱を足す．引数は <see cref="RecipeRow"/>．</summary>
    public ICommand AddCommand { get; }

    /// <summary>手入力の箱を足す．</summary>
    public ICommand AddManualCommand { get; }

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
    }

    // データ・言語・「解放済みだけ」から，全部の行と検索の対象の文字を作り直す．
    private void Rebuild()
    {
        _all =
        [
            .. RecipeCandidates.All(_state.Dataset, _state.UnlockedOnly).Select(entry =>
                (new RecipeRow(entry, _state), RecipeSearch.Haystack(entry.Building, entry.Recipe, _state))),
        ];
        Filter();
    }

    // いまの検索の文字で絞って，Rows を差し替える．
    private void Filter()
    {
        var words = RecipeSearch.Words(_searchText);
        Rows = [.. _all.Where(entry => RecipeSearch.Matches(entry.Haystack, words)).Select(entry => entry.Row)];
        Raise(nameof(Rows));
        Raise(nameof(IsEmpty));
    }
}
