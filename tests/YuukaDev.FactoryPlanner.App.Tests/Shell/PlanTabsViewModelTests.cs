using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

// タブの帯の裏側（足す・消す・名前を変える・切り替える）
public sealed class PlanTabsViewModelTests
{
    private readonly PlannerState _state = new(new Loc());
    private readonly PlanTabsViewModel _tabs;

    public PlanTabsViewModelTests() => _tabs = new PlanTabsViewModel(_state);

    // ----- 最初 -----

    // 最初は，選んでいる「計画 1」1 つで，消せない．状態の名前は空のまま．
    [Fact]
    public void Starts_OneSelectedTab_ThatCannotClose()
    {
        var item = Assert.Single(_tabs.Tabs);

        Assert.Equal(PlanBook.FirstTabId, item.Id);
        Assert.Equal("計画 1", item.Label);
        Assert.True(item.IsSelected);
        Assert.False(item.CanClose);
        Assert.False(item.IsEditing);
        Assert.Equal("", _state.Book.Tabs[0].Name);
    }

    // ----- 足す -----

    // 足すと右の端に「計画 2」が足されて選ばれる．消してもう 1 回足すと，また「計画 2」．
    [Fact]
    public void Add_AppendsAndSelects_WithTheNextName()
    {
        _tabs.AddCommand.Execute(null);

        Assert.Equal(["計画 1", "計画 2"], Labels());
        Assert.Equal([false, true], _tabs.Tabs.Select(item => item.IsSelected));
        Assert.All(_tabs.Tabs, item => Assert.True(item.CanClose));
        Assert.Equal("計画 2", _state.Book.Tabs[1].Name);

        _tabs.Tabs[1].CloseCommand.Execute(null);
        _tabs.AddCommand.Execute(null);

        Assert.Equal(["計画 1", "計画 2"], Labels());
        Assert.Equal("計画 2", _state.Book.Tabs[1].Name);
    }

    // 番号は，出している名前のどれとも重ならない最小のもの．
    [Fact]
    public void Add_UsesTheSmallestFreeNumber()
    {
        Rename(_tabs.Tabs[0], "鉄");

        _tabs.AddCommand.Execute(null);

        Assert.Equal("計画 1", _state.Book.Tabs[1].Name);
    }

    // ----- 選ぶ・隣へ -----

    // 押したタブ・右隣・左隣を選ぶ．端では反対の端へ回る．
    [Fact]
    public void SelectNextPrevious_ChangeTheActiveTab_AndWrapAround()
    {
        _tabs.AddCommand.Execute(null);
        _tabs.AddCommand.Execute(null);

        _tabs.NextCommand.Execute(null);
        Assert.Equal(0, Selected());
        _tabs.PreviousCommand.Execute(null);
        Assert.Equal(2, Selected());
        _tabs.PreviousCommand.Execute(null);
        Assert.Equal(1, Selected());
        _tabs.NextCommand.Execute(null);
        Assert.Equal(2, Selected());
        _tabs.Tabs[0].SelectCommand.Execute(null);
        Assert.Equal(0, Selected());
    }

    // タブが 1 つのときの隣へ・消す・いまのタブを選ぶ は，何もしない（切り替えの前の知らせも上げない）．
    [Fact]
    public void SingleTab_NextPreviousCloseSelect_DoNothing()
    {
        var switching = 0;
        _tabs.Switching += () => switching++;
        var book = _state.Book;

        _tabs.NextCommand.Execute(null);
        _tabs.PreviousCommand.Execute(null);
        _tabs.Tabs[0].CloseCommand.Execute(null);
        _tabs.Tabs[0].SelectCommand.Execute(null);

        Assert.Equal(0, switching);
        Assert.Same(book, _state.Book);
        Assert.False(_state.History.CanUndo);
        Assert.Single(_tabs.Tabs);
    }

    // ----- 消す -----

    // 消すと項目も消え，元に戻すと戻る．選んでいるタブを消したら，隣が選ばれる．
    [Fact]
    public void Close_Removes_AndUndoBringsItBack()
    {
        _tabs.AddCommand.Execute(null);

        _tabs.Tabs[1].CloseCommand.Execute(null);

        var left = Assert.Single(_tabs.Tabs);
        Assert.True(left.IsSelected);
        Assert.False(left.CanClose);

        Assert.True(_state.History.Undo());

        Assert.Equal(["計画 1", "計画 2"], Labels());
        Assert.Equal(1, Selected());
        Assert.All(_tabs.Tabs, item => Assert.True(item.CanClose));
    }

    // 選んでいないタブを消しても，選んでいるタブは変わらない．
    [Fact]
    public void Close_AnotherTab_KeepsTheSelection()
    {
        _tabs.AddCommand.Execute(null);
        var second = _state.ActiveTabId;

        _tabs.Tabs[0].CloseCommand.Execute(null);

        Assert.Equal(second, _state.ActiveTabId);
        Assert.Equal(["計画 2"], Labels());
    }

