using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using YuukaDev.FactoryPlanner.App.Editor;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Mvvm;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Plans;

namespace YuukaDev.FactoryPlanner.App.Shell;

/// <summary>上の一覧に出す，データセットの 1 件．</summary>
/// <param name="Choice">データセット．</param>
/// <param name="Label">一覧に出す文字（いまの言語）．</param>
internal sealed record DatasetOption(DatasetChoice Choice, string Label);

/// <summary>言語の一覧の 1 件．</summary>
/// <param name="Language">言語．</param>
/// <param name="Label">その言語で書いた，言語の名前．</param>
internal sealed record LanguageOption(UiLanguage Language, string Label);

/// <summary>最近開いたファイルの 1 件．</summary>
/// <param name="Path">ファイルの場所．</param>
/// <param name="Label">ファイルの名前．</param>
internal sealed record RecentFileItem(string Path, string Label);

/// <summary>
/// 窓の全体の裏側．編集面・左の一覧・右の収支をつなぎ，開く・保存・データの切り替え・言語・設定をまとめる．
/// UI のスレッドからだけ使う．
/// </summary>
internal sealed class MainViewModel : ObservableObject
{
    // 題の区切り（U+2014 の長い横棒）
    private const string TitleSeparator = " \u2014 ";

    private readonly DatasetLibrary _library;
    private readonly SettingsStore _settingsStore;
    private readonly IconCache _icons;
    private readonly AppLog _log;
    private readonly IDialogs _dialogs;
    private readonly RelayCommand _undoCommand;
    private readonly RelayCommand _redoCommand;

    // いまの設定．言語・最後のデータ・最近開いたファイルは，変えたらすぐ書く
    private AppSettings _settings = AppSettings.Default;

    // 一覧を作ったときの，置いてあるものの印（DatasetLibrary.Signature）．起動の前は null
    private string? _signature;

    // 開いた（または最後に保存した）ファイルに書いてあるゲーム名．データを選んでいないときは，これを書く
    private string? _fileGameName;

    private string? _filePath;
    private string _notice = "";
    private DatasetOption? _selectedDataset;
    private LanguageOption _selectedLanguage;

    /// <summary>画面の各部の裏側を作ってつなぐ．設定とデータは，<see cref="Start"/> で読む．</summary>
    public MainViewModel(PlannerState state, DatasetLibrary library, SettingsStore settings, IconCache icons,
        AppLog log, IDialogs dialogs)
    {
        State = state;
        _library = library;
        _settingsStore = settings;
        _icons = icons;
        _log = log;
        _dialogs = dialogs;
        _selectedLanguage = OptionFor(state.Loc.Language);

        Editor = new EditorViewModel(state);
        RecipeList = new RecipeListViewModel(state,
            (buildingId, recipeId) => Editor.AddMachine(buildingId, recipeId),
            () => Editor.AddManual());
        Balance = new BalanceViewModel(state);
        Editor.RequestManualEdit = node => _dialogs.EditManual(new ManualEditorViewModel(state, node));
        Editor.Notice += text => Notice = text;

        NewCommand = new RelayCommand(NewPlan);
        OpenCommand = new RelayCommand(Open);
        SaveCommand = new RelayCommand(() => Save());
        SaveAsCommand = new RelayCommand(() => SaveAs());
        OpenRecentCommand = new RelayCommand<RecentFileItem>(OpenRecent);
        _undoCommand = new RelayCommand(() => state.History.Undo(), () => state.History.CanUndo);
        _redoCommand = new RelayCommand(() => state.History.Redo(), () => state.History.CanRedo);
        ReloadDatasetsCommand = new RelayCommand(Reload);
        UseSampleCommand = new RelayCommand(UseSample);

        // 各部品が表示を作り直したあとで合わせるように，部品を作ったあとに結び付ける
        state.Refreshed += OnRefreshed;
        state.History.Changed += (_, _) => OnHistoryChanged();
    }

    /// <summary>開いている計画と，選んでいるデータ・言語．</summary>
    public PlannerState State { get; }

    /// <summary>中央の編集面．</summary>
    public EditorViewModel Editor { get; }

