using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.Core.Plans;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.App.Panels;

/// <summary>集落のページの，選ぶ欄の 1 件．</summary>
internal sealed class SettlementChoice(string? id) : ObservableObject
{
    private string _label = "";

    /// <summary>ID．「なし」は null．</summary>
    public string? Id { get; } = id;

    /// <summary>出す文字（いまの言語）．</summary>
    public string Label
    {
        get => _label;
        internal set => Set(ref _label, value);
    }
}

/// <summary>チェックの付く 1 行（食料．需要は <see cref="SettlementNeedRow"/>）．</summary>
internal class SettlementCheckRow : ObservableObject
{
    private readonly Action<SettlementCheckRow, bool> _check;
    private string _name = "";
    private bool _isSelected;

    /// <summary>行を作る．中身は <see cref="Show"/> で入れる．</summary>
    /// <param name="id">食料は製品の ID，需要は需要の ID．</param>
    /// <param name="check">利用者がチェックを変えたときにすること．</param>
    public SettlementCheckRow(string id, Action<SettlementCheckRow, bool> check)
    {
        Id = id;
        _check = check;
    }

    /// <summary>食料は製品の ID，需要は需要の ID．</summary>
    public string Id { get; }

    /// <summary>名前．データに無いものは「不明: ID」．</summary>
    public string Name
    {
        get => _name;
        private set => Set(ref _name, value);
    }

    /// <summary>供給するか．変えると計画を変える（値は，計画が変わったあとに入る）．</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (value != _isSelected)
            {
                _check(this, value);
            }
        }
    }

    /// <summary>計画の今の状態を映す．</summary>
    internal void Show(string name, bool isSelected)
    {
        Name = name;
        Set(ref _isSelected, isSelected, nameof(IsSelected));
    }
}

/// <summary>食料以外の需要の 1 行．使う施設を選べる．</summary>
internal sealed class SettlementNeedRow : SettlementCheckRow
{
    private readonly Action<SettlementNeedRow, SettlementChoice> _select;
    private SettlementChoice? _selectedModule;
    private bool _showsChoice;
    private bool _isLocked;

    /// <summary>行を作る．</summary>
    public SettlementNeedRow(string needId, Action<SettlementCheckRow, bool> check,
        Action<SettlementNeedRow, SettlementChoice> select)
        : base(needId, check) => _select = select;

    /// <summary>使える施設（データに無い ID を選んでいれば，それも）．</summary>
    public ObservableCollection<SettlementChoice> Choices { get; } = [];

    /// <summary>使う施設．供給していないときは，チェックを入れたら使うもの．</summary>
    public SettlementChoice? SelectedModule
    {
        get => _selectedModule;
        set
        {
            // 一覧を作り直す間に，画面の ComboBox が null を書いてくる
            if (value is not null && value != _selectedModule)
            {
                _select(this, value);
            }
        }
    }

    /// <summary>施設を選ぶ欄を出すか（2 つ以上あるか，データに無い施設を選んでいる）．</summary>
    public bool ShowsChoice
    {
        get => _showsChoice;
        private set => Set(ref _showsChoice, value);
    }

    /// <summary>選ぶ欄が無い行の，ただ 1 つの施設が未解放か（選ぶ欄があるときは，欄の名前に印が付く）．</summary>
    public bool IsLocked
    {
        get => _isLocked;
        private set => Set(ref _isLocked, value);
    }

    /// <summary>計画の今の状態を映す．</summary>
    internal void ShowModules(IReadOnlyList<SettlementChoice> choices, SettlementChoice? selected, bool showsChoice,
        bool isLocked)
    {
        CollectionSync.Reconcile(Choices, choices);
        _selectedModule = selected;
        Raise(nameof(SelectedModule));
        ShowsChoice = showsChoice;
        IsLocked = isLocked;
    }
}

/// <summary>食料の区分の 1 つ．</summary>
internal sealed class SettlementFoodGroup : ObservableObject
{
    private string _title = "";

    /// <summary>区分の名前．データに無い食料の欄は ""．</summary>
    public string Title
    {
        get => _title;
        internal set => Set(ref _title, value);
    }

    /// <summary>食料の行．</summary>
    public ObservableCollection<SettlementCheckRow> Rows { get; } = [];
}

/// <summary>Unity の内訳の 1 行．</summary>
/// <param name="Name">需要の名前か，「食料の種類」．</param>
/// <param name="Value">値の文字．</param>
internal sealed record SettlementUnityRow(string Name, string Value);

