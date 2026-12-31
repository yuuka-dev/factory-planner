using System.Collections.Immutable;
using System.Windows;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Farming;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Panels;

/// <summary>ラインの目標の出どころ．</summary>
/// <param name="Targets">目標（月あたりの量）．</param>
/// <param name="Supplies">外から入ってくる製品（集落の下水・ごみなど）．</param>
internal sealed record ChainGoals(ImmutableList<ChainTarget> Targets, ImmutableArray<ChainFlow> Supplies);

/// <summary>工程を選ぶ欄の項目．</summary>
/// <param name="Key">工程．先頭の項目（外から入れる・そのまま余らせる・既定）は null．</param>
/// <param name="Label">出す文字．</param>
/// <param name="Detail">全部の入出力と量（ツールチップ用）．無ければ null．</param>
/// <param name="IconPath">建物・農場の絵のファイルの場所．無ければ null．</param>
internal sealed record ChainOption(ProcessKey? Key, string Label, string? Detail, string? IconPath = null)
{
    /// <summary>絵の場所を取るか．先頭の項目は取らない．</summary>
    public bool HasIcon => Key is not null;
}

/// <summary>工程を選ぶ欄．</summary>
internal sealed class ChainChoice
{
    private readonly ChainOption _selected;
    private readonly Action<ProcessKey?> _choose;

    public ChainChoice(ImmutableArray<ChainOption> options, ChainOption selected, Action<ProcessKey?> choose)
    {
        Options = options;
        _selected = selected;
        _choose = choose;
    }

    /// <summary>項目．先頭は「選ばない」．</summary>
    public ImmutableArray<ChainOption> Options { get; }

    /// <summary>いまの工程．変えると，計画の選択を変える（行は作り直される）．</summary>
    public ChainOption Selected
    {
        get => _selected;
        set
        {
            // 行を作り直す間に，画面の ComboBox が null を書いてくる
            if (value is not null && value != _selected)
            {
                _choose(value.Key);
            }
        }
    }
}

/// <summary>製品と量の 1 つ（副産物など）．</summary>
/// <param name="HasIcon">絵の場所を取るか．電力だけ false．</param>
internal sealed record ChainAmountRow(string ProductId, string Name, string? IconPath, bool HasIcon, string Amount);

/// <summary>工程の行の，割り当てた製品の 1 つ．</summary>
/// <param name="Amount">この工程の，その製品の差し引きの量．</param>
/// <param name="IsProcessing">使う側（処理）の割り当てか．</param>
/// <param name="Choice">工程の選び直し．</param>
internal sealed record ChainAssignmentRow(string ProductId, string Name, string? IconPath, bool HasIcon, string Amount,
    bool IsProcessing, ChainChoice Choice);

/// <summary>工程の行の，入力の 1 つ．</summary>
/// <param name="CanMake">「作る」のボタンを出すか（作る工程があるか）．</param>
/// <param name="IsChosen">もう工程が決まっているか（ボタンは押せない）．</param>
internal sealed record ChainInputRow(string ProductId, string Name, string? IconPath, string Amount, bool CanMake,
    bool IsChosen, ICommand MakeCommand);

/// <summary>工程の行．</summary>
internal sealed class ChainStepRow
{
    /// <summary>深さに応じた字下げ．</summary>
    public required Thickness Indent { get; init; }

    /// <summary>割り当てた製品（ふつうは 1 つ）．</summary>
    public required ImmutableArray<ChainAssignmentRow> Assignments { get; init; }

    /// <summary>「1.72 台 → 2 台」の形の文字．</summary>
    public required string Machines { get; init; }

    /// <summary>労働者の文字．0 台の工程は ""．</summary>
    public required string Workers { get; init; }

    /// <summary>使う電力の文字．使わなければ ""．</summary>
    public required string Power { get; init; }

    /// <summary>発電の文字．発電しなければ ""．</summary>
    public required string Generated { get; init; }

