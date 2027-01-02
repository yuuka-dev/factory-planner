using System.Collections.ObjectModel;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Shell;

/// <summary>タブの帯の 1 件．値と編集の状態は，<see cref="PlanTabsViewModel"/> が入れる．</summary>
internal sealed class PlanTabItem : ObservableObject
{
    private string _label = "";
    private bool _isSelected;
    private bool _canClose;
    private bool _isEditing;
    private string _editText = "";

    public PlanTabItem(PlanTabsViewModel owner, string id)
    {
        Id = id;
        SelectCommand = new RelayCommand(() => owner.Select(id));
        CloseCommand = new RelayCommand(() => owner.Close(id));
        BeginRenameCommand = new RelayCommand(() => owner.BeginRename(this));
        CommitRenameCommand = new RelayCommand(() => owner.CommitRename(this));
        CancelRenameCommand = new RelayCommand(() => IsEditing = false);
    }

    /// <summary>タブの ID．</summary>
    public string Id { get; }

    /// <summary>出す名前．名前が空のタブは「計画 N」．</summary>
    public string Label
    {
        get => _label;
        internal set => Set(ref _label, value);
    }

    /// <summary>選んでいるタブか．</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => Set(ref _isSelected, value);
    }

    /// <summary>消せるか（タブが 2 つ以上）．</summary>
    public bool CanClose
    {
        get => _canClose;
        internal set => Set(ref _canClose, value);
    }

    /// <summary>名前を打ち直している途中か．</summary>
    public bool IsEditing
    {
        get => _isEditing;
        internal set => Set(ref _isEditing, value);
    }

    /// <summary>打ち直している名前．</summary>
    public string EditText
    {
        get => _editText;
        set => Set(ref _editText, value);
    }

    /// <summary>名前を打ち直し始めたときに <see cref="EditText"/> へ入れた文字．打ち替えたかを見るのに使う．</summary>
    internal string StartText { get; set; } = "";

    /// <summary>このタブを選ぶ．</summary>
    public ICommand SelectCommand { get; }

    /// <summary>このタブを消す．</summary>
    public ICommand CloseCommand { get; }

    /// <summary>名前を打ち直し始める．</summary>
    public ICommand BeginRenameCommand { get; }

    /// <summary>打ち直した名前を確定する．打ち直していなければ何もしない．</summary>
    public ICommand CommitRenameCommand { get; }

    /// <summary>打ち直しをやめる．</summary>
    public ICommand CancelRenameCommand { get; }
}

/// <summary>タブの帯の裏側（足す・消す・名前を変える・切り替える）．UI のスレッドからだけ使う．</summary>
internal sealed class PlanTabsViewModel : ObservableObject
{
    private readonly PlannerState _state;

    public PlanTabsViewModel(PlannerState state)
    {
        _state = state;
        AddCommand = new RelayCommand(Add);
        NextCommand = new RelayCommand(() => Step(1));
        PreviousCommand = new RelayCommand(() => Step(-1));
        state.TabsChanged += Sync;
        state.Refreshed += OnRefreshed;
        Sync();
    }

    /// <summary>
    /// 利用者の操作（選ぶ・足す・消す・隣へ）で状態を変える直前に 1 回上がる．打ちかけを，前のタブへ確定するため．
    /// 受けた側が計画を変えてもよい．
    /// </summary>
    public event Action? Switching;

    /// <summary>左からのタブ．同じ ID の項目は，作り直さない．</summary>
    public ObservableCollection<PlanTabItem> Tabs { get; } = [];

    /// <summary>右の端に，空の計画のタブを足して選ぶ．</summary>
    public ICommand AddCommand { get; }

    /// <summary>右隣のタブを選ぶ．右の端からは左の端へ．</summary>
    public ICommand NextCommand { get; }

    /// <summary>左隣のタブを選ぶ．左の端からは右の端へ．</summary>
    public ICommand PreviousCommand { get; }

    /// <summary>そのタブに出す名前．名前が空なら「計画 N」（N は左からの順番）．</summary>
    internal static string DisplayName(PlanBook book, int index, Loc loc)
    {
        var name = book.Tabs[index].Name;
        return name.Length > 0 ? name : loc.Format("tab.defaultName", index + 1);
    }

    // いま出している名前の全部
    private static HashSet<string> DisplayNames(PlanBook book, Loc loc) => Enumerable.Range(0, book.Tabs.Count)
        .Select(index => DisplayName(book, index, loc))
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>足すタブに付ける名前．いま出しているどの名前とも重ならない，最小の番号の「計画 N」．</summary>
    internal static string NewTabName(PlanBook book, Loc loc)
    {
        var used = DisplayNames(book, loc);
        var number = 1;
        while (used.Contains(loc.Format("tab.defaultName", number)))
        {
            number++;
        }

        return loc.Format("tab.defaultName", number);
    }

