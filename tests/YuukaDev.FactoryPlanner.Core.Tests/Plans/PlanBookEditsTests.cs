namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanBookEditsTests
{
    // 台数だけが違う計画（インスタンスは，呼ぶたびに別）
    private static Plan PlanOf(int count) =>
        PlanEdits.AddMachineNode(Plan.Empty, "Sample_Building", "Sample_Recipe", count, 0, 0).Plan;

    private static PlanBook Three() => new(
    [
        new PlanTab("a", "Sample_A", PlanOf(1)),
        new PlanTab("b", "Sample_B", PlanOf(2)),
        new PlanTab("c", "Sample_C", PlanOf(3)),
    ]);

    private static IEnumerable<string> Ids(PlanBook book) => book.Tabs.Select(tab => tab.Id);

    // タブの並びは，1 つ以上
    [Fact]
    public void Constructor_NoTabs_Throws() =>
        Assert.Throws<ArgumentException>(() => new PlanBook(ImmutableList<PlanTab>.Empty));

    // タブの ID は重ならない
    [Fact]
    public void Constructor_DuplicateIds_Throws() =>
        Assert.Throws<ArgumentException>(() => new PlanBook(
            [new PlanTab("a", "", Plan.Empty), new PlanTab("b", "", Plan.Empty), new PlanTab("a", "", Plan.Empty)]));

    [Fact]
    public void Single_HasOneUnnamedTab()
    {
        var plan = PlanOf(1);

        var tab = Assert.Single(PlanBook.Single(plan).Tabs);

        Assert.Equal(PlanBook.FirstTabId, tab.Id);
        Assert.Equal("", tab.Name);
        Assert.Same(plan, tab.Plan);
    }

    // 履歴は参照で見るので，空の並びは，いつも同じインスタンス
    [Fact]
    public void Empty_IsAlwaysTheSameInstance()
    {
        Assert.Same(PlanBook.Empty, PlanBook.Empty);
        Assert.Same(Plan.Empty, Assert.Single(PlanBook.Empty.Tabs).Plan);
    }

    [Fact]
    public void FindTabAndIndexOf()
    {
        var book = Three();

        Assert.Same(book.Tabs[1], book.FindTab("b"));
        Assert.Equal(1, book.IndexOf("b"));
        Assert.Null(book.FindTab("x"));
        Assert.Equal(-1, book.IndexOf("x"));
    }

    // 右の端に，空の計画のタブが足される．ほかのタブは，そのまま
    [Fact]
    public void AddTab_AppendsAnEmptyPlanAtTheRight()
    {
        var book = Three();

        var (added, id) = PlanBookEdits.AddTab(book, "Sample_D");

        Assert.Equal(["a", "b", "c", id], Ids(added));
        Assert.Equal("Sample_D", added.Tabs[3].Name);
        Assert.Same(Plan.Empty, added.Tabs[3].Plan);
        Assert.All(book.Tabs, (tab, i) => Assert.Same(tab.Plan, added.Tabs[i].Plan));
        Assert.Equal(3, book.Tabs.Count);
    }

    // 計画を指定すると，その計画（同じインスタンス）のタブが足される
    [Fact]
    public void AddTab_WithPlan_AppendsThatPlan()
    {
        var book = Three();
        var plan = PlanOf(4);

        var (added, id) = PlanBookEdits.AddTab(book, "Sample_D", plan);

        Assert.Equal(["a", "b", "c", id], Ids(added));
        Assert.Equal("Sample_D", added.Tabs[3].Name);
        Assert.Same(plan, added.Tabs[3].Plan);
        Assert.All(book.Tabs, (tab, i) => Assert.Same(tab.Plan, added.Tabs[i].Plan));
        Assert.Equal(3, book.Tabs.Count);
    }

    [Fact]
    public void AddTab_Twice_GivesDifferentIds()
    {
        var (first, firstId) = PlanBookEdits.AddTab(PlanBook.Empty, "");
        var (second, secondId) = PlanBookEdits.AddTab(first, "");

        Assert.NotEqual(firstId, secondId);
        Assert.Equal([PlanBook.FirstTabId, firstId, secondId], Ids(second));
    }

    [Fact]
    public void RemoveTab_ClosesTheGap()
    {
        var book = Three();

        var removed = PlanBookEdits.RemoveTab(book, "b");

        Assert.Equal(["a", "c"], Ids(removed));
        Assert.Same(book.Tabs[0].Plan, removed.Tabs[0].Plan);
        Assert.Same(book.Tabs[2].Plan, removed.Tabs[1].Plan);
    }

    // 最後の 1 つは消せない．無い ID は何もしない
    [Fact]
    public void RemoveTab_LastOneOrUnknownId_ReturnsTheSameBook()
    {
        var one = PlanBook.Single(PlanOf(1));
        var three = Three();

        Assert.Same(one, PlanBookEdits.RemoveTab(one, PlanBook.FirstTabId));
        Assert.Same(three, PlanBookEdits.RemoveTab(three, "x"));
    }

    [Fact]
    public void RenameTab_ChangesTheNameOnly()
    {
        var book = Three();

        var renamed = PlanBookEdits.RenameTab(book, "b", "Sample_New");

        Assert.Equal(["Sample_A", "Sample_New", "Sample_C"], renamed.Tabs.Select(tab => tab.Name));
        Assert.Equal(["a", "b", "c"], Ids(renamed));
        Assert.Same(book.Tabs[1].Plan, renamed.Tabs[1].Plan);
        Assert.Equal("Sample_B", book.Tabs[1].Name);
    }

    [Fact]
    public void RenameTab_SameNameOrUnknownId_ReturnsTheSameBook()
    {
        var book = Three();

        Assert.Same(book, PlanBookEdits.RenameTab(book, "b", "Sample_B"));
        Assert.Same(book, PlanBookEdits.RenameTab(book, "x", "Sample_New"));
    }

    // あるタブの計画を入れ替えても，ほかのタブの Plan のインスタンスは変わらない
    [Fact]
    public void SetPlan_ChangesThatTabOnly()
    {
        var book = Three();
        var plan = PlanOf(9);

        var changed = PlanBookEdits.SetPlan(book, "b", plan);

        Assert.Same(plan, changed.Tabs[1].Plan);
        Assert.Equal("Sample_B", changed.Tabs[1].Name);
        Assert.Equal(["a", "b", "c"], Ids(changed));
        Assert.Same(book.Tabs[0].Plan, changed.Tabs[0].Plan);
        Assert.Same(book.Tabs[2].Plan, changed.Tabs[2].Plan);
        Assert.NotSame(plan, book.Tabs[1].Plan);
    }

    [Fact]
    public void SetPlan_SamePlanOrUnknownId_ReturnsTheSameBook()
    {
        var book = Three();

        Assert.Same(book, PlanBookEdits.SetPlan(book, "b", book.Tabs[1].Plan));
        Assert.Same(book, PlanBookEdits.SetPlan(book, "x", PlanOf(9)));
    }

    // 消したタブは，元に戻すと同じ位置に同じ中身で戻り，保存した状態に戻る
    [Fact]
    public void RemoveTab_CanBeUndoneThroughHistory()
    {
        var book = Three();
        var history = new History<PlanBook>(book);

        history.Apply(PlanBookEdits.RemoveTab(history.Current, "b"));
        Assert.True(history.IsDirty);

        Assert.True(history.Undo());
        Assert.Same(book, history.Current);
        Assert.False(history.IsDirty);
    }

    // 現れたタブ（消したのを元に戻した，足したのをやり直した）を選ぶ
    [Fact]
    public void ActiveAfter_AppearedTab_IsSelected()
    {
        var after = Three();
        var before = PlanBookEdits.RemoveTab(after, "c");

        Assert.Equal("c", PlanBookEdits.ActiveAfter(before, after, "a"));
    }

    [Fact]
    public void ActiveAfter_ChangedOtherTab_IsSelected()
    {
        var before = Three();
        var after = PlanBookEdits.SetPlan(before, "c", PlanOf(9));

        Assert.Equal("c", PlanBookEdits.ActiveAfter(before, after, "a"));
    }

    [Fact]
    public void ActiveAfter_ChangedActiveTab_Stays()
    {
        var before = Three();
        var after = PlanBookEdits.SetPlan(before, "b", PlanOf(9));

        Assert.Equal("b", PlanBookEdits.ActiveAfter(before, after, "b"));
    }

    // 選んでいるタブも変わっていれば，左にほかの変わったタブがあっても，そのまま
    [Fact]
    public void ActiveAfter_ChangedActiveAndOtherTab_Stays()
    {
        var before = Three();
        var after = PlanBookEdits.SetPlan(PlanBookEdits.SetPlan(before, "a", PlanOf(8)), "c", PlanOf(9));

        Assert.Equal("c", PlanBookEdits.ActiveAfter(before, after, "c"));
    }

    [Fact]
    public void ActiveAfter_TwoChangedTabs_SelectsTheLeftmost()
    {
        var before = Three();
        var after = PlanBookEdits.SetPlan(PlanBookEdits.SetPlan(before, "c", PlanOf(9)), "b", PlanOf(8));

        Assert.Equal("b", PlanBookEdits.ActiveAfter(before, after, "a"));
    }

    [Fact]
    public void ActiveAfter_RemovedActiveTab_SelectsTheSamePosition()
    {
        var before = Three();
        var after = PlanBookEdits.RemoveTab(before, "b");

        Assert.Equal("c", PlanBookEdits.ActiveAfter(before, after, "b"));
    }

    [Fact]
    public void ActiveAfter_RemovedRightmostActiveTab_SelectsTheLeftNeighbor()
    {
        var before = Three();
        var after = PlanBookEdits.RemoveTab(before, "c");

        Assert.Equal("b", PlanBookEdits.ActiveAfter(before, after, "c"));
    }

    [Fact]
    public void ActiveAfter_RemovedAnotherTab_Stays()
    {
        var before = Three();
        var after = PlanBookEdits.RemoveTab(before, "a");

        Assert.Equal("c", PlanBookEdits.ActiveAfter(before, after, "c"));
    }

    // 名前だけが変わったときは，切り替えない
    [Fact]
    public void ActiveAfter_RenameOnly_Stays()
    {
        var before = Three();
        var after = PlanBookEdits.RenameTab(before, "c", "Sample_New");

        Assert.Equal("a", PlanBookEdits.ActiveAfter(before, after, "a"));
    }

    [Fact]
    public void ActiveAfter_NothingChanged_Stays()
    {
        var book = Three();

        Assert.Equal("b", PlanBookEdits.ActiveAfter(book, book, "b"));
    }

    // 決まりは上から順: 現れたタブは，中身が変わったタブより先
    [Fact]
    public void ActiveAfter_AppearedTabWinsOverChangedTab()
    {
        var full = Three();
        var before = PlanBookEdits.RemoveTab(full, "c");
        var after = PlanBookEdits.SetPlan(full, "a", PlanOf(9));

        Assert.Equal("c", PlanBookEdits.ActiveAfter(before, after, "b"));
    }

    // 決まりは上から順: 中身が変わったタブは，選んでいたタブが消えたときの隣より先
    [Fact]
    public void ActiveAfter_ChangedTabWinsOverRemovedActiveTab()
    {
        var before = Three();
        var after = PlanBookEdits.SetPlan(PlanBookEdits.RemoveTab(before, "b"), "a", PlanOf(9));

        Assert.Equal("a", PlanBookEdits.ActiveAfter(before, after, "b"));
    }
}
