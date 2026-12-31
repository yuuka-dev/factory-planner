namespace YuukaDev.FactoryPlanner.Core.Tests;

public class PlanHistoryTests
{
    private static PortRef Port(string node, string product) => new(node, product);

    private static Plan TwoNodes()
    {
        var plan = Plan.Empty;
        (plan, _) = PlanEdits.AddMachineNode(plan, "B1", "R1", 1, 0, 0);
        (plan, _) = PlanEdits.AddMachineNode(plan, "B2", "R2", 1, 100, 0);
        return plan;
    }

    // 作った直後は，戻せない・やり直せない・変更なし
    [Fact]
    public void New_HasNothingToUndo()
    {
        var history = new History<Plan>(Plan.Empty);
        Assert.Same(Plan.Empty, history.Current);
        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.False(history.IsDirty);
        Assert.False(history.Undo());
        Assert.False(history.Redo());
    }

    // 箱の追加・線の追加・台数・移動・手入力の箱の編集・線の削除・箱の削除を，順に戻して，順にやり直す
    [Fact]
    public void UndoAndRedo_WalkThroughEveryStep()
    {
        var steps = new List<Plan> { Plan.Empty };
        void Step(Plan next) => steps.Add(next);

        Step(PlanEdits.AddMachineNode(steps[^1], "B1", "R1", 1, 0, 0).Plan);                                             // 箱の追加
        Step(PlanEdits.AddManualNode(steps[^1], "外", [], [new ManualItem("P", 10m)], 0, 0).Plan);
        Step(PlanEdits.AddLink(steps[^1], Port("n2", "P"), Port("n1", "P")));                                            // 線の追加
        Step(PlanEdits.SetCount(steps[^1], "n1", 4));                                                                    // 台数
        Step(PlanEdits.MoveNodes(steps[^1], new Dictionary<string, (double, double)> { ["n1"] = (9, 9) }));              // 移動
        Step(PlanEdits.UpdateManualNode(steps[^1], "n2", "外 2", [], [new ManualItem("P", 20m)]));                       // 手入力の箱の編集
        Step(PlanEdits.RemoveLinks(steps[^1], [new PlanLink(Port("n2", "P"), Port("n1", "P"))]));                        // 線の削除
        Step(PlanEdits.RemoveNodes(steps[^1], ["n1"]));                                                                  // 箱の削除

        var history = new History<Plan>(steps[0]);
        foreach (var plan in steps.Skip(1))
        {
            history.Apply(plan);
        }

        for (var i = steps.Count - 2; i >= 0; i--)
        {
            Assert.True(history.Undo());
            Assert.Same(steps[i], history.Current);
        }

        Assert.False(history.CanUndo);
        for (var i = 1; i < steps.Count; i++)
        {
            Assert.True(history.Redo());
            Assert.Same(steps[i], history.Current);
        }

        Assert.False(history.CanRedo);
    }

    // 候補から足した箱と線は，1 回で戻る
    [Fact]
    public void AddProducerFor_IsOneUndoStep()
    {
        var start = TwoNodes();
        var history = new History<Plan>(start);
        history.Apply(PlanEdits.AddProducerFor(start, Port("n1", "A"), "B0", "R0", 2, -100, 0).Plan);
        Assert.Equal(3, history.Current.Nodes.Count);
        Assert.Single(history.Current.Links);

        Assert.True(history.Undo());
        Assert.Same(start, history.Current);
        Assert.False(history.CanUndo);
    }

    // 戻したあとに新しい操作をすると，やり直しは消える
    [Fact]
    public void Apply_AfterUndo_DropsRedo()
    {
        var a = TwoNodes();
        var b = PlanEdits.SetCount(a, "n1", 2);
        var c = PlanEdits.SetCount(a, "n1", 3);
        var history = new History<Plan>(a);
        history.Apply(b);
        history.Undo();
        Assert.True(history.CanRedo);

        history.Apply(c);
        Assert.False(history.CanRedo);
        Assert.Same(c, history.Current);
        Assert.True(history.Undo());
        Assert.Same(a, history.Current);
    }