/// <summary>結果の欄の種類．並びは，欄を出す順．</summary>
internal enum SettlementResultKind { Food, Supply, Medical, Output }

/// <summary>結果の 1 行．</summary>
/// <param name="Name">名前．</param>
/// <param name="IconPath">絵のファイルの場所．無ければ null．</param>
/// <param name="Value">月あたりの量（電力は kW）の文字．</param>
/// <param name="HasIcon">絵の場所を取るか．電力の行だけ false．</param>
internal sealed record SettlementResultRow(string Name, string? IconPath, string Value, bool HasIcon = true);

/// <summary>結果の欄の 1 つ．</summary>
/// <param name="Kind">欄の種類．</param>
/// <param name="Title">見出し．</param>
/// <param name="Rows">行．</param>
internal sealed record SettlementResultGroup(SettlementResultKind Kind, string Title, ImmutableArray<SettlementResultRow> Rows);

/// <summary>
/// 「集落」のページの裏側．入力は計画（<see cref="Plan.Settlement"/>）にあり，変えるたびに計画を差し替える．
/// 計画の入力が空の間は，書き出したときの人口を入れた「使う入力」（<see cref="SettlementDefaults"/>）を画面で使う．
/// 画面の部品を作り直さないように，行と選ぶ欄の項目は，データが変わるまで同じものを使う（言語を変えたら，文字だけを書き換える）．
/// </summary>
internal sealed class SettlementViewModel : ObservableObject
{
    // 選ぶ欄の名前（需要の施設の欄は "module:需要の ID"）
    private const string Housing = "housing";
    private const string Hospital = "hospital";
    private const string Medicine = "medicine";
    private const string Farm = "farm";
    private const string Fertilizer = "fertilizer";

    // 肥料の欄の「肥料なし」の ID（「そのまま」は null）
    private const string NoFertilizer = "";

    private readonly PlannerState _state;
    // 選ぶ欄ごとの項目．欄の名前と ID（「なし」は null）で引く
    private readonly Dictionary<(string Field, string? Id), SettlementChoice> _choices = [];
    private readonly Dictionary<string, SettlementFoodGroup> _groups = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SettlementCheckRow> _foodRows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SettlementNeedRow> _needRows = new(StringComparer.Ordinal);

    private readonly RelayCommand _replaceFarm;

    private string _populationText = "";

    // 「農場」「肥料」をまとめて替える欄の選択（計画には保存しない）．null は「そのまま」
    private string? _farmId;
    private string? _fertilizerId;
    private bool _canReplace;

    // 「替える」で替えられなかった作物の数と，そのときのラインの入力（これが変わったら知らせを消す）
    private int _leftCrops;
    private ChainInput _chainAfterReplace = ChainInput.Empty;
    private SettlementInput _inputAfterReplace = SettlementInput.Empty;

    // 欄に書いた，使う入力の人口．これが変わったときだけ欄を書き直す（打ちかけを消さない）
    private long? _shownPopulation;

    // 画面に映した，使う入力．同じ間は，ほかの編集（箱の移動など）で作り直さない
    private SettlementInput? _shownInput;

    /// <summary>いまの計画の集落の入力を写して作る．</summary>
    public SettlementViewModel(PlannerState state)
    {
        _state = state;
        CommitPopulationCommand = new RelayCommand(CommitPopulation);
        RevertPopulationCommand = new RelayCommand(ShowPopulation);
        IncreasePopulationCommand = new RelayCommand(() => StepPopulation(1));
        DecreasePopulationCommand = new RelayCommand(() => StepPopulation(-1));
        _replaceFarm = new RelayCommand(ReplaceFarm, () => _canReplace);
        Chain = new ChainResultViewModel(state, Goals, "settlement.chain.empty", showsMissingRecipes: false);
        Sync();
        state.Refreshed += OnRefreshed;
    }

    /// <summary>データに集落の情報があるか．無ければ，入力と結果を出さない．</summary>
    public bool HasData => Data is not null;

    /// <summary>人口の欄の文字．確定するまで，計画は変えない．</summary>
    public string PopulationText
    {
        get => _populationText;
        set => Set(ref _populationText, value);
    }

    /// <summary>人口の欄を確定する．読めない値は，元に戻す．</summary>
    public ICommand CommitPopulationCommand { get; }

    /// <summary>人口の欄を，使う入力の値に戻す．</summary>
    public ICommand RevertPopulationCommand { get; }

    /// <summary>人口を，次に大きい 10 の倍数にして確定する．</summary>
    public ICommand IncreasePopulationCommand { get; }