    /// <summary>
    /// ゲームからの取り込みの計画を，右の端の新しいタブにして選ぶ（元に戻す 1 回ぶん）．
    /// 利用者の操作で足すときと同じように，打ちかけは前のタブへ確定する．
    /// </summary>
    /// <param name="name">タブの名前．出している名前と重なるときは，後ろに「(2)」から順に番号を付ける．</param>
    /// <param name="plan">タブの中身の計画．</param>
    public void AddImported(string name, Plan plan)
    {
        Switching?.Invoke();
        var used = DisplayNames(_state.Book, _state.Loc);
        var unused = name;
        for (var number = 2; used.Contains(unused); number++)
        {
            unused = $"{name} ({number})";
        }

        _state.AddTab(unused, plan);
    }

    /// <summary>
    /// 打ち直している名前があれば，確定せずにやめる．新規・開くで計画を入れ替える前と，選んでいるタブが替わったときに呼ぶ．
    /// </summary>
    public void CancelRename()
    {
        foreach (var item in Tabs)
        {
            item.IsEditing = false;
        }
    }

    // ----- 項目の操作 -----
    // Switching を受けた側が計画やタブを変えることがあるので，状態は，上げたあとで読み直す

    internal void Select(string tabId)
    {
        if (tabId == _state.ActiveTabId || _state.Book.FindTab(tabId) is null)
        {
            return;
        }

        Switching?.Invoke();
        _state.SelectTab(tabId);
    }

    internal void Close(string tabId)
    {
        if (_state.Book.Tabs.Count < 2 || _state.Book.FindTab(tabId) is null)
        {
            return;
        }

        Switching?.Invoke();
        _state.RemoveTab(tabId);
    }

    internal void BeginRename(PlanTabItem item)
    {
        foreach (var other in Tabs.Where(other => other != item))
        {
            other.IsEditing = false;
        }

        item.StartText = item.Label;
        item.EditText = item.Label;
        item.IsEditing = true;
    }

    internal void CommitRename(PlanTabItem item)
    {
        // 取り消したあとも，欄からフォーカスが外れると確定が呼ばれる
        if (!item.IsEditing)
        {
            return;
        }

        item.IsEditing = false;
        var name = item.EditText.Trim();

        // 打ち替えていないのに書くと，名前の無いタブに「計画 N」が付いて，保存の版が上がる
        if (item.EditText == item.StartText || name.Length == 0 || name == item.Label)
        {
            return;
        }

        _state.RenameTab(item.Id, name);
    }

    private void Add()
    {
        Switching?.Invoke();
        _state.AddTab(NewTabName(_state.Book, _state.Loc));
    }

    private void Step(int offset)
    {
        if (_state.Book.Tabs.Count < 2)
        {
            return;
        }

        Switching?.Invoke();
        var tabs = _state.Book.Tabs;
        var index = (_state.Book.IndexOf(_state.ActiveTabId) + offset + tabs.Count) % tabs.Count;
        _state.SelectTab(tabs[index].Id);
    }

    // ----- 並びを合わせる -----

    private void OnRefreshed(RefreshReason reason)
    {
        // 元に戻す・やり直しでタブが替わったら，打ちかけの名前は捨てる（残すと，あとの確定が前のタブに書き，やり直しも消える）．
        // 押して切り替える・足す・消すときは，画面の側が Switching で先に確定しているので，ここでは何も残っていない
        if (reason.HasFlag(RefreshReason.Tab))
        {
            CancelRename();
        }

        // 名前の無いタブの表示は，言語で替わる
        if (reason.HasFlag(RefreshReason.Language))
        {
            Sync();
        }
    }

    private void Sync()
    {
        var book = _state.Book;
        var previous = Tabs.ToDictionary(item => item.Id);
        var items = new List<PlanTabItem>(book.Tabs.Count);
        for (var index = 0; index < book.Tabs.Count; index++)
        {
            var id = book.Tabs[index].Id;
            var item = previous.Remove(id, out var old) ? old : new PlanTabItem(this, id);
            item.Label = DisplayName(book, index, _state.Loc);
            item.IsSelected = id == _state.ActiveTabId;
            item.CanClose = book.Tabs.Count > 1;
            items.Add(item);
        }

        // 消えたタブの編集はやめる（このあと欄が外れて確定が呼ばれても，何もしない）
        foreach (var gone in previous.Values)
        {
            gone.IsEditing = false;
        }

        CollectionSync.Reconcile(Tabs, items);
    }
}
