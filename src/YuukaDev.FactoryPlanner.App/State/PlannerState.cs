using System.Diagnostics.CodeAnalysis;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.State;

/// <summary>何が変わって，表示を作り直すのか．</summary>
[Flags]
internal enum RefreshReason
{
    None = 0,
    Plan = 1,
    Dataset = 2,
    Language = 4,
    Filter = 8,
}

/// <summary>開いている計画と，選んでいるデータ・言語．画面の各部は，これを見る．UI のスレッドからだけ使う．</summary>
internal sealed class PlannerState
{
    // Result を作ったときの計画．同じインスタンスのままなら，作り直さない．
    private Plan _calculated;

    // 絵の場所（製品の ID・建物の ID → ファイルの場所．無ければ null）．データを選び直すまで覚える．
    // 箱の表示を作り直すたびに，同じファイルの有無をディスクへ見に行かないため（箱 200 個で，1 回に約 1,600 回になる）．
    private readonly Dictionary<string, string?> _productIcons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _buildingIcons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _farmIcons = new(StringComparer.Ordinal);

    private bool _unlockedOnly = true;

    /// <summary>空の計画で，データを選んでいない状態で始める．</summary>
    /// <param name="loc">言語．変わったら <see cref="Refreshed"/> を上げる．</param>
    public PlannerState(Loc loc)
    {
        Loc = loc;
        History = new History<Plan>(Plan.Empty);
        Dataset = NoDataset;
        Recalculate();
        History.Changed += OnHistoryChanged;
        loc.LanguageChanged += () => Refreshed?.Invoke(RefreshReason.Language);
    }

    /// <summary>計画・データ・言語・「解放済みだけ」のどれかが変わり，<see cref="Result"/> を作り直したあとに上がる．</summary>
    public event Action<RefreshReason>? Refreshed;

    /// <summary>建物も製品も無い，空のデータ（ゲーム名は ""，フォルダは無い）．データを選んでいないときの代わり．</summary>
    public static Dataset NoDataset { get; } = new(
        folderPath: null,
        formatVersion: DatasetReader.SupportedFormatVersion,
        exportedAtUtc: null,
        gameName: "",
        gameVersion: null,
        languages: [],
        mods: [],
        products: [],
        buildings: [],
        warnings: []);

    /// <summary>言語．</summary>
    public Loc Loc { get; }

    /// <summary>元に戻す・やり直しの履歴．新規・開くでも作り直さない（<see cref="History{T}.Reset"/> する）．</summary>
    public History<Plan> History { get; }

    /// <summary>いまの計画（<c>History.Current</c>）．</summary>
    public Plan Plan => History.Current;

    /// <summary>選んでいるデータ．選んでいなければ <see cref="NoDataset"/>．</summary>
    public Dataset Dataset { get; private set; }

    /// <summary>データを選んでいるか．</summary>
    public bool HasDataset => !ReferenceEquals(Dataset, NoDataset);

    /// <summary>解放済みだけを出すか．最初は true．</summary>
    public bool UnlockedOnly
    {
        get => _unlockedOnly;
        set
        {
            if (_unlockedOnly == value)
            {
                return;
            }

            _unlockedOnly = value;
            Refreshed?.Invoke(RefreshReason.Filter);
        }
    }

    /// <summary>計算の結果．いつも，いまの <see cref="Plan"/> と <see cref="Dataset"/> から計算したもの．</summary>
    public CalcResult Result { get; private set; }

    /// <summary>データを選ぶ．null は <see cref="NoDataset"/>．読み直しのため，同じインスタンスでも知らせる．</summary>
    public void SetDataset(Dataset? dataset)
    {
        Dataset = dataset ?? NoDataset;
        _productIcons.Clear();
        _buildingIcons.Clear();
        _farmIcons.Clear();
        Recalculate();
        Refreshed?.Invoke(RefreshReason.Dataset);
    }

    /// <summary>編集した後の計画を当てる（<c>History.Apply</c>）．</summary>
    public void Apply(Plan next) => History.Apply(next);

    /// <summary>製品の名前．いまの言語のもの（無ければほかの言語，ID の順）．データに無ければ ID．</summary>
    public string ProductName(string productId) =>
        Dataset.FindProduct(productId)?.Names.Resolve(Loc.DataLanguage, productId) ?? productId;

    /// <summary>建物の名前．決まりは <see cref="ProductName"/> と同じ．</summary>
    public string BuildingName(string buildingId) =>
        Dataset.FindBuilding(buildingId)?.Names.Resolve(Loc.DataLanguage, buildingId) ?? buildingId;

    /// <summary>
    /// 製品の絵のファイルの場所．無ければ null．データを選び直す（<see cref="SetDataset"/>）まで，前に返したものを返す
    /// （ファイルの有無を見直さない）．
    /// </summary>
    public string? ProductIconPath(string productId) =>
        IconPath(_productIcons, productId, Dataset.FindProduct(productId)?.Icon);

    /// <summary>建物の絵のファイルの場所．決まりは <see cref="ProductIconPath"/> と同じ．</summary>
    public string? BuildingIconPath(string buildingId) =>
        IconPath(_buildingIcons, buildingId, Dataset.FindBuilding(buildingId)?.Icon);

    /// <summary>農場（畜産）の絵のファイルの場所．決まりは <see cref="ProductIconPath"/> と同じ．</summary>
    public string? FarmIconPath(string farmId, string? icon) => IconPath(_farmIcons, farmId, icon);

    // 覚えていれば，それを返す．無ければ，データセットのフォルダの中を見て，覚える（無かったことも覚える）．
    private string? IconPath(Dictionary<string, string?> remembered, string id, string? icon)
    {
        if (!remembered.TryGetValue(id, out var path))
        {
            path = Dataset.ResolveIconPath(icon);
            remembered[id] = path;
        }

        return path;
    }

    private void OnHistoryChanged(object? sender, EventArgs e)
    {
        // 「保存した」の印など，計画そのものが変わらない知らせでは，作り直さない．
        if (ReferenceEquals(History.Current, _calculated))
        {
            return;
        }

        Recalculate();
        Refreshed?.Invoke(RefreshReason.Plan);
    }

    [MemberNotNull(nameof(_calculated), nameof(Result))]
    private void Recalculate()
    {
        _calculated = History.Current;
        Result = PlanCalculator.Calculate(_calculated, Dataset);
    }
}