    /// <summary>人口を，次に小さい 10 の倍数にして確定する．</summary>
    public ICommand DecreasePopulationCommand { get; }

    /// <summary>住宅の選ぶ欄の項目．先頭は「なし」．</summary>
    public ObservableCollection<SettlementChoice> HousingChoices { get; } = [];

    /// <summary>住宅．</summary>
    public SettlementChoice? SelectedHousing
    {
        get => Find(HousingChoices, Input.HousingId);
        set
        {
            if (value is not null && value.Id != Input.HousingId)
            {
                Apply(Input with { HousingId = value.Id });
            }
        }
    }

    /// <summary>食料の欄があるか．</summary>
    public bool HasFoods => FoodGroups.Count > 0;

    /// <summary>食料の区分ごとの欄．データに無い食料は，最後の欄．</summary>
    public ObservableCollection<SettlementFoodGroup> FoodGroups { get; } = [];

    /// <summary>需要の欄があるか．</summary>
    public bool HasNeeds => NeedRows.Count > 0;

    /// <summary>食料以外の需要の行．</summary>
    public ObservableCollection<SettlementNeedRow> NeedRows { get; } = [];

    /// <summary>医療の欄を出すか．</summary>
    public bool HasMedical => Data is { } data
        && (!data.Hospitals.IsEmpty || Input.HospitalId is not null || Input.MedicalProductId is not null);

    /// <summary>病院の選ぶ欄の項目．先頭は「なし」．</summary>
    public ObservableCollection<SettlementChoice> HospitalChoices { get; } = [];

    /// <summary>病院．替えると，その病院で使えない医療品は外れる（使えるものが 1 つだけなら，それにする）．</summary>
    public SettlementChoice? SelectedHospital
    {
        get => Find(HospitalChoices, Input.HospitalId);
        set
        {
            if (value is not null && value.Id != Input.HospitalId)
            {
                SelectHospital(value.Id);
            }
        }
    }

    /// <summary>医療品の選ぶ欄の項目．先頭は「なし」．</summary>
    public ObservableCollection<SettlementChoice> MedicineChoices { get; } = [];

    /// <summary>医療品を選べるか（病院を選んだか，外すものがある）．</summary>
    public bool CanChooseMedicine => Input.HospitalId is not null || Input.MedicalProductId is not null;

    /// <summary>医療品．</summary>
    public SettlementChoice? SelectedMedicine
    {
        get => Find(MedicineChoices, Input.MedicalProductId);
        set
        {
            if (value is not null && value.Id != Input.MedicalProductId)
            {
                Apply(Input with { MedicalProductId = value.Id });
            }
        }
    }

    /// <summary>行のある欄だけ．順は 食料，水・電力など，医療，出てくる物．</summary>
    public ImmutableArray<SettlementResultGroup> Results { get; private set; } = [];

    /// <summary>出す結果があるか．</summary>
    public bool HasResults => !Results.IsEmpty;

    /// <summary>Unity の内訳の行があるか．無ければ欄ごと出さない．</summary>
    public bool HasUnity => !UnityRows.IsEmpty;

    /// <summary>住宅による Unity の増加率の文字．</summary>
    public string UnityBonus { get; private set; } = "";

    /// <summary>需要ごとの行と，食料の種類の行．</summary>
    public ImmutableArray<SettlementUnityRow> UnityRows { get; private set; } = [];

    /// <summary>Unity の合計の文字．</summary>
    public string UnityTotal { get; private set; } = "";

    /// <summary>ラインの部品: 集落の消費を目標に，出てくる物を供給にする．工程の選択は「ライン」のページと同じ．</summary>
    public ChainResultViewModel Chain { get; }

    /// <summary>農場と肥料を替える欄を出すか（データに農場があるか）．</summary>
    public bool HasFarms => FarmChoices.Count > 0;

    /// <summary>農場の選ぶ欄の項目．先頭は「そのまま」．</summary>
    public ObservableCollection<SettlementChoice> FarmChoices { get; } = [];

    /// <summary>替える先の農場．</summary>
    public SettlementChoice? SelectedFarm
    {
        get => Find(FarmChoices, _farmId);
        set
        {
            if (value is not null && value.Id != _farmId)
            {
                _farmId = value.Id;
                Raise();
                UpdateReplace();
                ShowLeftCrops(0);
            }
        }
    }

    /// <summary>肥料の選ぶ欄の項目．「そのまま」「肥料なし」と，各肥料．</summary>
    public ObservableCollection<SettlementChoice> FertilizerChoices { get; } = [];

