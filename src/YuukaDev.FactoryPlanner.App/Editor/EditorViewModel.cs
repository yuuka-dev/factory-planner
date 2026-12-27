using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Editor;

/// <summary>中央の編集面の裏側．計画と計算の結果から，画面に出す箱・口・線を作る．</summary>
internal sealed class EditorViewModel : ObservableObject
{
    public const double MinZoom = 0.25;
    public const double MaxZoom = 2;

    private readonly PlannerState _state;
    private Point _viewportLocation;
    private double _viewportZoom = 1;
    private Size _viewportSize;

    /// <summary>作った時点の計画を，すぐに表示へ写す（<c>Refreshed</c> を待たない）．</summary>
    public EditorViewModel(PlannerState state)
    {
        _state = state;
        Pending = new PendingLinkViewModel(CompleteLink);
        DragCompletedCommand = new RelayCommand(CompleteDrag);
        RemoveLinkCommand = new RelayCommand<LinkViewModel>(RemoveLink);
        DisconnectPortCommand = new RelayCommand<PortViewModel>(DisconnectPort);
        DeleteSelectionCommand = new RelayCommand(DeleteSelection);
        Candidates = new CandidatesViewModel(state, this);
        PortClicked += Candidates.Open;
        state.Refreshed += reason => Rebuild(startOver: reason.HasFlag(RefreshReason.Dataset));
        Rebuild(startOver: true);
    }

    /// <summary>下の欄に出す文（その言語の文字）．</summary>
    public event Action<string>? Notice;

    /// <summary>丸を押した（その場で離した）．</summary>
    public event Action<PortViewModel>? PortClicked;

    /// <summary>箱．計画の箱の順．</summary>
    public ObservableCollection<NodeViewModel> Nodes { get; } = [];

    /// <summary>線．両端の箱があるものだけ．</summary>
    public ObservableCollection<LinkViewModel> Links { get; } = [];

    /// <summary>選んでいる箱（中身は <see cref="NodeViewModel"/>．Nodify の SelectedItems）．</summary>
    public ObservableCollection<object> SelectedNodes { get; } = [];

    /// <summary>選んでいる線．</summary>
    public ObservableCollection<LinkViewModel> SelectedLinks { get; } = [];

    /// <summary>引いている途中の線．</summary>
    public PendingLinkViewModel Pending { get; }

    /// <summary>丸を押したときの候補．</summary>
    public CandidatesViewModel Candidates { get; }

    /// <summary>箱のドラッグが終わった（引数なし）．</summary>
    public ICommand DragCompletedCommand { get; }

    /// <summary>線を 1 本消す（引数は <see cref="LinkViewModel"/>）．</summary>
    public ICommand RemoveLinkCommand { get; }

    /// <summary>丸につながる線を全部消す（引数は <see cref="PortViewModel"/>）．</summary>
    public ICommand DisconnectPortCommand { get; }

    /// <summary>選んでいる箱と線を消す．</summary>
    public ICommand DeleteSelectionCommand { get; }

    /// <summary>手入力の箱の中身を聞く（引数は，いまの箱．新しく足すときは null）．取り消しは null を返す．</summary>
    public Func<ManualNode?, ManualEdit?>? RequestManualEdit { get; set; }

    /// <summary>見えている範囲の左上．</summary>
    public Point ViewportLocation
    {
        get => _viewportLocation;
        set => Set(ref _viewportLocation, value);
    }

    /// <summary>拡大率．<see cref="MinZoom"/>〜<see cref="MaxZoom"/> に収める．</summary>
    public double ViewportZoom
    {
        get => _viewportZoom;
        set
        {
            // 数でない値は，収めようがないので無視する（Math.Clamp は NaN を NaN のまま返す）．
            if (!double.IsNaN(value))
            {
                Set(ref _viewportZoom, Math.Clamp(value, MinZoom, MaxZoom));
            }
        }
    }