    /// <summary>0 台（副産物で足りている）か．薄く出す．</summary>
    public required bool IsIdle { get; init; }

    /// <summary>入力（電力を除く）．</summary>
    public required ImmutableArray<ChainInputRow> Inputs { get; init; }

    /// <summary>副産物（割り当て以外の出力．電力を除く）．</summary>
    public required ImmutableArray<ChainAmountRow> Byproducts { get; init; }

    /// <summary>入力の欄を出すか．</summary>
    public bool HasInputs => !Inputs.IsEmpty;

    /// <summary>副産物の欄を出すか．</summary>
    public bool HasByproducts => !Byproducts.IsEmpty;
}

/// <summary>外から要る物と，余る物の 1 行．</summary>
/// <param name="CanMake">「作る」のボタンを出すか．</param>
/// <param name="MakeCommand">「作る」．</param>
/// <param name="Choice">「処理」の選ぶ欄．出さない行は null．</param>
internal sealed record ChainFlowRow(string ProductId, string Name, string? IconPath, bool HasIcon, string Amount,
    bool CanMake, ICommand? MakeCommand, ChainChoice? Choice)
{
    /// <summary>「処理」の欄を出すか．</summary>
    public bool HasChoice => Choice is not null;
}

/// <summary>作付けの 1 行: 同じ作付けの面をまとめたもの．</summary>
/// <param name="Label">「面 1」の形．番号は，まとめた面の最初のもの．</param>
/// <param name="Crops">枠の順の作物の名前（「A → B」）．</param>
/// <param name="FieldCount">まとめた面の数．</param>
internal sealed record ChainFieldRow(string Label, string Crops, int FieldCount)
{
    /// <summary>「× 3」の形．1 面なら ""．</summary>
    public string Count => FieldCount > 1 ? $"× {FieldCount}" : "";
}

/// <summary>作付けの，作物ごとの行．</summary>
/// <param name="Name">作物の名前．</param>
/// <param name="Needed">必要な面数．</param>
/// <param name="Actual">実際の面数．</param>
/// <param name="Demand">需要（月あたり）．</param>
/// <param name="Output">できる量（月あたり）．</param>
/// <param name="IsShort">できる量が需要に足りないか．</param>
internal sealed record ChainRotationCropRow(string Name, string Needed, string Actual, string Demand, string Output, bool IsShort);

/// <summary>農場と肥料の 1 組の作付け．</summary>
/// <param name="Title">農場の名前と肥料．</param>
/// <param name="Fields">面ごとの作付け．</param>
/// <param name="Crops">作物ごとの行．</param>
/// <param name="Fertilizer">肥料の量の文字．肥料を使わなければ ""．</param>
/// <param name="Water">水の量の文字．</param>
/// <param name="IsShort">足りない作物があるか．</param>
internal sealed record ChainRotationGroup(string Title, ImmutableArray<ChainFieldRow> Fields,
    ImmutableArray<ChainRotationCropRow> Crops, string Fertilizer, string Water, bool IsShort);

/// <summary>気づきの 1 行．</summary>
/// <param name="Text">文．</param>
/// <param name="RemoveCommand">その選択を外す．外せる気づきでなければ null．</param>
internal sealed record ChainIssueRow(string Text, ICommand? RemoveCommand)
{
    /// <summary>「外す」のボタンを出すか．</summary>
    public bool CanRemove => RemoveCommand is not null;
}

/// <summary>
/// ラインの結果の部品の裏側（工程の行・外から要る物・余る物・合計・気づき）．目標と供給は外から受け取るので，
/// 「ライン」のページと，ほかの目標の出どころ（集落の需要など）で使える．工程の選択は，計画の <c>Chain.Choices</c> を読み書きする．
/// 計算が重くなりうるので，データ・「解放済みだけ」・目標・供給・選択が同じ間は解き直さない．
/// 見えていないページでは（<see cref="IsActive"/> が偽），変わった印だけを付けて，出すときに解く．
/// </summary>
internal sealed class ChainResultViewModel : ObservableObject
{
    // 字下げは 1 段あたりこの幅．深い鎖で行がつぶれないように，段数は上限まで
    private const double IndentWidth = 16;
    private const int MaxIndentDepth = 10;