    /// <summary>左の一覧．</summary>
    public RecipeListViewModel RecipeList { get; }

    /// <summary>右の収支．</summary>
    public BalanceViewModel Balance { get; }

    /// <summary>窓の題．ファイル名（無ければ「無題」）と未保存の印に，アプリの名前を続ける．</summary>
    public string Title =>
        DocumentName + (State.History.IsDirty ? "*" : "") + TitleSeparator + State.Loc["app.title"];

    /// <summary>開いている計画のファイル（フルパス）．まだ保存していなければ null．</summary>
    public string? FilePath
    {
        get => _filePath;
        private set
        {
            if (Set(ref _filePath, value))
            {
                Raise(nameof(Title));
            }
        }
    }

    /// <summary>下の欄に出す知らせ．無ければ ""．計画が変わると空になる．</summary>
    public string Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    /// <summary>上の一覧のデータセット．</summary>
    public ObservableCollection<DatasetOption> Datasets { get; } = [];

    /// <summary>
    /// 選んでいるデータセット．入れると読み込む．使えないもの・読めないものは選ばず（前のまま），知らせる．
    /// null を入れても何もしない．
    /// </summary>
    public DatasetOption? SelectedDataset
    {
        get => _selectedDataset;
        set
        {
            // 一覧を作り直す間に，画面の ComboBox が null を書いてくる．同じものを書いてきたときは，読み直さない
            if (value is null || value == _selectedDataset)
            {
                return;
            }

            if (!TryUse(value))
            {
                Notice = State.Loc.Format("notice.dataset.unusable", value.Label);

                // 画面の選択を，前のものに戻させる
                Raise();
            }
        }
    }

    /// <summary>使えるデータセットが，一覧に 1 つも無いか．</summary>
    public bool HasNoUsableDataset => !Datasets.Any(option => option.Choice.IsUsable);

    /// <summary>中央に入れ方の案内を出すか．使えるデータが無く，計画に箱が無いとき．</summary>
    public bool ShowsGuide => HasNoUsableDataset && State.Plan.Nodes.IsEmpty;

    /// <summary>選べる言語．</summary>
    public IReadOnlyList<LanguageOption> Languages { get; } =
        [new(UiLanguage.Japanese, "日本語"), new(UiLanguage.English, "English")];

    /// <summary>いまの言語．変えると，画面の文言が変わり，設定に覚える．</summary>
    public LanguageOption SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (value is null || value.Language == _selectedLanguage.Language)
            {
                return;
            }

