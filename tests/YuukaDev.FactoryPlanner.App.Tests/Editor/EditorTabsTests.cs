using YuukaDev.FactoryPlanner.App.Editor;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;
using static YuukaDev.FactoryPlanner.App.Tests.EditorProjectionTests;

namespace YuukaDev.FactoryPlanner.App.Tests;

// タブを切り替えたときに，編集面（と，そのまわりの部品）が前のタブのものを何も引き継がないこと．
// どのタブも，箱の ID は n1 から振るので，同じ ID の箱が別のタブにある状態で確かめる．
public sealed class EditorTabsTests
{
    private const string First = PlanBook.FirstTabId;

    // 選択は空になり，箱と線の表示の部品は作り直す．戻ると，1 つ目のタブの位置と台数が出る．
    [Fact]
    public void SwitchTab_ClearsSelection_AndRebuildsBoxes()
    {
        var (state, second) = TwoLinkedTabs();
        var editor = new EditorViewModel(state);
        var node = Node(editor, "n1");
        var link = Assert.Single(editor.Links);
        editor.SelectedNodes.Add(node);
        editor.SelectedLinks.Add(link);

        state.SelectTab(second);

        Assert.Empty(editor.SelectedNodes);
        Assert.Empty(editor.SelectedLinks);
        Assert.NotSame(node, Node(editor, "n1"));
        Assert.NotSame(link, Assert.Single(editor.Links));
        Assert.Equal((new Point(300, 400), "5"), (Node(editor, "n1").Location, Node(editor, "n1").CountText));

        state.SelectTab(First);

        Assert.Empty(editor.SelectedNodes);
        Assert.NotSame(node, Node(editor, "n1"));
        Assert.Equal((new Point(20, 40), "2"), (Node(editor, "n1").Location, Node(editor, "n1").CountText));
    }

    // 前のタブの箱の台数の欄が，あとから確定しても，どちらのタブも変わらない．
    [Fact]
    public void SwitchTab_StaleCountCommit_ChangesNeitherTab()
    {
        var (state, second) = TwoLinkedTabs();
        var editor = new EditorViewModel(state);
        var node = Node(editor, "n1");
        node.CountText = "9";

        state.SelectTab(second);
        var book = state.Book;
        node.CountText = "9";
        node.CommitCountCommand.Execute(null);

        Assert.Same(book, state.Book);
        Assert.Equal("5", Node(editor, "n1").CountText);
    }

    // 選んでいるタブを消して，隣のタブに同じ ID の箱があっても，消えたタブの箱の欄は何も変えない．
    [Fact]
    public void RemoveActiveTab_StaleCountCommit_DoesNothing()
    {
        var (state, second) = TwoLinkedTabs();
        state.SelectTab(second);
        var editor = new EditorViewModel(state);
        var node = Node(editor, "n1");

        state.RemoveTab(second);
        var book = state.Book;
        node.CountText = "9";
        node.CommitCountCommand.Execute(null);

        Assert.Same(book, state.Book);
        Assert.Equal("2", Node(editor, "n1").CountText);
    }

    // 線を引いている途中で切り替えたら，引くのをやめる（離しても，どちらのタブにも線は増えず，候補も開かない）．
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SwitchTab_CancelsThePendingLink(bool releaseOnStart)
    {
        var state = CreateState();
        AddSmelter(state);
        Add(state, "SampleCaster", "SampleCastPlate");
        var second = state.AddTab("食料");
        AddSmelter(state);
        Add(state, "SampleCaster", "SampleCastPlate");
        state.SelectTab(First);
        var editor = new EditorViewModel(state);
        var start = Output(Node(editor, "n1"), "Sample_Melt");
        editor.Pending.StartedCommand.Execute(start);

        state.SelectTab(second);
        var book = state.Book;
        editor.Pending.CompletedCommand.Execute(releaseOnStart ? start : Input(Node(editor, "n2"), "Sample_Melt"));

        Assert.Same(book, state.Book);
        Assert.False(editor.Candidates.IsOpen);
    }

    // 候補の窓は閉じ，前のタブの候補を選んでも何も足さない．収支は，いまのタブのものになる．
    [Fact]
    public void SwitchTab_ClosesCandidates_AndBalanceFollows()
    {
        var (state, second) = TwoLinkedTabs();
        var editor = new EditorViewModel(state);
        var balance = new BalanceViewModel(state);
        var machines = balance.Machines;
        editor.Candidates.Open(Input(Node(editor, "n1"), "Sample_Ore"));
        Assert.True(editor.Candidates.IsOpen);
        var item = editor.Candidates.Items[0];

        state.SelectTab(second);
        var book = state.Book;
        editor.Candidates.ChooseCommand.Execute(item);

        Assert.False(editor.Candidates.IsOpen);
        Assert.Same(book, state.Book);
        Assert.NotEqual(machines, balance.Machines);
        Assert.Equal(state.Loc.Format("right.machines.value", state.Result.Totals.Machines), balance.Machines);
    }

    // 左の一覧の絞り込みと探す欄は，タブを切り替えても変わらない．
    [Fact]
    public void SwitchTab_KeepsTheLeftList()
    {
        var (state, second) = TwoLinkedTabs();
        var list = new RecipeListViewModel(state, (_, _) => { }, () => { });
        list.SearchText = "板";
        list.OpenProductCommand.Execute(list.ProductRows.Single(row => row.ProductId == "Sample_Plate"));
        var (focus, rows) = (list.Focus, list.Rows);

        state.SelectTab(second);

        Assert.Equal("板", list.SearchText);
        Assert.Same(focus, list.Focus);
        Assert.True(rows == list.Rows);   // ImmutableArray の == は，同じ配列かどうか
    }

    // 2 つのタブに，炉（n1）の溶湯を鋳型（n2）へつないだ計画を置き，1 つ目を選んで返す．
    // 1 つ目は炉 2 台で (20, 40)，2 つ目は炉 5 台で (300, 400)．
    private static (PlannerState State, string Second) TwoLinkedTabs()
    {
        var state = CreateState();
        Fill(state, 2, 20, 40);
        var second = state.AddTab("食料");
        Fill(state, 5, 300, 400);
        state.SelectTab(First);
        return (state, second);
    }

    private static void Fill(PlannerState state, int count, double x, double y)
    {
        var smelter = AddSmelter(state, count, x, y);
        var caster = Add(state, "SampleCaster", "SampleCastPlate", x: x + 400, y: y);
        Link(state, smelter, caster, "Sample_Melt");
    }
}
