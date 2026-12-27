using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Candidates;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Editor;

/// <summary>候補の 1 行．</summary>
internal sealed class CandidateItem
{
    private CandidateItem()
    {
    }

    /// <summary>「手入力の箱で入れる」の行か．</summary>
    public bool IsManual { get; private init; }

    /// <summary>建物の名前．手入力の行は「手入力の箱で入れる」の文．</summary>
    public string Title { get; private init; } = "";

    /// <summary>建物の絵のファイルの場所．手入力の行と，絵が無いときは null．</summary>
    public string? IconPath { get; private init; }

    /// <summary>レシピの全部の入出力の文字．手入力の行は，製品の名前と入れる量．</summary>
    public string Detail { get; private init; } = "";

    /// <summary>レシピの入力．手入力の行は空．</summary>
    public ImmutableArray<RecipeItemView> Inputs { get; private init; } = [];

    /// <summary>レシピの出力．手入力の行は，その製品 1 つ（量は，入れる量）．</summary>
    public ImmutableArray<RecipeItemView> Outputs { get; private init; } = [];

    /// <summary>1 台あたりの量の文字．手入力の行は ""．</summary>
    public string PerMachineText { get; private init; } = "";

    /// <summary>足される台数の文字．手入力の行は ""．</summary>
    public string CountText { get; private init; } = "";

    /// <summary>解放されていない（「解放済みだけ」を外したときだけ出る）．</summary>
    public bool IsLocked { get; private init; }

    // ここから下は，選んだときに使う値．
    internal string BuildingId { get; private init; } = "";

    internal string RecipeId { get; private init; } = "";

    internal int Count { get; private init; }

    internal decimal ManualAmount { get; private init; }

    /// <summary>足す箱の大きさの見積もり．</summary>
    internal Size NodeSize { get; private init; }

    /// <summary>レシピの行を作る．</summary>
    /// <param name="candidate">候補のレシピ．</param>
    /// <param name="count">足す台数．</param>
    /// <param name="productName">押した丸の製品の名前．</param>
    /// <param name="state">名前・絵・言語を引く所．</param>
    internal static CandidateItem ForRecipe(RecipeCandidate candidate, int count, string productName, PlannerState state)
    {
        var (building, recipe, perMachine) = candidate;
        return new CandidateItem
        {
            Title = state.BuildingName(building.Id),
            IconPath = state.BuildingIconPath(building.Id),
            Detail = DisplayText.RecipeDetail(recipe, state),
            Inputs = DisplayText.RecipeItems(recipe, PortDirection.Input, state),
            Outputs = DisplayText.RecipeItems(recipe, PortDirection.Output, state),
            PerMachineText = state.Loc.Format("cand.perMachine", productName, DisplayText.Amount(perMachine)),
            CountText = state.Loc.Format("cand.count", count),
            IsLocked = building.IsUnlocked == false || recipe.IsUnlocked == false,
            BuildingId = building.Id,
            RecipeId = recipe.Id,
            Count = count,
            NodeSize = EditorViewModel.EstimateMachineSize(recipe),
        };
    }

    /// <summary>「手入力の箱で入れる」の行を作る．</summary>
    /// <param name="port">押した入口の丸．</param>
    /// <param name="amount">手入力の箱が出す量．</param>
    /// <param name="state">言語を引く所．</param>
    internal static CandidateItem ForManual(PortViewModel port, decimal amount, PlannerState state)
    {
        var text = DisplayText.Amount(Rational.FromDecimal(amount));
        return new CandidateItem
        {
            IsManual = true,
            Title = state.Loc["cand.manual"],
            Detail = state.Loc.Format("cand.manual.amount", port.Name, text),
            Outputs = [new RecipeItemView(port.Name, port.IconPath, text)],
            ManualAmount = amount,
            NodeSize = NodePlacement.EstimateSize(inputs: 0, outputs: 1, hints: 0),
        };
    }
}

/// <summary>丸を押したときに出す候補（作るレシピ・使うレシピ・手入力）．</summary>
internal sealed class CandidatesViewModel : ObservableObject
{
    private readonly PlannerState _state;
    private readonly EditorViewModel _editor;
    private bool _isOpen;
    private PortViewModel? _port;
    private Point _anchor;
    private string _title = "";
    private string? _productIconPath;
    private string _hint = "";
    private string _hiddenText = "";