    /// <summary>替える先の肥料．</summary>
    public SettlementChoice? SelectedFertilizer
    {
        get => Find(FertilizerChoices, _fertilizerId);
        set
        {
            if (value is not null && value.Id != _fertilizerId)
            {
                _fertilizerId = value.Id;
                Raise();
                UpdateReplace();
                ShowLeftCrops(0);
            }
        }
    }

    /// <summary>いまの結果の作物の工程を，選んだ農場・肥料の工程に入れ替える．</summary>
    public ICommand ReplaceFarmCommand => _replaceFarm;

    /// <summary>「替える」で替えられなかった作物があるときの知らせ．無ければ ""．</summary>
    public string ReplaceNotice => _leftCrops > 0 ? _state.Loc.Format("settlement.farm.left", _leftCrops) : "";

    /// <summary>知らせを出すか．</summary>
    public bool HasReplaceNotice => _leftCrops > 0;

    private SettlementData? Data => _state.Dataset.Settlement;

    // 使う入力．表示・計算・操作は，計画の値ではなく，こちらを使う（計画の値そのものを見るのは，「替える」の知らせの見張りだけ）
    private SettlementInput Input => SettlementDefaults.Effective(_state.Plan.Settlement, Data?.CurrentPopulation);

    private void OnRefreshed(RefreshReason reason)
    {
        // データかタブが変わったら，行と項目を作り直す（計画に保存しない選択と知らせも，持ち越さない）
        if ((reason & (RefreshReason.Dataset | RefreshReason.Tab)) != 0)
        {
            _farmId = null;
            _fertilizerId = null;
            ShowLeftCrops(0);
            ClearRows();
            _groups.Clear();
            _foodRows.Clear();
            _needRows.Clear();
        }

        // 別のタブの人口が同じでも，打ちかけが残らないように，欄を書き直させる
        if (reason.HasFlag(RefreshReason.Tab))
        {
            _shownPopulation = null;
        }

        // 元に戻す・新規・集落の入力の変更などで，選択か入力が変わったら，前の「替える」の知らせは合わなくなる
        if (_leftCrops > 0
            && (!_state.Plan.Chain.Equals(_chainAfterReplace) || !_state.Plan.Settlement.Equals(_inputAfterReplace)))
        {
            ShowLeftCrops(0);
        }

        if (reason != RefreshReason.Filter && !(reason == RefreshReason.Plan && Input.Equals(_shownInput)))
        {
            Sync();
        }
    }

    private void ShowLeftCrops(int count)
    {
        _leftCrops = count;
        Raise(nameof(ReplaceNotice));
        Raise(nameof(HasReplaceNotice));
    }

    // 計画の今の状態に，画面を合わせる
    private void Sync()
    {
        _shownInput = Input;
        if (Input.Population != _shownPopulation)
        {
            ShowPopulation();
        }

        if (Data is { } data)
        {
            SyncHousing(data);
            SyncFoods(data);
            SyncNeeds(data);
            SyncMedical(data);
            SyncFarms();
            Results = MakeResults(data);
            SyncUnity(data);
        }
        else
        {
            ClearRows();
            Results = [];
            UnityRows = [];
        }

        Raise(nameof(HasData));
        Raise(nameof(SelectedHousing));
        Raise(nameof(HasFoods));
        Raise(nameof(HasNeeds));
        Raise(nameof(HasMedical));
        Raise(nameof(SelectedHospital));
        Raise(nameof(CanChooseMedicine));
        Raise(nameof(SelectedMedicine));
        Raise(nameof(Results));
        Raise(nameof(HasResults));
        Raise(nameof(HasUnity));
        Raise(nameof(UnityBonus));
        Raise(nameof(UnityRows));
        Raise(nameof(UnityTotal));
        Raise(nameof(HasFarms));
        Raise(nameof(SelectedFarm));
        Raise(nameof(SelectedFertilizer));
        Raise(nameof(ReplaceNotice));
        UpdateReplace();
    }

    // 空の一覧は触らない（Clear は，空でも画面に知らせる）
    private void ClearRows()
    {
        CollectionSync.Reconcile(FoodGroups, []);
        CollectionSync.Reconcile(NeedRows, []);
        CollectionSync.Reconcile(HousingChoices, []);
        CollectionSync.Reconcile(HospitalChoices, []);
        CollectionSync.Reconcile(MedicineChoices, []);
        CollectionSync.Reconcile(FarmChoices, []);
        CollectionSync.Reconcile(FertilizerChoices, []);
    }

    private void ShowPopulation()
    {
        _shownPopulation = Input.Population;
        PopulationText = Input.Population.ToString(CultureInfo.InvariantCulture);
    }

