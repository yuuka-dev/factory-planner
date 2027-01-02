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

    /// <summary>選んでいるタブが替わった．前のタブのものは何も引き継がない（<see cref="Plan"/> は付けない）．</summary>
    Tab = 16,
}

/// <summary>開いている計画（タブの並びと，選んでいるタブ）と，選んでいるデータ・言語．画面の各部は，これを見る．UI のスレッドからだけ使う．</summary>
internal sealed class PlannerState
{
    // Result を作ったときの計画．同じインスタンスのままなら，作り直さない．
    private Plan _calculated;

    // 知らせを最後に合わせたときのタブの並び．履歴の知らせで，何が変わったかを見るのに使う．
    private PlanBook _book;

    // Reset が，これから選ぶタブの ID．履歴の知らせを受けたときに使う．Reset の間でなければ null．
    private string? _resetTabId;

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
        History = new History<PlanBook>(PlanBook.Empty);
        _book = History.Current;
        ActiveTabId = PlanBook.FirstTabId;
        Dataset = NoDataset;
        loc.SetDatasetLanguages(Dataset.Languages);
        Recalculate();
        History.Changed += OnHistoryChanged;
        loc.LanguageChanged += () => Refreshed?.Invoke(RefreshReason.Language);
    }

    /// <summary>
    /// 選んでいるタブの計画・選んでいるタブ・データ・言語・「解放済みだけ」のどれかが変わり，
    /// <see cref="Result"/> を作り直したあとに上がる．
    /// </summary>
    public event Action<RefreshReason>? Refreshed;

    /// <summary><see cref="Book"/> か <see cref="ActiveTabId"/> が変わったあと，<see cref="Refreshed"/> のあとに 1 回上がる．</summary>
    public event Action? TabsChanged;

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

    /// <summary>元に戻す・やり直しの履歴（ファイルに 1 本）．新規・開くでも作り直さない（<see cref="Reset"/> する）．</summary>
    public History<PlanBook> History { get; }

    /// <summary>いまのタブの並び（<c>History.Current</c>）．</summary>
    public PlanBook Book => History.Current;

    /// <summary>選んでいるタブの ID．いつも <see cref="Book"/> の中にある．</summary>
    public string ActiveTabId { get; private set; }

    /// <summary>選んでいるタブの計画．</summary>
    public Plan Plan => Book.FindTab(ActiveTabId)!.Plan;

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
        // このあとの知らせで名前を引くので，先に，名前を引く言語を合わせる
        Loc.SetDatasetLanguages(Dataset.Languages);
        _productIcons.Clear();
        _buildingIcons.Clear();
        _farmIcons.Clear();
        Recalculate();
        Refreshed?.Invoke(RefreshReason.Dataset);
    }

    /// <summary>編集した後の計画を，選んでいるタブに当てて，履歴に積む．</summary>
    public void Apply(Plan next) => History.Apply(PlanBookEdits.SetPlan(Book, ActiveTabId, next));

    /// <summary>タブを選ぶ．編集ではないので，履歴にも未保存の印にも触らない．無い ID と，いまのタブは，何もしない．</summary>
    public void SelectTab(string tabId)
    {
        if (tabId == ActiveTabId || Book.FindTab(tabId) is null)
        {
            return;
        }

        Follow(tabId);
    }

    /// <summary>右の端に，空の計画のタブを足して選ぶ（元に戻す 1 回ぶん）．</summary>
    /// <returns>足したタブの ID．</returns>
    public string AddTab(string name) => AddTab(name, Plan.Empty);

    /// <summary>右の端に，<paramref name="plan"/> を中身にしたタブを足して選ぶ（元に戻す 1 回ぶん）．</summary>
    /// <returns>足したタブの ID．</returns>
    public string AddTab(string name, Plan plan)
    {
        var (book, tabId) = PlanBookEdits.AddTab(Book, name, plan);
        History.Apply(book);
        return tabId;
    }

    /// <summary>タブを消す．無い ID と，最後の 1 つは，何もしない．</summary>
    public void RemoveTab(string tabId) => History.Apply(PlanBookEdits.RemoveTab(Book, tabId));

    /// <summary>タブの名前を変える．無い ID と，同じ名前は，何もしない．</summary>
    public void RenameTab(string tabId, string name) => History.Apply(PlanBookEdits.RenameTab(Book, tabId, name));

    /// <summary>新規・開く: 履歴を空にして <paramref name="book"/> を保存した状態にし，そのタブを選ぶ．</summary>
    /// <param name="book">タブの並び．</param>
    /// <param name="activeIndex">選ぶタブの位置（0 から）．範囲の外は 0．</param>
    public void Reset(PlanBook book, int activeIndex = 0)
    {
        var tabId = book.Tabs[activeIndex >= 0 && activeIndex < book.Tabs.Count ? activeIndex : 0].Id;

        // 履歴の知らせの中で，ほかより先に選ぶタブを合わせる（新しい並びに，前の ID が残らないように）
        _resetTabId = tabId;
        History.Reset(book);

        // 並びも履歴も変わらないときは知らせが来ないので，選ぶタブが違う場合だけ，ここで合わせる
        if (_resetTabId is not null)
        {
            _resetTabId = null;
            if (tabId != ActiveTabId)
            {
                Follow(tabId, reset: true);
            }
        }
    }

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
        if (_resetTabId is { } resetTabId)
        {
            _resetTabId = null;
            Follow(resetTabId, reset: true);
        }
        else if (!ReferenceEquals(Book, _book))
        {
            // 「保存した」の印だけの知らせは，並びが同じなので，ここへ来ない
            Follow(PlanBookEdits.ActiveAfter(_book, Book, ActiveTabId));
        }
    }

    // いまの並びと，選ぶタブに合わせて，知らせる．知らせを受ける側がさらに編集してもよいように，状態を先にそろえる．
    private void Follow(string tabId, bool reset = false)
    {
        var switched = tabId != ActiveTabId;
        ActiveTabId = tabId;
        _book = Book;

        var reason = reset ? RefreshReason.Plan
            : switched ? RefreshReason.Tab
            : ReferenceEquals(Plan, _calculated) ? RefreshReason.None
            : RefreshReason.Plan;
        if (reason != RefreshReason.None)
        {
            Recalculate();
            Refreshed?.Invoke(reason);
        }

        TabsChanged?.Invoke();
    }

    [MemberNotNull(nameof(_calculated), nameof(Result))]
    private void Recalculate()
    {
        _calculated = Plan;
        Result = PlanCalculator.Calculate(_calculated, Dataset);
    }
}