    internal CandidatesViewModel(PlannerState state, EditorViewModel editor)
    {
        _state = state;
        _editor = editor;
        ChooseCommand = new RelayCommand<CandidateItem>(Choose);

        // 中身が古くなるので閉じる．見えている範囲が動いたときも，出した場所がずれるので閉じる．
        state.Refreshed += _ => Close();
        editor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(EditorViewModel.ViewportLocation) or nameof(EditorViewModel.ViewportZoom))
            {
                Close();
            }
        };
    }

    /// <summary>開いているか．画面（外を押す，Esc）からも閉じられる．</summary>
    public bool IsOpen
    {
        get => _isOpen;
        set => Set(ref _isOpen, value);
    }

    /// <summary>押した丸．</summary>
    public PortViewModel? Port
    {
        get => _port;
        private set => Set(ref _port, value);
    }

    /// <summary>開いたときの丸の位置（編集面の座標）．出す場所の基準．</summary>
    public Point Anchor
    {
        get => _anchor;
        private set => Set(ref _anchor, value);
    }

    /// <summary>見出し．</summary>
    public string Title
    {
        get => _title;
        private set => Set(ref _title, value);
    }

    /// <summary>押した丸の製品の絵．無ければ null．</summary>
    public string? ProductIconPath
    {
        get => _productIconPath;
        private set => Set(ref _productIconPath, value);
    }

    /// <summary>候補の行．</summary>
    public ObservableCollection<CandidateItem> Items { get; } = [];

    /// <summary>下の説明．行が無ければ，無いことを知らせる文．</summary>
    public string Hint
    {
        get => _hint;
        private set => Set(ref _hint, value);
    }

    /// <summary>未解放で隠した数の文．隠していなければ ""．</summary>
    public string HiddenText
    {
        get => _hiddenText;
        private set => Set(ref _hiddenText, value);
    }

    /// <summary>行を選ぶ（引数は <see cref="CandidateItem"/>）．</summary>
    public ICommand ChooseCommand { get; }

    /// <summary>丸の候補を開く．線をつなげない口（幻の丸，量が決まっていない口）では，何もしない．</summary>
    public void Open(PortViewModel port)
    {
        if (!port.CanConnect || port.Result is not { Quantity: { } quantity } result)
        {
            return;
        }

        var unlockedOnly = _state.UnlockedOnly;
        var found = Find(port, unlockedOnly);
        var missing = quantity - result.Delivered;
        if (missing.Sign < 0)
        {
            missing = Rational.Zero;
        }

        // 台数で不足を埋めるのは，ふつうの入口だけ．出口と，捨てる入口は 1 台．
        var fillsGap = port.IsInput && !port.IsDisposal;
        Items.Clear();
        foreach (var candidate in found)
        {
            var count = fillsGap ? MachineCount.MinimumFor(missing, candidate.PerMachine) : 1;
            Items.Add(CandidateItem.ForRecipe(candidate, count, port.Name, _state));
        }

        if (fillsGap && missing.Sign > 0)
        {
            Items.Add(CandidateItem.ForManual(port, MachineCount.ManualAmountFor(missing), _state));
        }

        var hidden = unlockedOnly ? Find(port, unlockedOnly: false).Length - found.Length : 0;
        Port = port;
        Anchor = port.Anchor;
        Title = _state.Loc.Format(port.IsInput ? "cand.producers" : "cand.consumers", port.Name);
        ProductIconPath = port.IconPath;
        Hint = _state.Loc[Items.Count > 0 ? "cand.hint" : "cand.none"];
        HiddenText = hidden > 0 ? _state.Loc.Format("cand.hidden", hidden) : "";

        // 中身がそろってから開く．
        IsOpen = true;
    }

    /// <summary>閉じる．</summary>
    public void Close() => IsOpen = false;

    // 入口なら作るレシピ，出口なら使うレシピ．
    private ImmutableArray<RecipeCandidate> Find(PortViewModel port, bool unlockedOnly) => port.IsInput
        ? RecipeCandidates.Producers(_state.Dataset, port.ProductId, unlockedOnly)
        : RecipeCandidates.Consumers(_state.Dataset, port.ProductId, unlockedOnly);

    // 箱を足して線をつなぐ．入口の相手は左へ，出口の相手は右へ置く．
    private void Choose(CandidateItem? item)
    {
        // 閉じたあとの行や，開き直す前の行が選ばれても，何もしない．
        if (!IsOpen || Port is not { } port || item is null || !Items.Contains(item))
        {
            return;
        }

        var anchor = new Rect(port.Node.Location, port.Node.EstimatedSize);
        var occupied = _editor.OccupiedRects();
        var place = port.IsInput
            ? NodePlacement.LeftOf(anchor, item.NodeSize, occupied)
            : NodePlacement.RightOf(anchor, item.NodeSize, occupied);

        var (plan, id) = item.IsManual
            ? PlanEdits.AddManualSourceFor(_state.Plan, port.Ref, _state.Loc["node.manual.defaultTitle"],
                item.ManualAmount, place.X, place.Y)
            : port.IsInput
                ? PlanEdits.AddProducerFor(_state.Plan, port.Ref, item.BuildingId, item.RecipeId, item.Count,
                    place.X, place.Y)
                : PlanEdits.AddConsumerFor(_state.Plan, port.Ref, item.BuildingId, item.RecipeId, item.Count,
                    place.X, place.Y);
        _state.Apply(plan);
        _editor.SelectOnly(id);
        Close();
    }
}