    private void CommitPopulation()
    {
        if (AmountText.TryParsePopulation(PopulationText, out var population))
        {
            Apply(Input with { Population = population });
        }

        // 読めなかったときと，書き方だけが違うとき（全角など）も，欄を整える
        ShowPopulation();
    }

    // 人口の上下のボタン．欄の打ちかけが読めればその値，読めなければ使う入力の値から動かし，欄の確定と同じ道を通す
    private void StepPopulation(int direction)
    {
        var current = AmountText.TryParsePopulation(PopulationText, out var typed) ? typed : Input.Population;
        var next = SpinStep.Population(current, direction);

        // 入力が空に戻って，既定の人口がまた出る所では，何もしない（下を押し続けると，輪になって履歴が増え続ける）
        if (Data?.CurrentPopulation is >= 1 && (Input with { Population = next }).IsEmpty)
        {
            return;
        }

        PopulationText = next.ToString(CultureInfo.InvariantCulture);
        CommitPopulation();
    }

    // 使う入力と同じなら何もしない（既定の人口の欄を出入りして確定しただけで，計画に入れない）
    private void Apply(SettlementInput input)
    {
        if (!input.Equals(Input))
        {
            _state.Apply(PlanEdits.SetSettlement(_state.Plan, input));
        }
    }

    // ----- 住宅・食料・需要・医療 -----

    private void SyncHousing(SettlementData data)
    {
        List<SettlementChoice> choices =
        [
            None(Housing),
            .. data.Housing.Select(house => Named(Housing, house.Id, house.Names, house.IsUnlocked)),
        ];
        if (Input.HousingId is { } id && data.Housing.All(house => house.Id != id))
        {
            choices.Add(Unknown(Housing, id));
        }

        CollectionSync.Reconcile(HousingChoices, choices);
    }

    private void SyncFoods(SettlementData data)
    {
        var selected = Input.FoodProductIds;
        var groups = new List<SettlementFoodGroup>();
        foreach (var category in data.FoodCategories)
        {
            var rows = data.Foods.Where(food => food.CategoryId == category.Id)
                .Select(food => FoodRow(food.ProductId, _state.ProductName(food.ProductId), selected.Contains(food.ProductId)))
                .ToList();
            if (rows.Count > 0)
            {
                groups.Add(FoodGroup(category.Id, Resolve(category.Names, category.Id), rows));
            }
        }

        var unknown = selected.Where(id => data.Foods.All(food => food.ProductId != id))
            .Select(id => FoodRow(id, UnknownText(id), true))
            .ToList();
        if (unknown.Count > 0)
        {
            // 区分の ID は空でないので，"" を，データに無い食料の欄の鍵にする
            groups.Add(FoodGroup("", "", unknown));
        }

        CollectionSync.Reconcile(FoodGroups, groups);
    }

    private SettlementFoodGroup FoodGroup(string categoryId, string title, IReadOnlyList<SettlementCheckRow> rows)
    {
        if (!_groups.TryGetValue(categoryId, out var group))
        {
            group = new SettlementFoodGroup();
            _groups.Add(categoryId, group);
        }

        group.Title = title;
        CollectionSync.Reconcile(group.Rows, rows);
        return group;
    }

    private SettlementCheckRow FoodRow(string productId, string name, bool isSelected)
    {
        if (!_foodRows.TryGetValue(productId, out var row))
        {
            row = new SettlementCheckRow(productId, CheckFood);
            _foodRows.Add(productId, row);
        }

        row.Show(name, isSelected);
        return row;
    }

    private void CheckFood(SettlementCheckRow row, bool on)
    {
        // 一覧から消えた行（前のタブのものなど）から呼ばれても，何もしない
        if (!FoodGroups.Any(group => group.Rows.Contains(row)))
        {
            return;
        }

        Apply(Input with
        {
            FoodProductIds = on ? Input.FoodProductIds.Add(row.Id) : Input.FoodProductIds.Remove(row.Id),
        });
    }

