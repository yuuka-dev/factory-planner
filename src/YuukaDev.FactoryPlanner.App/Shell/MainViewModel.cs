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
using YuukaDev.FactoryPlanner.App.Themes;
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

/// <summary>テーマの一覧の 1 件．</summary>
/// <param name="theme">テーマ．</param>
/// <param name="loc">文言．</param>
/// <param name="select">選んだときに呼ぶ．</param>
internal sealed class ThemeOption(ThemeInfo theme, Loc loc, Action<ThemeInfo> select) : ObservableObject
{
    private bool _isSelected;

    /// <summary>テーマ．</summary>
    public ThemeInfo Theme { get; } = theme;

    /// <summary>テーマの名前（いまの言語）．</summary>
    public string Label => loc[Theme.NameKey];

    /// <summary>いま効いているテーマか．</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    /// <summary>このテーマに替える．</summary>
    public ICommand SelectCommand { get; } = new RelayCommand(() => select(theme));

    /// <summary>言語が変わったので，名前を出し直す．</summary>
    public void Relabel() => Raise(nameof(Label));
}

/// <summary>最近開いたファイルの 1 件．</summary>
/// <param name="Path">ファイルの場所．</param>
/// <param name="Label">ファイルの名前．</param>
internal sealed record RecentFileItem(string Path, string Label);

/// <summary>中央に出すページ．計画には保存しない．</summary>
internal enum MainPage
{
    /// <summary>箱と線の編集面．</summary>
    Plan,

    /// <summary>目標の量から組むライン．</summary>
    Chain,

    /// <summary>集落の入力と，要る量．</summary>
    Settlement,
}

/// <summary>
/// 窓の全体の裏側．編集面・左の一覧・右の収支をつなぎ，開く・保存・データの切り替え・言語・設定をまとめる．
/// UI のスレッドからだけ使う．
/// </summary>
internal sealed partial class MainViewModel : ObservableObject
{
    // 題の区切り（U+2014 の長い横棒）
    private const string TitleSeparator = " \u2014 ";

    private readonly DatasetLibrary _library;
    private readonly SettingsStore _settingsStore;
    private readonly IconCache _icons;
    private readonly AppLog _log;
    private readonly CountingDialogs _dialogs;
    private readonly ImportInbox _inbox;
    private readonly RelayCommand _undoCommand;
    private readonly RelayCommand _redoCommand;
    private readonly RelayCommand _arrangeCommand;

    // いまの設定．言語・最後のデータ・最近開いたファイルは，変えたらすぐ書く
    private AppSettings _settings = AppSettings.Default;

    // 一覧を作ったときの，置いてあるものの印（DatasetLibrary.Signature）．起動の前は null
    private string? _signature;

    // 開いた（または最後に保存した）ファイルに書いてあるゲーム名．データを選んでいないときは，これを書く
    private string? _fileGameName;

    // タブの ID ごとの見え方．消したタブのぶんも残す（元に戻したときに戻すため）．新規・開くで空にする
    private readonly Dictionary<string, PlanView> _views = new(StringComparer.Ordinal);

    // いま編集面に見え方を出しているタブの ID
    private string _shownTabId;

    private string? _filePath;
    private string _notice = "";
    private DatasetOption? _selectedDataset;
    private LanguageOption _selectedLanguage;
    private MainPage _page;

