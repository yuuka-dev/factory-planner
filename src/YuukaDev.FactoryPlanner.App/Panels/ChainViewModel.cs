using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Panels;

/// <summary>目標に選べる製品．</summary>
/// <param name="HasIcon">絵の場所を取るか．電力だけ false．</param>
internal sealed record ChainProductOption(string ProductId, string Name, string? IconPath, bool HasIcon);

/// <summary>目標の 1 行．</summary>
internal sealed class ChainTargetRow : ObservableObject
{
    private readonly Action<ChainTargetRow> _commit;
    private string _name = "";
    private string? _iconPath;
    private string _unit = "";
    private string _amount = "";

    // 欄に書いた，計画の量．これが変わったときだけ欄を書き直す（打ちかけを消さない）
    private Rational? _planned;

    public ChainTargetRow(string productId, Action<ChainTargetRow> commit, Action<ChainTargetRow> remove)
    {
        ProductId = productId;
        _commit = commit;
        CommitCommand = new RelayCommand(Commit);
        RevertCommand = new RelayCommand(Revert);
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    /// <summary>製品の ID．</summary>
    public string ProductId { get; }

    /// <summary>目標の一覧の中の番号．</summary>
    internal int Index { get; private set; }

    /// <summary>絵の場所を取るか．電力だけ false．</summary>
    public bool HasIcon => ChainResultViewModel.HasIcon(ProductId);

    /// <summary>製品の名前．</summary>
    public string Name
    {
        get => _name;
        private set => Set(ref _name, value);
    }

    /// <summary>製品の絵のファイルの場所．無ければ null．</summary>
    public string? IconPath
    {
        get => _iconPath;
        private set => Set(ref _iconPath, value);
    }

    /// <summary>量の単位（「/月」か「kW」）．</summary>
    public string Unit
    {
        get => _unit;
        private set => Set(ref _unit, value);
    }

    /// <summary>量の欄の文字．確定するまで，計画は変えない．</summary>
    public string Amount
    {
        get => _amount;
        set => Set(ref _amount, value);
    }

    /// <summary>読んだ量．欄の文字が計画のままか，読めない値なら null．</summary>
    internal decimal? Typed { get; private set; }

    /// <summary>量の欄を確定する．読めない値は，元に戻す．</summary>
    public ICommand CommitCommand { get; }

    /// <summary>量の欄を，計画の値に戻す．</summary>
    public ICommand RevertCommand { get; }

    /// <summary>この目標を消す．</summary>
    public ICommand RemoveCommand { get; }

    /// <summary>計画の今の状態を映す．</summary>
    internal void Show(int index, string name, string? iconPath, string unit, Rational planned)
    {
        Index = index;
        Name = name;
        IconPath = iconPath;
        Unit = unit;
        if (planned != _planned)
        {
            _planned = planned;
            Revert();
        }
    }

    private void Revert() => Amount = _planned is { } planned ? Text(planned) : "";

    private void Commit()
    {
        // 文字を変えていなければ，何もしない（欄に出ない桁を丸めて，計画を変えない）
        Typed = _planned is { } planned && Amount != Text(planned)
            && AmountText.TryParseAmount(Amount, out var value) && value > 0
                ? value
                : null;
        if (Typed is not null)
        {
            _commit(this);
        }

        // 読めなかったときと，書き方だけが違うとき（全角など）も，欄を整える
        Revert();
    }

    private static string Text(Rational value) =>
        value.TryToExactDecimal(out var exact) ? AmountText.FormatAmount(exact) : DisplayText.Amount(value);
}

/// <summary>
/// 「ライン」のページの裏側: 目標の編集（計画の <c>Chain.Targets</c>）と，結果の部品（<see cref="Results"/>）．
/// </summary>
internal sealed class ChainViewModel : ObservableObject
{
    private readonly PlannerState _state;
    private readonly RelayCommand _add;
    private readonly Dictionary<(string ProductId, int Occurrence), ChainTargetRow> _rows = [];

    // 目標に選べる製品の全部．一覧を開くまで作らない
    private ImmutableArray<ChainProductOption>? _products;

    private string _searchText = "";
    private bool _isPickerOpen;
    private ChainProductOption? _picked;
    private bool _canAdd;