    private void SyncNeeds(SettlementData data)
    {
        var chosen = Input.ModuleByNeed;
        var rows = new List<SettlementNeedRow>();
        foreach (var need in data.Needs)
        {
            // 食料は食料の欄が受け持つ．施設の無い需要（医療など）は，選んであるときだけ出す
            var modules = data.Modules.Where(module => module.NeedId == need.Id).ToList();
            var moduleId = chosen.GetValueOrDefault(need.Id);
            if (moduleId is null && (need.Kind == PopNeedKind.Food || modules.Count == 0))
            {
                continue;
            }

            rows.Add(NeedRow(need.Id, Resolve(need.Names, need.Id), modules, moduleId));
        }

        // 需要そのものがデータに無いもの．施設の ID を出す
        foreach (var (needId, moduleId) in chosen)
        {
            if (data.Needs.All(need => need.Id != needId))
            {
                var row = NeedRow(needId);
                row.Show(UnknownText(moduleId), true);
                row.ShowModules([], null, showsChoice: false, isLocked: false);
                rows.Add(row);
            }
        }

        CollectionSync.Reconcile(NeedRows, rows);
    }

    private SettlementNeedRow NeedRow(string needId, string name, IReadOnlyList<SettlementModule> modules, string? moduleId)
    {
        var field = "module:" + needId;
        var choices = modules.Select(module => Named(field, module.Id, module.Names, module.IsUnlocked)).ToList();
        var isUnknown = moduleId is not null && modules.All(module => module.Id != moduleId);
        if (isUnknown)
        {
            choices.Add(Unknown(field, moduleId!));
        }

        // まだ供給していないときは，解放済み（分からないものも含む）の先頭を使う
        var selectedId = moduleId
            ?? (modules.FirstOrDefault(module => module.IsUnlocked != false) ?? modules[0]).Id;
        var showsChoice = choices.Count > 1 || isUnknown;

        var row = NeedRow(needId);
        row.Show(name, moduleId is not null);
        row.ShowModules(choices, choices.First(choice => choice.Id == selectedId), showsChoice,
            isLocked: !showsChoice && modules[0].IsUnlocked == false);
        return row;
    }

    private SettlementNeedRow NeedRow(string needId)
    {
        if (!_needRows.TryGetValue(needId, out var row))
        {
            row = new SettlementNeedRow(needId, CheckNeed, SelectModule);
            _needRows.Add(needId, row);
        }

        return row;
    }

    private void CheckNeed(SettlementCheckRow row, bool on)
    {
        // 消えた行については，CheckFood と同じ
        if (!NeedRows.Contains((SettlementNeedRow)row))
        {
            return;
        }

        if (!on)
        {
            Apply(Input with { ModuleByNeed = Input.ModuleByNeed.Remove(row.Id) });
        }
        else if (((SettlementNeedRow)row).SelectedModule?.Id is { } moduleId)
        {
            Apply(Input with { ModuleByNeed = Input.ModuleByNeed.SetItem(row.Id, moduleId) });
        }
    }

    private void SelectModule(SettlementNeedRow row, SettlementChoice choice)
    {
        if (NeedRows.Contains(row) && row.IsSelected && choice.Id is { } moduleId)
        {
            Apply(Input with { ModuleByNeed = Input.ModuleByNeed.SetItem(row.Id, moduleId) });
        }
    }

    private void SyncMedical(SettlementData data)
    {
        var hospitalId = Input.HospitalId;
        var hospital = data.Hospitals.FirstOrDefault(candidate => candidate.Id == hospitalId);

        List<SettlementChoice> hospitals =
        [
            None(Hospital),
            .. data.Hospitals.Select(candidate => Named(Hospital, candidate.Id, candidate.Names, candidate.IsUnlocked)),
        ];
        if (hospitalId is not null && hospital is null)
        {
            hospitals.Add(Unknown(Hospital, hospitalId));
        }

        var supplies = hospital?.SupplyProductIds ?? [];
        List<SettlementChoice> medicines =
        [
            None(Medicine),
            .. supplies.Select(id => Choice(Medicine, id, _state.ProductName(id))),
        ];
        if (Input.MedicalProductId is { } medicine && !supplies.Contains(medicine))
        {
            // 病院が分からないだけで，医療品はデータにあるときは，名前を出す
            var isKnown = hospital is null && data.Hospitals.Any(candidate => candidate.SupplyProductIds.Contains(medicine));
            medicines.Add(isKnown ? Choice(Medicine, medicine, _state.ProductName(medicine)) : Unknown(Medicine, medicine));
        }

        CollectionSync.Reconcile(HospitalChoices, hospitals);
        CollectionSync.Reconcile(MedicineChoices, medicines);
    }

    private void SelectHospital(string? hospitalId)
    {
        var medicine = Input.MedicalProductId;
        if (hospitalId is null)
        {
            medicine = null;
        }
        else if (Data?.Hospitals.FirstOrDefault(candidate => candidate.Id == hospitalId) is { } hospital
            && (medicine is null || !hospital.SupplyProductIds.Contains(medicine)))
        {
            medicine = hospital.SupplyProductIds.Length == 1 ? hospital.SupplyProductIds[0] : null;
        }

        Apply(Input with { HospitalId = hospitalId, MedicalProductId = medicine });
    }

