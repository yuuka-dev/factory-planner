using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

// PlannerState のうち，タブ（選んでいるタブと，その知らせ）．
// 知らせは，Refreshed の理由と TabsChanged（"Tabs"）を，上がった順に 1 つの並びにして確かめる．
public sealed class PlannerStateTabsTests
{
    private const string First = PlanBook.FirstTabId;

    // 作った直後は，名前の無い空のタブ 1 つで，それを選んでいる．
    [Fact]
    public void Starts_OneNamelessEmptyTab()
    {
        var state = Create();

        Assert.Same(PlanBook.Empty, state.Book);
        Assert.Same(state.History.Current, state.Book);
        Assert.Equal(First, state.ActiveTabId);
        Assert.Same(Plan.Empty, state.Plan);
    }

    // ----- 編集 -----

    // Apply は，選んでいるタブの計画だけを変える．ほかのタブの Plan は，同じインスタンスのまま．
    [Fact]
    public void Apply_ChangesOnlyTheActiveTab()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        var second = state.AddTab("食料");
        var firstPlan = state.Book.FindTab(First)!.Plan;
        var events = Watch(state);

        AddSmelter(state, 2);

        Assert.Equal(["Plan", "Tabs"], events);
        Assert.Equal(second, state.ActiveTabId);
        Assert.Same(state.Book.FindTab(second)!.Plan, state.Plan);
        Assert.Same(firstPlan, state.Book.FindTab(First)!.Plan);
        Assert.Equal(2, state.Result.Totals.Machines);
    }

    // ----- 足す・選ぶ -----

    // 足したタブが選ばれ，Tab の知らせが上がる．足すのは 1 回の操作で，元に戻せて，未保存になる．
    [Fact]
    public void AddTab_SelectsTheNewTab()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        state.History.MarkSaved();
        var events = Watch(state);

        var id = state.AddTab("食料");

        Assert.Equal(["Tab", "Tabs"], events);
        Assert.Equal(id, state.ActiveTabId);
        Assert.Equal([First, id], state.Book.Tabs.Select(tab => tab.Id));
        Assert.Equal("食料", state.Book.FindTab(id)!.Name);
        Assert.Same(Plan.Empty, state.Plan);
        Assert.Empty(state.Result.Nodes);
        Assert.True(state.History.IsDirty);
        Assert.True(state.History.Undo());
        Assert.True(state.History.Undo());
        Assert.False(state.History.CanUndo);
    }

    // 計画つきのタブは，履歴 1 つで足して選ぶ．元に戻すと，タブが消える．
    [Fact]
    public void AddTab_WithPlan_IsOneHistoryStep()
    {
        var state = CreateWithSample();
        state.History.MarkSaved();
        var plan = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", 3).Plan;
        var events = Watch(state);

        var id = state.AddTab("取り込み", plan);

        Assert.Equal(["Tab", "Tabs"], events);
        Assert.Equal(id, state.ActiveTabId);
        Assert.Same(plan, state.Plan);
        Assert.Equal(3, state.Result.Totals.Machines);
        Assert.True(state.History.IsDirty);
        Assert.True(state.History.Undo());
        Assert.False(state.History.CanUndo);
        Assert.Equal([First], state.Book.Tabs.Select(tab => tab.Id));
        Assert.Equal(First, state.ActiveTabId);
    }

    // 切り替えると Result が替わる．編集ではないので，未保存の印も，元に戻す・やり直しの履歴も変わらない．
    [Fact]
    public void SelectTab_SwitchesResult_WithoutTouchingHistory()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        var second = state.AddTab("食料");
        AddSmelter(state, 1);
        AddSmelter(state, 1);
        state.History.MarkSaved();
        var book = state.Book;
        var events = Watch(state);

        state.SelectTab(First);

        Assert.Equal(["Tab", "Tabs"], events);
        Assert.Equal(First, state.ActiveTabId);
        Assert.Single(state.Result.Nodes);
        Assert.Same(book, state.Book);
        Assert.False(state.History.IsDirty);
        Assert.True(state.History.CanUndo);
        Assert.False(state.History.CanRedo);

        state.SelectTab(second);

        Assert.Equal(2, state.Result.Nodes.Count);
        Assert.False(state.History.IsDirty);
    }

    // 切り替えても，やり直しの履歴は捨てない．
    [Fact]
    public void SelectTab_KeepsRedo()
    {
        var state = CreateWithSample();
        state.AddTab("食料");
        AddSmelter(state, 1);
        state.History.Undo();

        state.SelectTab(First);

        Assert.True(state.History.CanRedo);
    }

    // どちらも空の計画（同じインスタンス）でも，切り替えれば Tab の知らせが上がる．
    [Fact]
    public void SelectTab_BetweenEmptyTabs_StillRaisesTab()
    {
        var state = Create();
        state.AddTab("食料");
        var events = Watch(state);

        state.SelectTab(First);

        Assert.Equal(["Tab", "Tabs"], events);
    }

    // いまと同じタブと，無い ID では，何も上がらない．
    [Fact]
    public void SelectTab_SameOrUnknown_RaisesNothing()
    {
        var state = CreateWithSample();
        var second = state.AddTab("食料");
        var events = Watch(state);

        state.SelectTab(second);
        state.SelectTab("nope");

        Assert.Empty(events);
        Assert.Equal(second, state.ActiveTabId);
    }

    // ----- 名前を変える・消す -----

    // 名前の変更は，選んでいるタブでも，ほかのタブでも，Result を作り直さない．
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RenameTab_KeepsResult(bool active)
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        var second = state.AddTab("食料");
        var target = active ? second : First;
        var result = state.Result;
        state.History.MarkSaved();
        var events = Watch(state);

        state.RenameTab(target, "建材");

        Assert.Equal(["Tabs"], events);
        Assert.Equal("建材", state.Book.FindTab(target)!.Name);
        Assert.Equal(second, state.ActiveTabId);
        Assert.Same(result, state.Result);
        Assert.True(state.History.IsDirty);
    }

    // 同じ名前と，無い ID では，何も上がらず，履歴も増えない．
    [Fact]
    public void RenameTab_SameNameOrUnknown_RaisesNothing()
    {
        var state = CreateWithSample();
        var events = Watch(state);

        state.RenameTab(First, "");
        state.RenameTab("nope", "建材");

        Assert.Empty(events);
        Assert.False(state.History.CanUndo);
    }

    // 選んでいないタブを消しても，選んでいるタブと Result は変わらない．
    [Fact]
    public void RemoveTab_Inactive_KeepsResult()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        var second = state.AddTab("食料");
        var result = state.Result;
        var events = Watch(state);

        state.RemoveTab(First);

        Assert.Equal(["Tabs"], events);
        Assert.Equal([second], state.Book.Tabs.Select(tab => tab.Id));
        Assert.Equal(second, state.ActiveTabId);
        Assert.Same(result, state.Result);
    }

    // 選んでいるタブを消すと，同じ位置のタブ（無ければ左隣）が選ばれる．
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public void RemoveTab_Active_SelectsSamePositionElseLeft(int removed, int expected)
    {
        var state = CreateWithSample();
        string[] ids = [First, state.AddTab("食料"), state.AddTab("建材")];
        state.SelectTab(ids[removed]);
        var events = Watch(state);

        state.RemoveTab(ids[removed]);

        Assert.Equal(["Tab", "Tabs"], events);
        Assert.Equal(ids[expected], state.ActiveTabId);
    }

    // 最後の 1 つと，無い ID は消えない．何も上がらず，履歴も増えない．
    [Fact]
    public void RemoveTab_LastOrUnknown_RaisesNothing()
    {
        var state = CreateWithSample();
        var events = Watch(state);

        state.RemoveTab(First);
        state.RemoveTab("nope");

        Assert.Empty(events);
        Assert.Single(state.Book.Tabs);
        Assert.False(state.History.CanUndo);
    }

    // ----- 元に戻す・やり直し -----

    // 別のタブの編集を元に戻す・やり直すと，そのタブが選ばれる．
    [Fact]
    public void UndoRedo_EditOfAnotherTab_SelectsThatTab()
    {
        var state = CreateWithSample();
        var second = state.AddTab("食料");
        state.SelectTab(First);
        AddSmelter(state, 1);
        state.SelectTab(second);
        var events = Watch(state);

        state.History.Undo();

        Assert.Equal(["Tab", "Tabs"], events);
        Assert.Equal(First, state.ActiveTabId);
        Assert.Empty(state.Result.Nodes);

        state.SelectTab(second);
        events.Clear();
        state.History.Redo();

        Assert.Equal(["Tab", "Tabs"], events);
        Assert.Equal(First, state.ActiveTabId);
        Assert.Single(state.Result.Nodes);
    }

    // 消したタブを元に戻すと，そのタブが選ばれる．
    [Fact]
    public void Undo_RemovedTab_SelectsIt()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        state.AddTab("食料");
        state.RemoveTab(First);
        var events = Watch(state);

        state.History.Undo();

        Assert.Equal(["Tab", "Tabs"], events);
        Assert.Equal(First, state.ActiveTabId);
        Assert.Single(state.Result.Nodes);
    }

    // 足したタブ（選んでいる）を元に戻すと，消えて隣が選ばれる．やり直すと，また選ばれる．
    [Fact]
    public void UndoRedo_AddedActiveTab_SelectsNeighborThenIt()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        var second = state.AddTab("食料");
        var events = Watch(state);

        state.History.Undo();

        Assert.Equal(["Tab", "Tabs"], events);
        Assert.Equal(First, state.ActiveTabId);
        Assert.Single(state.Result.Nodes);

        events.Clear();
        state.History.Redo();

        Assert.Equal(["Tab", "Tabs"], events);
        Assert.Equal(second, state.ActiveTabId);
        Assert.Empty(state.Result.Nodes);
    }

    // 選んでいないタブの追加を元に戻しても，切り替わらない．
    [Fact]
    public void Undo_AddedInactiveTab_KeepsActive()
    {
        var state = CreateWithSample();
        state.AddTab("食料");
        state.SelectTab(First);
        var result = state.Result;
        var events = Watch(state);

        state.History.Undo();

        Assert.Equal(["Tabs"], events);
        Assert.Equal(First, state.ActiveTabId);
        Assert.Same(result, state.Result);
    }

    // 名前の変更を元に戻しても，切り替わらず，作り直さない．
    [Fact]
    public void Undo_Rename_DoesNotSwitch()
    {
        var state = CreateWithSample();
        var second = state.AddTab("食料");
        state.RenameTab(First, "鉄");
        var result = state.Result;
        var events = Watch(state);

        state.History.Undo();

        Assert.Equal(["Tabs"], events);
        Assert.Equal(second, state.ActiveTabId);
        Assert.Equal("", state.Book.FindTab(First)!.Name);
        Assert.Same(result, state.Result);
    }

    // タブの操作と編集を混ぜて，全部を元に戻し，全部をやり直す．どの 1 歩でも，選んでいるタブがあり，Result と合っている．
    [Fact]
    public void UndoAllThenRedoAll_ActiveTabAndResultStayInStep()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        var second = state.AddTab("食料");
        AddSmelter(state, 3);
        state.SelectTab(First);
        state.RenameTab(First, "鉄");
        state.RemoveTab(second);
        var last = state.Book;

        var undone = new List<string>();
        while (state.History.CanUndo)
        {
            state.History.Undo();
            AssertInStep(state);
            undone.Add(state.ActiveTabId);
        }

        Assert.Equal([second, second, second, First, First], undone);
        Assert.Same(PlanBook.Empty, state.Book);
        Assert.False(state.History.IsDirty);

        var redone = new List<string>();
        while (state.History.CanRedo)
        {
            state.History.Redo();
            AssertInStep(state);
            redone.Add(state.ActiveTabId);
        }

        Assert.Equal([First, second, second, second, First], redone);
        Assert.Same(last, state.Book);
    }

    // ----- 新規・開く -----

    // Reset は，その位置のタブを選び（範囲の外は 0），履歴を空にして未保存でなくする．知らせは Plan．
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    [InlineData(99, 0)]
    [InlineData(-1, 0)]
    public void Reset_SelectsTheTabAtIndex_AndClearsHistory(int activeIndex, int expected)
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        AddSmelter(state, 1);
        state.History.Undo();
        var book = TwoTabs();
        var events = Watch(state);

        state.Reset(book, activeIndex);

        Assert.Equal(["Plan", "Tabs"], events);
        Assert.Same(book, state.Book);
        Assert.Equal(book.Tabs[expected].Id, state.ActiveTabId);
        Assert.Equal(expected + 1, state.Result.Nodes.Count);
        Assert.False(state.History.CanUndo);
        Assert.False(state.History.CanRedo);
        Assert.False(state.History.IsDirty);
    }

    // 開き直して選ぶタブの ID が替わっても，Tab ではなく Plan で知らせる．
    [Fact]
    public void Reset_WhenTheActiveTabIdChanges_RaisesPlanNotTab()
    {
        var state = CreateWithSample();
        state.Reset(TwoTabs());
        var events = Watch(state);

        state.Reset(PlanBook.Empty);

        Assert.Equal(["Plan", "Tabs"], events);
        Assert.Equal(First, state.ActiveTabId);
        Assert.Empty(state.Result.Nodes);
    }

    // 開き直して同じ ID（t1）のタブになっても，Plan で知らせて，新しい方の計画になる．
    [Fact]
    public void Reset_SameTabId_ShowsTheNewPlan()
    {
        var state = CreateWithSample();
        var (one, _) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre");
        var (three, _) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", 3);
        state.Reset(PlanBook.Single(one));
        var events = Watch(state);
        var next = PlanBook.Single(three);

        state.Reset(next);

        Assert.Equal(["Plan", "Tabs"], events);
        Assert.Same(next, state.Book);
        Assert.Equal(First, state.ActiveTabId);
        Assert.Same(three, state.Plan);
        Assert.Equal(3, state.Result.Totals.Machines);
    }

    // 何も変わらない Reset では，何も上がらない．
    [Fact]
    public void Reset_NothingChanges_RaisesNothing()
    {
        var state = CreateWithSample();
        var book = TwoTabs();
        state.Reset(book, 1);
        var events = Watch(state);

        state.Reset(book, 1);

        Assert.Empty(events);
    }

    // 同じ並びで履歴も空でも，選ぶタブが違えば，そのタブにして知らせる．
    [Fact]
    public void Reset_SameCleanBook_OtherTab_RaisesPlan()
    {
        var state = CreateWithSample();
        var book = TwoTabs();
        state.Reset(book);
        var events = Watch(state);

        state.Reset(book, 1);

        Assert.Equal(["Plan", "Tabs"], events);
        Assert.Equal(book.Tabs[1].Id, state.ActiveTabId);
        Assert.Equal(2, state.Result.Nodes.Count);
    }

    // 同じ並びでも，履歴があれば捨てて，知らせる．
    [Fact]
    public void Reset_SameBookWithRedo_ClearsItAndRaisesPlan()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        state.History.Undo();
        var events = Watch(state);

        state.Reset(state.Book);

        Assert.Equal(["Plan", "Tabs"], events);
        Assert.False(state.History.CanRedo);
    }

    // Reset の間に上がる履歴の知らせを受ける側も，新しい並びと，その中のタブを見る．
    [Fact]
    public void Reset_HistorySubscribersSeeTheNewActiveTab()
    {
        var state = CreateWithSample();
        var seen = new List<(string Id, int Nodes)>();
        state.History.Changed += (_, _) => seen.Add((state.ActiveTabId, state.Plan.Nodes.Count));

        state.Reset(TwoTabs(), 1);

        Assert.Equal([("x2", 2)], seen);
    }

    // 「保存した」の印を付けただけでは，Refreshed も TabsChanged も上がらない．
    [Fact]
    public void MarkSaved_RaisesNothing()
    {
        var state = CreateWithSample();
        state.AddTab("食料");
        var events = Watch(state);

        state.History.MarkSaved();

        Assert.Empty(events);
    }

    // TabsChanged が上がる時点で，選んでいるタブと Result は合っている．
    [Fact]
    public void TabsChanged_ComesAfterResultIsRebuilt()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        var seen = new List<int>();
        state.TabsChanged += () => seen.Add(state.Result.Nodes.Count);

        state.AddTab("食料");
        state.SelectTab(First);

        Assert.Equal([0, 1], seen);
    }

    // Refreshed を受けた側がその中で編集しても，選んでいるタブ・計画・Result は合っていて，
    // TabsChanged は，外側と内側の 2 回とも，編集後の並びで上がる．
    [Fact]
    public void Apply_InsideRefreshed_StaysInStep()
    {
        var state = CreateWithSample();
        var second = state.AddTab("食料");
        state.SelectTab(First);
        var edited = false;
        state.Refreshed += _ =>
        {
            if (!edited)
            {
                edited = true;
                AddSmelter(state, 3);
            }
        };
        var seen = new List<(string Id, PlanBook Book)>();
        state.TabsChanged += () => seen.Add((state.ActiveTabId, state.Book));

        state.SelectTab(second);

        Assert.Equal(second, state.ActiveTabId);
        Assert.Single(state.Plan.Nodes);
        Assert.Empty(state.Book.FindTab(First)!.Plan.Nodes);
        AssertInStep(state);
        Assert.Equal(3, state.Result.Totals.Machines);
        Assert.Equal([(second, state.Book), (second, state.Book)], seen);
    }

    private static PlannerState Create() => new(new Loc());

    private static PlannerState CreateWithSample()
    {
        var state = Create();
        state.SetDataset(SampleData.Load());
        return state;
    }

    private static List<string> Watch(PlannerState state)
    {
        var events = new List<string>();
        state.Refreshed += reason => events.Add(reason.ToString());
        state.TabsChanged += () => events.Add("Tabs");
        return events;
    }

    private static void AddSmelter(PlannerState state, int count)
    {
        var (plan, _) = Plans.Machine(state.Plan, "SampleSmelter", "SampleSmeltOre", count);
        state.Apply(plan);
    }

    // タブ 2 つ（箱は 1 つと 2 つ）
    private static PlanBook TwoTabs()
    {
        var (one, _) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre");
        var (two, _) = Plans.Machine(one, "SampleSmelter", "SampleSmeltOre", 3);
        return new PlanBook([new PlanTab("x1", "", one), new PlanTab("x2", "食料", two)]);
    }

    // 選んでいるタブが並びにあり，Result が，そのタブの計画のもの
    private static void AssertInStep(PlannerState state)
    {
        Assert.Same(state.Book.FindTab(state.ActiveTabId)!.Plan, state.Plan);
        Assert.Equal(state.Plan.Nodes.Count, state.Result.Nodes.Count);
        Assert.Equal(
            PlanCalculator.Calculate(state.Plan, state.Dataset).Totals.Machines,
            state.Result.Totals.Machines);
    }
}
