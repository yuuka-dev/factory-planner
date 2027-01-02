using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Editor;

/// <summary>箱の見せ方の種類．<c>Missing</c> は，データに無い箱と知らない種類の箱（灰色）．</summary>
internal enum NodeKind { Machine, Manual, Missing }

/// <summary>編集面の箱の 1 つ．</summary>
internal sealed class NodeViewModel : ObservableObject
{
    // いま出している，計画の箱．
    private PlanNode _node;

    private NodeKind _kind;
    private string _title = "";
    private string _subtitle = "";
    private string _detail = "";
    private string? _iconPath;
    private bool _hasCount;
    private bool _isCountEditable;
    private string _countText = "";
    private readonly RelayCommand _increaseCount;
    private readonly RelayCommand _decreaseCount;
    private Point _location;
    private Size _estimatedSize;

    /// <param name="node">出す計画の箱．</param>
    /// <param name="commitCount">台数の欄が確定されたときの処理．</param>
    /// <param name="stepCount">台数の上下のボタンが押されたときの処理．第 2 引数は，上が +1，下が −1．</param>
    /// <param name="editManual">手入力の箱の中身を変えたいときの処理．</param>
    internal NodeViewModel(PlanNode node, Action<NodeViewModel> commitCount, Action<NodeViewModel, int> stepCount,
        Action<NodeViewModel> editManual)
    {
        _node = node;
        Id = node.Id;
        CommitCountCommand = new RelayCommand(() => commitCount(this));
        RevertCountCommand = new RelayCommand(RevertCount);
        _increaseCount = new RelayCommand(() => stepCount(this, 1), () => IsCountEditable);
        _decreaseCount = new RelayCommand(() => stepCount(this, -1), () => IsCountEditable);
        EditCommand = new RelayCommand(() => editManual(this));
    }

    /// <summary>箱の ID．</summary>
    public string Id { get; }

    /// <summary>見せ方の種類．</summary>
    public NodeKind Kind
    {
        get => _kind;
        private set
        {
            if (Set(ref _kind, value))
            {
                Raise(nameof(IsManual));
                Raise(nameof(IsMissing));
            }
        }
    }

    /// <summary>手入力の箱か．</summary>
    public bool IsManual => Kind == NodeKind.Manual;

    /// <summary>データに無い箱か（知らない種類を含む）．</summary>
    public bool IsMissing => Kind == NodeKind.Missing;

    /// <summary>見出し．</summary>
    public string Title
    {
        get => _title;
        private set => Set(ref _title, value);
    }

    /// <summary>見出しの下の 1 行．</summary>
    public string Subtitle
    {
        get => _subtitle;
        private set => Set(ref _subtitle, value);
    }

    /// <summary>ツールチップ用の説明．無ければ ""．</summary>
    public string Detail
    {
        get => _detail;
        private set => Set(ref _detail, value);
    }

    /// <summary>建物の絵のファイルの場所．無ければ null．</summary>
    public string? IconPath
    {
        get => _iconPath;
        private set => Set(ref _iconPath, value);
    }

    /// <summary>台数を出すか．</summary>
    public bool HasCount
    {
        get => _hasCount;
        private set => Set(ref _hasCount, value);
    }