    // ----- 名前 -----

    // 名前を変え始めると，出している名前が入る．
    [Fact]
    public void BeginRename_PutsTheLabelInTheEditText()
    {
        var item = _tabs.Tabs[0];

        item.BeginRenameCommand.Execute(null);

        Assert.True(item.IsEditing);
        Assert.Equal("計画 1", item.EditText);
    }

    // 確定すると，前後の空白を落として名前になる．
    [Theory]
    [InlineData("鉄", "鉄")]
    [InlineData("  鉄  ", "鉄")]
    [InlineData("🏭 第 2 工場", "🏭 第 2 工場")]
    public void CommitRename_SetsTheTrimmedName(string typed, string expected)
    {
        var item = _tabs.Tabs[0];

        Rename(item, typed);

        Assert.False(item.IsEditing);
        Assert.Equal(expected, _state.Book.Tabs[0].Name);
        Assert.Equal(expected, item.Label);
        Assert.True(_state.History.CanUndo);
    }

    // 長い名前も，そのまま入る．
    [Fact]
    public void CommitRename_KeepsALongName()
    {
        var name = new string('あ', 200);

        Rename(_tabs.Tabs[0], name);

        Assert.Equal(name, _state.Book.Tabs[0].Name);
    }

    // 空にして確定しても変えない（全角の空白だけも同じ）．履歴も増えない．
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u3000")]
    public void CommitRename_Blank_ChangesNothing(string typed)
    {
        var item = _tabs.Tabs[0];

        Rename(item, typed);

        Assert.False(item.IsEditing);
        Assert.Equal("", _state.Book.Tabs[0].Name);
        Assert.Equal("計画 1", item.Label);
        Assert.False(_state.History.CanUndo);
    }

    // 名前の無いタブを，開いてそのまま確定しても，名前は付かない（保存の版が上がらない）．
    [Fact]
    public void CommitRename_Untouched_NamelessTabStaysNameless()
    {
        var item = _tabs.Tabs[0];
        item.BeginRenameCommand.Execute(null);

        item.CommitRenameCommand.Execute(null);

        Assert.False(item.IsEditing);
        Assert.Equal("", _state.Book.Tabs[0].Name);
        Assert.False(_state.History.CanUndo);
    }

    // ファイルから来た，前後に空白のある名前も，開いて閉じただけでは書き換えない．
    [Fact]
    public void CommitRename_Untouched_KeepsSurroundingSpaces()
    {
        _state.Reset(new PlanBook([new PlanTab("t1", "  鉄  ", Plan.Empty)]));
        var item = _tabs.Tabs[0];
        item.BeginRenameCommand.Execute(null);

        item.CommitRenameCommand.Execute(null);

        Assert.Equal("  鉄  ", _state.Book.Tabs[0].Name);
        Assert.False(_state.History.IsDirty);
    }

    // 打ち替えていなければ，打っている間に番号がずれても，名前を付けない．
    [Fact]
    public void CommitRename_Untouched_AfterTheNumberShifts_StaysNameless()
    {
        _state.Reset(new PlanBook([new PlanTab("t1", "鉄", Plan.Empty), new PlanTab("t2", "", Plan.Empty)]), 1);
        var item = _tabs.Tabs[1];
        item.BeginRenameCommand.Execute(null);

        _state.RemoveTab("t1");
        item.CommitRenameCommand.Execute(null);

        Assert.Equal("", Assert.Single(_state.Book.Tabs).Name);
    }

    // 取り消すと変わらない．そのあと確定が呼ばれても（フォーカスが外れたとき），変わらない．
    [Fact]
    public void CancelRename_ChangesNothing_EvenIfCommitFollows()
    {
        var item = _tabs.Tabs[0];
        item.BeginRenameCommand.Execute(null);
        item.EditText = "鉄";

        item.CancelRenameCommand.Execute(null);
        item.CommitRenameCommand.Execute(null);

        Assert.False(item.IsEditing);
        Assert.Equal("", _state.Book.Tabs[0].Name);
        Assert.False(_state.History.CanUndo);
    }

    // 別のタブの名前を変え始めたら，前のものは取り消す．
    [Fact]
    public void BeginRename_CancelsTheOtherOne()
    {
        _tabs.AddCommand.Execute(null);
        var first = _tabs.Tabs[0];
        first.BeginRenameCommand.Execute(null);
        first.EditText = "鉄";

        _tabs.Tabs[1].BeginRenameCommand.Execute(null);

        Assert.False(first.IsEditing);
        Assert.True(_tabs.Tabs[1].IsEditing);
        Assert.Equal("", _state.Book.Tabs[0].Name);
    }