    public ChainViewModel(PlannerState state)
    {
        _state = state;
        Results = new ChainResultViewModel(state, () => new ChainGoals(state.Plan.Chain.Targets, []));
        _add = new RelayCommand(Add, () => _canAdd);
        PickCommand = new RelayCommand<ChainProductOption>(option =>
        {
            if (option is not null)
            {
                Pick(option);
            }
        });
        SubmitCommand = new RelayCommand(Submit);
        SyncTargets();
        state.Refreshed += OnRefreshed;
    }

    /// <summary>結果の部品．</summary>
    public ChainResultViewModel Results { get; }

    /// <summary>データを選んでいるか．選んでいなければ，案内だけを出す．</summary>
    public bool HasData => _state.HasDataset;

    /// <summary>目標の行．</summary>
    public ObservableCollection<ChainTargetRow> Targets { get; } = [];

    /// <summary>目標の製品を探す欄の文字．打つと，一覧を開いて絞る．</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value))
            {
                _picked = null;
                Raise(nameof(Picked));
                IsPickerOpen = value.Length > 0;
                ShowMatches();
            }
        }
    }

    /// <summary>製品の一覧を開いているか．</summary>
    public bool IsPickerOpen
    {
        get => _isPickerOpen;
        set
        {
            if (Set(ref _isPickerOpen, value))
            {
                ShowMatches();
            }
        }
    }

    /// <summary>絞った一覧．開いていなければ空．</summary>
    public ImmutableArray<ChainProductOption> Matches { get; private set; } = [];

    /// <summary>開いていて，当てはまる製品が無いか．</summary>
    public bool HasNoMatch => IsPickerOpen && Matches.IsEmpty;

    /// <summary>一覧で選んだ製品．無ければ null．</summary>
    public ChainProductOption? Picked => _picked;

    /// <summary>一覧から選ぶ．引数は <see cref="ChainProductOption"/>．</summary>
    public ICommand PickCommand { get; }

    /// <summary>選んだ製品（一覧が 1 件に絞れていれば，それ）を，目標に足す．</summary>
    public ICommand AddCommand => _add;

    /// <summary>探す欄で Enter: 選んでいなければ先頭を選び，選んでいれば足す．</summary>
    public ICommand SubmitCommand { get; }

    private ChainInput Saved => _state.Plan.Chain;

    private ImmutableArray<ChainProductOption> Products => _products ??= MakeProducts();

    private void OnRefreshed(RefreshReason reason)
    {
        // データ・言語・「解放済みだけ」が変わったら，選べる製品を作り直す
        if ((reason & (RefreshReason.Dataset | RefreshReason.Language | RefreshReason.Filter)) != 0)
        {
            _products = null;
            _picked = null;
            Set(ref _searchText, "", nameof(SearchText));
            Set(ref _isPickerOpen, false, nameof(IsPickerOpen));
            Raise(nameof(Picked));
            ShowMatches();
        }

        SyncTargets();
    }

    // ----- 目標 -----

    private void SyncTargets()
    {
        var rows = new List<ChainTargetRow>();
        if (_state.HasDataset)
        {
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var target in Saved.Targets)
            {
                var id = target.ProductId;
                var occurrence = seen.GetValueOrDefault(id);
                seen[id] = occurrence + 1;
                if (!_rows.TryGetValue((id, occurrence), out var row))
                {
                    row = new ChainTargetRow(id, Change, Remove);
                    _rows.Add((id, occurrence), row);
                }

                row.Show(rows.Count, Results.Name(id), Results.IconPath(id),
                    id == ChainProducts.Electricity ? "kW" : _state.Loc["chain.perMonth"], target.PerMonth);
                rows.Add(row);
            }
        }

        // 消えた行は忘れる（元に戻したときは，計画の値で作り直す）
        foreach (var key in _rows.Keys.ToList())
        {
            if (!rows.Contains(_rows[key]))
            {
                _rows.Remove(key);
            }
        }

        CollectionSync.Reconcile(Targets, rows);
        Raise(nameof(HasData));
        UpdateCanAdd();
    }

    // 一覧から消えた行の欄が，あとから確定することがある（別の計画を開いたあとなど）．そのときは何もしない
    private void Change(ChainTargetRow row)
    {
        if (row.Typed is { } amount && Targets.Contains(row))
        {
            SetTargets(Saved.Targets.SetItem(row.Index, new ChainTarget(row.ProductId, Rational.FromDecimal(amount))));
        }
    }

    private void Remove(ChainTargetRow row)
    {
        if (Targets.Contains(row))
        {
            SetTargets(Saved.Targets.RemoveAt(row.Index));
        }
    }

    private void SetTargets(ImmutableList<ChainTarget> targets) =>
        _state.Apply(PlanEdits.SetChain(_state.Plan, Saved with { Targets = targets }));

    // ----- 製品を選んで足す -----

    private void Pick(ChainProductOption option)
    {
        _picked = option;
        Set(ref _searchText, option.Name, nameof(SearchText));
        Raise(nameof(Picked));
        IsPickerOpen = false;
        UpdateCanAdd();
    }

    private void Submit()
    {
        if (Picked is not null)
        {
            if (AddCommand.CanExecute(null))
            {
                Add();
            }
        }
        else if (SearchText.Length > 0 && !Matches.IsEmpty)
        {
            Pick(Matches[0]);
        }
    }

    // 選んだもの．選んでいなくても，打った文字で 1 件に絞れていれば，それ
    private ChainProductOption? Candidate => Picked ?? (SearchText.Length > 0 && Matches is [var only] ? only : null);

    private void Add()
    {
        if (Candidate is not { } option)
        {
            return;
        }

        SearchText = "";
        IsPickerOpen = false;
        UpdateCanAdd();

        // 同じ製品の目標は，2 つにしない（量は行で変える）
        if (Saved.Targets.All(target => target.ProductId != option.ProductId))
        {
            SetTargets(Saved.Targets.Add(new ChainTarget(option.ProductId, OneMachine(option.ProductId))));
        }
    }

    // 足したときの量: 既定の工程の 1 台分（小数第 4 位まで．欄に入らない大きさと 0 は避ける）
    private Rational OneMachine(string productId)
    {
        if (Results.Catalog.Producers(productId) is not [var process, ..])
        {
            return 1;
        }

        var net = process.Outputs.Where(rate => rate.ProductId == productId).Sum(rate => rate.PerMachine)
            - process.Inputs.Where(rate => rate.ProductId == productId).Sum(rate => rate.PerMachine);
        var most = Rational.FromDecimal(AmountText.MaxAmount);
        var rounded = Rational.Min(net, most).ToDecimalRounded(4);
        return rounded > 0 ? Rational.FromDecimal(rounded) : 1;
    }

    private ImmutableArray<ChainProductOption> MakeProducts()
    {
        var names = StringComparer.Create(CultureInfo.GetCultureInfo(_state.Loc.DataLanguage), ignoreCase: true);
        return
        [
            .. _state.Dataset.Products.Select(product => product.Id).Append(ChainProducts.Electricity)
                .Distinct()
                .Where(id => !Results.Catalog.Producers(id).IsEmpty)
                .Select(id => new ChainProductOption(id, Results.Name(id), Results.IconPath(id), ChainResultViewModel.HasIcon(id)))
                .OrderBy(option => option.Name, names)
                .ThenBy(option => option.ProductId, StringComparer.Ordinal),
        ];
    }

    private void ShowMatches()
    {
        if (IsPickerOpen)
        {
            // 選んだ名前のままで開き直したときは，全部を出す
            var words = RecipeSearch.Words(Picked is null ? SearchText : "");
            Matches =
            [
                .. Products.Where(option => RecipeSearch.Matches($"{option.Name}\n{option.ProductId}", words)),
            ];
        }
        else
        {
            Matches = [];
        }

        Raise(nameof(Matches));
        Raise(nameof(HasNoMatch));
        UpdateCanAdd();
    }

    private void UpdateCanAdd()
    {
        var canAdd = _state.HasDataset && Candidate is not null;
        if (canAdd != _canAdd)
        {
            _canAdd = canAdd;
            _add.RaiseCanExecuteChanged();
        }
    }
}
