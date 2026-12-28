using YuukaDev.FactoryPlanner.App.Shell;

namespace YuukaDev.FactoryPlanner.App.Tests;

// MainViewModelTests のうち，データの操作（選択・読み直し・見本・窓が前に出たとき）
public sealed partial class MainViewModelTests
{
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
}