    /// <summary>台数を打ち替えられるか．</summary>
    public bool IsCountEditable
    {
        get => _isCountEditable;
        private set
        {
            if (Set(ref _isCountEditable, value))
            {
                _increaseCount.RaiseCanExecuteChanged();
                _decreaseCount.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>台数の欄の文字．打っている間は，計画を変えない．</summary>
    public string CountText
    {
        get => _countText;
        set => Set(ref _countText, value);
    }

    /// <summary>台数の欄を確定する．</summary>
    public ICommand CommitCountCommand { get; }

    /// <summary>台数の欄を，計画の値に戻す．</summary>
    public ICommand RevertCountCommand { get; }

    /// <summary>台数を 1 増やして確定する．台数を打ち替えられる箱だけ押せる．</summary>
    public ICommand IncreaseCountCommand => _increaseCount;

    /// <summary>台数を 1 減らして確定する．台数を打ち替えられる箱だけ押せる．</summary>
    public ICommand DecreaseCountCommand => _decreaseCount;

    /// <summary>手入力の箱の中身を変える（手入力の箱だけ動く）．</summary>
    public ICommand EditCommand { get; }

    /// <summary>入口．レシピの順で，幻の丸はそのあと．</summary>
    public ObservableCollection<PortViewModel> Inputs { get; } = [];

    /// <summary>出口．並びの決まりは <see cref="Inputs"/> と同じ．</summary>
    public ObservableCollection<PortViewModel> Outputs { get; } = [];

    /// <summary>箱の位置．Nodify と両方向．ここに入れても，計画は変えない．</summary>
    public Point Location
    {
        get => _location;
        set => Set(ref _location, value);
    }

    /// <summary>箱の大きさの見積もり（<see cref="NodePlacement.EstimateSize"/>）．</summary>
    public Size EstimatedSize
    {
        get => _estimatedSize;
        private set => Set(ref _estimatedSize, value);
    }

    /// <summary>計画にある，この箱の位置．</summary>
    internal Point PlannedLocation => new(_node.X, _node.Y);

    // 計画にある台数の文字．台数の無い箱は ""．
    private string PlannedCountText =>
        _node is MachineNode machine ? machine.Count.ToString(CultureInfo.InvariantCulture) : "";

    /// <summary>台数の欄を，計画の値に戻す．</summary>
    internal void RevertCount()
    {
        _countText = PlannedCountText;

        // 画面の欄だけが打ちかけのことがあるので，値が同じでも知らせて，書き直させる．
        Raise(nameof(CountText));
    }

    /// <summary>このインスタンスのままで <paramref name="node"/> を出せるか: 箱の種類が同じで，機械なら建物とレシピも同じ．</summary>
    internal bool CanShow(PlanNode node) => (_node, node) switch
    {
        (MachineNode mine, MachineNode other) => mine.BuildingId == other.BuildingId && mine.RecipeId == other.RecipeId,
        (ManualNode, ManualNode) => true,
        (UnknownNode, UnknownNode) => true,
        _ => false,
    };

    /// <summary>計画の箱と計算の結果から，表示の値を入れ直す．口は（向き，製品）で引き継ぐ．</summary>
    /// <param name="node">計画の箱．</param>
    /// <param name="state">計算の結果・データ・言語．</param>
    /// <param name="linkEnds">計画の線の端が指している製品（箱と向きごとに，線の順）．</param>
    internal void Update(PlanNode node, PlannerState state,
        ILookup<(string NodeId, PortDirection Direction), string> linkEnds)
    {
        _node = node;
        var result = state.Result.Nodes[node.Id];
        Kind = result.Status != NodeStatus.Ok ? NodeKind.Missing
            : node is ManualNode ? NodeKind.Manual
            : NodeKind.Machine;

        switch (node)
        {
            case MachineNode machine:
                ShowMachine(machine, state);
                break;
            case ManualNode manual:
                // 絵は，出す製品の最初のもの．出すものが無ければ，使う製品の最初のもの
                var shown = manual.Outputs.FirstOrDefault() ?? manual.Inputs.FirstOrDefault();
                ShowPlain(
                    string.IsNullOrWhiteSpace(manual.Title) ? state.Loc["node.manual.defaultTitle"] : manual.Title,
                    state.Loc["node.manual.subtitle"],
                    shown is null ? null : state.ProductIconPath(shown.ProductId));
                break;
            case UnknownNode unknown:
                ShowPlain(unknown.Kind, state.Loc["node.missing"]);
                break;
        }

        Location = new Point(node.X, node.Y);

        var described = PortLookup.Describe(node, state.Dataset);
        UpdatePorts(Inputs, PortDirection.Input, result.Inputs, described, linkEnds[(Id, PortDirection.Input)], state);
        UpdatePorts(Outputs, PortDirection.Output, result.Outputs, described, linkEnds[(Id, PortDirection.Output)], state);
        EstimatedSize = NodePlacement.EstimateSize(Inputs.Count, Outputs.Count,
            Inputs.Concat(Outputs).Count(port => port.HasHint));
    }

    // 機械の箱．建物かレシピがデータに無ければ，台数は出すだけで，打ち替えられない．
    private void ShowMachine(MachineNode machine, PlannerState state)
    {
        var recipe = state.Dataset.FindBuilding(machine.BuildingId)?.FindRecipe(machine.RecipeId);
        Title = state.BuildingName(machine.BuildingId);
        Subtitle = recipe is null ? state.Loc["node.missing"] : DisplayText.RecipeSummary(recipe, state);
        Detail = recipe is null ? "" : DisplayText.RecipeDetail(recipe, state);
        IconPath = state.BuildingIconPath(machine.BuildingId);
        HasCount = true;
        IsCountEditable = recipe is not null;
        CountText = PlannedCountText;
    }

    // 機械でない箱（手入力，知らない種類）は，見出しと説明と絵だけ．
    private void ShowPlain(string title, string subtitle, string? iconPath = null)
    {
        Title = title;
        Subtitle = subtitle;
        Detail = "";
        IconPath = iconPath;
        HasCount = false;
        IsCountEditable = false;
        CountText = PlannedCountText;
    }

    // 片側の口を，計算の結果の順に並べる．そのあとに，線の端が指しているのに箱に無い口（幻の丸）を，線の順に足す．
    private void UpdatePorts(ObservableCollection<PortViewModel> ports, PortDirection direction,
        ImmutableArray<PortResult> results, NodePorts described, IEnumerable<string> linkedProducts, PlannerState state)
    {
        var previous = ports.ToDictionary(port => port.ProductId);
        var next = new List<PortViewModel>();
        foreach (var result in results)
        {
            next.Add(Port(result.ProductId, result, described.Find(direction, result.ProductId)!.IsDisposal));
        }

        foreach (var productId in linkedProducts.Except(results.Select(result => result.ProductId)))
        {
            next.Add(Port(productId, null, isDisposal: false));
        }

        CollectionSync.Reconcile(ports, next);

        PortViewModel Port(string productId, PortResult? result, bool isDisposal)
        {
            var port = previous.GetValueOrDefault(productId) ?? new PortViewModel(this, direction, productId);
            port.Update(result, isDisposal, state);
            return port;
        }
    }
}