            ShowLanguage(value.Language);
            RelabelDatasets();
            ChangeSettings(_settings with { Language = Loc.ToCode(value.Language) });
        }
    }

    /// <summary>最近開いたファイル（新しい順）．</summary>
    public ObservableCollection<RecentFileItem> RecentFiles { get; } = [];

    /// <summary>最近開いたファイルがあるか．</summary>
    public bool HasRecentFiles => RecentFiles.Count > 0;

    /// <summary>新規．</summary>
    public ICommand NewCommand { get; }

    /// <summary>開く．</summary>
    public ICommand OpenCommand { get; }

    /// <summary>保存．</summary>
    public ICommand SaveCommand { get; }

    /// <summary>名前を付けて保存．</summary>
    public ICommand SaveAsCommand { get; }

    /// <summary>最近開いたファイルを開く．引数は <see cref="RecentFileItem"/>．</summary>
    public ICommand OpenRecentCommand { get; }

    /// <summary>元に戻す．</summary>
    public ICommand UndoCommand => _undoCommand;

    /// <summary>やり直し．</summary>
    public ICommand RedoCommand => _redoCommand;

    /// <summary>データを読み直す．</summary>
    public ICommand ReloadDatasetsCommand { get; }

    /// <summary>見本のデータを取り出して選ぶ．</summary>
    public ICommand UseSampleCommand { get; }

    /// <summary>設定にあった，窓の位置と大きさ．無ければ null．</summary>
    public WindowPlacement? InitialPlacement { get; private set; }

    /// <summary>起動のときに 1 回呼ぶ．設定を読み，言語とデータセットを選び，<paramref name="fileToOpen"/> があれば開く．</summary>
    /// <param name="fileToOpen">開くファイル．無ければ null．</param>
    public void Start(string? fileToOpen)
    {
        _settings = _settingsStore.Load();
        ShowLanguage(Loc.FromCode(_settings.Language) ?? Loc.FromCulture(CultureInfo.CurrentUICulture));
        InitialPlacement = _settings.Window;
        ShowRecentFiles();

        RebuildDatasets();
        SelectInitialDataset(_settings.LastDatasetFolder);

        if (!string.IsNullOrEmpty(fileToOpen))
        {
            OpenFile(fileToOpen);
        }
    }

    /// <summary>
    /// 計画ファイルを開く（未保存の確認はしない）．開けなければ知らせて，いまの計画・ファイル・未保存の印を変えない．
    /// </summary>
    /// <returns>開けたら true．</returns>
    public bool OpenFile(string path)
    {
        var fullPath = path;
        PlanDocument document;
        try
        {
            fullPath = Path.GetFullPath(path);
            document = PlanFile.Load(fullPath);
        }
        catch (PlanFileException e)
        {
            var key = e.Error switch
            {
                PlanFileError.NewerVersion => "error.open.newer",
                PlanFileError.InvalidContent => "error.open.invalid",
                _ => "error.open.broken",
            };
            _log.Error($"計画を開けません: {fullPath}", e);
            _dialogs.ShowError(State.Loc.Format(key, fullPath));
            return false;
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            _log.Error($"計画を開けません: {fullPath}", e);
            _dialogs.ShowError(State.Loc.Format("error.open.io", fullPath, e.Message));
            return false;
        }

        State.History.Reset(document.Plan);
        FilePath = fullPath;
        _fileGameName = document.DatasetGameName;
        ClearSelection();
        Editor.SetView(document.View);
        Notice = "";
        RememberRecentFile(fullPath);

        // データの知らせは，上で知らせを空にしたあとに入れる
        SelectDatasetFor(document.DatasetGameName);
        return true;
    }

    /// <summary>窓が前に出たときに呼ぶ．置いてあるデータセットが変わっていたら，読み直す．</summary>
    public void OnActivated()
    {
        // 起動の前（一覧をまだ作っていない）は，比べるものが無い
        if (_signature is not null && _library.Signature() != _signature)
        {
            Reload();
        }
    }

    /// <summary>窓を閉じてよいか．未保存なら聞く．</summary>
    public bool CanClose() => ConfirmDiscard();

    /// <summary>設定を書く（閉じるとき）．</summary>
    /// <param name="placement">窓の位置と大きさ．null と，有限でない値のあるものは，前の値を保つ．</param>
    public void SaveSettings(WindowPlacement? placement)
    {
        // 有限でない値（出していない窓の NaN など）がある窓は，null と同じに扱う
        var window = placement is not null && IsFinite(placement) ? placement : _settings.Window;
        ChangeSettings(_settings with { Window = window });
    }

    // 題と未保存の確認に出す名前
    private string DocumentName => FilePath is { } path ? Path.GetFileName(path) : State.Loc["file.untitled"];

    private void OnRefreshed(RefreshReason reason)
    {
        if (reason.HasFlag(RefreshReason.Plan))
        {
            Notice = "";
            Raise(nameof(ShowsGuide));
        }

        if (reason.HasFlag(RefreshReason.Language))
        {
            Raise(nameof(Title));
        }
    }

    // 履歴が変わった（「保存した」の印だけが変わったときも呼ばれる）
    private void OnHistoryChanged()
    {
        Raise(nameof(Title));
        _undoCommand.RaiseCanExecuteChanged();
        _redoCommand.RaiseCanExecuteChanged();
    }

    // ----- 開く・保存 -----

    private void NewPlan()
    {
        if (!ConfirmDiscard())
        {
            return;
        }

        State.History.Reset(Plan.Empty);
        FilePath = null;
        _fileGameName = null;
        ClearSelection();
        Editor.SetView(PlanView.Default);
        Notice = "";
    }

    private void Open()
    {
        if (ConfirmDiscard() && _dialogs.PickOpenFile() is { } path)
        {
            OpenFile(path);
        }
    }

    private void OpenRecent(RecentFileItem? item)
    {
        if (item is null || !ConfirmDiscard())
        {
            return;
        }

        // 開けなくて，ファイルが無ければ，一覧から外す（あるのに開けないだけなら残す）
        if (!OpenFile(item.Path) && !File.Exists(item.Path))
        {
            ForgetRecentFile(item.Path);
        }
    }

    // 未保存なら聞く．先へ進んでよければ true（「保存」は，書けたときだけ）
    private bool ConfirmDiscard()
    {
        if (!State.History.IsDirty)
        {
            return true;
        }

        return _dialogs.ConfirmSave(DocumentName) switch
        {
            SaveChoice.Save => Save(),
            SaveChoice.Discard => true,
            _ => false,
        };
    }

    // 保存先が決まっていなければ聞く．書けたら true
    private bool Save() => FilePath is { } path ? WriteTo(path) : SaveAs();

    private bool SaveAs()
    {
        var suggested = FilePath is { } current
            ? Path.GetFileName(current)
            : State.Loc["file.untitled"] + PlanFile.Extension;
        return _dialogs.PickSaveFile(suggested) is { } path && WriteTo(path);
    }

    // 書けなければ知らせて，何も変えない
    private bool WriteTo(string path)
    {
        var gameName = State.HasDataset ? State.Dataset.GameName : _fileGameName;
        var fullPath = path;
        try
        {
            fullPath = Path.GetFullPath(path);
            PlanFile.Save(fullPath, new PlanDocument(State.Plan, gameName, Editor.GetView()));
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            _log.Error($"計画を保存できません: {fullPath}", e);
            _dialogs.ShowError(State.Loc.Format("error.save.io", fullPath, e.Message));
            return false;
        }

        _fileGameName = gameName;
        FilePath = fullPath;
        State.History.MarkSaved();
        Notice = State.Loc.Format("notice.saved", Path.GetFileName(fullPath));
        RememberRecentFile(fullPath);
        return true;
    }

    // 別の計画にも同じ ID の箱（同じレシピ）があると，前の選択が残るので，空にする
    private void ClearSelection()
    {
        Editor.SelectedNodes.Clear();
        Editor.SelectedLinks.Clear();
    }

    // ----- データセット -----

    // 置いてあるものを見て，一覧を作り直す．選択は，呼んだ側が入れる
    private void RebuildDatasets()
    {
        // 一覧を作る間の変化を見逃さないように，印は先に取る
        _signature = _library.Signature();
        ReplaceDatasets(_library.List());
    }

    // 言語を変えたとき．中身は読み直さず，一覧の文字だけを作り直す．選択は保つ
    private void RelabelDatasets()
    {
        var selected = _selectedDataset?.Choice;
        ReplaceDatasets([.. Datasets.Select(option => option.Choice)]);
        _selectedDataset = Datasets.FirstOrDefault(option => option.Choice == selected);
        Raise(nameof(SelectedDataset));
    }

    private void ReplaceDatasets(IEnumerable<DatasetChoice> choices)
    {
        Datasets.Clear();
        foreach (var choice in choices)
        {
            Datasets.Add(new DatasetOption(choice, DatasetLabels.For(choice, State.Loc)));
        }

        Raise(nameof(HasNoUsableDataset));
        Raise(nameof(ShowsGuide));
    }

    private DatasetOption? FindByFolder(string folder) =>
        Datasets.FirstOrDefault(option => IsSameFolder(option.Choice.FolderPath, folder));

    // データを読んで，選んだことにする．使えないもの・読めないものは，選ばずに false
    private bool TryUse(DatasetOption option)
    {
        if (!option.Choice.IsUsable || _library.Load(option.Choice.FolderPath) is not { } dataset)
        {
            return false;
        }

        _selectedDataset = option;
        State.SetDataset(dataset);
        Raise(nameof(SelectedDataset));
        RememberDataset(option.Choice.FolderPath);
        return true;
    }

    // 最後に使ったもの，駄目なら最初の使えるもの．どれも使えなければ，選ばない
    private void SelectInitialDataset(string? lastFolder)
    {
        foreach (var option in Datasets.OrderByDescending(option => IsSameFolder(option.Choice.FolderPath, lastFolder)))
        {
            if (TryUse(option))
            {
                break;
            }
        }
    }

    // 開いたファイルのゲーム名と同じデータを選ぶ．無ければ，いまの選択のまま知らせる
    private void SelectDatasetFor(string? gameName)
    {
        if (string.IsNullOrEmpty(gameName) || (State.HasDataset && State.Dataset.GameName == gameName))
        {
            return;
        }

        var match = Datasets.FirstOrDefault(option => option.Choice.IsUsable && option.Choice.GameName == gameName);
        if (match is null || !TryUse(match))
        {
            Notice = State.HasDataset
                ? State.Loc.Format("notice.dataset.fallback", gameName, State.Dataset.GameName)
                : State.Loc.Format("notice.dataset.missing", gameName);
        }
    }

    // 絵を忘れ，一覧を作り直して，同じデータを読み直す．無くなった・使えなくなったら，選択なし．計画と履歴は変えない
    private void Reload()
    {
        _icons.Clear();
        var previous = _selectedDataset?.Choice.FolderPath;
        RebuildDatasets();

        var again = previous is null ? null : FindByFolder(previous);
        if (again is null || !TryUse(again))
        {
            _selectedDataset = null;
            State.SetDataset(null);
            Raise(nameof(SelectedDataset));
        }

        Notice = State.Loc["notice.reloaded"];
    }

    private void UseSample()
    {
        if (_library.ExtractSample() is not { } sample)
        {
            _dialogs.ShowError(State.Loc["error.sample"]);
            return;
        }

        RebuildDatasets();
        if (FindByFolder(sample.FolderPath) is not { } option || !TryUse(option))
        {
            // 一覧を作り直したので，画面の選択は入れ直させる
            Raise(nameof(SelectedDataset));
        }
    }

    // ----- 言語・設定 -----

    private LanguageOption OptionFor(UiLanguage language) => Languages.First(option => option.Language == language);

    private void ShowLanguage(UiLanguage language)
    {
        _selectedLanguage = OptionFor(language);
        State.Loc.Language = language;
        Raise(nameof(SelectedLanguage));
    }

    private void ChangeSettings(AppSettings next)
    {
        _settings = next;
        _settingsStore.Save(_settings);
    }

    private void RememberDataset(string folder)
    {
        if (!IsSameFolder(folder, _settings.LastDatasetFolder))
        {
            ChangeSettings(_settings with { LastDatasetFolder = folder });
        }
    }

    private void RememberRecentFile(string fullPath)
    {
        ChangeSettings(_settings.WithRecentFile(fullPath));
        ShowRecentFiles();
    }

    // 設定の文字をそのまま比べる（パスとして読めない文字があるものも外せるように）
    private void ForgetRecentFile(string path)
    {
        var files = _settings.RecentFiles.RemoveAll(file => string.Equals(file, path, StringComparison.OrdinalIgnoreCase));
        ChangeSettings(_settings with { RecentFiles = files });
        ShowRecentFiles();
    }

    private void ShowRecentFiles()
    {
        RecentFiles.Clear();
        foreach (var file in _settings.RecentFiles)
        {
            RecentFiles.Add(new RecentFileItem(file, Path.GetFileName(file)));
        }

        Raise(nameof(HasRecentFiles));
    }

    // フォルダは，フルパスに直し，大文字・小文字を区別せずに比べる．直せないものは，違うとする
    private static bool IsSameFolder(string folder, string? other)
    {
        if (other is null)
        {
            return false;
        }

        try
        {
            return string.Equals(Normalize(folder), Normalize(other), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (IsFileFailure(e))
        {
            return false;
        }

        static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    // ファイルやフォルダを扱うときの失敗（パスとして使えない文字があるときの例外も含む）
    private static bool IsFileFailure(Exception e) =>
        e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static bool IsFinite(WindowPlacement placement) =>
        double.IsFinite(placement.Left) && double.IsFinite(placement.Top)
        && double.IsFinite(placement.Width) && double.IsFinite(placement.Height);
}