    /// <summary>見えている範囲の大きさ．</summary>
    public Size ViewportSize
    {
        get => _viewportSize;
        set => Set(ref _viewportSize, value);
    }

    /// <summary>計画ファイルに書く見え方．</summary>
    public PlanView GetView() => new(ViewportLocation.X, ViewportLocation.Y, ViewportZoom);

    /// <summary>計画ファイルの見え方を当てる．有限でない値があれば <see cref="PlanView.Default"/>．倍率は収める．</summary>
    public void SetView(PlanView view)
    {
        if (!double.IsFinite(view.X) || !double.IsFinite(view.Y) || !double.IsFinite(view.Zoom))
        {
            view = PlanView.Default;
        }

        ViewportLocation = new Point(view.X, view.Y);
        ViewportZoom = view.Zoom;
    }

    /// <summary>見えている範囲のまん中に，1 台の箱を足して選ぶ．</summary>
    /// <returns>足した箱の ID．建物かレシピがデータに無ければ，何もせず null．</returns>
    public string? AddMachine(string buildingId, string recipeId)
    {
        if (_state.Dataset.FindBuilding(buildingId)?.FindRecipe(recipeId) is not { } recipe)
        {
            return null;
        }

        var place = PlaceForNewNode(EstimateMachineSize(recipe));
        return AddAndSelect(PlanEdits.AddMachineNode(_state.Plan, buildingId, recipeId, count: 1, place.X, place.Y));
    }

    /// <summary><see cref="RequestManualEdit"/> の結果で，手入力の箱を足して選ぶ．</summary>
    /// <returns>足した箱の ID．取り消しか，聞く相手が無ければ null．</returns>
    public string? AddManual()
    {
        if (RequestManualEdit?.Invoke(null) is not { } edit)
        {
            return null;
        }

        var place = PlaceForNewNode(NodePlacement.EstimateSize(edit.Inputs.Count, edit.Outputs.Count, hints: 0));
        return AddAndSelect(PlanEdits.AddManualNode(_state.Plan, edit.Title, edit.Inputs, edit.Outputs,
            place.X, place.Y));
    }

    /// <summary>いまの箱がある所（<see cref="NodePlacement"/> の occupied 用）．</summary>
    public IReadOnlyCollection<Rect> OccupiedRects() =>
        [.. Nodes.Select(node => new Rect(node.Location, node.EstimatedSize))];

    /// <summary>その ID の箱だけを選ぶ（線の選択は外す）．</summary>
    public void SelectOnly(string nodeId)
    {
        SelectedLinks.Clear();
        SelectedNodes.Clear();
        if (Nodes.FirstOrDefault(node => node.Id == nodeId) is { } found)
        {
            SelectedNodes.Add(found);
        }
    }

    /// <summary>これから足す機械の箱の大きさ（ヒントはまだ無い）．</summary>
    internal static Size EstimateMachineSize(Recipe recipe) => NodePlacement.EstimateSize(
        PortLookup.RecipePorts(recipe, PortDirection.Input, 1).Length,
        PortLookup.RecipePorts(recipe, PortDirection.Output, 1).Length,
        hints: 0);

    private Point PlaceForNewNode(Size size) =>
        NodePlacement.Centered(ViewportLocation, ViewportSize, size, OccupiedRects());

    private string AddAndSelect((Plan Plan, string NodeId) added)
    {
        _state.Apply(added.Plan);
        SelectOnly(added.NodeId);
        return added.NodeId;
    }

    // 丸から丸へ引き終えた．同じ丸の上で離したのは，押しただけ．
    private void CompleteLink(PortViewModel start, PortViewModel end)
    {
        if (ReferenceEquals(start, end))
        {
            PortClicked?.Invoke(start);
            return;
        }

        if (start.Direction == end.Direction)
        {
            Tell("notice.link.direction");
            return;
        }

        // どちらから引いても，線は出口 → 入口．
        var (from, to) = start.IsInput ? (end, start) : (start, end);
        var check = PortLookup.CheckLink(_state.Plan, _state.Dataset, from.Ref, to.Ref);
        if (check == LinkCheck.Ok)
        {
            _state.Apply(PlanEdits.AddLink(_state.Plan, from.Ref, to.Ref));
            return;
        }

        Tell(check switch
        {
            LinkCheck.SameNode => "notice.link.sameNode",
            LinkCheck.DifferentProduct => "notice.link.product",
            LinkCheck.UnknownQuantity => "notice.link.unknown",
            LinkCheck.AlreadyLinked => "notice.link.exists",
            _ => "notice.link.noPort",
        });
    }