    // ----- ライン・農場と肥料 -----

    // 集落の消費を目標に，出てくる物を供給にする
    private ChainGoals Goals()
    {
        if (Data is not { } data)
        {
            return new ChainGoals([], []);
        }

        var demand = SettlementChain.ToDemand(SettlementCalculator.Calculate(data, Input));
        return new ChainGoals(demand.Targets, demand.Supplies);
    }

    private void SyncFarms()
    {
        if (_state.Dataset.Farming is not { Farms.IsEmpty: false } farming)
        {
            CollectionSync.Reconcile(FarmChoices, []);
            CollectionSync.Reconcile(FertilizerChoices, []);
            return;
        }

        var keep = _state.Loc["settlement.farm.keep"];
        CollectionSync.Reconcile(FarmChoices,
        [
            Choice(Farm, null, keep),
            .. farming.Farms.Select(farm => Named(Farm, farm.Id, farm.Names, farm.IsUnlocked)),
        ]);
        CollectionSync.Reconcile(FertilizerChoices,
        [
            Choice(Fertilizer, null, keep),
            Choice(Fertilizer, NoFertilizer, _state.Loc["settlement.fertilizer.none"]),
            .. farming.Fertilizers.Select(item => Choice(Fertilizer, item.ProductId, _state.ProductName(item.ProductId))),
        ]);
    }

    private void UpdateReplace()
    {
        var canReplace = HasFarms && (_farmId is not null || _fertilizerId is not null);
        if (canReplace != _canReplace)
        {
            _canReplace = canReplace;
            _replaceFarm.RaiseCanExecuteChanged();
        }
    }

    // 結果に出ている作物の工程を（既定で選ばれている物も）選択に入れてから，農場と肥料を替える．元に戻すのは 1 回．
    // 替わらなかった工程は，選択を元のままにする（同じ農場を選んだだけで，既定が固定されないように）
    private void ReplaceFarm()
    {
        ShowLeftCrops(0);
        var saved = _state.Plan.Chain;

        // 製品 → いま結果に出ている作物の工程
        var shown = new Dictionary<string, ProcessKey>(StringComparer.Ordinal);
        foreach (var step in Chain.Result.Steps)
        {
            var key = step.Process.Key;
            if (!step.Process.IsMachineRecipe && FarmProcesses.TryParseCrop(key.RecipeId, out _, out _))
            {
                foreach (var productId in step.AssignedProductIds)
                {
                    shown[productId] = key;
                }
            }
        }

        var choices = FarmProcesses.ReplaceFarm(saved with { Choices = saved.Choices.SetItems(shown) }, _state.Dataset, _farmId,
            fertilizerChange: _fertilizerId is not null,
            fertilizerProductId: _fertilizerId == NoFertilizer ? null : _fertilizerId).Choices;

        var left = new HashSet<string>(StringComparer.Ordinal);    // 替えられなかった作物の ID
        foreach (var (productId, current) in shown)
        {
            var next = choices[productId];
            if (FarmProcesses.TryParseCrop(next.RecipeId, out var cropId, out var fertilizer) && !IsRequested(next, fertilizer))
            {
                left.Add(cropId);
            }

            if (next == current)
            {
                choices = saved.Choices.TryGetValue(productId, out var original)
                    ? choices.SetItem(productId, original)
                    : choices.Remove(productId);
            }
        }

        var replaced = saved with { Choices = choices };
        if (!replaced.Equals(saved))
        {
            _state.Apply(PlanEdits.SetChain(_state.Plan, replaced));
        }

        _chainAfterReplace = _state.Plan.Chain;
        _inputAfterReplace = _state.Plan.Settlement;
        ShowLeftCrops(left.Count);
    }

    // 選んだ農場・肥料の工程か（「そのまま」の方は問わない）
    private bool IsRequested(ProcessKey key, string? fertilizerProductId) =>
        (_farmId is null || key.BuildingId == _farmId)
        && (_fertilizerId is null || fertilizerProductId == (_fertilizerId == NoFertilizer ? null : _fertilizerId));

    // ----- Unity -----