    /// <summary>画面の各部の裏側を作ってつなぐ．設定とデータは，<see cref="Start"/> で読む．</summary>
    public MainViewModel(PlannerState state, DatasetLibrary library, SettingsStore settings, IconCache icons,
        AppLog log, IDialogs dialogs)
    {
        State = state;
        _shownTabId = state.ActiveTabId;
        _library = library;
        _settingsStore = settings;
        _icons = icons;
        _log = log;
        _dialogs = new CountingDialogs(dialogs);
        _inbox = new ImportInbox(library.Paths, log);
        _selectedLanguage = OptionFor(state.Loc.Language);
        Themes = [.. AppTheme.All.Select(theme => new ThemeOption(theme, state.Loc, SelectTheme))];
        MarkTheme(AppTheme.Current);

        Editor = new EditorViewModel(state);
        RecipeList = new RecipeListViewModel(state,
            (buildingId, recipeId) => ShowAdded(Editor.AddMachine(buildingId, recipeId)),
            () => ShowAdded(Editor.AddManual()));
        Balance = new BalanceViewModel(state);
        PlanTabs = new PlanTabsViewModel(state);
        Settlement = new SettlementViewModel(state);
        Settlement.Chain.Appended += ShowAppended;
        Chain = new ChainViewModel(state);
        Chain.Results.Appended += ShowAppended;
        ActivateShownPage();
        Editor.RequestManualEdit = node => _dialogs.EditManual(new ManualEditorViewModel(state, node));
        Editor.Notice += text => Notice = text;

        NewCommand = new RelayCommand(NewPlan);
        OpenCommand = new RelayCommand(Open);
        SaveCommand = new RelayCommand(() => Save());
        SaveAsCommand = new RelayCommand(() => SaveAs());
        OpenRecentCommand = new RelayCommand<RecentFileItem>(OpenRecent);
        _undoCommand = new RelayCommand(() => state.History.Undo(), () => state.History.CanUndo);
        _redoCommand = new RelayCommand(() => state.History.Redo(), () => state.History.CanRedo);
        _arrangeCommand = new RelayCommand(Editor.Arrange, () => IsPlanPage && state.Plan.Nodes.Count >= 2);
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

    /// <summary>中央の「集落」のページ．</summary>
    public SettlementViewModel Settlement { get; }

    /// <summary>中央の「ライン」のページ．</summary>
    public ChainViewModel Chain { get; }

    /// <summary>上のタブの帯．</summary>
    public PlanTabsViewModel PlanTabs { get; }

    /// <summary>中央に出しているページ．</summary>
    public MainPage Page
    {
        get => _page;
        set
        {
            if (Set(ref _page, value))
            {
                ActivateShownPage();
                Raise(nameof(IsPlanPage));
                Raise(nameof(IsChainPage));
                Raise(nameof(IsSettlementPage));
                Raise(nameof(ShowsGuide));
                _arrangeCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>「計画」のページか．true を入れると，そのページにする（切り替えの丸いボタンのため）．</summary>
    public bool IsPlanPage
    {
        get => Page == MainPage.Plan;
        set
        {
            if (value)
            {
                Page = MainPage.Plan;
            }
        }
    }

    /// <summary>「ライン」のページか．true を入れると，そのページにする．</summary>
    public bool IsChainPage
    {
        get => Page == MainPage.Chain;
        set
        {
            if (value)
            {
                Page = MainPage.Chain;
            }
        }
    }

    /// <summary>「集落」のページか．true を入れると，そのページにする．</summary>
    public bool IsSettlementPage
    {
        get => Page == MainPage.Settlement;
        set
        {
            if (value)
            {
                Page = MainPage.Settlement;
            }
        }
    }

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

    /// <summary>下の欄に出す知らせ．無ければ ""．計画・選んでいるタブ・言語のどれかが変わると空になる．</summary>
    public string Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    /// <summary>上の一覧のデータセット．</summary>
    public ObservableCollection<DatasetOption> Datasets { get; } = [];

    /// <summary>
    /// 選んでいるデータセット．入れると読み込み，知らせを空にする．使えないもの・読めないものは選ばず（前のまま），知らせる．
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

            if (TryUse(value))
            {
                // 前に選べなかったときの知らせを残さない
                Notice = "";
                CheckImports();
            }
            else
            {
                Notice = State.Loc.Format("notice.dataset.unusable", value.Label);

                // 画面の選択を，前のものに戻させる
                Raise();
            }
        }
    }

    /// <summary>使えるデータセットが，一覧に 1 つも無いか．</summary>
    public bool HasNoUsableDataset => !Datasets.Any(option => option.Choice.IsUsable);

    /// <summary>中央に入れ方の案内を出すか．「計画」のページで，使えるデータが無く，計画が空のとき．</summary>
    public bool ShowsGuide => IsPlanPage && HasNoUsableDataset && IsPlanBlank;

    /// <summary>選べる言語．</summary>
    public IReadOnlyList<LanguageOption> Languages { get; } =
        [.. UiLanguage.All.Select(language => new LanguageOption(language, language.NativeName))];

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

    /// <summary>選べるテーマ．選ぶと，画面の色がその場で替わり，設定に覚える．</summary>
    public IReadOnlyList<ThemeOption> Themes { get; }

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

    /// <summary>選んでいるタブの箱を並べ直す．「計画」のページで，箱が 2 つ以上のときだけ実行できる．</summary>
    public ICommand ArrangeCommand => _arrangeCommand;

    /// <summary>データを読み直す．</summary>
    public ICommand ReloadDatasetsCommand { get; }

    /// <summary>見本のデータを取り出して選ぶ．</summary>
    public ICommand UseSampleCommand { get; }

    /// <summary>設定にあった，窓の位置と大きさ．無ければ null．</summary>
    public WindowPlacement? InitialPlacement { get; private set; }

    /// <summary>
    /// 起動のときに 1 回呼ぶ．設定を読み，言語とデータセットを選び，<paramref name="fileToOpen"/> があれば開いて，
    /// 届いている取り込みを新しいタブにする．
    /// </summary>
    /// <param name="fileToOpen">開くファイル．無ければ null．</param>
    public void Start(string? fileToOpen)
    {
        LogLoadErrors(_log, Texts.LoadErrors);
        _settings = _settingsStore.Load();
        ShowLanguage(Loc.FromCode(_settings.Language) ?? Loc.FromCulture(CultureInfo.CurrentUICulture));
        ShowTheme(AppTheme.Find(_settings.Theme));
        InitialPlacement = _settings.Window;
        ShowRecentFiles();

        RebuildDatasets();
        SelectInitialDataset(_settings.LastDatasetFolder);

        if (!string.IsNullOrEmpty(fileToOpen))
        {
            LoadFile(fileToOpen);
        }

        // 開くと計画を入れ替えるので，取り込みは開いたあと
        CheckImports();
    }

    /// <summary>読めなかった言語のファイルがあれば，ログに残す（その言語は英語で出る）．</summary>
    /// <param name="log">書く先．</param>
    /// <param name="errors">読めなかったファイルごとの 1 行（<see cref="Texts.LoadErrors"/>）．</param>
    internal static void LogLoadErrors(AppLog log, IEnumerable<string> errors)
    {
        foreach (var error in errors)
        {
            log.Error($"言語のファイルが読めません: {error}");
        }
    }

    /// <summary>設定を書く（閉じるとき）．</summary>
    /// <param name="placement">窓の位置と大きさ．null と，有限でない値のあるものは，前の値を保つ．</param>
    public void SaveSettings(WindowPlacement? placement)
    {
        // 有限でない値（出していない窓の NaN など）がある窓は，null と同じに扱う
        var window = placement is { IsFinite: true } ? placement : _settings.Window;
        ChangeSettings(_settings with { Window = window });
    }

    // 左の一覧から箱を足したら，「計画」のページで見せる（ほかのページでは，隠れた編集面に足されて分からない）．
    // 足さなかったとき（手入力の取り消しなど）は，ページを変えない
    private void ShowAdded(string? nodeId)
    {
        if (nodeId is not null)
        {
            Page = MainPage.Plan;
        }
    }

    // 見えていないページの結果の部品は，解かずにおく
    private void ActivateShownPage()
    {
        Chain.Results.IsActive = Page == MainPage.Chain;
        Settlement.Chain.IsActive = Page == MainPage.Settlement;
    }

    // 「計画に入れる」で箱を足したら，「計画」のページで見せる
    private void ShowAppended(IReadOnlyList<string> nodeIds)
    {
        Page = MainPage.Plan;
        Editor.ShowNodes([.. nodeIds]);
    }

    // 計画が空か（箱も線も無く，集落とラインの入力も無い）
    private bool IsPlanBlank => State.Plan.Nodes.IsEmpty && State.Plan.Links.IsEmpty && State.Plan.Settlement.IsEmpty
        && State.Plan.Chain.IsEmpty;

    // 題と未保存の確認に出す名前
    private string DocumentName => FilePath is { } path ? Path.GetFileName(path) : State.Loc["file.untitled"];

    private void OnRefreshed(RefreshReason reason)
    {
        // 箱の数は，編集でもタブの切り替えでも変わる
        _arrangeCommand.RaiseCanExecuteChanged();

        if (reason.HasFlag(RefreshReason.Tab))
        {
            SwitchView();
        }

        if ((reason & (RefreshReason.Plan | RefreshReason.Tab)) != 0)
        {
            Notice = "";
            Raise(nameof(ShowsGuide));
        }

        if (reason.HasFlag(RefreshReason.Language))
        {
            // 前の言語の知らせを残さない
            Notice = "";
            Raise(nameof(Title));
            foreach (var option in Themes)
            {
                option.Relabel();
            }
        }
    }

    // タブが替わった: 出していたタブの見え方を覚えて，新しいタブの見え方を当てる．
    // 編集面は先に知らせを受けて作り直しているが，見え方は前のタブのまま
    private void SwitchView()
    {
        _views[_shownTabId] = Editor.GetView();
        ShowView();
    }

    // 選んでいるタブの見え方（覚えていなければ既定）を，編集面に当てる
    private void ShowView()
    {
        _shownTabId = State.ActiveTabId;
        Editor.SetView(_views.GetValueOrDefault(_shownTabId, PlanView.Default));
    }

    // 履歴が変わった（「保存した」の印だけが変わったときも呼ばれる）
    private void OnHistoryChanged()
    {
        Raise(nameof(Title));
        _undoCommand.RaiseCanExecuteChanged();
        _redoCommand.RaiseCanExecuteChanged();
    }

    // ----- 言語・設定 -----

    private LanguageOption OptionFor(UiLanguage language) => Languages.First(option => option.Language == language);

    private void ShowLanguage(UiLanguage language)
    {
        _selectedLanguage = OptionFor(language);
        AppFont.Apply(language);
        State.Loc.Language = language;
        Raise(nameof(SelectedLanguage));
    }

    // テーマの一覧で選んだ
    private void SelectTheme(ThemeInfo theme)
    {
        if (theme == AppTheme.Current)
        {
            return;
        }

        ShowTheme(theme);
        ChangeSettings(_settings with { Theme = theme.Id });
    }

    private void ShowTheme(ThemeInfo theme)
    {
        AppTheme.Apply(theme);
        MarkTheme(theme);
    }

    private void MarkTheme(ThemeInfo theme)
    {
        foreach (var option in Themes)
        {
            option.IsSelected = option.Theme == theme;
        }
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
}
