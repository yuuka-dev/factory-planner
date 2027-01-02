using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.App.Themes;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// 全体の裏側（開く・保存・データの切り替え・設定）のテスト．置き場所の根は一時フォルダで，窓は <see cref="FakeDialogs"/> が受ける．
/// このファイルは，欄と補助，起動・言語・題・設定・元に戻す・知らせ・閉じる．
/// </summary>
public sealed partial class MainViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly AppPaths _paths;
    private readonly AppLog _log;
    private readonly IconCache _icons = new();
    private readonly FakeDialogs _dialogs = new();

    public MainViewModelTests()
    {
        _paths = new AppPaths(_temp.Path);
        // ログのファイル名は日付つきなので，時刻を固定する（日付をまたいで落ちないように）
        _log = new AppLog(_paths, () => new DateTime(2026, 12, 28, 12, 0, 0));
    }

    public void Dispose() => _temp.Dispose();

    // ----- 起動 -----

    // データセットが 1 つも無ければ，何も選ばず，案内を出す．
    [Fact]
    public void Start_NoDatasets_ShowsGuide()
    {
        var viewModel = Launch();

        Assert.True(viewModel.HasNoUsableDataset);
        Assert.True(viewModel.ShowsGuide);
        Assert.Empty(viewModel.Datasets);
        Assert.Null(viewModel.SelectedDataset);
        Assert.Equal("無題 — Factory Planner", viewModel.Title);
        Assert.False(viewModel.State.HasDataset);
        Assert.Empty(_dialogs.Errors);
        Assert.Empty(_dialogs.ConfirmSaveCalls);
        Assert.Equal(0, _dialogs.PickOpenCalls);
        Assert.Empty(_dialogs.PickSaveCalls);
        Assert.Empty(_dialogs.EditManualCalls);
    }

    // 最後に使ったデータセットが使えれば，それを選ぶ．
    [Fact]
    public void Start_SelectsLastUsed_WhenUsable()
    {
        AddDataset("A-factory");
        var b = AddDataset("B-factory");

        var viewModel = Launch(lastDataset: b);

        Assert.Equal(b, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Equal(b, viewModel.State.Dataset.FolderPath);
    }

    // 最後に使ったデータセットが無ければ，最初の使えるもの（壊れたものは飛ばす）．エラーは出さない．
    [Fact]
    public void Start_LastUsedMissing_FallsBackToFirstUsable()
    {
        AddBrokenDataset("0-bad");
        var a = AddDataset("A-factory");

        var viewModel = Launch(lastDataset: _temp.File("gone"));

        Assert.Equal(a, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Equal(a, viewModel.State.Dataset.FolderPath);
        Assert.Empty(_dialogs.Errors);
    }

    // 設定が壊れていても，既定で起動する．
    [Fact]
    public void Start_SettingsBroken_UsesDefaults()
    {
        File.WriteAllText(_paths.SettingsFile, "{ not json");
        var viewModel = Create();

        viewModel.Start(null);

        Assert.Empty(_dialogs.Errors);
        Assert.Empty(viewModel.RecentFiles);
        Assert.False(viewModel.HasRecentFiles);
    }

    // 言語は，設定のもの．
    [Fact]
    public void Start_LanguageFromSettings()
    {
        WriteSettings(new AppSettings("en", null, [], null));
        var viewModel = Create();

        viewModel.Start(null);

        Assert.Equal(UiLanguage.English, viewModel.State.Loc.Language);
        Assert.Equal("English", viewModel.SelectedLanguage.Label);
        Assert.Equal("Untitled — Factory Planner", viewModel.Title);
    }

    // 言語の一覧は 22 個で，その言語での名前を出す．
    [Fact]
    public void Languages_ListsAll22_WithNativeNames()
    {
        var viewModel = Create();

        Assert.Equal(22, viewModel.Languages.Count);
        Assert.Equal(UiLanguage.All, viewModel.Languages.Select(option => option.Language));
        Assert.All(viewModel.Languages, option => Assert.Equal(option.Language.NativeName, option.Label));
    }

    // 設定の言語を知らなければ，落ちずに，OS の表示の言語で始める．
    [Fact]
    public void Start_UnknownLanguageInSettings_UsesTheUiCulture()
    {
        WriteSettings(new AppSettings("xx", null, [], null));
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-CA");
            var viewModel = Create();

            viewModel.Start(null);

            Assert.Equal("fr", viewModel.State.Loc.Language.Code);
            Assert.Equal("fr", viewModel.SelectedLanguage.Language.Code);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // 選んだ言語は設定に覚え，次の起動もその言語になる．
    [Fact]
    public void SelectLanguage_IsRemembered_ForTheNextStart()
    {
        WriteSettings(new AppSettings("ja", null, [], null));
        var viewModel = Create();
        viewModel.Start(null);

        viewModel.SelectedLanguage = viewModel.Languages.Single(option => option.Language.Code == "de");

        Assert.Equal("de", new SettingsStore(_paths, _log).Load().Language);

        var next = Create();
        next.Start(null);

        Assert.Equal("de", next.State.Loc.Language.Code);
        Assert.Equal("Deutsch", next.SelectedLanguage.Label);
    }

    // 設定に言語が無ければ，OS の表示の言語から選ぶ（合うものが無ければ英語）．
    [Theory]
    [InlineData("ja-JP", "ja")]
    [InlineData("en-US", "en")]
    [InlineData("de-DE", "de")]
    [InlineData("zh-TW", "zh-Hant")]
    [InlineData("fi-FI", "en")]
    public void Start_NoLanguageInSettings_UsesTheUiCulture(string culture, string code)
    {
        var expected = UiLanguage.FromCode(code)!;
        WriteSettings(new AppSettings(null, null, [], null));
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var viewModel = Create();

            viewModel.Start(null);

            Assert.Equal(expected, viewModel.State.Loc.Language);
            Assert.Equal(expected, viewModel.SelectedLanguage.Language);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // 起動の引数のファイルを開く．
    [Fact]
    public void Start_WithFile_OpensIt()
    {
        AddDataset("A-factory");
        var path = PlanFileWith("a.fplan");

        var viewModel = Launch(fileToOpen: path);

        Assert.Equal(path, viewModel.FilePath);
        Assert.Single(viewModel.State.Plan.Nodes);
        Assert.Equal("a.fplan — Factory Planner", viewModel.Title);
    }

    // 起動の引数のファイルが無ければ，知らせて，空の計画で始める．
    [Fact]
    public void Start_WithMissingFile_ShowsError_StartsEmpty()
    {
        var viewModel = Launch(fileToOpen: _temp.File("nothing.fplan"));

        Assert.Contains("ファイルを開けません", Assert.Single(_dialogs.Errors));
        Assert.Empty(viewModel.State.Plan.Nodes);
        Assert.Null(viewModel.FilePath);
    }

    // ----- 題と知らせ -----

    // 題は，ファイル名と未保存の印．
    [Fact]
    public void Title_ShowsFileNameAndDirtyMark()
    {
        AddDataset("A-factory");
        var viewModel = Launch();

        AddBox(viewModel);
        Assert.Equal("無題* — Factory Planner", viewModel.Title);

        _dialogs.NextSaveFile = _temp.File("a.fplan");
        viewModel.SaveCommand.Execute(null);
        Assert.Equal("a.fplan — Factory Planner", viewModel.Title);

        AddBox(viewModel);
        Assert.Equal("a.fplan* — Factory Planner", viewModel.Title);
    }

    // 画面が読み直すための知らせ（PropertyChanged）が上がる．
    [Fact]
    public void Changes_RaisePropertyChanged()
    {
        AddDataset("A-factory");
        var viewModel = Launch();
        var raised = RaisedNames(viewModel);

        AddBox(viewModel);
        Assert.Contains(nameof(MainViewModel.Title), raised);
        Assert.Contains(nameof(MainViewModel.ShowsGuide), raised);

        raised.Clear();
        _dialogs.NextSaveFile = _temp.File("a.fplan");
        viewModel.SaveCommand.Execute(null);
        Assert.Contains(nameof(MainViewModel.FilePath), raised);
        Assert.Contains(nameof(MainViewModel.Title), raised);
        Assert.Contains(nameof(MainViewModel.Notice), raised);
        Assert.Contains(nameof(MainViewModel.HasRecentFiles), raised);

        raised.Clear();
        viewModel.SelectedLanguage = viewModel.Languages[1];
        Assert.Contains(nameof(MainViewModel.Title), raised);
        Assert.Contains(nameof(MainViewModel.SelectedLanguage), raised);
        Assert.Contains(nameof(MainViewModel.SelectedDataset), raised);
    }

    // ----- 元に戻す -----

    // 元に戻す・やり直しの命令は，履歴に合わせて使えるようになる．
    [Fact]
    public void UndoRedo_Commands_FollowHistory()
    {
        var viewModel = Launch();
        var changed = 0;
        viewModel.UndoCommand.CanExecuteChanged += (_, _) => changed++;
        Assert.False(viewModel.UndoCommand.CanExecute(null));
        Assert.False(viewModel.RedoCommand.CanExecute(null));

        AddBox(viewModel);
        Assert.True(viewModel.UndoCommand.CanExecute(null));
        Assert.True(changed > 0);

        viewModel.UndoCommand.Execute(null);
        Assert.Empty(viewModel.State.Plan.Nodes);
        Assert.True(viewModel.RedoCommand.CanExecute(null));

        viewModel.RedoCommand.Execute(null);
        Assert.Single(viewModel.State.Plan.Nodes);
    }

    // ----- 言語・知らせ・手入力・一覧 -----

    // 言語を変えると，題・データの一覧の文字・設定が変わる．選択は保つ．
    [Fact]
    public void Language_Change_UpdatesLabelsTitleAndSettings()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();

        viewModel.SelectedLanguage = viewModel.Languages.Single(option => option.Language == UiLanguage.English);

        Assert.Equal("Untitled — Factory Planner", viewModel.Title);
        Assert.StartsWith("見本の工場 (mods: 1", Assert.Single(viewModel.Datasets).Label);
        Assert.Equal(a, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.StartsWith("見本の工場 (mods: 1", viewModel.SelectedDataset?.Label);
        Assert.Equal("en", ReadSettings().Language);
    }

    // 編集面の知らせは下の欄に出て，計画が変わると消える．
    [Fact]
    public void Notice_FromEditor_IsShown_ThenClearedOnPlanChange()
    {
        AddDataset("A-factory");
        var viewModel = Launch();
        DrawOutputToOutput(viewModel);
        Assert.Equal("出口から入口へつないでください．", viewModel.Notice);

        AddBox(viewModel);
        Assert.Equal("", viewModel.Notice);
    }

    // 言語を切り替えたら，前の言語の知らせは消す．
    [Fact]
    public void Language_Change_ClearsNotice()
    {
        AddDataset("A-factory");
        var viewModel = Launch();
        DrawOutputToOutput(viewModel);
        Assert.Equal("出口から入口へつないでください．", viewModel.Notice);

        viewModel.SelectedLanguage = viewModel.Languages.Single(option => option.Language == UiLanguage.English);

        Assert.Equal("", viewModel.Notice);
    }

    // 手入力の箱は，窓の結果で足す．
    [Fact]
    public void ManualEdit_GoesThroughDialogs()
    {
        AddDataset("A-factory");
        var viewModel = Launch();
        _dialogs.NextManualEdit = new ManualEdit("買う", [], [new ManualItem("Sample_Ore", 60m)]);

        viewModel.RecipeList.AddManualCommand.Execute(null);

        Assert.Equal("手入力", Assert.Single(_dialogs.EditManualCalls).Title);
        Assert.Equal("買う", Assert.IsType<ManualNode>(Assert.Single(viewModel.State.Plan.Nodes)).Title);
    }

    // 左の一覧から足すと，機械の箱が足される．
    [Fact]
    public void AddFromRecipeList_AddsMachineNode()
    {
        AddDataset("A-factory");
        var viewModel = Launch();

        viewModel.RecipeList.AddCommand.Execute(viewModel.RecipeList.Rows[0]);

        var node = Assert.IsType<MachineNode>(Assert.Single(viewModel.State.Plan.Nodes));
        Assert.Equal("SampleSmelter", node.BuildingId);
    }

    // ----- 整列 -----

    // 「整列」は，「計画」のページで，選んでいるタブの箱が 2 つ以上のときだけ押せる．
    [Fact]
    public void Arrange_CanExecute_OnlyOnThePlanPageWithTwoBoxes()
    {
        var viewModel = Launch();
        var command = viewModel.ArrangeCommand;
        Assert.False(command.CanExecute(null));

        AddBox(viewModel);
        Assert.False(command.CanExecute(null));

        AddBox(viewModel);
        Assert.True(command.CanExecute(null));

        viewModel.Page = MainPage.Chain;
        Assert.False(command.CanExecute(null));

        viewModel.Page = MainPage.Plan;
        Assert.True(command.CanExecute(null));

        var first = viewModel.State.ActiveTabId;
        viewModel.State.AddTab("食料");
        Assert.False(command.CanExecute(null));

        viewModel.State.SelectTab(first);
        Assert.True(command.CanExecute(null));
    }

    // 箱を足した・ページを替えた・タブを替えたときに，押せるかを出し直す．
    [Fact]
    public void Arrange_RaisesCanExecuteChanged()
    {
        var viewModel = Launch();
        var first = viewModel.State.ActiveTabId;
        var second = viewModel.State.AddTab("食料");
        viewModel.State.SelectTab(first);
        AddBox(viewModel);
        var seen = new List<bool>();    // 知らせを受けた時点で，押せたか
        viewModel.ArrangeCommand.CanExecuteChanged += (_, _) => seen.Add(viewModel.ArrangeCommand.CanExecute(null));

        AssertSeen(true, () => AddBox(viewModel));
        AssertSeen(false, () => viewModel.Page = MainPage.Chain);
        AssertSeen(true, () => viewModel.Page = MainPage.Plan);
        AssertSeen(false, () => viewModel.State.SelectTab(second));
        AssertSeen(true, () => viewModel.State.SelectTab(first));

        void AssertSeen(bool expected, Action action)
        {
            seen.Clear();
            action();
            Assert.Contains(expected, seen);
        }
    }

    // 「整列」を実行すると箱が動き，元に戻す 1 回で戻る．
    [Fact]
    public void Arrange_MovesBoxes_AndUndoRestores()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        AddBox(viewModel);
        viewModel.State.Apply(Plans.Link(viewModel.State.Plan, "n1", "n2", "Sample_Plate"));
        var before = viewModel.State.Plan.Nodes.ToList();

        viewModel.ArrangeCommand.Execute(null);

        Assert.Equal([(0, 0), (340, 0)], viewModel.State.Plan.Nodes.Select(node => (node.X, node.Y)));

        viewModel.UndoCommand.Execute(null);

        Assert.Equal(before, viewModel.State.Plan.Nodes);
    }

    // ----- 閉じる -----

    // 変更が無ければ，聞かずに閉じてよい．
    [Fact]
    public void CanClose_Clean_IsTrue_WithoutAsking()
    {
        var viewModel = Launch();

        Assert.True(viewModel.CanClose());
        Assert.Empty(_dialogs.ConfirmSaveCalls);
    }

    // 未保存で「取消」なら閉じない．
    [Fact]
    public void CanClose_Dirty_Cancel_IsFalse()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveChoice = SaveChoice.Cancel;

        Assert.False(viewModel.CanClose());
    }

    // 「保存しない」なら閉じてよい．
    [Fact]
    public void CanClose_Dirty_Discard_IsTrue()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveChoice = SaveChoice.Discard;

        Assert.True(viewModel.CanClose());
    }

    // 「保存」で保存できなければ（保存先の指定を取り消したら），閉じない．
    [Fact]
    public void CanClose_Dirty_SaveFails_IsFalse()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveChoice = SaveChoice.Save;
        _dialogs.NextSaveFile = null;

        Assert.False(viewModel.CanClose());
    }

    // ----- 窓の位置の設定 -----

    // 閉じるときの窓の位置と大きさを書き，次の起動で読む．
    [Fact]
    public void SaveSettings_WritesPlacement_AndNextStartReadsIt()
    {
        var viewModel = Launch();

        viewModel.SaveSettings(new WindowPlacement(10, 20, 1200, 800, false));

        var next = Create();
        next.Start(null);
        Assert.Equal(new WindowPlacement(10, 20, 1200, 800, false), next.InitialPlacement);
    }

    // 窓の値が無いときは，前の値を保つ．
    [Fact]
    public void SaveSettings_NullPlacement_KeepsPrevious()
    {
        var viewModel = Launch();
        viewModel.SaveSettings(new WindowPlacement(10, 20, 1200, 800, false));

        viewModel.SaveSettings(null);

        Assert.Equal(new WindowPlacement(10, 20, 1200, 800, false), ReadSettings().Window);
    }

    // 有限でない値のある窓は，無いときと同じに扱う（前の値を保つ）．
    [Theory]
    [InlineData(double.NaN, 20, 1200, 800)]
    [InlineData(10, double.PositiveInfinity, 1200, 800)]
    [InlineData(10, 20, double.NaN, 800)]
    [InlineData(10, 20, 1200, double.NegativeInfinity)]
    public void SaveSettings_NonFinitePlacement_KeepsPrevious(double left, double top, double width, double height)
    {
        var viewModel = Launch();
        viewModel.SaveSettings(new WindowPlacement(10, 20, 1200, 800, false));

        viewModel.SaveSettings(new WindowPlacement(left, top, width, height, false));

        Assert.Equal(new WindowPlacement(10, 20, 1200, 800, false), ReadSettings().Window);
    }

    // ----- 補助 -----

    // データセットの置き場所に見本を写す．gameName を渡すと，写しのゲーム名を書き換える．
    private string AddDataset(string folderName, string? gameName = null)
    {
        var folder = SampleData.CopyTo(_paths.DatasetsRoot, folderName);
        if (gameName is not null)
        {
            Rewrite(folder, "見本の工場", gameName);
        }

        return folder;
    }

    // 読めないデータセット
    private string AddBrokenDataset(string folderName)
    {
        var folder = Path.Combine(_paths.DatasetsRoot, folderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, DatasetFields.FileName), "not json");
        return folder;
    }

    // 写したデータセットの中の文字を置き換える．
    private static void Rewrite(string datasetFolder, string before, string after)
    {
        var file = Path.Combine(datasetFolder, DatasetFields.FileName);
        File.WriteAllText(file, File.ReadAllText(file).Replace(before, after, StringComparison.Ordinal));
    }

    private MainViewModel Create() => new(new PlannerState(new Loc()), new DatasetLibrary(_paths, _log),
        new SettingsStore(_paths, _log), _icons, _log, _dialogs);

    // ----- テーマ -----

    // 設定に無ければダーク．一覧は 4 つで，名前はいまの言語．選んだものに印が付く．
    [Fact]
    public void Themes_ListAll_DarkByDefault()
    {
        try
        {
            var viewModel = Launch();

            Assert.Equal(["ダーク", "ホワイト", "メンヘラピンク", "地雷系"], viewModel.Themes.Select(option => option.Label));
            Assert.Equal(["dark"], viewModel.Themes.Where(option => option.IsSelected).Select(option => option.Theme.Id));
            Assert.Equal(AppTheme.Default, AppTheme.Current);

            viewModel.SelectedLanguage = viewModel.Languages.Single(option => option.Language == UiLanguage.English);
            Assert.Equal(["Dark", "White", "Menhera Pink", "Jirai"], viewModel.Themes.Select(option => option.Label));
        }
        finally
        {
            AppTheme.Apply(AppTheme.Default);
        }
    }

    // 選ぶと，その場で効き，印が移り，設定に覚える．同じものを選び直しても，設定は書き直さない．
    [Fact]
    public void SelectTheme_Applies_Marks_AndRemembers()
    {
        try
        {
            var viewModel = Launch();
            var jirai = viewModel.Themes.Single(option => option.Theme.Id == "jirai");
            var raised = new List<string?>();
            jirai.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

            jirai.SelectCommand.Execute(null);

            Assert.Equal("jirai", AppTheme.Current.Id);
            Assert.Equal(["jirai"], viewModel.Themes.Where(option => option.IsSelected).Select(option => option.Theme.Id));
            Assert.Equal([nameof(ThemeOption.IsSelected)], raised);
            Assert.Equal("jirai", ReadSettings().Theme);
            // ほかの設定は，そのまま
            Assert.Equal("ja", ReadSettings().Language);

            File.Delete(_paths.SettingsFile);
            jirai.SelectCommand.Execute(null);
            Assert.False(File.Exists(_paths.SettingsFile));
        }
        finally
        {
            AppTheme.Apply(AppTheme.Default);
        }
    }

    // 設定に覚えたテーマで起動する．
    [Fact]
    public void Start_AppliesTheRememberedTheme()
    {
        try
        {
            WriteSettings(new AppSettings("ja", null, [], null) { Theme = "menhera-pink" });
            var viewModel = Create();

            viewModel.Start(null);

            Assert.Equal("menhera-pink", AppTheme.Current.Id);
            Assert.Equal(["menhera-pink"], viewModel.Themes.Where(option => option.IsSelected).Select(option => option.Theme.Id));
            // 言語を替えても，テーマは設定に残る
            viewModel.SelectedLanguage = viewModel.Languages.Single(option => option.Language == UiLanguage.English);
            Assert.Equal("menhera-pink", ReadSettings().Theme);
        }
        finally
        {
            AppTheme.Apply(AppTheme.Default);
        }
    }

    // 日本語の設定を書いて，起動する．
    private MainViewModel Launch(string? lastDataset = null, string? fileToOpen = null)
    {
        WriteSettings(new AppSettings("ja", lastDataset, [], null));
        var viewModel = Create();
        viewModel.Start(fileToOpen);
        return viewModel;
    }

    private void WriteSettings(AppSettings settings) => new SettingsStore(_paths, _log).Save(settings);

    private AppSettings ReadSettings() => new SettingsStore(_paths, _log).Load();

    // 左の一覧から箱を足したら，隠れた編集面ではなく「計画」のページで見せる．手入力の取り消しでは，ページを変えない．
    [Fact]
    public void AddFromLeftList_SwitchesToThePlanPage()
    {
        AddDataset("A-factory");
        var viewModel = Launch();
        viewModel.IsSettlementPage = true;

        viewModel.RecipeList.AddManualCommand.Execute(null);

        Assert.Equal(MainPage.Settlement, viewModel.Page);
        Assert.Single(_dialogs.EditManualCalls);

        viewModel.RecipeList.AddCommand.Execute(viewModel.RecipeList.Rows[0]);

        Assert.Equal(MainPage.Plan, viewModel.Page);
        Assert.Single(viewModel.State.Plan.Nodes);
    }

    // 炉の箱 1 つの計画
    private static Plan OneSmelter() => Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre").Plan;

    // 編集面で炉と鋳型を足し，出口から出口へ線を引く（つなげない知らせが出る）．データを選んでから呼ぶ．
    private static void DrawOutputToOutput(MainViewModel viewModel)
    {
        viewModel.Editor.AddMachine("SampleSmelter", "SampleSmeltOre");
        viewModel.Editor.AddMachine("SampleCaster", "SampleCastPlate");
        var from = viewModel.Editor.Nodes[0].Outputs.First(port => port.ProductId == "Sample_Melt");
        var to = viewModel.Editor.Nodes[1].Outputs.First();

        viewModel.Editor.Pending.StartedCommand.Execute(from);
        viewModel.Editor.Pending.CompletedCommand.Execute(to);
    }

    // 鋳型の箱を 1 つ足す（データを選んでいなくても足せる）．
    private static void AddBox(MainViewModel viewModel) =>
        viewModel.State.Apply(Plans.Machine(viewModel.State.Plan, "SampleCaster", "SampleCastPlate").Plan);

    // 計画ファイルを作る．
    private string PlanFileWith(string name, string? gameName = "見本の工場", PlanView? view = null, Plan? plan = null)
    {
        var path = _temp.File(name);
        PlanFile.Save(path, new PlanDocument(plan ?? OneSmelter(), gameName, view ?? PlanView.Default));
        return path;
    }

    private static DatasetOption Option(MainViewModel viewModel, string folder) =>
        viewModel.Datasets.Single(option => option.Choice.FolderPath == folder);

    private static List<string?> RaisedNames(MainViewModel viewModel)
    {
        var names = new List<string?>();
        viewModel.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        return names;
    }
}
