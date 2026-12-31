using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.App.Shell;

namespace YuukaDev.FactoryPlanner.App.Tests;

// MainViewModelTests のうち，ファイルの操作（新規・開く・保存・最近開いたファイル）
public sealed partial class MainViewModelTests
{
    // ----- 保存 -----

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

    // タブのあるファイルは，保存したときのタブを選んで開き，そのまま保存しても，どのタブも見え方も変わらない．
    [Fact]
    public void Open_Tabs_SelectsSavedTab_AndSaveKeepsAllTabs()
    {
        var path = TabbedPlanFile("a.fplan");
        var before = File.ReadAllText(path);
        var viewModel = Launch();

        Assert.True(viewModel.OpenFile(path));

        Assert.Equal(["鉄", "食料"], viewModel.State.Book.Tabs.Select(tab => tab.Name));
        Assert.Equal(viewModel.State.Book.Tabs[1].Id, viewModel.State.ActiveTabId);
        Assert.Empty(viewModel.State.Plan.Nodes);
        Assert.Equal(0.5, viewModel.Editor.ViewportZoom);

        viewModel.SaveCommand.Execute(null);

        Assert.Equal(before, File.ReadAllText(path));
        Assert.False(viewModel.State.History.IsDirty);
    }

    // タブのあるファイルから新規にすると，名前の無い空のタブ 1 つに戻る．
    [Fact]
    public void New_AfterTabs_GoesBackToOneEmptyTab()
    {
        var path = TabbedPlanFile("a.fplan");
        var viewModel = Launch();
        Assert.True(viewModel.OpenFile(path));

        viewModel.NewCommand.Execute(null);

        Assert.Same(PlanBook.Empty, viewModel.State.Book);
        Assert.Equal(PlanBook.FirstTabId, viewModel.State.ActiveTabId);
        Assert.False(viewModel.State.History.IsDirty);
    }

    // タブ 2 つ（「鉄」は箱 1 つ，「食料」は空）で，2 つ目を選んで保存したファイル．どちらの見え方も既定ではない
    private string TabbedPlanFile(string name)
    {
        var path = _temp.File(name);
        var book = new PlanBook([new PlanTab("t1", "鉄", OneSmelter()), new PlanTab("t2", "食料", Plan.Empty)]);
        PlanFile.Save(path, new PlanDocument(book, null, [new PlanView(30, 70, 2), new PlanView(120, -40, 0.5)], 1));
        return path;
    }

    // ----- 新規 -----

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
}