    // ほかの理由で並びを合わせ直しても，項目も打ちかけも残る．
    [Fact]
    public void Tabs_KeepInstancesAndEditing_WhenSynced()
    {
        _tabs.AddCommand.Execute(null);
        var first = _tabs.Tabs[0];
        var second = _tabs.Tabs[1];
        second.BeginRenameCommand.Execute(null);
        second.EditText = "食";

        _state.Apply(Plans.Machine(_state.Plan, "SampleCaster", "SampleCastPlate").Plan);
        _state.RenameTab(first.Id, "鉄");
        _state.Loc.Language = UiLanguage.English;

        Assert.Same(first, _tabs.Tabs[0]);
        Assert.Same(second, _tabs.Tabs[1]);
        Assert.Equal("鉄", first.Label);
        Assert.True(second.IsEditing);
        Assert.Equal("食", second.EditText);

        // 足すとタブが替わるので，打ちかけは残らない．項目は同じまま
        _state.AddTab("建材");

        Assert.Same(first, _tabs.Tabs[0]);
        Assert.Same(second, _tabs.Tabs[1]);
        Assert.False(second.IsEditing);
    }

    // 編集中のタブが消えたら，その編集はやめる．元に戻して戻った項目は，編集中ではない．
    [Fact]
    public void RemovedTab_StopsEditing()
    {
        _tabs.AddCommand.Execute(null);
        _tabs.Tabs[0].SelectCommand.Execute(null);
        var second = _tabs.Tabs[1];
        second.BeginRenameCommand.Execute(null);
        second.EditText = "食料";

        _state.RemoveTab(second.Id);

        Assert.False(second.IsEditing);
        Assert.True(_state.History.Undo());
        second.CommitRenameCommand.Execute(null);
        Assert.False(_tabs.Tabs[1].IsEditing);
        Assert.Equal("計画 2", _state.Book.Tabs[1].Name);
    }

    // 打ちかけをやめると，確定が呼ばれても名前は変わらない．打っていないときは，何もしない．
    [Fact]
    public void CancelRename_DropsTheEdit()
    {
        var item = _tabs.Tabs[0];
        _tabs.CancelRename();
        item.BeginRenameCommand.Execute(null);
        item.EditText = "鉄";

        _tabs.CancelRename();
        item.CommitRenameCommand.Execute(null);

        Assert.False(item.IsEditing);
        Assert.Equal("", _state.Book.Tabs[0].Name);
        Assert.False(_state.History.CanUndo);
    }

    // 打っている途中に元に戻してタブが替わったら，打ちかけは捨てる．あとで確定が呼ばれても，何も書かず，やり直せる．
    [Fact]
    public void Undo_ThatSwitchesTabs_DropsTheEdit()
    {
        _tabs.AddCommand.Execute(null);
        var second = _state.ActiveTabId;
        _tabs.Tabs[0].SelectCommand.Execute(null);
        _state.Apply(Plans.Machine(_state.Plan, "SampleCaster", "SampleCastPlate").Plan);
        _tabs.Tabs[1].SelectCommand.Execute(null);
        var item = _tabs.Tabs[1];
        item.BeginRenameCommand.Execute(null);
        item.EditText = "打ちかけ";

        _state.History.Undo();
        Assert.Equal(PlanBook.FirstTabId, _state.ActiveTabId);
        item.CommitRenameCommand.Execute(null);

        Assert.False(item.IsEditing);
        Assert.Equal(["", "計画 2"], _state.Book.Tabs.Select(tab => tab.Name));
        Assert.Equal(second, _state.Book.Tabs[1].Id);
        Assert.True(_state.History.CanRedo);
    }

    // やり直しでタブが替わっても同じ．
    [Fact]
    public void Redo_ThatSwitchesTabs_DropsTheEdit()
    {
        _tabs.AddCommand.Execute(null);
        _tabs.Tabs[0].SelectCommand.Execute(null);
        _state.Apply(Plans.Machine(_state.Plan, "SampleCaster", "SampleCastPlate").Plan);
        _state.History.Undo();
        _tabs.Tabs[1].SelectCommand.Execute(null);
        var item = _tabs.Tabs[1];
        item.BeginRenameCommand.Execute(null);
        item.EditText = "打ちかけ";

        _state.History.Redo();
        Assert.Equal(PlanBook.FirstTabId, _state.ActiveTabId);
        var book = _state.Book;
        item.CommitRenameCommand.Execute(null);

        Assert.False(item.IsEditing);
        Assert.Same(book, _state.Book);
    }