    private readonly PlannerState _state;
    private readonly Func<ChainGoals> _goals;
    private readonly string _emptyTextKey;
    private readonly bool _showsMissingRecipes;

    private bool _isActive = true;

    // 見えていない間に起きた変化
    private RefreshReason _pending;
    private readonly RelayCommand _makeAll;
    private readonly RelayCommand _externalAll;
    private readonly RelayCommand _append;

    private ProcessCatalog? _catalog;
    private (Dataset Dataset, bool UnlockedOnly) _catalogKey;

    // いまの結果を解いたときの入力
    private (ProcessCatalog Catalog, ChainInput Input, ImmutableArray<ChainFlow> Supplies)? _solved;

    // 前に知らせた，ボタンを押せるかどうか
    private (bool MakeAll, bool ExternalAll, bool Append) _enabled;

    /// <param name="state">計画とデータ．</param>
    /// <param name="goals">いまの目標と供給を返す．計画かデータから作ること（<c>Refreshed</c> のたびに読み直す）．</param>
    /// <param name="emptyTextKey">目標も供給も無いときの案内の文言のキー．</param>
    /// <param name="showsMissingRecipes">
    /// 作るレシピの無い目標を気づきに出すか．目標を利用者が足していないとき（集落の消費）は，「外から要る物」に出れば足りる．
    /// </param>
    public ChainResultViewModel(PlannerState state, Func<ChainGoals> goals, string emptyTextKey = "chain.empty",
        bool showsMissingRecipes = true)
    {
        _state = state;
        _showsMissingRecipes = showsMissingRecipes;
        _goals = goals;
        _emptyTextKey = emptyTextKey;
        _makeAll = new RelayCommand(MakeAll, () => _enabled.MakeAll);
        _externalAll = new RelayCommand(ExternalAll, () => _enabled.ExternalAll);
        _append = new RelayCommand(Append, () => _enabled.Append);
        Refresh(RefreshReason.Dataset);
        state.Refreshed += OnRefreshed;
    }

