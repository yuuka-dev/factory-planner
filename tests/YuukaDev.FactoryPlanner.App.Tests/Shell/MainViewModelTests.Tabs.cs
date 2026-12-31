using YuukaDev.FactoryPlanner.App.Shell;

namespace YuukaDev.FactoryPlanner.App.Tests;

// MainViewModelTests のうち，タブ（新規・開く・保存と，タブごとの見え方）
public sealed partial class MainViewModelTests
{
    private const string FirstTab = PlanBook.FirstTabId;

    // 2 つのタブで使う，既定でない見え方
    private static readonly PlanView ViewA = new(120, -40, 0.5);
    private static readonly PlanView ViewB = new(30, 70, 2);

    // ----- 保存の形 -----

    // タブが 1 つで名前が空なら，これまでと同じ形（版 1）で書く（1.2.2 で開ける）．タブを足して消したあとも同じ．
    [Fact]
    public void Save_OneNamelessTab_WritesTheOldFormat()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        viewModel.State.RemoveTab(viewModel.State.AddTab("食料"));
        var path = _temp.File("a.fplan");
        _dialogs.NextSaveFile = path;

        viewModel.SaveCommand.Execute(null);

        var text = File.ReadAllText(path);
        Assert.Contains("\"formatVersion\": 1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"tabs\"", text, StringComparison.Ordinal);
    }

    // 足したタブも保存され，開き直すと，保存したときに選んでいたタブが選ばれる．
    [Fact]
    public void Save_TwoTabs_ReopensOnTheSelectedTab()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        viewModel.State.AddTab("食料");
        var path = _temp.File("a.fplan");
        _dialogs.NextSaveFile = path;

        viewModel.SaveCommand.Execute(null);

        var document = PlanFile.Load(path);
        Assert.Equal(2, document.Book.Tabs.Count);
        Assert.Equal(1, document.ActiveTab);
        var next = Launch(fileToOpen: path);
        Assert.Equal(next.State.Book.Tabs[1].Id, next.State.ActiveTabId);
        Assert.Equal("食料", next.State.Book.Tabs[1].Name);
    }

    // ----- タブごとの見え方 -----

    // 見え方はタブごと．初めてのタブは既定で，戻ると前の見え方になる．保存して開いても同じ．
    [Fact]
    public void View_IsKeptPerTab_AndSurvivesSaveAndOpen()
    {
        var viewModel = Launch();
        viewModel.Editor.SetView(ViewA);

        var second = viewModel.State.AddTab("食料");
        Assert.Equal(PlanView.Default, viewModel.Editor.GetView());
        viewModel.Editor.SetView(ViewB);

        viewModel.State.SelectTab(FirstTab);
        Assert.Equal(ViewA, viewModel.Editor.GetView());
        viewModel.State.SelectTab(second);
        Assert.Equal(ViewB, viewModel.Editor.GetView());

        var path = _temp.File("a.fplan");
        _dialogs.NextSaveFile = path;
        viewModel.SaveCommand.Execute(null);
        var next = Launch(fileToOpen: path);

        Assert.Equal(ViewB, next.Editor.GetView());
        next.State.SelectTab(next.State.Book.Tabs[0].Id);
        Assert.Equal(ViewA, next.Editor.GetView());
    }

    // 別のファイル（タブの ID は同じ t1・t2）を開くと，そのファイルの見え方になる．
    [Fact]
    public void Open_AnotherFile_UsesItsViews()
    {
        var a = TwoTabFile("a.fplan", ViewA, ViewB);
        var b = TwoTabFile("b.fplan", new PlanView(1, 2, 1.5), new PlanView(3, 4, 0.75));
        var viewModel = Launch(fileToOpen: a);
        viewModel.State.SelectTab(viewModel.State.Book.Tabs[1].Id);

        Assert.True(viewModel.OpenFile(b));

        Assert.Equal(new PlanView(1, 2, 1.5), viewModel.Editor.GetView());
        viewModel.State.SelectTab(viewModel.State.Book.Tabs[1].Id);
        Assert.Equal(new PlanView(3, 4, 0.75), viewModel.Editor.GetView());
    }

    // 切り替えは編集ではない．未保存の印は付かず，中央のページも変わらない．
    [Fact]
    public void SwitchingTabs_KeepsCleanTitle_AndPage()
    {
        var viewModel = Launch(fileToOpen: TwoTabFile("a.fplan", ViewA, ViewB));
        viewModel.IsChainPage = true;

        viewModel.State.SelectTab(viewModel.State.Book.Tabs[1].Id);

        Assert.Equal("a.fplan — Factory Planner", viewModel.Title);
        Assert.Equal(MainPage.Chain, viewModel.Page);
    }

    // 消したタブの見え方は覚えていて，元に戻すと戻る．
    [Fact]
    public void RemovedTab_Undo_RestoresItsView()
    {
        var viewModel = Launch();
        viewModel.Editor.SetView(ViewA);
        var second = viewModel.State.AddTab("食料");
        viewModel.Editor.SetView(ViewB);

        viewModel.State.RemoveTab(second);
        Assert.Equal(ViewA, viewModel.Editor.GetView());
        viewModel.UndoCommand.Execute(null);

        Assert.Equal(second, viewModel.State.ActiveTabId);
        Assert.Equal(ViewB, viewModel.Editor.GetView());
    }

    // 新規は，名前の無いタブ 1 つと既定の見え方．前のファイル（同じ ID の t1）の見え方を引き継がない．
    [Fact]
    public void New_AfterViews_StartsWithTheDefaultView()
    {
        var viewModel = Launch(fileToOpen: TwoTabFile("a.fplan", ViewA, ViewB));
        viewModel.State.SelectTab(viewModel.State.Book.Tabs[1].Id);

        viewModel.NewCommand.Execute(null);

        Assert.Equal("", Assert.Single(viewModel.State.Book.Tabs).Name);
        Assert.Equal(PlanView.Default, viewModel.Editor.GetView());
        var added = viewModel.State.AddTab("食料");
        Assert.Equal(PlanView.Default, viewModel.Editor.GetView());
        viewModel.State.SelectTab(FirstTab);
        Assert.Equal(PlanView.Default, viewModel.Editor.GetView());
        Assert.Equal(added, viewModel.State.Book.Tabs[1].Id);
    }

    // ----- 開けない・保存できない -----

    // 開けないファイル（版 3 でタブが無い）なら，計画・タブ・ファイル・未保存の印・見え方を変えない．
    [Fact]
    public void Open_NoTabs_ShowsError_KeepsTabsAndViews()
    {
        var path = TwoTabFile("a.fplan", ViewA, ViewB);
        var viewModel = Launch(fileToOpen: path);
        AddBox(viewModel);
        var book = viewModel.State.Book;
        var active = viewModel.State.ActiveTabId;
        var broken = _temp.File("broken.fplan");
        File.WriteAllText(broken, """{"formatVersion":3,"activeTab":0,"tabs":[]}""");

        Assert.False(viewModel.OpenFile(broken));

        Assert.Contains("中身がおかしい", Assert.Single(_dialogs.Errors), StringComparison.Ordinal);
        Assert.Same(book, viewModel.State.Book);
        Assert.Equal(active, viewModel.State.ActiveTabId);
        Assert.Equal(path, viewModel.FilePath);
        Assert.True(viewModel.State.History.IsDirty);
        Assert.Equal(ViewA, viewModel.Editor.GetView());
        viewModel.State.SelectTab(viewModel.State.Book.Tabs[1].Id);
        Assert.Equal(ViewB, viewModel.Editor.GetView());
    }

    // 保存に失敗したら，タブ・選んでいるタブ・未保存の印・見え方を変えない．
    [Fact]
    public void Save_Fails_KeepsTabsAndViews()
    {
        var viewModel = Launch();
        viewModel.Editor.SetView(ViewA);
        var second = viewModel.State.AddTab("食料");
        viewModel.Editor.SetView(ViewB);
        var book = viewModel.State.Book;
        var folder = _temp.File("a.fplan");
        Directory.CreateDirectory(folder);
        _dialogs.NextSaveFile = folder;

        viewModel.SaveCommand.Execute(null);

        Assert.Single(_dialogs.Errors);
        Assert.Same(book, viewModel.State.Book);
        Assert.Equal(second, viewModel.State.ActiveTabId);
        Assert.True(viewModel.State.History.IsDirty);
        Assert.Equal(ViewB, viewModel.Editor.GetView());
        viewModel.State.SelectTab(FirstTab);
        Assert.Equal(ViewA, viewModel.Editor.GetView());
    }

    // ----- 知らせと案内 -----

    // 「計画が空」は，選んでいるタブで見る．切り替えると，案内を出し直す知らせが上がる．
    [Fact]
    public void SwitchingTabs_UpdatesTheGuide()
    {
        var viewModel = Launch();
        AddBox(viewModel);
        Assert.False(viewModel.ShowsGuide);
        var raised = RaisedNames(viewModel);

        viewModel.State.AddTab("食料");

        Assert.True(viewModel.ShowsGuide);
        Assert.Contains(nameof(MainViewModel.ShowsGuide), raised);
        raised.Clear();
        viewModel.State.SelectTab(FirstTab);
        Assert.False(viewModel.ShowsGuide);
        Assert.Contains(nameof(MainViewModel.ShowsGuide), raised);
    }

    // タブを切り替えたら，前のタブの知らせは消す．
    [Fact]
    public void SwitchingTabs_ClearsNotice()
    {
        var viewModel = Launch();
        viewModel.State.AddTab("食料");
        _dialogs.NextSaveFile = _temp.File("a.fplan");
        viewModel.SaveCommand.Execute(null);
        Assert.NotEqual("", viewModel.Notice);

        viewModel.State.SelectTab(FirstTab);

        Assert.Equal("", viewModel.Notice);
    }

    // ----- タブの帯 -----

    // タブの帯は，開いたファイルのタブを出し，押すと見え方ごと切り替わる．
    [Fact]
    public void PlanTabs_ShowTheOpenedTabs_AndSwitchWithTheirViews()
    {
        var viewModel = Launch(fileToOpen: TwoTabFile("a.fplan", ViewA, ViewB));
        Assert.Equal(["鉄", "食料"], viewModel.PlanTabs.Tabs.Select(item => item.Label));

        viewModel.PlanTabs.Tabs[1].SelectCommand.Execute(null);

        Assert.True(viewModel.PlanTabs.Tabs[1].IsSelected);
        Assert.Equal(ViewB, viewModel.Editor.GetView());
    }

    // タブを足して元に戻した直後に，名前を打っている途中で新規にすると，打ちかけは新しい計画に持ち越さない．
    [Fact]
    public void New_WhileRenaming_DropsTheEdit()
    {
        var viewModel = Launch();
        viewModel.PlanTabs.AddCommand.Execute(null);
        viewModel.UndoCommand.Execute(null);
        var item = Assert.Single(viewModel.PlanTabs.Tabs);
        item.BeginRenameCommand.Execute(null);
        item.EditText = "打ちかけ";

        viewModel.NewCommand.Execute(null);
        item.CommitRenameCommand.Execute(null);

        Assert.False(Assert.Single(viewModel.PlanTabs.Tabs).IsEditing);
        Assert.Equal("", Assert.Single(viewModel.State.Book.Tabs).Name);
        Assert.False(viewModel.State.History.CanUndo);
    }

    // 名前を打っている途中でファイルを開いても，開いたファイルのタブ（同じ ID の t1）の名前は変わらない．
    [Fact]
    public void Open_WhileRenaming_DropsTheEdit()
    {
        var path = TwoTabFile("a.fplan", ViewA, ViewB);
        var viewModel = Launch();
        var item = viewModel.PlanTabs.Tabs[0];
        item.BeginRenameCommand.Execute(null);
        item.EditText = "打ちかけ";

        Assert.True(viewModel.OpenFile(path));
        item.CommitRenameCommand.Execute(null);

        Assert.False(viewModel.PlanTabs.Tabs[0].IsEditing);
        Assert.Equal("鉄", viewModel.State.Book.Tabs[0].Name);
        Assert.False(viewModel.State.History.IsDirty);
    }

    // 開けなかったときは，打ちかけをそのまま続けられる．
    [Fact]
    public void Open_Fails_WhileRenaming_KeepsTheEdit()
    {
        var broken = _temp.File("broken.fplan");
        File.WriteAllText(broken, "{ not json");
        var viewModel = Launch();
        var item = viewModel.PlanTabs.Tabs[0];
        item.BeginRenameCommand.Execute(null);
        item.EditText = "打ちかけ";

        Assert.False(viewModel.OpenFile(broken));

        Assert.True(item.IsEditing);
        Assert.Equal("打ちかけ", item.EditText);
    }

    // タブ 2 つ（「鉄」は箱 1 つ，「食料」は空）で，1 つ目を選んで保存したファイル
    private string TwoTabFile(string name, PlanView first, PlanView second)
    {
        var path = _temp.File(name);
        var book = new PlanBook([new PlanTab("t1", "鉄", OneSmelter()), new PlanTab("t2", "食料", Plan.Empty)]);
        PlanFile.Save(path, new PlanDocument(book, null, [first, second], 0));
        return path;
    }
}
