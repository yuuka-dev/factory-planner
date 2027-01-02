using YuukaDev.FactoryPlanner.App.Editor;
using YuukaDev.FactoryPlanner.App.State;
using static YuukaDev.FactoryPlanner.App.Tests.EditorProjectionTests;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class EditorEditingTests
{
    // 出口から入口へ引くと，線が足される．
    [Fact]
    public void Drag_OutputToInput_AddsLink()
    {
        var (state, editor) = SmelterAndCaster();
        var notices = Notices(editor);

        Drag(editor, Output(Node(editor, "n1"), "Sample_Melt"), Input(Node(editor, "n2"), "Sample_Melt"));

        Assert.Equal([MeltLink("n1", "n2")], state.Plan.Links);
        Assert.Single(editor.Links);
        Assert.Empty(notices);
    }

    // 入口から出口へ引いても，線は出口から入口になる．
    [Fact]
    public void Drag_InputToOutput_AddsSameLink()
    {
        var (state, editor) = SmelterAndCaster();

        Drag(editor, Input(Node(editor, "n2"), "Sample_Melt"), Output(Node(editor, "n1"), "Sample_Melt"));

        Assert.Equal([MeltLink("n1", "n2")], state.Plan.Links);
    }

    // 向きが同じ口どうしは，つなげずに知らせる．
    [Fact]
    public void Drag_SameDirection_Notices()
    {
        var (state, editor) = SmelterAndCaster();
        var notices = Notices(editor);

        AssertUnchanged(state, () =>
            Drag(editor, Output(Node(editor, "n1"), "Sample_Melt"), Output(Node(editor, "n2"), "Sample_Plate")));

        Assert.Equal(["出口から入口へつないでください．"], notices);
    }

    // 製品が違う口は，つなげずに知らせる．
    [Fact]
    public void Drag_DifferentProduct_Notices()
    {
        var (state, editor) = SmelterAndCaster();
        var notices = Notices(editor);

        AssertUnchanged(state, () =>
            Drag(editor, Output(Node(editor, "n1"), "Sample_Dross"), Input(Node(editor, "n2"), "Sample_Melt")));

        Assert.Equal(["製品が違うので，つなげません．"], notices);
    }

    // 同じ箱の出口と入口は，つなげずに知らせる．
    [Fact]
    public void Drag_SameNode_Notices()
    {
        var state = CreateState();
        var (plan, id) = Plans.Manual(state.Plan, "往復", outputs: "Sample_Ore:5", inputs: "Sample_Ore:5");
        state.Apply(plan);
        var editor = new EditorViewModel(state);
        var notices = Notices(editor);

        AssertUnchanged(state, () =>
            Drag(editor, Output(Node(editor, id), "Sample_Ore"), Input(Node(editor, id), "Sample_Ore")));

        Assert.Equal(["同じ箱の口どうしは，つなげません．"], notices);
    }

    // 量が決まっていない口は，つなげずに知らせる．
    [Fact]
    public void Drag_UnknownQuantity_Notices()
    {
        var state = CreateState();
        var mixer = Add(state, "SampleMixer", "SampleMixGel");
        var (plan, sink) = Plans.Manual(state.Plan, "使う", inputs: "Sample_Lump:5");
        state.Apply(plan);
        var editor = new EditorViewModel(state);
        var notices = Notices(editor);

        AssertUnchanged(state, () =>
            Drag(editor, Output(Node(editor, mixer), "Sample_Lump"), Input(Node(editor, sink), "Sample_Lump")));

        Assert.Equal(["量が決まっていない口には，つなげません．"], notices);
    }

    // もうある線を引くと，知らせるだけで，線は増えない．
    [Fact]
    public void Drag_AlreadyLinked_Notices()
    {
        var (state, editor) = SmelterAndCaster();
        var notices = Notices(editor);
        var source = Output(Node(editor, "n1"), "Sample_Melt");
        var target = Input(Node(editor, "n2"), "Sample_Melt");
        Drag(editor, source, target);

        AssertUnchanged(state, () => Drag(editor, source, target));

        Assert.Equal(["もうつながっています．"], notices);
        Assert.Single(state.Plan.Links);
    }

    // 幻の丸からは，つなげずに知らせる．
    [Fact]
    public void Drag_FromPhantomPort_Notices()
    {
        var state = CreateState();
        var missing = Add(state, "Nope", "NopeRecipe");
        var first = Add(state, "SampleCaster", "SampleCastPlate");
        var second = Add(state, "SampleCaster", "SampleCastPlate");
        Link(state, missing, first, "Sample_Melt");
        var editor = new EditorViewModel(state);
        var notices = Notices(editor);
        var phantom = Output(Node(editor, missing), "Sample_Melt");
        Assert.True(phantom.IsPhantom);

        AssertUnchanged(state, () => Drag(editor, phantom, Input(Node(editor, second), "Sample_Melt")));

        Assert.Equal(["この口には，つなげません．"], notices);
    }

    // 空いた所で離したら，何もしない．
    [Fact]
    public void Drop_OnEmpty_DoesNothing()
    {
        var (state, editor) = SmelterAndCaster();
        var notices = Notices(editor);
        var clicked = Clicks(editor);

        AssertUnchanged(state, () => Drag(editor, Output(Node(editor, "n1"), "Sample_Melt"), null));

        Assert.Empty(notices);
        Assert.Empty(clicked);
    }

    // 始めた丸の上でそのまま離すと，「押した」になる．
    [Fact]
    public void Click_OnPort_RaisesPortClicked()
    {
        var (state, editor) = SmelterAndCaster();
        var clicked = Clicks(editor);
        var port = Output(Node(editor, "n1"), "Sample_Melt");

        AssertUnchanged(state, () => Drag(editor, port, port));

        Assert.Same(port, Assert.Single(clicked));
    }

    // 引き終えたら始めた丸は忘れるので，始めずに終えても何もしない．
    [Fact]
    public void Completed_WithoutStart_DoesNothing()
    {
        var (state, editor) = SmelterAndCaster();
        var clicked = Clicks(editor);
        Drag(editor, Output(Node(editor, "n1"), "Sample_Melt"), null);

        AssertUnchanged(state, () =>
            editor.Pending.CompletedCommand.Execute(Input(Node(editor, "n2"), "Sample_Melt")));

        Assert.Empty(clicked);
    }

    // 動かした箱は刻みに合わせて計画へ写し，何個でも 1 回で元に戻る．
    [Fact]
    public void DragCompleted_MovesChangedNodes_Snapped_OneUndoStep()
    {
        var state = CreateState();
        var first = AddSmelter(state);
        var second = Add(state, "SampleCaster", "SampleCastPlate", 1, 300, 0);
        var editor = new EditorViewModel(state);
        Node(editor, first).Location = new Point(33, 47);
        Node(editor, second).Location = new Point(310, 95);

        editor.DragCompletedCommand.Execute(null);

        Assert.Equal((40d, 40d), PositionOf(state, first));
        Assert.Equal((320d, 100d), PositionOf(state, second));
        Assert.Equal(new Point(40, 40), Node(editor, first).Location);
        Assert.Equal(new Point(320, 100), Node(editor, second).Location);

        Assert.True(state.History.Undo());

        Assert.Equal((0d, 0d), PositionOf(state, first));
        Assert.Equal((300d, 0d), PositionOf(state, second));
    }

    // 何も動いていなければ，計画は変えない．
    [Fact]
    public void DragCompleted_NothingMoved_KeepsPlan()
    {
        var (state, editor) = SmelterAndCaster();

        AssertUnchanged(state, () => editor.DragCompletedCommand.Execute(null));
    }

    // 有限でない位置は計画に入れず，箱を計画の位置に戻す．
    [Fact]
    public void DragCompleted_NonFiniteLocation_IsIgnored()
    {
        var state = CreateState();
        var id = AddSmelter(state);
        var editor = new EditorViewModel(state);
        Node(editor, id).Location = new Point(double.NaN, 0);

        AssertUnchanged(state, () => editor.DragCompletedCommand.Execute(null));

        Assert.Equal(new Point(0, 0), Node(editor, id).Location);
    }

    // 少し動かしただけで刻みに合わせると元の位置になるときは，計画を変えず，箱を元の位置に戻す．
    [Fact]
    public void DragCompleted_RoundedBackToSamePlace_KeepsPlan()
    {
        var state = CreateState();
        var id = AddSmelter(state);
        var editor = new EditorViewModel(state);
        Node(editor, id).Location = new Point(5, 9);

        AssertUnchanged(state, () => editor.DragCompletedCommand.Execute(null));

        Assert.Equal(new Point(0, 0), Node(editor, id).Location);
    }

    // 1 本の線を消すと，その線だけが消える．
    [Fact]
    public void RemoveLink_RemovesOnlyThatLink()
    {
        var (state, editor) = Fork();

        editor.RemoveLinkCommand.Execute(editor.Links.Single(link => link.Link.To.NodeId == "n2"));

        Assert.Equal([MeltLink("n1", "n3")], state.Plan.Links);
    }

    // 出口の丸の線は，全部を 1 回で消す．
    [Fact]
    public void DisconnectPort_RemovesAllLinksOfThatPort_OneUndoStep()
    {
        var (state, editor) = Fork();

        editor.DisconnectPortCommand.Execute(Output(Node(editor, "n1"), "Sample_Melt"));

        Assert.Empty(state.Plan.Links);
        Assert.True(state.History.Undo());
        Assert.Equal(2, state.Plan.Links.Count);
    }

    // 入口の丸では，入ってくる線だけを消す．
    [Fact]
    public void DisconnectPort_Input_RemovesOnlyIncoming()
    {
        var (state, editor) = Fork();

        editor.DisconnectPortCommand.Execute(Input(Node(editor, "n2"), "Sample_Melt"));

        Assert.Equal([MeltLink("n1", "n3")], state.Plan.Links);
    }

    // 選んだ箱と線は，まとめて 1 回で消す．
    [Fact]
    public void DeleteSelection_RemovesNodesAndLinks_OneUndoStep()
    {
        var (state, editor) = Fork();
        editor.SelectedNodes.Add(Node(editor, "n2"));
        editor.SelectedLinks.Add(editor.Links.Single(link => link.Link.To.NodeId == "n3"));

        editor.DeleteSelectionCommand.Execute(null);

        Assert.Equal(["n1", "n3"], state.Plan.Nodes.Select(node => node.Id));
        Assert.Empty(state.Plan.Links);
        Assert.True(state.History.Undo());
        Assert.Equal(3, state.Plan.Nodes.Count);
        Assert.Equal(2, state.Plan.Links.Count);
    }

    // 何も選んでいなければ，何もしない．
    [Fact]
    public void DeleteSelection_Nothing_KeepsPlan()
    {
        var (state, editor) = Fork();

        AssertUnchanged(state, () => editor.DeleteSelectionCommand.Execute(null));
    }

    // 読める台数は計画へ入れ，欄は計画の台数の文字にする．
    [Theory]
    [InlineData("3", 3, "3")]
    [InlineData("１２", 12, "12")]
    [InlineData(" 7 ", 7, "7")]
    [InlineData("007", 7, "7")]
    public void CountText_Commit_Valid_SetsCount(string input, int count, string text)
    {
        var (state, editor) = TwoSmelters();
        var node = Node(editor, "n1");
        node.CountText = input;

        node.CommitCountCommand.Execute(null);

        Assert.Equal(count, Assert.IsType<MachineNode>(state.Plan.FindNode("n1")).Count);
        Assert.Equal(text, node.CountText);
    }

    // 読めない台数は入れず，欄を元の値に戻す．
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1.5")]
    [InlineData("1000000")]
    public void CountText_Commit_Invalid_Reverts(string input)
    {
        var (state, editor) = TwoSmelters();
        var node = Node(editor, "n1");
        node.CountText = input;

        AssertUnchanged(state, () => node.CommitCountCommand.Execute(null));

        Assert.Equal("2", node.CountText);
    }

    // 同じ台数を確定しても，計画は変えない．
    [Fact]
    public void CountText_Commit_SameValue_KeepsPlan()
    {
        var (state, editor) = TwoSmelters();
        var node = Node(editor, "n1");
        node.CountText = "2";

        AssertUnchanged(state, () => node.CommitCountCommand.Execute(null));
    }

    // 同じ台数を別の書き方で確定したときは，欄だけを計画の書き方に直す．
    [Fact]
    public void CountText_Commit_SameValueWrittenDifferently_ShowsPlanText()
    {
        var (state, editor) = TwoSmelters();
        var node = Node(editor, "n1");
        node.CountText = "０２";

        AssertUnchanged(state, () => node.CommitCountCommand.Execute(null));

        Assert.Equal("2", node.CountText);
    }

    // 取り消すと，欄は計画の台数に戻る．
    [Fact]
    public void CountText_Revert_RestoresPlanValue()
    {
        var (state, editor) = TwoSmelters();
        var node = Node(editor, "n1");
        node.CountText = "9";

        AssertUnchanged(state, () => node.RevertCountCommand.Execute(null));

        Assert.Equal("2", node.CountText);
    }

    // 画面の欄だけが打ちかけのことがあるので，戻すときは，値が同じでも知らせる．
    [Fact]
    public void CountText_Revert_NotifiesEvenWhenUnchanged()
    {
        var (_, editor) = TwoSmelters();
        var node = Node(editor, "n1");
        var changes = Watch(node);

        node.RevertCountCommand.Execute(null);

        Assert.Equal([nameof(NodeViewModel.CountText)], changes);
    }

    // データに無い箱の台数は，打ち替えられない．
    [Fact]
    public void CountText_MissingNode_IsNotEditable()
    {
        var state = CreateState();
        var id = Add(state, "Nope", "NopeRecipe", 3);
        var editor = new EditorViewModel(state);
        var node = Node(editor, id);
        node.CountText = "9";

        AssertUnchanged(state, () => node.CommitCountCommand.Execute(null));

        Assert.Equal("3", node.CountText);
    }

    // ----- 台数の上下のボタン -----

    // 上下は 1 ずつで，1 回押すごとに履歴が 1 つ．
    [Fact]
    public void CountStep_ChangesByOne_WithOneHistoryEntry()
    {
        var (state, editor) = TwoSmelters();
        state.Apply(PlanEdits.SetCount(state.Plan, "n1", 3));
        var before = state.Plan;
        var node = Node(editor, "n1");

        node.IncreaseCountCommand.Execute(null);

        Assert.Equal(4, Assert.IsType<MachineNode>(state.Plan.FindNode("n1")).Count);
        Assert.Equal("4", node.CountText);
        state.History.Undo();
        Assert.Same(before, state.Plan);

        node.DecreaseCountCommand.Execute(null);

        Assert.Equal(2, Assert.IsType<MachineNode>(state.Plan.FindNode("n1")).Count);
        Assert.Equal("2", node.CountText);
        state.History.Undo();
        Assert.Same(before, state.Plan);
    }

    // 下限（1）と上限では，計画も履歴も変えない．
    [Theory]
    [InlineData(1, false)]
    [InlineData(AmountText.MaxCount, true)]
    public void CountStep_AtTheLimit_KeepsPlan(int count, bool up)
    {
        var (state, editor) = TwoSmelters();
        state.Apply(PlanEdits.SetCount(state.Plan, "n1", count));
        var node = Node(editor, "n1");

        AssertUnchanged(state, () => (up ? node.IncreaseCountCommand : node.DecreaseCountCommand).Execute(null));

        Assert.Equal(count.ToString(CultureInfo.InvariantCulture), node.CountText);
    }

    // もとにするのは，打ちかけが読めればその値，読めなければ計画の値．結果が計画と同じなら，欄だけを戻す．
    [Theory]
    [InlineData("7", 1, 8)]
    [InlineData("７", -1, 6)]
    [InlineData("abc", 1, 3)]
    [InlineData("0", 1, 3)]
    [InlineData("", -1, 1)]
    [InlineData("1", 1, 2)]
    public void CountStep_UsesTheTypedValue(string typed, int direction, int expected)
    {
        var (state, editor) = TwoSmelters();   // n1 は 2 台
        var node = Node(editor, "n1");
        node.CountText = typed;

        (direction > 0 ? node.IncreaseCountCommand : node.DecreaseCountCommand).Execute(null);

        Assert.Equal(expected, Assert.IsType<MachineNode>(state.Plan.FindNode("n1")).Count);
        Assert.Equal(expected.ToString(CultureInfo.InvariantCulture), node.CountText);
    }

    // 台数を変えられない箱（データに無い箱・手入力の箱）では押せない．
    [Fact]
    public void CountStep_NotEditable_CannotExecute()
    {
        var state = CreateState();
        var missing = Add(state, "Nope", "NopeRecipe", 3);
        var (plan, manual) = Plans.Manual(state.Plan, "鉱山", outputs: "Sample_Ore:30");
        state.Apply(plan);
        var editor = new EditorViewModel(state);

        foreach (var node in new[] { Node(editor, missing), Node(editor, manual) })
        {
            Assert.False(node.IncreaseCountCommand.CanExecute(null));
            Assert.False(node.DecreaseCountCommand.CanExecute(null));
            AssertUnchanged(state, () => node.IncreaseCountCommand.Execute(null));
        }
    }

    // 打ち替えられる箱では押せる（下限でも押せる．押しても何も変わらないだけ）．
    [Fact]
    public void CountStep_Editable_CanExecute()
    {
        var (_, editor) = TwoSmelters();

        Assert.True(Node(editor, "n1").IncreaseCountCommand.CanExecute(null));
        Assert.True(Node(editor, "n1").DecreaseCountCommand.CanExecute(null));
    }

    // 1 台の箱を，見えている範囲のまん中に足して選ぶ．
    [Fact]
    public void AddMachine_PlacesAtViewportCentre_AndSelects()
    {
        var state = CreateState();
        var editor = new EditorViewModel(state) { ViewportSize = new Size(1000, 600) };

        var id = editor.AddMachine("SampleSmelter", "SampleSmeltOre");

        Assert.Equal("n1", id);
        var node = Node(editor, "n1");
        Assert.Equal(new Point(360, 200), node.Location);
        Assert.Equal("1", node.CountText);
        Assert.Same(node, Assert.Single(editor.SelectedNodes));
    }

    // まん中が塞がっていれば，ずらして足し，選ぶのは足した箱だけにする．
    [Fact]
    public void AddMachine_Second_IsShifted()
    {
        var editor = new EditorViewModel(CreateState()) { ViewportSize = new Size(1000, 600) };
        editor.AddMachine("SampleSmelter", "SampleSmeltOre");

        var second = editor.AddMachine("SampleSmelter", "SampleSmeltOre");

        Assert.NotNull(second);
        Assert.Equal(new Point(560, 400), Node(editor, second).Location);
        Assert.Same(Node(editor, second), Assert.Single(editor.SelectedNodes));
    }

    // データに無い建物・レシピは足さない．
    [Theory]
    [InlineData("Nope", "Nope")]
    [InlineData("SampleSmelter", "Nope")]
    public void AddMachine_UnknownRecipe_ReturnsNull(string buildingId, string recipeId)
    {
        var state = CreateState();
        var editor = new EditorViewModel(state);

        AssertUnchanged(state, () => Assert.Null(editor.AddMachine(buildingId, recipeId)));
    }

    // 手入力の箱は，窓の結果で足して選ぶ．
    [Fact]
    public void AddManual_UsesDialogResult()
    {
        var state = CreateState();
        var editor = new EditorViewModel(state);
        var asked = new List<ManualNode?>();
        editor.RequestManualEdit = node =>
        {
            asked.Add(node);
            return new ManualEdit("買う", [], [new ManualItem("Sample_Ore", 60)]);
        };

        var id = editor.AddManual();

        Assert.Equal("n1", id);
        var manual = Assert.IsType<ManualNode>(state.Plan.FindNode("n1"));
        Assert.Equal("買う", manual.Title);
        Assert.Empty(manual.Inputs);
        Assert.Equal([new ManualItem("Sample_Ore", 60)], manual.Outputs);
        Assert.Equal(new Point(360, 260), Node(editor, "n1").Location);
        Assert.Same(Node(editor, "n1"), Assert.Single(editor.SelectedNodes));
        Assert.Null(Assert.Single(asked));
    }

    // 窓を取り消したときと，窓が入っていないときは，何も足さない．
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddManual_CancelledOrNoDialog_KeepsPlan(bool hasDialog)
    {
        var state = CreateState();
        var editor = new EditorViewModel(state);
        if (hasDialog)
        {
            editor.RequestManualEdit = _ => null;
        }

        AssertUnchanged(state, () => Assert.Null(editor.AddManual()));
    }

    // 中身を変えると，消した行の線も一緒に消え，1 回で元に戻る．
    [Fact]
    public void EditManual_UpdatesNode_AndDropsLinksOfRemovedRows()
    {
        var (state, editor) = ManualAndSmelter();
        ManualNode? asked = null;
        editor.RequestManualEdit = node =>
        {
            asked = node;
            return new ManualEdit("買う", [], [new ManualItem("Sample_Fuel", 5)]);
        };

        Node(editor, "n1").EditCommand.Execute(null);

        Assert.NotNull(asked);
        Assert.Equal("買う", asked.Title);
        Assert.Equal([new ManualItem("Sample_Ore", 60)], asked.Outputs);
        Assert.Equal([new ManualItem("Sample_Fuel", 5)], ManualOf(state, "n1").Outputs);
        Assert.Empty(state.Plan.Links);
        Assert.True(state.History.Undo());
        Assert.Equal([new ManualItem("Sample_Ore", 60)], ManualOf(state, "n1").Outputs);
        Assert.Single(state.Plan.Links);
    }

    // 窓を取り消したら，何も変えない．
    [Fact]
    public void EditManual_Cancelled_KeepsPlan()
    {
        var (state, editor) = ManualAndSmelter();
        editor.RequestManualEdit = _ => null;

        AssertUnchanged(state, () => Node(editor, "n1").EditCommand.Execute(null));
    }

    // 機械の箱の「中身を変える」は，何もしない．
    [Fact]
    public void EditCommand_OnMachineNode_DoesNothing()
    {
        var (state, editor) = TwoSmelters();
        var asked = 0;
        editor.RequestManualEdit = _ =>
        {
            asked++;
            return new ManualEdit("x", [], []);
        };

        AssertUnchanged(state, () => Node(editor, "n1").EditCommand.Execute(null));

        Assert.Equal(0, asked);
    }

    // 消えた箱の欄やボタンから呼ばれても，例外にせず，何もしない．
    [Fact]
    public void NodeCommands_OnRemovedNode_DoNothing()
    {
        var (state, editor) = ManualAndSmelter();
        var manual = Node(editor, "n1");
        var smelter = Node(editor, "n2");
        var asked = 0;
        editor.RequestManualEdit = _ =>
        {
            asked++;
            return new ManualEdit("x", [], []);
        };
        state.Apply(PlanEdits.RemoveNodes(state.Plan, ["n1", "n2"]));
        smelter.CountText = "5";

        AssertUnchanged(state, () =>
        {
            smelter.CommitCountCommand.Execute(null);
            manual.EditCommand.Execute(null);
        });

        Assert.Equal(0, asked);
    }

    // ----- 整列 -----

    // 整列すると，全部の線で，出口の側の箱が入口の側より左になる．
    [Fact]
    public void Arrange_PutsMakersLeftOfUsers()
    {
        var (state, editor) = ScatteredLine();

        editor.Arrange();

        Assert.Equal(2, state.Plan.Links.Count);
        Assert.All(state.Plan.Links, link =>
            Assert.True(Node(editor, link.From.NodeId).Location.X < Node(editor, link.To.NodeId).Location.X));
    }

    // 箱の大きさは，出ている箱の見積もりを使う（口の多い箱の下は，そのぶん空ける）．
    [Fact]
    public void Arrange_SpacesBoxesByTheirEstimatedSize()
    {
        var state = CreateState();
        var first = AddSmelter(state);
        var second = AddSmelter(state);
        var caster = Add(state, "SampleCaster", "SampleCastPlate");
        Link(state, first, caster, "Sample_Melt");
        Link(state, second, caster, "Sample_Melt");
        var editor = new EditorViewModel(state);

        editor.Arrange();

        var height = Node(editor, first).EstimatedSize.Height;
        Assert.Equal(Math.Ceiling((height + PlanLayout.RowGap) / PlanLayout.Grid) * PlanLayout.Grid,
            Node(editor, second).Location.Y - Node(editor, first).Location.Y);
    }

    // 変わるのは箱の位置だけ（手入力の中身と，知らない kind の箱の中身も，そのまま）．
    [Fact]
    public void Arrange_ChangesOnlyPositions()
    {
        var (state, editor) = ScatteredLine();
        var (withManual, _) = Plans.Manual(state.Plan, "買う", outputs: "Sample_Ore:60", x: 13, y: 7);
        state.Apply(withManual with
        {
            Nodes = withManual.Nodes.Add(new UnknownNode("n9", "future", "{\"kind\":\"future\"}", 5, 3)),
        });
        var before = state.Plan;

        editor.Arrange();

        Assert.NotSame(before, state.Plan);
        var restored = PlanEdits.MoveNodes(state.Plan,
            before.Nodes.ToDictionary(node => node.Id, node => (node.X, node.Y)));
        Assert.Equal(before.Nodes, restored.Nodes);
        Assert.Equal(before.Links, restored.Links);
        Assert.Equal(before.Settlement, restored.Settlement);
        Assert.Equal(before.Chain, restored.Chain);
    }

    // 整列は，元に戻す 1 回ぶん．
    [Fact]
    public void Arrange_IsOneUndoStep()
    {
        var (state, editor) = ScatteredLine();
        state.Apply(PlanEdits.SetCount(state.Plan, "n1", 3));
        var before = state.Plan.Nodes.ToList();

        editor.Arrange();
        state.History.Undo();

        Assert.Equal(before, state.Plan.Nodes);

        state.History.Undo();

        Assert.Equal(1, Assert.IsType<MachineNode>(state.Plan.FindNode("n1")).Count);
    }

    // 並べたあとにもう 1 回整列しても，何も変わらず，履歴も増えない（やり直しも残る）．
    [Fact]
    public void Arrange_Again_DoesNothing()
    {
        var (state, editor) = ScatteredLine();
        editor.Arrange();
        state.Apply(PlanEdits.SetCount(state.Plan, "n1", 3));
        state.History.Undo();

        AssertUnchanged(state, editor.Arrange);

        Assert.True(state.History.CanRedo);
    }

    // 見え方（移動と拡大率）は変えない．
    [Fact]
    public void Arrange_KeepsTheView()
    {
        var (_, editor) = ScatteredLine();
        editor.SetView(new PlanView(123, -45, 1.5));

        editor.Arrange();

        Assert.Equal(new PlanView(123, -45, 1.5), editor.GetView());
    }

    // 選んでいないタブの計画は変わらない．
    [Fact]
    public void Arrange_LeavesOtherTabsUntouched()
    {
        var (state, editor) = ScatteredLine();
        var first = state.ActiveTabId;
        var second = state.AddTab("食料");
        Add(state, "SampleCaster", "SampleCastPlate", x: 500, y: 500);
        Add(state, "SampleCaster", "SampleCastPlate", x: 13, y: 7);
        var other = state.Plan;
        state.SelectTab(first);
        var before = state.Plan;

        editor.Arrange();

        Assert.NotSame(before, state.Plan);
        Assert.Same(other, state.Book.FindTab(second)!.Plan);
    }

    // 箱が 0 個・1 個（刻みの上）なら，何も変わらない．
    [Fact]
    public void Arrange_WithFewerThanTwoBoxes_DoesNothing()
    {
        var state = CreateState();
        var editor = new EditorViewModel(state);

        AssertUnchanged(state, editor.Arrange);

        Add(state, "SampleCaster", "SampleCastPlate", x: 40, y: 60);

        AssertUnchanged(state, editor.Arrange);
    }

    // 炉（n1）→ 鋳型（n2）→ 作業台（n3）を，ばらばらの位置に置いた計画（左から右の順にはなっていない）．
    private static (PlannerState State, EditorViewModel Editor) ScatteredLine()
    {
        var state = CreateState();
        var smelter = AddSmelter(state, x: 900, y: 500);
        var caster = Add(state, "SampleCaster", "SampleCastPlate", x: 20, y: 40);
        var bench = Add(state, "SampleBench", "SamplePartFromPlate", x: 400, y: 900);
        Link(state, smelter, caster, "Sample_Melt");
        Link(state, caster, bench, "Sample_Plate");
        return (state, new EditorViewModel(state));
    }

    // 線を引く: 始めてから，離す．
    private static void Drag(EditorViewModel editor, PortViewModel? from, PortViewModel? to)
    {
        editor.Pending.StartedCommand.Execute(from);
        editor.Pending.CompletedCommand.Execute(to);
    }

    // 「計画はそのまま」: 同じインスタンスで，元に戻せるかも変わらない．
    private static void AssertUnchanged(PlannerState state, Action action)
    {
        var plan = state.Plan;
        var canUndo = state.History.CanUndo;

        action();

        Assert.Same(plan, state.Plan);
        Assert.Equal(canUndo, state.History.CanUndo);
    }

    private static List<string> Notices(EditorViewModel editor)
    {
        var notices = new List<string>();
        editor.Notice += notices.Add;
        return notices;
    }

    private static List<PortViewModel> Clicks(EditorViewModel editor)
    {
        var clicked = new List<PortViewModel>();
        editor.PortClicked += clicked.Add;
        return clicked;
    }

    internal static PlanLink MeltLink(string fromId, string toId) =>
        new(new PortRef(fromId, "Sample_Melt"), new PortRef(toId, "Sample_Melt"));

    private static (double X, double Y) PositionOf(PlannerState state, string id)
    {
        var node = state.Plan.FindNode(id)!;
        return (node.X, node.Y);
    }

    private static ManualNode ManualOf(PlannerState state, string id) =>
        Assert.IsType<ManualNode>(state.Plan.FindNode(id));

    // 炉（n1）と鋳型（n2）．線は無い．
    private static (PlannerState State, EditorViewModel Editor) SmelterAndCaster()
    {
        var state = CreateState();
        AddSmelter(state);
        Add(state, "SampleCaster", "SampleCastPlate");
        return (state, new EditorViewModel(state));
    }

    // 炉 × 2（n1）．
    private static (PlannerState State, EditorViewModel Editor) TwoSmelters()
    {
        var state = CreateState();
        AddSmelter(state, 2);
        return (state, new EditorViewModel(state));
    }

    // 炉（n1）の溶湯を，鋳型 A（n2）と鋳型 B（n3）へ．
    private static (PlannerState State, EditorViewModel Editor) Fork()
    {
        var state = CreateState();
        var smelter = AddSmelter(state);
        var first = Add(state, "SampleCaster", "SampleCastPlate");
        var second = Add(state, "SampleCaster", "SampleCastPlate");
        Link(state, smelter, first, "Sample_Melt");
        Link(state, smelter, second, "Sample_Melt");
        return (state, new EditorViewModel(state));
    }

    // 手入力「買う」（n1，鉱石 60）の鉱石を，炉（n2）へ．
    private static (PlannerState State, EditorViewModel Editor) ManualAndSmelter()
    {
        var state = CreateState();
        var (plan, manual) = Plans.Manual(state.Plan, "買う", outputs: "Sample_Ore:60");
        state.Apply(plan);
        var smelter = AddSmelter(state);
        Link(state, manual, smelter, "Sample_Ore");
        return (state, new EditorViewModel(state));
    }
}