    // タブが替わらない元に戻す（同じタブの中の編集）では，打ちかけは続く．
    [Fact]
    public void Undo_WithinTheSameTab_KeepsTheEdit()
    {
        _state.Apply(Plans.Machine(_state.Plan, "SampleCaster", "SampleCastPlate").Plan);
        var item = _tabs.Tabs[0];
        item.BeginRenameCommand.Execute(null);
        item.EditText = "打ちかけ";

        _state.History.Undo();

        Assert.Empty(_state.Plan.Nodes);
        Assert.True(item.IsEditing);
        Assert.Equal("打ちかけ", item.EditText);
    }

    // ----- 切り替えの前の知らせ -----

    // 選ぶ・足す・消す・隣へ のたびに，状態が変わる前に 1 回上がる．
    [Fact]
    public void Switching_IsRaisedOnce_BeforeTheStateChanges()
    {
        var seen = new List<(string Active, PlanBook Book)>();
        _tabs.Switching += () => seen.Add((_state.ActiveTabId, _state.Book));

        ExpectOneSwitchingBefore(() => _tabs.AddCommand.Execute(null));
        ExpectOneSwitchingBefore(() => _tabs.Tabs[0].SelectCommand.Execute(null));
        ExpectOneSwitchingBefore(() => _tabs.NextCommand.Execute(null));
        ExpectOneSwitchingBefore(() => _tabs.PreviousCommand.Execute(null));
        ExpectOneSwitchingBefore(() => _tabs.Tabs[1].CloseCommand.Execute(null));

        void ExpectOneSwitchingBefore(Action operation)
        {
            seen.Clear();
            var before = (_state.ActiveTabId, _state.Book);

            operation();

            Assert.Equal(before, Assert.Single(seen));
            Assert.NotEqual(before, (_state.ActiveTabId, _state.Book));
        }
    }

    // 元に戻す・やり直しでの切り替えと，名前の変更では上がらない．
    [Fact]
    public void Switching_IsNotRaised_ByUndoOrRename()
    {
        _tabs.AddCommand.Execute(null);
        var switching = 0;
        _tabs.Switching += () => switching++;

        Rename(_tabs.Tabs[1], "食料");
        _tabs.Tabs[1].BeginRenameCommand.Execute(null);
        _tabs.Tabs[1].CancelRenameCommand.Execute(null);
        _state.History.Undo();
        _state.History.Undo();
        _state.History.Redo();

        Assert.Equal(0, switching);
    }

    // 知らせを受けた側が前のタブに確定した中身は残り，足すタブの名前は，そのあとの並びで決める．
    [Fact]
    public void Add_UsesTheStateAfterSwitching()
    {
        var committed = false;
        _tabs.Switching += () =>
        {
            if (!committed)
            {
                committed = true;
                _state.Apply(Plans.Machine(_state.Plan, "SampleCaster", "SampleCastPlate").Plan);
                _state.RenameTab(_state.ActiveTabId, "計画 2");
            }
        };

        _tabs.AddCommand.Execute(null);

        Assert.Equal(["計画 2", "計画 1"], _state.Book.Tabs.Select(tab => tab.Name));
        Assert.Single(_state.Book.Tabs[0].Plan.Nodes);
        Assert.Empty(_state.Book.Tabs[1].Plan.Nodes);
    }

    // 隣へ は，知らせのあとの並びで決める．
    [Fact]
    public void Next_UsesTheStateAfterSwitching()
    {
        _tabs.AddCommand.Execute(null);
        _tabs.AddCommand.Execute(null);
        _tabs.Tabs[0].SelectCommand.Execute(null);
        var third = _tabs.Tabs[2].Id;
        _tabs.Switching += () => _state.RemoveTab(_tabs.Tabs[1].Id);

        _tabs.NextCommand.Execute(null);

        Assert.Equal(third, _state.ActiveTabId);
    }

    // ----- 言語 -----

    // 言語を替えると，名前の無いタブの表示だけが替わる．入れた名前は替わらない．
    [Fact]
    public void Language_ChangesOnlyTheNamelessLabels()
    {
        _tabs.AddCommand.Execute(null);

        _state.Loc.Language = UiLanguage.English;

        Assert.Equal(["Plan 1", "計画 2"], Labels());

        _tabs.AddCommand.Execute(null);

        Assert.Equal("Plan 2", _state.Book.Tabs[2].Name);
    }

    private IEnumerable<string> Labels() => _tabs.Tabs.Select(item => item.Label);

    // 選んでいる項目の位置．状態の選んでいるタブと同じであることも確かめる
    private int Selected()
    {
        var item = Assert.Single(_tabs.Tabs, tab => tab.IsSelected);
        Assert.Equal(_state.ActiveTabId, item.Id);
        return _tabs.Tabs.IndexOf(item);
    }

    private static void Rename(PlanTabItem item, string name)
    {
        item.BeginRenameCommand.Execute(null);
        item.EditText = name;
        item.CommitRenameCommand.Execute(null);
    }
}