    private void Tell(string key) => Notice?.Invoke(_state.Loc[key]);

    // 箱のドラッグが終わった．動いた箱の全部を，1 回の操作で計画へ写す．
    private void CompleteDrag()
    {
        var positions = new Dictionary<string, (double X, double Y)>();
        foreach (var node in Nodes)
        {
            var location = node.Location;
            if (location != node.PlannedLocation && double.IsFinite(location.X) && double.IsFinite(location.Y))
            {
                var snapped = NodePlacement.Snap(location);
                positions[node.Id] = (snapped.X, snapped.Y);
            }
        }

        _state.Apply(PlanEdits.MoveNodes(_state.Plan, positions));

        // 計画が変わらなかった箱（刻みに合わせると元の位置，有限でない位置）は，表示を計画の位置に戻す．
        foreach (var node in Nodes)
        {
            node.Location = node.PlannedLocation;
        }
    }

    private void RemoveLink(LinkViewModel? link)
    {
        if (link is not null)
        {
            _state.Apply(PlanEdits.RemoveLinks(_state.Plan, [link.Link]));
        }
    }

    // 出口なら出ていく線，入口なら入ってくる線の全部．
    private void DisconnectPort(PortViewModel? port)
    {
        if (port is not null)
        {
            _state.Apply(PlanEdits.RemoveLinks(_state.Plan,
                _state.Plan.Links.Where(link => (port.IsInput ? link.To : link.From) == port.Ref)));
        }
    }

    private void DeleteSelection()
    {
        var plan = PlanEdits.RemoveLinks(_state.Plan, SelectedLinks.Select(link => link.Link));
        plan = PlanEdits.RemoveNodes(plan, SelectedNodes.OfType<NodeViewModel>().Select(node => node.Id));
        _state.Apply(plan);
    }

    // 台数の欄を確定する．読めて，いまと違うときだけ計画が変わる．どの場合も，欄は計画の台数に戻す．
    private void CommitCount(NodeViewModel node)
    {
        // 消えた箱の欄（フォーカスが外れたときなど）から呼ばれることがある．
        if (!Nodes.Contains(node))
        {
            return;
        }

        if (node.IsCountEditable && AmountText.TryParseCount(node.CountText, out var count))
        {
            _state.Apply(PlanEdits.SetCount(_state.Plan, node.Id, count));
        }

        node.RevertCount();
    }

    // 手入力の箱の中身を聞いて，入れ替える．行を消した口の線は，Core が同じ操作の中で消す．
    private void EditManualNode(NodeViewModel node)
    {
        if (!Nodes.Contains(node)
            || _state.Plan.FindNode(node.Id) is not ManualNode manual
            || RequestManualEdit?.Invoke(manual) is not { } edit)
        {
            return;
        }

        _state.Apply(PlanEdits.UpdateManualNode(_state.Plan, manual.Id, edit.Title, edit.Inputs, edit.Outputs));
    }

