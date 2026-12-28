using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.App.Panels;

/// <summary>収支の欄の種類．並びは，欄を出す順．</summary>
internal enum BalanceGroupKind { Shortage, External, Surplus, Disposal }

/// <summary>収支の欄の 1 行．</summary>
internal sealed class BalanceRow
{
    /// <summary>出す文字を受け取って作る．</summary>
    public BalanceRow(string productId, string name, string? iconPath, string value, string note)
    {
        ProductId = productId;
        Name = name;
        IconPath = iconPath;
        Value = value;
        Note = note;
    }

    /// <summary>製品の ID．</summary>
    public string ProductId { get; }

    /// <summary>製品の名前．</summary>
    public string Name { get; }

    /// <summary>製品の絵のファイルの場所．無ければ null．</summary>
    public string? IconPath { get; }

    /// <summary>量の文字．不足は「−」，余りは「+」が付く．</summary>
    public string Value { get; }

    /// <summary>量の内訳の文字．無ければ空．</summary>
    public string Note { get; }
}

/// <summary>収支の欄の 1 つ．</summary>
internal sealed class BalanceGroup
{
    /// <summary>欄の種類・見出し・行を受け取って作る．</summary>
    public BalanceGroup(BalanceGroupKind kind, string title, ImmutableArray<BalanceRow> rows)
    {
        Kind = kind;
        Title = title;
        Rows = rows;
    }

    /// <summary>欄の種類．</summary>
    public BalanceGroupKind Kind { get; }

    /// <summary>見出し．</summary>
    public string Title { get; }

    /// <summary>行（量の大きい順）．</summary>
    public ImmutableArray<BalanceRow> Rows { get; }
}

/// <summary>右の収支の裏側．</summary>
internal sealed class BalanceViewModel : ObservableObject
{
    // 不足の量に付ける負の記号（U+2212．ハイフンではない）
    private const string MinusSign = "\u2212";

    private readonly PlannerState _state;

    /// <summary>いまの計画の収支を写して作る．</summary>
    public BalanceViewModel(PlannerState state)
    {
        _state = state;
        Groups = BuildGroups();
        BuildCostRows = MakeBuildCostRows();
        state.Refreshed += _ => Rebuild();
    }

    /// <summary>行のある欄だけ．順は 不足，外から要る，余る・できる，捨てる．行の順は Core が返す順のまま．</summary>
    public ImmutableArray<BalanceGroup> Groups { get; private set; }

    /// <summary>計画に箱が 1 つも無いか．</summary>
    public bool IsEmpty => _state.Plan.Nodes.IsEmpty;

    /// <summary>台数の合計．</summary>
    public string Machines => _state.Loc.Format("right.machines.value", _state.Result.Totals.Machines);

    /// <summary>労働者の合計．</summary>
    public string Workers => _state.Loc.Format("right.workers.value", _state.Result.Totals.Workers);

    /// <summary>消費する電力の合計．</summary>
    public string PowerConsumed => Kilowatts(_state.Result.Totals.ElectricityConsumedKw);

    /// <summary>発電する電力の合計．</summary>
    public string PowerGenerated => Kilowatts(_state.Result.Totals.ElectricityGeneratedKw);

    /// <summary>建設コストの行（資材ごとの合計）．並びは，個数の多い順 → 名前の順．</summary>
    public ImmutableArray<BuildCostView> BuildCostRows { get; private set; }

    /// <summary>建設コストの欄を出すか（行か，コストが不明な機械があるとき）．</summary>
    public bool HasBuildCost => !BuildCostRows.IsEmpty || HasUnknownCost;

    /// <summary>コストが不明な機械があるか．</summary>
    public bool HasUnknownCost => _state.Result.BuildCost.UnknownMachines > 0;

    /// <summary>コストが不明な台数の注記．不明な機械が無ければ空．</summary>
    public string UnknownCostNote => HasUnknownCost
        ? _state.Loc.Format("right.buildcost.unknown", _state.Result.BuildCost.UnknownMachines)
        : "";

    private ImmutableArray<BuildCostView> MakeBuildCostRows() => DisplayText.BuildCostItems(
        _state.Result.BuildCost.Rows.Select(row => (row.ProductId, row.Quantity)), _state);

    private string Kilowatts(Rational kilowatts) =>
        _state.Loc.Format("right.kw", DisplayText.Amount(kilowatts));

    // 計画・データ・言語のどれが変わっても，全部を作り直す．
    private void Rebuild()
    {
        Groups = BuildGroups();
        BuildCostRows = MakeBuildCostRows();
        Raise(nameof(Groups));
        Raise(nameof(IsEmpty));
        Raise(nameof(Machines));
        Raise(nameof(Workers));
        Raise(nameof(PowerConsumed));
        Raise(nameof(PowerGenerated));
        Raise(nameof(BuildCostRows));
        Raise(nameof(HasBuildCost));
        Raise(nameof(HasUnknownCost));
        Raise(nameof(UnknownCostNote));
    }

    private ImmutableArray<BalanceGroup> BuildGroups()
    {
        var balance = _state.Result.Balance;
        var loc = _state.Loc;
        BalanceGroup[] groups =
        [
            MakeGroup(BalanceGroupKind.Shortage, "right.shortage", balance.Shortages.Select(row => MakeRow(
                row.ProductId,
                MinusSign + DisplayText.Amount(row.Shortage),
                loc.Format("right.shortage.note",
                    DisplayText.Amount(row.Produced), DisplayText.Amount(row.Consumed))))),
            MakeGroup(BalanceGroupKind.External, "right.external", balance.External.Select(row => MakeRow(
                row.ProductId,
                DisplayText.Amount(row.Total),
                // 手入力の箱から流れた分があるときだけ，内訳を出す
                row.FromManual.Sign == 0 ? ""
                    : row.Unconnected.Sign == 0 ? loc["right.external.manual"]
                    : loc.Format("right.external.partManual", DisplayText.Amount(row.FromManual))))),
            MakeGroup(BalanceGroupKind.Surplus, "right.surplus", balance.Surplus.Select(row => MakeRow(
                row.ProductId,
                "+" + DisplayText.Amount(row.Surplus),
                ""))),
            MakeGroup(BalanceGroupKind.Disposal, "right.disposal", balance.Disposal.Select(row => MakeRow(
                row.ProductId,
                DisplayText.Amount(row.Disposed),
                loc.Format("right.disposal.note", DisplayText.Amount(row.Headroom))))),
        ];

        return [.. groups.Where(group => !group.Rows.IsEmpty)];
    }

    private BalanceGroup MakeGroup(BalanceGroupKind kind, string titleKey, IEnumerable<BalanceRow> rows) =>
        new(kind, _state.Loc[titleKey], [.. rows]);

    private BalanceRow MakeRow(string productId, string value, string note) =>
        new(productId, _state.ProductName(productId), _state.ProductIconPath(productId), value, note);
}