    // 同じインスタンスを渡しても，履歴は増えない
    [Fact]
    public void Apply_SameInstance_DoesNothing()
    {
        var plan = TwoNodes();
        var history = new History<Plan>(plan);
        var raised = 0;
        history.Changed += (_, _) => raised++;
        history.Apply(plan);
        Assert.False(history.CanUndo);
        Assert.Equal(0, raised);
    }

    // 中身が同じでも，別のインスタンスなら，1 回の操作として積み，「変更あり」になる
    [Fact]
    public void Apply_EqualPlanInAnotherInstance_IsAStep()
    {
        var plan = TwoNodes();
        var copy = new Plan(plan.Nodes, plan.Links);
        var history = new History<Plan>(plan);

        history.Apply(copy);
        Assert.Same(copy, history.Current);
        Assert.True(history.CanUndo);
        Assert.True(history.IsDirty);
    }

    // 保存した所からずれると「変更あり」．戻して同じ所に帰ると「変更なし」
    [Fact]
    public void IsDirty_FollowsTheSavedSnapshot()
    {
        var a = TwoNodes();
        var b = PlanEdits.SetCount(a, "n1", 2);
        var history = new History<Plan>(a);
        history.Apply(b);
        Assert.True(history.IsDirty);

        history.MarkSaved();
        Assert.False(history.IsDirty);
        history.Undo();
        Assert.True(history.IsDirty);
        history.Redo();
        Assert.False(history.IsDirty);
    }

    // 新規・開く: 履歴が空になり，変更なしになる
    [Fact]
    public void Reset_ClearsHistory()
    {
        var history = new History<Plan>(Plan.Empty);
        history.Apply(TwoNodes());
        var opened = PlanEdits.SetCount(TwoNodes(), "n1", 7);

        history.Reset(opened);
        Assert.Same(opened, history.Current);
        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.False(history.IsDirty);
    }

    // 戻したあとに，いまの計画と同じインスタンスを渡しても，やり直しは残り，Changed も上がらない
    [Fact]
    public void Apply_CurrentInstanceAfterUndo_KeepsRedo()
    {
        var a = TwoNodes();
        var history = new History<Plan>(a);
        history.Apply(PlanEdits.SetCount(a, "n1", 2));
        history.Undo();
        var raised = 0;
        history.Changed += (_, _) => raised++;

        history.Apply(history.Current);

        Assert.True(history.CanRedo);
        Assert.Equal(0, raised);
    }

    // 履歴も変更も無い状態で別の計画を開くと，変わるのは Current だけでも，Changed が 1 回上がる
    [Fact]
    public void Reset_ToAnotherPlanWithoutHistory_RaisesChanged()
    {
        var history = new History<Plan>(Plan.Empty);
        var raised = 0;
        history.Changed += (_, _) => raised++;

        history.Reset(TwoNodes());

        Assert.Equal(1, raised);
    }

    // 変わったときにだけ，Changed が上がる
    [Fact]
    public void Changed_IsRaisedOnEveryChange()
    {
        var history = new History<Plan>(Plan.Empty);
        var raised = 0;
        history.Changed += (_, _) => raised++;

        history.Apply(TwoNodes());        // 1
        history.Undo();                   // 2
        history.Redo();                   // 3
        history.MarkSaved();              // 4
        history.Reset(Plan.Empty);        // 5
        Assert.Equal(5, raised);

        Assert.False(history.Undo());     // 戻せないときは上がらない
        Assert.Equal(5, raised);
    }

    // 何も変わらない呼び出しでは上がらない．同じ計画への Reset でも，履歴が消えるなら上がる
    [Fact]
    public void Changed_IsNotRaisedWhenNothingChanges()
    {
        var plan = TwoNodes();
        var history = new History<Plan>(plan);
        var raised = 0;
        history.Changed += (_, _) => raised++;

        history.MarkSaved();                 // すでに「保存した」計画
        Assert.False(history.Redo());        // やり直せない
        history.Reset(plan);                 // 同じ計画で，履歴も無い
        Assert.Equal(0, raised);

        history.Apply(PlanEdits.SetCount(plan, "n1", 2));
        history.MarkSaved();
        raised = 0;
        history.Reset(history.Current);      // 変わるのは CanUndo だけ
        Assert.Equal(1, raised);
    }
}