    /// <summary>
    /// 一覧の中身を，<paramref name="items"/> の並びに合わせる．同じインスタンスは残し，要らないものを外し，並べ替え，足りないものを差し込む．
    /// 全部を入れ直すと，画面の部品が作り直されるため．<paramref name="items"/> に，同じインスタンスを 2 回入れないこと．
    /// </summary>
    internal static void Reconcile<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
        where T : class
    {
        var wanted = items.ToHashSet();
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], items[i]))
            {
                continue;
            }

            var current = target.IndexOf(items[i]);
            if (current < 0)
            {
                target.Insert(i, items[i]);
            }
            else
            {
                target.Move(current, i);
            }
        }
    }

    // いまの計画と計算の結果に，表示を合わせる．startOver なら，何も引き継がない（データが変わったとき）．
    private void Rebuild(bool startOver)
    {
        var plan = _state.Plan;

        // 線の端が指している製品．箱にその口が無ければ，幻の丸になる．
        var linkEnds = plan.Links
            .SelectMany(link => new[]
            {
                (Port: (link.From.NodeId, PortDirection.Output), link.From.ProductId),
                (Port: (link.To.NodeId, PortDirection.Input), link.To.ProductId),
            })
            .ToLookup(end => end.Port, end => end.ProductId);

        var nodes = BuildNodes(plan, linkEnds, startOver);
        var links = BuildLinks(plan, nodes, startOver);

        var connected = links.SelectMany(link => new[] { link.Source, link.Target }).ToHashSet();
        foreach (var port in nodes.SelectMany(node => node.Inputs.Concat(node.Outputs)))
        {
            port.IsConnected = connected.Contains(port);
        }

        // 無くなる箱と線は，選択からも外す．
        Deselect(SelectedNodes, nodes);
        Deselect(SelectedLinks, links);
        Reconcile(Nodes, nodes);
        Reconcile(Links, links);
    }

    // 箱は ID で引き継ぐ．同じ ID が別の箱に使われていたら，新しく作る．
    private List<NodeViewModel> BuildNodes(Plan plan, ILookup<(string, PortDirection), string> linkEnds, bool startOver)
    {
        var previous = startOver ? [] : Nodes.ToDictionary(node => node.Id);
        var nodes = new List<NodeViewModel>(plan.Nodes.Count);

        // 同じ ID の箱が 2 つある計画は作れないが，計算と同じく，最初の 1 つを使う．
        foreach (var planNode in plan.Nodes.DistinctBy(node => node.Id))
        {
            var node = previous.TryGetValue(planNode.Id, out var old) && old.CanShow(planNode)
                ? old
                : new NodeViewModel(planNode, CommitCount, EditManualNode);
            node.Update(planNode, _state, linkEnds);
            nodes.Add(node);
        }

        return nodes;
    }

    // 線は，計画の線と両端のインスタンスで引き継ぐ．端の箱が無い線は描かない（計画には残る）．
    private List<LinkViewModel> BuildLinks(Plan plan, List<NodeViewModel> nodes, bool startOver)
    {
        var nodesById = nodes.ToDictionary(node => node.Id);
        var previous = startOver ? [] : Links.ToDictionary(link => link.Link);
        var links = new List<LinkViewModel>(plan.Links.Count);
        foreach (var planLink in plan.Links.Distinct())
        {
            if (!nodesById.TryGetValue(planLink.From.NodeId, out var from)
                || !nodesById.TryGetValue(planLink.To.NodeId, out var to))
            {
                continue;
            }

            // 口が無い端には幻の丸を足してあるので，必ず見つかる．
            var source = from.Outputs.First(port => port.ProductId == planLink.From.ProductId);
            var target = to.Inputs.First(port => port.ProductId == planLink.To.ProductId);
            var link = previous.TryGetValue(planLink, out var old)
                && ReferenceEquals(old.Source, source) && ReferenceEquals(old.Target, target)
                    ? old
                    : new LinkViewModel(planLink, source, target);
            link.Update(_state.Result.Links[planLink].Flow);
            links.Add(link);
        }

        return links;
    }

    // 残らないものを，選択から外す．
    private static void Deselect<T>(ObservableCollection<T> selection, IEnumerable<T> remaining)
        where T : class
    {
        var alive = remaining.ToHashSet();
        for (var i = selection.Count - 1; i >= 0; i--)
        {
            if (!alive.Contains(selection[i]))
            {
                selection.RemoveAt(i);
            }
        }
    }
}