    /// <summary>この部品のあるページを出しているか．最初は true．</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            if (value && _pending != RefreshReason.None)
            {
                var reason = _pending;
                _pending = RefreshReason.None;
                Refresh(reason);
            }
        }
    }

    /// <summary>「計画に入れる」で箱を足したあと．足した箱の ID を渡す．</summary>
    public event Action<IReadOnlyList<string>>? Appended;

    /// <summary>いまの工程の一覧（データと「解放済みだけ」が同じ間は，同じもの）．</summary>
    public ProcessCatalog Catalog
    {
        get
        {
            var key = (_state.Dataset, _state.UnlockedOnly);
            if (_catalog is null || _catalogKey != key)
            {
                _catalog = ProcessCatalog.FromDataset(_state.Dataset, _state.UnlockedOnly);
                _catalogKey = key;
            }

            return _catalog;
        }
    }

    /// <summary>解いた結果．</summary>
    public ChainResult Result { get; private set; } = ChainResult.Empty;

    /// <summary>目標も供給も無いか（データが無いときも）．</summary>
    public bool IsEmpty { get; private set; } = true;

    /// <summary>目標も供給も無いときの案内の文．</summary>
    public string EmptyText => _state.Loc[_emptyTextKey];

    /// <summary>気づきの行．</summary>
    public ImmutableArray<ChainIssueRow> Issues { get; private set; } = [];

    /// <summary>工程の行（深さ → たどった順）．</summary>
    public ImmutableArray<ChainStepRow> Steps { get; private set; } = [];

    /// <summary>外から要る物．</summary>
    public ImmutableArray<ChainFlowRow> External { get; private set; } = [];

    /// <summary>余る物．</summary>
    public ImmutableArray<ChainFlowRow> Surplus { get; private set; } = [];

    /// <summary>外から要る物があるか．</summary>
    public bool HasExternal => !External.IsEmpty;

    /// <summary>余る物があるか．</summary>
    public bool HasSurplus => !Surplus.IsEmpty;

    /// <summary>合計を出すか（工程があるか）．</summary>
    public bool HasTotals => !Steps.IsEmpty;

    /// <summary>建てる数の合計．</summary>
    public string Built => Result.Totals.Built.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>労働者の合計．</summary>
    public string Workers => _state.Loc.Format("right.workers.value", Result.Totals.Workers);

    /// <summary>使う電力の合計．</summary>
    public string PowerConsumed => Kilowatts(Result.Totals.ElectricityConsumedKw);

    /// <summary>発電の合計．</summary>
    public string PowerGenerated => Kilowatts(Result.Totals.ElectricityGeneratedKw);

    /// <summary>建設コストの行（資材ごとの合計）．</summary>
    public ImmutableArray<BuildCostView> BuildCostRows { get; private set; } = [];

    /// <summary>コストが不明な建物があるか．</summary>
    public bool HasUnknownCost => Result.Totals.BuildCost.UnknownMachines > 0;

    /// <summary>建設コストの欄を出すか．</summary>
    public bool HasBuildCost => !BuildCostRows.IsEmpty || HasUnknownCost;

    /// <summary>コストが不明な台数の注記．不明な建物が無ければ空．</summary>
    public string UnknownCostNote => HasUnknownCost
        ? _state.Loc.Format("right.buildcost.unknown", Result.Totals.BuildCost.UnknownMachines)
        : "";

    /// <summary>農場と肥料の組ごとの作付け．</summary>
    public ImmutableArray<FarmRotationGroup> Rotations { get; private set; } = [];

    /// <summary>作付けの欄の行（いまの言語）．</summary>
    public ImmutableArray<ChainRotationGroup> RotationRows { get; private set; } = [];

    /// <summary>作付けの欄を出すか（作物の工程があるか）．</summary>
    public bool HasRotations => !RotationRows.IsEmpty;

    /// <summary>全部作る: 外から要る物が無くなるまで，既定の工程を選ぶ．</summary>
    public ICommand MakeAllCommand => _makeAll;

    /// <summary>全部外から: 選択を全部消す．</summary>
    public ICommand ExternalAllCommand => _externalAll;

    /// <summary>計画に入れる: 工程を箱と線にして足す．</summary>
    public ICommand AppendCommand => _append;

    private ChainInput Saved => _state.Plan.Chain;

    // ----- 解く -----

    private void OnRefreshed(RefreshReason reason)
    {
        if (IsActive)
        {
            Refresh(reason);
        }
        else
        {
            _pending |= reason;
        }
    }

    private void Refresh(RefreshReason reason)
    {
        // タブが替わったら，入力が同じでも，前のタブの結果は使い回さない
        if (reason.HasFlag(RefreshReason.Tab))
        {
            _solved = null;
        }

        var goals = _state.HasDataset ? _goals() : new ChainGoals([], []);
        var input = new ChainInput(goals.Targets, Saved.Choices);
        var isSame = _solved is { } last && last.Catalog == Catalog && last.Input.Equals(input)
            && last.Supplies.SequenceEqual(goals.Supplies);
        if (!isSame)
        {
            var hasGoals = !goals.Targets.IsEmpty || !goals.Supplies.IsEmpty;
            IsEmpty = !hasGoals;
            Result = hasGoals ? ChainSolver.Solve(Catalog, input, goals.Supplies) : ChainResult.Empty;

            // 作付けは結果から決める（計画には保存しない）．解き直したときだけ決め直す
            Rotations = hasGoals ? FarmRotations.FromChain(_state.Dataset, Result) : [];
            _solved = (Catalog, input, goals.Supplies);
        }
        else if (reason == RefreshReason.Plan)
        {
            // ラインに関係の無い編集（箱の移動など）では，行を作り直さない
            UpdateCommands();
            return;
        }

        Show(input);
    }

    private void Show(ChainInput input)
    {
        var targets = input.Targets.Where(target => target.PerMonth.Sign > 0).Select(target => target.ProductId)
            .ToHashSet(StringComparer.Ordinal);

        Issues = [.. Result.Issues
            .Where(issue => _showsMissingRecipes || issue.Kind != ChainIssueKind.NoProducer)
            .Select(MakeIssue)];
        Steps = [.. Result.Steps.Select(step => MakeStep(step, targets))];
        External = [.. Result.External.Select(MakeExternal)];
        var assigned = Result.Steps.SelectMany(step => step.AssignedProductIds).ToHashSet(StringComparer.Ordinal);
        Surplus = [.. Result.Surplus.Select(flow => MakeSurplus(flow, targets.Contains(flow.ProductId) || assigned.Contains(flow.ProductId)))];
        BuildCostRows = DisplayText.BuildCostItems(
            Result.Totals.BuildCost.Rows.Select(row => (row.ProductId, row.Quantity)), _state);
        RotationRows = [.. Rotations.Select(MakeRotation)];

        foreach (var name in (string[])
                 [
                     nameof(IsEmpty), nameof(EmptyText), nameof(Issues), nameof(Steps), nameof(External), nameof(Surplus), nameof(HasExternal),
                     nameof(HasSurplus), nameof(HasTotals), nameof(Built), nameof(Workers), nameof(PowerConsumed),
                     nameof(PowerGenerated), nameof(BuildCostRows), nameof(HasUnknownCost), nameof(HasBuildCost),
                     nameof(UnknownCostNote), nameof(RotationRows), nameof(HasRotations),
                 ])
        {
            Raise(name);
        }

        UpdateCommands();
    }

    // 押せるかどうかが変わったときだけ知らせる
    private void UpdateCommands()
    {
        var enabled = (
            MakeAll: Result.IsSolved && Result.External.Any(flow => !Catalog.Producers(flow.ProductId).IsEmpty),
            ExternalAll: _state.HasDataset && !Saved.Choices.IsEmpty,
            Append: Result.IsSolved && Result.Steps.Any(step => step.Built >= 1));
        var previous = _enabled;
        _enabled = enabled;
        if (previous.MakeAll != enabled.MakeAll)
        {
            _makeAll.RaiseCanExecuteChanged();
        }

        if (previous.ExternalAll != enabled.ExternalAll)
        {
            _externalAll.RaiseCanExecuteChanged();
        }

        if (previous.Append != enabled.Append)
        {
            _append.RaiseCanExecuteChanged();
        }
    }

    // ----- 編集 -----

    private void Choose(string productId, ProcessKey? process) => SetChoices(process is null
        ? Saved.Choices.Remove(productId)
        : Saved.Choices.SetItem(productId, process));

    private void SetChoices(ImmutableSortedDictionary<string, ProcessKey> choices) =>
        _state.Apply(PlanEdits.SetChain(_state.Plan, Saved with { Choices = choices }));

    private void Make(string productId)
    {
        if (Catalog.Producers(productId) is [var first, ..])
        {
            Choose(productId, first.Key);
        }
    }

    private void MakeAll()
    {
        var goals = _goals();
        var made = ChainAuto.MakeAll(Catalog, new ChainInput(goals.Targets, Saved.Choices), goals.Supplies);
        SetChoices(made.Choices);
    }

    private void ExternalAll() => SetChoices(ChainInput.Empty.Choices);

    private void Append()
    {
        var before = _state.Plan;

        // 手入力の箱（農場と畜産）の題は，工程ごとの名前（農場・作物 など）にする
        var next = ChainToPlan.Append(before, Result, key => ProcessText.Describe(key, _state).Name);
        if (ReferenceEquals(next, before))
        {
            return;
        }

        var existing = before.Nodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        _state.Apply(next);
        Appended?.Invoke([.. next.Nodes.Select(node => node.Id).Where(id => !existing.Contains(id))]);
    }

    // ----- 行 -----

    private ChainStepRow MakeStep(ChainStep step, HashSet<string> targets)
    {
        var isIdle = step.Machines.IsZero;
        var assigned = step.AssignedProductIds;
        return new ChainStepRow
        {
            Indent = new Thickness(Math.Min(step.Depth, MaxIndentDepth) * IndentWidth, 0, 0, 0),
            Assignments = [.. assigned.Select(id => MakeAssignment(step, id, targets.Contains(id)))],
            Machines = _state.Loc.Format(MachinesKey(step.Process), DisplayText.Machines(step.Machines), step.Built),
            Workers = isIdle ? "" : _state.Loc.Format("chain.step.workers", WorkersOf(step)),
            Power = PowerText("chain.step.power", step.Inputs),
            Generated = PowerText("chain.step.generated", step.Outputs),
            IsIdle = isIdle,
            Inputs = isIdle
                ? []
                : [.. step.Inputs.Where(flow => flow.ProductId != ChainProducts.Electricity).Select(flow => MakeInput(flow, targets))],
            Byproducts = isIdle
                ? []
                : [.. step.Outputs
                    .Where(flow => flow.ProductId != ChainProducts.Electricity && !assigned.Contains(flow.ProductId))
                    .Select(MakeAmount)],
        };
    }

    // 数え方: 機械は「台」，作物は「面」，畜産は「棟」
    private static string MachinesKey(ChainProcess process) =>
        process.IsMachineRecipe ? "chain.machines"
        : process.Key.RecipeId == FarmProcesses.AnimalsRecipeId ? "chain.barns"
        : "chain.fields";

    private string WorkersOf(ChainStep step) => step.Process.Workers is { } perMachine
        ? ((System.Numerics.BigInteger)perMachine * step.Built).ToString(System.Globalization.CultureInfo.InvariantCulture)
        : DisplayText.Unknown;

    private string PowerText(string key, ImmutableArray<ChainFlow> flows)
    {
        var power = Sum(flows, ChainProducts.Electricity);
        return power.Sign > 0 ? _state.Loc.Format(key, Kilowatts(power)) : "";
    }

    private ChainAssignmentRow MakeAssignment(ChainStep step, string productId, bool isTarget)
    {
        // 台数が 0 でも向きが分かるように，1 台あたりの量で見る
        var process = step.Process;
        var isProcessing = process.NetOf(productId).Sign < 0;
        var net = Sum(step.Outputs, productId) - Sum(step.Inputs, productId);
        var first = isTarget ? "chain.choice.default" : isProcessing ? "chain.choice.surplus" : "chain.choice.external";
        var candidates = isProcessing ? Catalog.Consumers(productId) : Catalog.Producers(productId);

        return new ChainAssignmentRow(productId, Name(productId), IconPath(productId), HasIcon(productId),
            AmountWithUnit(productId, net.Sign < 0 ? -net : net), isProcessing,
            MakeChoice(productId, first, candidates, process));
    }

    // 選ぶ欄: 先頭の「選ばない」と候補．いまの工程が候補に無ければ（「解放済みだけ」で外れたもの）足す
    private ChainChoice MakeChoice(string productId, string firstKey, ImmutableArray<ChainProcess> candidates,
        ChainProcess? current)
    {
        if (current is not null && candidates.All(candidate => candidate.Key != current.Key))
        {
            candidates = candidates.Add(current);
        }

        var options = candidates.Select(MakeOption).ToList();

        // 同じ名前になった項目は，量まで出して区別する
        var duplicated = options.GroupBy(option => option.Label).Where(group => group.Count() > 1)
            .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        options =
        [
            new ChainOption(null, _state.Loc[firstKey], null),
            .. options.Select(option => duplicated.Contains(option.Label) && option.Detail is { } detail
                ? option with { Label = $"{option.Label} ({detail})" }
                : option),
        ];

        var selected = current is null ? options[0] : options.First(option => option.Key == current.Key);
        return new ChainChoice([.. options], selected, process => Choose(productId, process));
    }

    // 機械は「建物の名前 · 入力の名前の列」，農場と畜産は工程の名前
    private ChainOption MakeOption(ChainProcess process)
    {
        var view = ProcessText.Describe(process.Key, _state);
        var label = view.Name;
        string detail;
        if (_state.Dataset.FindBuilding(process.Key.BuildingId)?.FindRecipe(process.Key.RecipeId) is { } recipe)
        {
            var inputs = string.Join(", ", process.Inputs
                .Where(rate => rate.ProductId != ChainProducts.Electricity)
                .Select(rate => _state.ProductName(rate.ProductId)));
            label += inputs.Length == 0 ? "" : " · " + inputs;
            detail = DisplayText.RecipeDetail(recipe, _state);
        }
        else
        {
            detail = ProcessText.Detail(process, _state);
        }

        if (process.IsUnlocked == false)
        {
            label = _state.Loc.Format("chain.locked.choice", label);
        }

        return new ChainOption(process.Key, label, detail, view.IconPath);
    }

    private ChainInputRow MakeInput(ChainFlow flow, HashSet<string> targets)
    {
        var id = flow.ProductId;
        var isChosen = targets.Contains(id) || IsUsableChoice(id);
        return new ChainInputRow(id, Name(id), IconPath(id), DisplayText.Amount(flow.PerMonth),
            CanMake: !Catalog.Producers(id).IsEmpty, isChosen, new RelayCommand(() => Make(id), () => !isChosen));
    }

    // 選択があって，その工程がいまも使えるか（使えない選択は，「作る」で入れ替えられる）．使える条件は Core と同じ
    private bool IsUsableChoice(string productId) =>
        Saved.Choices.TryGetValue(productId, out var key)
        && Catalog.Find(key) is { } process
        && !process.NetOf(productId).IsZero;

    private ChainAmountRow MakeAmount(ChainFlow flow) => new(flow.ProductId, Name(flow.ProductId),
        IconPath(flow.ProductId), HasIcon(flow.ProductId), DisplayText.Amount(flow.PerMonth));

    private ChainFlowRow MakeExternal(ChainFlow flow)
    {
        var id = flow.ProductId;
        var canMake = !Catalog.Producers(id).IsEmpty;
        return new ChainFlowRow(id, Name(id), IconPath(id), HasIcon(id), AmountWithUnit(id, flow.PerMonth),
            canMake, canMake ? new RelayCommand(() => Make(id)) : null, Choice: null);
    }

    private ChainFlowRow MakeSurplus(ChainFlow flow, bool isMade)
    {
        var id = flow.ProductId;

        // 作っている製品は，処理を選ぶと作る工程が外れるので出さない．電力の余りは，使う工程が全部の機械になるので出さない
        var consumers = isMade || id == ChainProducts.Electricity ? [] : Catalog.Consumers(id);
        return new ChainFlowRow(id, Name(id), IconPath(id), HasIcon(id), AmountWithUnit(id, flow.PerMonth),
            CanMake: false, MakeCommand: null,
            consumers.IsEmpty ? null : MakeChoice(id, "chain.choice.surplus", consumers, current: null));
    }

    private ChainIssueRow MakeIssue(ChainIssue issue)
    {
        var name = issue.ProductId is { } id ? Name(id) : "";
        switch (issue.Kind)
        {
            case ChainIssueKind.NoProducer:
                return new ChainIssueRow(_state.Loc.Format("chain.issue.noProducer", name), null);
            case ChainIssueKind.UnknownChoice:
                var process = "";
                if (issue.Process is { } key)
                {
                    var view = ProcessText.Describe(key, _state);
                    process = view.IsMachineRecipe ? $"{view.Name} · {key.RecipeId}" : view.Name;
                }

                return new ChainIssueRow(_state.Loc.Format("chain.issue.unknownChoice", name, process),
                    new RelayCommand(() => Choose(issue.ProductId!, null)));
            default:
                return new ChainIssueRow(_state.Loc["chain.issue.unsolvable"], null);
        }
    }

    // ----- 作付け -----

    private ChainRotationGroup MakeRotation(FarmRotationGroup group)
    {
        var farm = group.Farm.Names.Resolve(_state.Loc.DataLanguage, group.Farm.Id);
        var rotation = group.Rotation;
        var cropNames = _state.Dataset.Farming!.Crops.ToDictionary(
            crop => crop.Id, crop => crop.Names.Resolve(_state.Loc.DataLanguage, crop.Id), StringComparer.Ordinal);

        // 同じ作付けの面は続けて並んでいるので，まとめて 1 行にする
        var fields = new List<ChainFieldRow>();
        for (var first = 0; first < rotation.Fields.Length;)
        {
            var crops = rotation.Fields[first].CropIds;
            var next = first + 1;
            while (next < rotation.Fields.Length && rotation.Fields[next].CropIds.SequenceEqual(crops))
            {
                next++;
            }

            fields.Add(new ChainFieldRow(_state.Loc.Format("chain.rotation.field", first + 1),
                string.Join(" → ", crops.Select(id => cropNames[id])), next - first));
            first = next;
        }

        return new ChainRotationGroup(
            group.Fertilizer is { } fertilizer
                ? _state.Loc.Format("chain.rotation.group", farm, _state.ProductName(fertilizer.ProductId))
                : _state.Loc.Format("chain.rotation.group.none", farm),
            [.. fields],
            [.. rotation.Crops.Select(row => new ChainRotationCropRow(cropNames[row.CropId],
                DisplayText.Machines(row.FieldsNeeded), DisplayText.Machines(row.FieldsActual),
                DisplayText.Amount(row.Demand), DisplayText.Amount(row.Output), IsShort: !row.IsSatisfied))],
            group.Fertilizer is null
                ? ""
                : _state.Loc.Format("chain.rotation.fertilizer", DisplayText.Amount(rotation.FertilizerPerMonth)),
            _state.Loc.Format("chain.rotation.water", DisplayText.Amount(rotation.WaterPerMonth)),
            IsShort: !rotation.IsSatisfied);
    }

    // ----- 製品 -----

    /// <summary>製品の名前．電力は文言，データに無いものは「不明: ID」．</summary>
    public string Name(string productId) =>
        productId == ChainProducts.Electricity ? _state.Loc["chain.power"]
        : _state.Dataset.FindProduct(productId) is null ? _state.Loc.Format("chain.unknown", productId)
        : _state.ProductName(productId);

    /// <summary>製品の絵．電力は無し．</summary>
    public string? IconPath(string productId) =>
        productId == ChainProducts.Electricity ? null : _state.ProductIconPath(productId);

    /// <summary>絵の場所を取るか．</summary>
    public static bool HasIcon(string productId) => productId != ChainProducts.Electricity;

    private string AmountWithUnit(string productId, Rational amount) =>
        productId == ChainProducts.Electricity ? Kilowatts(amount) : DisplayText.Amount(amount);

    private string Kilowatts(Rational amount) => _state.Loc.Format("right.kw", DisplayText.Amount(amount));

    private static Rational Sum(ImmutableArray<ChainFlow> flows, string productId) =>
        flows.Where(flow => flow.ProductId == productId).Sum(flow => flow.PerMonth);
}

/// <summary>有理数の合計．</summary>
internal static class RationalSum
{
    public static Rational Sum<T>(this IEnumerable<T> items, Func<T, Rational> amount) =>
        items.Aggregate(Rational.Zero, (total, item) => total + amount(item));
}