    private void SyncUnity(SettlementData data)
    {
        var unity = SettlementUnity.Calculate(data, Input);
        UnityBonus = _state.Loc.Format("settlement.unity.percent", DisplayText.Unity(unity.HousingBonusPercent));
        UnityRows =
        [
            .. unity.Rows.Select(row => new SettlementUnityRow(
                row.Kind == UnityRowKind.Need && data.Needs.FirstOrDefault(need => need.Id == row.NeedId) is { } need
                    ? Resolve(need.Names, need.Id)
                    : _state.Loc["settlement.unity.variety"],
                DisplayText.Unity(row.Unity))),
        ];
        UnityTotal = DisplayText.Unity(unity.Total);
    }

    // ----- 項目と名前 -----

    private static SettlementChoice? Find(IEnumerable<SettlementChoice> choices, string? id) =>
        choices.FirstOrDefault(choice => choice.Id == id);

    // 同じ欄の同じ ID には，同じ項目を使い，文字だけを書き換える（選ぶ欄の選択が外れないように）
    private SettlementChoice Choice(string field, string? id, string label)
    {
        if (!_choices.TryGetValue((field, id), out var choice))
        {
            choice = new SettlementChoice(id);
            _choices.Add((field, id), choice);
        }

        choice.Label = label;
        return choice;
    }

    private SettlementChoice None(string field) => Choice(field, null, _state.Loc["settlement.none"]);

    private SettlementChoice Unknown(string field, string id) => Choice(field, id, UnknownText(id));

    private SettlementChoice Named(string field, string id, LocalizedNames names, bool? isUnlocked)
    {
        var name = Resolve(names, id);
        return Choice(field, id, isUnlocked == false ? _state.Loc.Format("settlement.locked.choice", name) : name);
    }

    private string Resolve(LocalizedNames names, string id) => names.Resolve(_state.Loc.DataLanguage, id);

    private string UnknownText(string id) => _state.Loc.Format("settlement.unknown", id);

    // ----- 結果 -----

    private ImmutableArray<SettlementResultGroup> MakeResults(SettlementData data)
    {
        var result = SettlementCalculator.Calculate(data, Input);

        // 食料の需要がデータに無いときの食料は，需要の ID が ""
        var kinds = new Dictionary<string, PopNeedKind>(StringComparer.Ordinal) { [""] = PopNeedKind.Food };
        foreach (var need in data.Needs)
        {
            kinds.TryAdd(need.Id, need.Kind);
        }

        IEnumerable<SettlementResultRow> Consumed(PopNeedKind kind) => Rows(result.Consumption
            .Where(row => kinds[row.NeedId] == kind)
            .Select(row => (row.ProductId, row.PerMonth)));

        var supply = Consumed(PopNeedKind.Other).ToList();
        if (result.ElectricityKw.Sign > 0)
        {
            supply.Add(new SettlementResultRow(_state.Loc["settlement.power"], IconPath: null,
                _state.Loc.Format("right.kw", DisplayText.Amount(result.ElectricityKw)), HasIcon: false));
        }

        // 施設から出る物は製品ごとにまとめ，ごみ（需要の無い行）は別の行にする
        var output = Rows(result.Production.Where(row => row.NeedId is not null).Select(row => (row.ProductId, row.PerMonth)))
            .Concat(result.Production.Where(row => row.NeedId is null).Select(row => new SettlementResultRow(
                _state.Loc.Format("settlement.estimate", _state.ProductName(row.ProductId)),
                _state.ProductIconPath(row.ProductId),
                DisplayText.Amount(row.PerMonth))));

        SettlementResultGroup[] groups =
        [
            Group(SettlementResultKind.Food, "settlement.food", Consumed(PopNeedKind.Food)),
            Group(SettlementResultKind.Supply, "settlement.result.supply", supply),
            Group(SettlementResultKind.Medical, "settlement.medical", Consumed(PopNeedKind.Healthcare)),
            Group(SettlementResultKind.Output, "settlement.result.output", output),
        ];

        return [.. groups.Where(group => !group.Rows.IsEmpty)];
    }

    private SettlementResultGroup Group(SettlementResultKind kind, string titleKey, IEnumerable<SettlementResultRow> rows) =>
        new(kind, _state.Loc[titleKey], [.. rows]);

    // 同じ製品を，2 つの需要が使うこともあるので，製品ごとにまとめる（並びは，はじめに出た順）
    private IEnumerable<SettlementResultRow> Rows(IEnumerable<(string ProductId, Rational PerMonth)> amounts) =>
        amounts.GroupBy(amount => amount.ProductId, StringComparer.Ordinal)
            .Select(product => new SettlementResultRow(
                _state.ProductName(product.Key),
                _state.ProductIconPath(product.Key),
                DisplayText.Amount(product.Aggregate(Rational.Zero, (sum, amount) => sum + amount.PerMonth))));
}
