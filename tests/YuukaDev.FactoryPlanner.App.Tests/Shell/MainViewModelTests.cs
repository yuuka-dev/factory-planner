using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// 全体の裏側（開く・保存・データの切り替え・設定）のテスト．置き場所の根は一時フォルダで，窓は <see cref="FakeDialogs"/> が受ける．
/// </summary>
public sealed class MainViewModelTests : IDisposable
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

    // 設定に言語が無ければ，OS の表示の言語から選ぶ（ja は日本語，ほかは英語）．
    [Theory]
    [InlineData("ja-JP", UiLanguage.Japanese)]
    [InlineData("en-US", UiLanguage.English)]
    [InlineData("de-DE", UiLanguage.English)]
    public void Start_NoLanguageInSettings_UsesTheUiCulture(string culture, UiLanguage expected)
    {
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

    // ----- データセットの選び直し -----

    // 選ぶと読み込み，最後に使ったデータセットとして覚える．
    [Fact]
    public void SelectDataset_LoadsIt_AndRemembers()
    {
        AddDataset("A-factory");
        var b = AddDataset("B-factory");
        var viewModel = Launch();

        viewModel.SelectedDataset = Option(viewModel, b);

        Assert.Equal(b, viewModel.State.Dataset.FolderPath);
        Assert.Equal(b, ReadSettings().LastDatasetFolder);
    }

    // 使えないものは選ばず，知らせる．画面の選択を戻すために，PropertyChanged は上げる．
    [Fact]
    public void SelectDataset_Unusable_KeepsCurrent_AndNotices()
    {
        var bad = AddBrokenDataset("0-bad");
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        var raised = RaisedNames(viewModel);

        viewModel.SelectedDataset = Option(viewModel, bad);

        Assert.Equal(a, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Equal(a, viewModel.State.Dataset.FolderPath);
        Assert.StartsWith("このデータは使えません", viewModel.Notice);
        Assert.Contains(nameof(MainViewModel.SelectedDataset), raised);
        Assert.Equal(a, ReadSettings().LastDatasetFolder);
    }

    // 使えないものを選んだ知らせは，使えるものを選び直すと消える．
    [Fact]
    public void SelectDataset_Usable_ClearsTheUnusableNotice()
    {
        var bad = AddBrokenDataset("0-bad");
        var a = AddDataset("A-factory");
        var b = AddDataset("B-factory");
        var viewModel = Launch(lastDataset: a);

        viewModel.SelectedDataset = Option(viewModel, bad);
        Assert.StartsWith("このデータは使えません", viewModel.Notice);

        viewModel.SelectedDataset = Option(viewModel, b);

        Assert.Equal(b, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Equal("", viewModel.Notice);
    }

    // 一覧では使えても，読めなければ選ばない（一覧を作ったあとで消えた場合など）．
    [Fact]
    public void SelectDataset_LoadFails_KeepsCurrent_AndNotices()
    {
        var a = AddDataset("A-factory");
        var b = AddDataset("B-factory");
        var viewModel = Launch();
        var option = Option(viewModel, b);
        Directory.Delete(b, recursive: true);
        var raised = RaisedNames(viewModel);

        viewModel.SelectedDataset = option;

        Assert.Equal(a, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Equal(a, viewModel.State.Dataset.FolderPath);
        Assert.StartsWith("このデータは使えません", viewModel.Notice);
        Assert.Contains(nameof(MainViewModel.SelectedDataset), raised);
    }

    // データを選び直しても，計画と未保存の印はそのまま．
    [Fact]
    public void SelectDataset_KeepsPlanAndDirty()
    {
        AddDataset("A-factory");
        var b = AddDataset("B-factory");
        var viewModel = Launch();
        AddBox(viewModel);
        var plan = viewModel.State.Plan;

        viewModel.SelectedDataset = Option(viewModel, b);

        Assert.Same(plan, viewModel.State.Plan);
        Assert.True(viewModel.State.History.IsDirty);
    }

    // 画面の ComboBox が null を書いてきても，何もしない．
    [Fact]
    public void SelectDataset_Null_IsIgnored()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();

        viewModel.SelectedDataset = null;

        Assert.Equal(a, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.True(viewModel.State.HasDataset);
    }

    // ----- 題と保存 -----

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

    // 初めての保存は，保存先を聞いて書き，未保存の印を消す．データのゲーム名と表示位置も書く．
    [Fact]
    public void Save_Untitled_AsksPath_Writes_ClearsDirty()
    {
        AddDataset("A-factory");
        var viewModel = Launch();
        AddBox(viewModel);
        viewModel.Editor.SetView(new PlanView(120, -40, 0.5));
        var path = _temp.File("a.fplan");
        _dialogs.NextSaveFile = path;

        viewModel.SaveCommand.Execute(null);

        Assert.True(File.Exists(path));
        Assert.Equal(["無題.fplan"], _dialogs.PickSaveCalls);
        Assert.False(viewModel.State.History.IsDirty);
        Assert.Equal("保存しました: a.fplan", viewModel.Notice);
        Assert.Equal(path, viewModel.RecentFiles[0].Path);
        Assert.Equal("a.fplan", viewModel.RecentFiles[0].Label);
        var document = PlanFile.Load(path);
        Assert.Equal("見本の工場", document.DatasetGameName);
        Assert.Equal(new PlanView(120, -40, 0.5), document.View);
    }

    // 保存先が決まっていれば，聞かずに書く．
    [Fact]
    public void Save_Titled_DoesNotAsk()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveFile = _temp.File("a.fplan");
        viewModel.SaveCommand.Execute(null);
        AddBox(viewModel);

        viewModel.SaveCommand.Execute(null);

        Assert.Single(_dialogs.PickSaveCalls);
        Assert.False(viewModel.State.History.IsDirty);
        Assert.Equal(2, PlanFile.Load(_temp.File("a.fplan")).Plan.Nodes.Count);
    }

    // 2 回目の保存はファイルの名前が変わらないが，題の知らせは上がる（未保存の印が消えるため）．
    [Fact]
    public void Save_Twice_RaisesTitleEachTime()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveFile = _temp.File("a.fplan");
        viewModel.SaveCommand.Execute(null);
        AddBox(viewModel);
        var raised = RaisedNames(viewModel);

        viewModel.SaveCommand.Execute(null);

        Assert.Contains(nameof(MainViewModel.Title), raised);
        Assert.Equal("a.fplan — Factory Planner", viewModel.Title);
    }

    // 保存先の場所に使えない文字があっても，落ちずに知らせて，未保存の印を保つ．
    [Fact]
    public void Save_UnusablePath_ShowsError_KeepsDirty()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveFile = _temp.File("a\0.fplan");

        viewModel.SaveCommand.Execute(null);

        Assert.Single(_dialogs.Errors);
        Assert.True(viewModel.State.History.IsDirty);
        Assert.Null(viewModel.FilePath);
    }

    // 保存先の指定を取り消したら，何も変えない．
    [Fact]
    public void Save_PickCancelled_KeepsDirty()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveFile = null;

        viewModel.SaveCommand.Execute(null);

        Assert.Empty(Directory.EnumerateFiles(_temp.Path, "*.fplan", SearchOption.AllDirectories));
        Assert.True(viewModel.State.History.IsDirty);
        Assert.Null(viewModel.FilePath);
    }

    // 保存できなければ，知らせて，ログに書き，計画と未保存の印を保つ．
    [Fact]
    public void Save_Fails_ShowsError_KeepsDirtyAndPlan()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        var plan = viewModel.State.Plan;
        var folder = _temp.File("a.fplan");
        Directory.CreateDirectory(folder);
        _dialogs.NextSaveFile = folder;

        viewModel.SaveCommand.Execute(null);

        Assert.Contains("保存できません", Assert.Single(_dialogs.Errors));
        Assert.True(viewModel.State.History.IsDirty);
        Assert.Same(plan, viewModel.State.Plan);
        Assert.Null(viewModel.FilePath);
        Assert.Empty(viewModel.RecentFiles);
        Assert.Contains(folder, File.ReadAllText(_log.CurrentFile));
    }

    // 名前を付けて保存すると，以後はその名前になる．
    [Fact]
    public void SaveAs_ChangesFilePath()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveFile = _temp.File("a.fplan");
        viewModel.SaveCommand.Execute(null);
        _dialogs.NextSaveFile = _temp.File("b.fplan");

        viewModel.SaveAsCommand.Execute(null);

        Assert.Equal(_temp.File("b.fplan"), viewModel.FilePath);
        Assert.Equal("a.fplan", _dialogs.PickSaveCalls[1]);
        Assert.True(File.Exists(_temp.File("a.fplan")));
        Assert.True(File.Exists(_temp.File("b.fplan")));
    }

    // データに無い機械・知らない種類の箱・その線・表示位置は，保存してもそのまま残る．
    [Fact]
    public void Save_KeepsMissingNodes()
    {
        AddDataset("A-factory");
        const string json = """
            {"formatVersion":1,"dataset":{"gameName":"見本の工場"},"view":{"x":120,"y":-40,"zoom":0.5},"nodes":[{"id":"n1","kind":"machine","building":"Nope","recipe":"NopeRecipe","count":3,"x":0,"y":0},{"id":"n2","kind":"group","x":40,"y":60,"label":"まとめ"},{"id":"n3","kind":"machine","building":"SampleCaster","recipe":"SampleCastPlate","count":1,"x":300,"y":0}],"links":[{"from":{"node":"n1","product":"Sample_Melt"},"to":{"node":"n3","product":"Sample_Melt"}}]}
            """;
        var path = _temp.File("a.fplan");
        PlanFile.Save(path, PlanFile.Deserialize(json));
        var before = File.ReadAllText(path);
        var viewModel = Launch();

        Assert.True(viewModel.OpenFile(path));
        viewModel.SaveCommand.Execute(null);

        Assert.Equal(before, File.ReadAllText(path));
        Assert.Empty(_dialogs.Errors);
        Assert.Empty(_dialogs.PickSaveCalls);
    }

    // データを選んでいなければ，開いたファイルに書いてあったゲーム名を保つ．
    [Fact]
    public void Save_NoDataset_KeepsFileGameName()
    {
        var path = PlanFileWith("a.fplan", gameName: "どこかの工場");
        var viewModel = Launch();
        Assert.True(viewModel.OpenFile(path));

        viewModel.SaveCommand.Execute(null);

        Assert.Equal("どこかの工場", PlanFile.Load(path).DatasetGameName);
    }

    // 保存したあとにデータが無くなっても，保存したときのゲーム名を保つ（ファイルの中身を黙って消さない）．
    [Fact]
    public void Save_AfterDatasetGone_KeepsSavedGameName()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveFile = _temp.File("a.fplan");
        viewModel.SaveCommand.Execute(null);
        Directory.Delete(a, recursive: true);
        viewModel.ReloadDatasetsCommand.Execute(null);
        AddBox(viewModel);

        viewModel.SaveCommand.Execute(null);

        Assert.Equal("見本の工場", PlanFile.Load(_temp.File("a.fplan")).DatasetGameName);
    }

    // ----- 開く -----

    // 未保存で「取消」なら，開くファイルも聞かず，何も変えない．
    [Fact]
    public void Open_Dirty_Cancel_KeepsEverything()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        var plan = viewModel.State.Plan;
        _dialogs.NextSaveChoice = SaveChoice.Cancel;

        viewModel.OpenCommand.Execute(null);

        Assert.Equal(0, _dialogs.PickOpenCalls);
        Assert.Same(plan, viewModel.State.Plan);
    }

    // 「保存しない」なら，そのまま開く．
    [Fact]
    public void Open_Dirty_Discard_Opens()
    {
        var path = PlanFileWith("a.fplan");
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveChoice = SaveChoice.Discard;
        _dialogs.NextOpenFile = path;

        viewModel.OpenCommand.Execute(null);

        Assert.Equal(path, viewModel.FilePath);
        Assert.False(viewModel.State.History.IsDirty);
        Assert.Equal(["無題"], _dialogs.ConfirmSaveCalls);
    }

    // 「保存」なら，保存してから開く．
    [Fact]
    public void Open_Dirty_Save_SavesThenOpens()
    {
        var other = PlanFileWith("b.fplan");
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveFile = _temp.File("a.fplan");
        viewModel.SaveCommand.Execute(null);
        AddBox(viewModel);
        _dialogs.NextSaveChoice = SaveChoice.Save;
        _dialogs.NextOpenFile = other;

        viewModel.OpenCommand.Execute(null);

        Assert.Equal(2, PlanFile.Load(_temp.File("a.fplan")).Plan.Nodes.Count);
        Assert.Equal(other, viewModel.FilePath);
        Assert.Equal(["a.fplan"], _dialogs.ConfirmSaveCalls);
    }

    // 保存できなければ（保存先の指定を取り消したら），開かない．
    [Fact]
    public void Open_Dirty_SaveFails_DoesNotOpen()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveChoice = SaveChoice.Save;
        _dialogs.NextSaveFile = null;

        viewModel.OpenCommand.Execute(null);

        Assert.Equal(0, _dialogs.PickOpenCalls);
    }

    // 壊れている・新しすぎる・中身がおかしいファイルは，知らせて，ログに書き，いまの計画と未保存の印を保つ．
    [Theory]
    [InlineData("{ not json", "壊れています")]
    [InlineData("""{"formatVersion":99,"nodes":[],"links":[]}""", "新しい版")]
    [InlineData("""{"formatVersion":1,"nodes":5,"links":[]}""", "中身がおかしい")]
    public void Open_Broken_ShowsError_KeepsPlanAndDirty(string content, string word)
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveFile = _temp.File("a.fplan");
        viewModel.SaveCommand.Execute(null);
        AddBox(viewModel);
        var plan = viewModel.State.Plan;
        var broken = _temp.File("broken.fplan");
        File.WriteAllText(broken, content);

        var opened = viewModel.OpenFile(broken);

        Assert.False(opened);
        var error = Assert.Single(_dialogs.Errors);
        Assert.Contains(word, error);
        Assert.Contains(broken, error);
        Assert.Same(plan, viewModel.State.Plan);
        Assert.True(viewModel.State.History.IsDirty);
        Assert.Equal(_temp.File("a.fplan"), viewModel.FilePath);
        Assert.Contains(broken, File.ReadAllText(_log.CurrentFile));
    }

    // 開くファイルの指定を取り消したら，何も変えない．
    [Fact]
    public void Open_PickCancelled_DoesNothing()
    {
        var viewModel = Launch();
        var plan = viewModel.State.Plan;
        _dialogs.NextOpenFile = null;

        viewModel.OpenCommand.Execute(null);

        Assert.Equal(1, _dialogs.PickOpenCalls);
        Assert.Same(plan, viewModel.State.Plan);
        Assert.Null(viewModel.FilePath);
        Assert.Equal("無題 — Factory Planner", viewModel.Title);
        Assert.Empty(_dialogs.Errors);
    }

    // ファイルのゲーム名と同じデータを選ぶ．
    [Fact]
    public void Open_SelectsDatasetByGameName()
    {
        var a = AddDataset("A-factory");
        var b = AddDataset("B-factory", gameName: "別の工場");
        var path = PlanFileWith("a.fplan", gameName: "別の工場");
        var viewModel = Launch(lastDataset: a);

        Assert.True(viewModel.OpenFile(path));

        Assert.Equal(b, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Equal(b, viewModel.State.Dataset.FolderPath);
        Assert.Equal("", viewModel.Notice);
    }

    // いま選んでいるデータが同じゲーム名なら，そのまま．
    [Fact]
    public void Open_SameGameName_KeepsCurrentSelection()
    {
        AddDataset("A-factory");
        var second = AddDataset("A2-factory");
        var path = PlanFileWith("a.fplan");
        var viewModel = Launch(lastDataset: second);

        Assert.True(viewModel.OpenFile(path));

        Assert.Equal(second, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Equal(second, viewModel.State.Dataset.FolderPath);
    }

    // ゲーム名の書いていないファイルは，いまの選択のまま，知らせない．
    [Fact]
    public void Open_NoGameName_KeepsSelection_Silently()
    {
        var a = AddDataset("A-factory");
        var path = PlanFileWith("a.fplan", gameName: null);
        var viewModel = Launch();

        Assert.True(viewModel.OpenFile(path));

        Assert.Equal(a, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Equal("", viewModel.Notice);
    }

    // 同じゲーム名のデータが無ければ，いまのデータで開いて，知らせる．
    [Fact]
    public void Open_DatasetNotFound_KeepsCurrent_AndNotices()
    {
        var a = AddDataset("A-factory");
        var path = PlanFileWith("a.fplan", gameName: "どこかの工場");
        var viewModel = Launch();

        Assert.True(viewModel.OpenFile(path));

        Assert.Equal(a, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Equal("計画のデータ「どこかの工場」が無いので，「見本の工場」で開きました．", viewModel.Notice);
    }

    // データを何も選んでいなければ，無いことを知らせる．
    [Fact]
    public void Open_DatasetNotFound_NoneSelected_Notices()
    {
        var path = PlanFileWith("a.fplan", gameName: "どこかの工場");
        var viewModel = Launch();

        Assert.True(viewModel.OpenFile(path));

        Assert.Equal("計画のデータ「どこかの工場」がありません．", viewModel.Notice);
    }

    // 開くと，ファイルの表示位置になり，元に戻す・やり直しは空になる．
    [Fact]
    public void Open_RestoresView_AndResetsHistory()
    {
        var path = PlanFileWith("a.fplan", view: new PlanView(120, -40, 0.5));
        var viewModel = Launch();
        AddBox(viewModel);

        Assert.True(viewModel.OpenFile(path));

        Assert.Equal(new Point(120, -40), viewModel.Editor.ViewportLocation);
        Assert.Equal(0.5, viewModel.Editor.ViewportZoom);
        Assert.False(viewModel.State.History.CanUndo);
        Assert.False(viewModel.State.History.IsDirty);
    }

    // 開いたファイルは，新しい順に，重ならずに覚える．
    [Fact]
    public void Open_AddsToRecentFiles_NewestFirst_NoDuplicates()
    {
        var a = PlanFileWith("a.fplan");
        var b = PlanFileWith("b.fplan");
        var viewModel = Launch();

        Assert.True(viewModel.OpenFile(a));
        Assert.True(viewModel.OpenFile(b));
        Assert.True(viewModel.OpenFile(a));

        Assert.Equal([a, b], viewModel.RecentFiles.Select(item => item.Path));
        Assert.True(viewModel.HasRecentFiles);
        Assert.Equal([a, b], ReadSettings().RecentFiles);
    }

    // 最近開いたファイルが無くなっていたら，知らせて，一覧から外す．
    [Fact]
    public void OpenRecent_MissingFile_ShowsError_AndRemovesIt()
    {
        var a = PlanFileWith("a.fplan");
        var b = PlanFileWith("b.fplan");
        var viewModel = Launch();
        Assert.True(viewModel.OpenFile(a));
        File.Delete(a);
        Assert.True(viewModel.OpenFile(b));

        viewModel.OpenRecentCommand.Execute(viewModel.RecentFiles.Single(item => item.Path == a));

        Assert.Single(_dialogs.Errors);
        Assert.Equal([b], viewModel.RecentFiles.Select(item => item.Path));
        Assert.Equal([b], ReadSettings().RecentFiles);
        Assert.Equal(b, viewModel.FilePath);
    }

    // ファイルがあるのに開けないだけなら，一覧に残す．
    [Fact]
    public void OpenRecent_BrokenFile_KeepsItInList()
    {
        var a = PlanFileWith("a.fplan");
        var viewModel = Launch();
        Assert.True(viewModel.OpenFile(a));
        File.WriteAllText(a, "{ not json");

        viewModel.OpenRecentCommand.Execute(viewModel.RecentFiles[0]);

        Assert.Single(_dialogs.Errors);
        Assert.Equal([a], viewModel.RecentFiles.Select(item => item.Path));
    }

    // 設定に，パスとして読めない文字があっても，落ちずに知らせて外す．
    [Fact]
    public void OpenRecent_UnusablePath_ShowsError_AndRemovesIt()
    {
        WriteSettings(new AppSettings("ja", null, ["a\0b"], null));
        var viewModel = Create();
        viewModel.Start(null);

        viewModel.OpenRecentCommand.Execute(viewModel.RecentFiles[0]);

        Assert.Single(_dialogs.Errors);
        Assert.Empty(viewModel.RecentFiles);
    }

    // 未保存で「取消」なら，最近開いたファイルも開かない．
    [Fact]
    public void OpenRecent_Dirty_Cancel_KeepsPlan()
    {
        var a = PlanFileWith("a.fplan");
        var viewModel = Launch();
        Assert.True(viewModel.OpenFile(a));
        AddBox(viewModel);
        var plan = viewModel.State.Plan;
        _dialogs.NextSaveChoice = SaveChoice.Cancel;

        viewModel.OpenRecentCommand.Execute(viewModel.RecentFiles[0]);

        Assert.Equal(["a.fplan"], _dialogs.ConfirmSaveCalls);
        Assert.Same(plan, viewModel.State.Plan);
    }

    // 同じ ID の箱があるファイルを開き直しても，前の選択は残らない．
    [Fact]
    public void Open_ClearsSelection()
    {
        AddDataset("A-factory");
        var viewModel = Launch();
        viewModel.Editor.AddMachine("SampleSmelter", "SampleSmeltOre");
        var path = _temp.File("a.fplan");
        _dialogs.NextSaveFile = path;
        viewModel.SaveCommand.Execute(null);
        Assert.Single(viewModel.Editor.SelectedNodes);

        Assert.True(viewModel.OpenFile(path));

        Assert.Single(viewModel.Editor.Nodes);
        Assert.Empty(viewModel.Editor.SelectedNodes);
    }

    // 線の選択も残らない．
    [Fact]
    public void Open_ClearsLinkSelection()
    {
        AddDataset("A-factory");
        var viewModel = Launch();
        var plan = OneSmelter();
        var (withCaster, caster) = Plans.Machine(plan, "SampleCaster", "SampleCastPlate", x: 300);
        var path = PlanFileWith("a.fplan", plan: Plans.Link(withCaster, "n1", caster, "Sample_Melt"));
        Assert.True(viewModel.OpenFile(path));
        viewModel.Editor.SelectedLinks.Add(Assert.Single(viewModel.Editor.Links));

        Assert.True(viewModel.OpenFile(path));

        Assert.Single(viewModel.Editor.Links);
        Assert.Empty(viewModel.Editor.SelectedLinks);
    }

    // ----- 新規と元に戻す -----

    // 未保存で「取消」なら，新規にしない．
    [Fact]
    public void New_Dirty_Cancel_KeepsPlan()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        var plan = viewModel.State.Plan;
        _dialogs.NextSaveChoice = SaveChoice.Cancel;

        viewModel.NewCommand.Execute(null);

        Assert.Same(plan, viewModel.State.Plan);
        Assert.Equal(["無題"], _dialogs.ConfirmSaveCalls);
    }

    // 新規は，箱・ファイル・表示位置・履歴を空にする．
    [Fact]
    public void New_ResetsPlanFileAndView()
    {
        AddDataset("A-factory");
        var path = PlanFileWith("a.fplan", view: new PlanView(120, -40, 0.5));
        var viewModel = Launch();
        Assert.True(viewModel.OpenFile(path));

        viewModel.NewCommand.Execute(null);

        Assert.Empty(viewModel.State.Plan.Nodes);
        Assert.Null(viewModel.FilePath);
        Assert.Equal("無題 — Factory Planner", viewModel.Title);
        Assert.Equal(new Point(0, 0), viewModel.Editor.ViewportLocation);
        Assert.Equal(1, viewModel.Editor.ViewportZoom);
        Assert.False(viewModel.State.History.IsDirty);
        Assert.False(viewModel.State.History.CanUndo);
        Assert.Equal("", viewModel.Notice);
    }

    // 「保存しない」で新規にすると，履歴も捨てる．
    [Fact]
    public void New_Dirty_Discard_ResetsHistory()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        _dialogs.NextSaveChoice = SaveChoice.Discard;

        viewModel.NewCommand.Execute(null);

        Assert.Empty(viewModel.State.Plan.Nodes);
        Assert.False(viewModel.State.History.CanUndo);
        Assert.False(viewModel.State.History.IsDirty);
    }

    // 新規にすると，選択も空になる．
    [Fact]
    public void New_ClearsSelection()
    {
        AddDataset("A-factory");
        var viewModel = Launch();
        viewModel.Editor.AddMachine("SampleSmelter", "SampleSmeltOre");
        Assert.Single(viewModel.Editor.SelectedNodes);
        _dialogs.NextSaveChoice = SaveChoice.Discard;

        viewModel.NewCommand.Execute(null);

        Assert.Empty(viewModel.Editor.SelectedNodes);
    }

    // 新規にすると，前のファイルのゲーム名は持ち越さない．
    [Fact]
    public void New_ForgetsFileGameName()
    {
        var path = PlanFileWith("a.fplan", gameName: "どこかの工場");
        var viewModel = Launch();
        Assert.True(viewModel.OpenFile(path));
        viewModel.NewCommand.Execute(null);
        AddBox(viewModel);
        _dialogs.NextSaveFile = _temp.File("b.fplan");

        viewModel.SaveCommand.Execute(null);

        Assert.Null(PlanFile.Load(_temp.File("b.fplan")).DatasetGameName);
    }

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

    // ----- 読み直し -----

    // 読み直しても，計画・履歴・未保存の印はそのまま．同じデータを選び直し，絵は読み直す．
    [Fact]
    public void Reload_KeepsPlanHistoryAndDirty_ReselectsSameDataset_ClearsIcons() => Sta.Run(() =>
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        AddBox(viewModel);
        AddBox(viewModel);
        var plan = viewModel.State.Plan;
        Assert.NotNull(_icons.Get(viewModel.State.ProductIconPath("Sample_Ore")));
        Assert.Equal(1, _icons.Count);
        Rewrite(a, "見本の炉", "見本の大きな炉");

        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Same(plan, viewModel.State.Plan);
        Assert.True(viewModel.State.History.IsDirty);
        Assert.True(viewModel.State.History.CanUndo);
        Assert.Equal(a, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Equal("見本の大きな炉", viewModel.State.BuildingName("SampleSmelter"));
        Assert.Equal(0, _icons.Count);
        Assert.Equal("データを読み直しました．", viewModel.Notice);
    });

    // 読み直したら選んでいたデータが無くなっていた: 選択なしにして，箱は残す．
    [Fact]
    public void Reload_DatasetGone_SelectsNone_KeepsPlan()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        AddBox(viewModel);
        Directory.Delete(a, recursive: true);

        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Null(viewModel.SelectedDataset);
        Assert.False(viewModel.State.HasDataset);
        Assert.True(Assert.Single(viewModel.Editor.Nodes).IsMissing);
        Assert.True(viewModel.HasNoUsableDataset);
        Assert.False(viewModel.ShowsGuide);
    }

    // 選んでいたものが無くなったときは，ほかに使えるものがあっても，選ばない．
    [Fact]
    public void Reload_DatasetGone_OtherUsable_StillSelectsNone()
    {
        var a = AddDataset("A-factory");
        AddDataset("B-factory");
        var viewModel = Launch();
        Directory.Delete(a, recursive: true);

        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Null(viewModel.SelectedDataset);
        Assert.False(viewModel.State.HasDataset);
    }

    // 何も選んでいないときの読み直しは，計画に箱が無ければ，起動と同じ決まりで選ぶ．
    [Fact]
    public void Reload_NothingSelected_EmptyPlan_SelectsLikeStart()
    {
        var viewModel = Launch();
        var a = AddDataset("A-factory");

        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Equal(a, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.True(viewModel.State.HasDataset);
        Assert.False(viewModel.ShowsGuide);
        Assert.Equal("データを読み直しました．", viewModel.Notice);
    }

    // 窓が前に出たときの読み直しでも，同じように選ぶ．
    [Fact]
    public void OnActivated_NothingSelected_EmptyPlan_SelectsLikeStart()
    {
        var viewModel = Launch();
        var a = AddDataset("A-factory");

        viewModel.OnActivated();

        Assert.Equal(a, viewModel.SelectedDataset?.Choice.FolderPath);
    }

    // 起動と同じ決まりなので，最後に使ったものが使えれば，それを選ぶ．
    [Fact]
    public void Reload_NothingSelected_EmptyPlan_PrefersLastUsed()
    {
        var viewModel = Launch(lastDataset: Path.Combine(_paths.DatasetsRoot, "B-factory"));
        AddDataset("A-factory");
        var b = AddDataset("B-factory");

        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Equal(b, viewModel.SelectedDataset?.Choice.FolderPath);
    }

    // 計画のゲーム名と同じデータがあれば，最後に使ったものより先に選ぶ．
    [Fact]
    public void Reload_NothingSelected_GameNameBeatsLastUsed()
    {
        var path = PlanFileWith("a.fplan", gameName: "別の工場", plan: Plan.Empty);
        var viewModel = Launch(lastDataset: Path.Combine(_paths.DatasetsRoot, "A-factory"));
        Assert.True(viewModel.OpenFile(path));
        AddDataset("A-factory");
        var b = AddDataset("B-factory", gameName: "別の工場");

        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Equal(b, viewModel.SelectedDataset?.Choice.FolderPath);
    }

    // 計画のゲーム名と同じデータがあれば，箱があっても選ぶ．計画と未保存の印は変えない．
    [Fact]
    public void Reload_NothingSelected_PlanGameNameMatches_SelectsIt()
    {
        var path = PlanFileWith("a.fplan", gameName: "別の工場");
        var viewModel = Launch();
        Assert.True(viewModel.OpenFile(path));
        AddDataset("A-factory");
        var b = AddDataset("B-factory", gameName: "別の工場");
        var plan = viewModel.State.Plan;

        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Equal(b, viewModel.SelectedDataset?.Choice.FolderPath);
        Assert.Same(plan, viewModel.State.Plan);
        Assert.False(viewModel.State.History.IsDirty);
    }

    // 箱のある計画は，同じゲーム名のデータが無ければ，黙って別のデータで計算し直さない．
    [Fact]
    public void Reload_NothingSelected_PlanHasNodes_NoMatch_StaysUnselected()
    {
        var path = PlanFileWith("a.fplan", gameName: "どこかの工場");
        var viewModel = Launch();
        Assert.True(viewModel.OpenFile(path));
        AddDataset("A-factory");

        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Null(viewModel.SelectedDataset);
        Assert.False(viewModel.State.HasDataset);
        Assert.Single(viewModel.Datasets);
        Assert.False(viewModel.HasNoUsableDataset);
    }

    // 窓が前に出たときは，置いてあるものが変わったときだけ読み直す．
    [Fact]
    public void OnActivated_ReloadsOnlyWhenSomethingChanged()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        var first = viewModel.State.Dataset;

        viewModel.OnActivated();
        Assert.Same(first, viewModel.State.Dataset);

        File.SetLastWriteTimeUtc(Path.Combine(a, DatasetFields.FileName), DateTime.UtcNow.AddMinutes(1));
        viewModel.OnActivated();
        Assert.NotSame(first, viewModel.State.Dataset);
        Assert.Equal(a, viewModel.State.Dataset.FolderPath);
    }

    // ----- 見本 -----

    // 見本を取り出して選ぶ．
    [Fact]
    public void UseSample_ExtractsAndSelects()
    {
        var viewModel = Launch();

        viewModel.UseSampleCommand.Execute(null);

        var option = Assert.Single(viewModel.Datasets);
        Assert.Contains("［見本］", option.Label);
        Assert.Equal(option, viewModel.SelectedDataset);
        Assert.False(viewModel.HasNoUsableDataset);
        Assert.True(viewModel.State.HasDataset);
        Assert.Empty(_dialogs.Errors);
    }

    // 見本を取り出すと，案内を出すかの知らせが上がる．
    [Fact]
    public void UseSample_RaisesGuideNotifications()
    {
        var viewModel = Launch();
        var raised = RaisedNames(viewModel);

        viewModel.UseSampleCommand.Execute(null);

        Assert.Contains(nameof(MainViewModel.HasNoUsableDataset), raised);
        Assert.Contains(nameof(MainViewModel.ShowsGuide), raised);
    }

    // 見本を選んだすぐあとに窓が前に出ても，読み直さない（自分で取り出したものなので）．
    [Fact]
    public void UseSample_ThenOnActivated_DoesNotReload()
    {
        var viewModel = Launch();
        viewModel.UseSampleCommand.Execute(null);
        var dataset = viewModel.State.Dataset;

        viewModel.OnActivated();

        Assert.Same(dataset, viewModel.State.Dataset);
    }

    // 見本を取り出せなければ，知らせる．
    [Fact]
    public void UseSample_Failure_ShowsError()
    {
        var viewModel = Launch();
        File.WriteAllText(_paths.SampleRoot, "フォルダではない");

        viewModel.UseSampleCommand.Execute(null);

        Assert.Contains("見本のデータを取り出せません", Assert.Single(_dialogs.Errors));
        Assert.False(viewModel.State.HasDataset);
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
