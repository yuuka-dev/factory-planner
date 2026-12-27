using YuukaDev.FactoryPlanner.App.Editor;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.State;
using static YuukaDev.FactoryPlanner.App.Tests.EditorEditingTests;
using static YuukaDev.FactoryPlanner.App.Tests.EditorProjectionTests;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class CandidatesTests
{
    // 入口を押すと，作るレシピ（不足を満たす台数つき）と，手入力の行が出る．
    [Fact]
    public void Inlet_ListsProducers_WithCountCoveringTheGap_AndManualRow()
    {
        var (_, editor) = TwoCasters();

        var candidates = Press(editor, Input(Node(editor, "n1"), "Sample_Melt"));

        Assert.True(candidates.IsOpen);
        Assert.Equal("見本の溶湯 を作るレシピ", candidates.Title);
        Assert.EndsWith("Sample_Melt.png", candidates.ProductIconPath);
        Assert.Equal(2, candidates.Items.Count);
        var smelter = candidates.Items[0];
        Assert.False(smelter.IsManual);
        Assert.Equal("見本の炉", smelter.Title);
        Assert.Equal("× 2", smelter.CountText);
        Assert.Equal("1 台で 見本の溶湯 18", smelter.PerMachineText);
        Assert.Equal("見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12", smelter.Detail);
        Assert.False(smelter.IsLocked);
        Assert.EndsWith("SampleSmelter.png", smelter.IconPath);
        var manual = candidates.Items[1];
        Assert.True(manual.IsManual);
        Assert.Equal("手入力の箱で入れる", manual.Title);
        Assert.Equal("見本の溶湯 24", manual.Detail);
        Assert.Equal("", manual.CountText);
        Assert.Equal("選ぶと箱が足され，線がつながる．", candidates.Hint);
        Assert.Equal("未解放の 1 件は隠している．", candidates.HiddenText);
    }

    // 「解放済みだけ」を外すと，未解放のレシピも印つきで出る．
    [Fact]
    public void Inlet_UnlockedOnlyOff_ShowsLockedRecipes()
    {
        var (state, editor) = TwoCasters();
        state.UnlockedOnly = false;

        var candidates = Press(editor, Input(Node(editor, "n1"), "Sample_Melt"));

        Assert.Equal(3, candidates.Items.Count);
        Assert.Equal("× 2", candidates.Items[0].CountText);
        Assert.Equal("1 台で 見本の溶湯 18", candidates.Items[0].PerMachineText);
        Assert.False(candidates.Items[0].IsLocked);
        Assert.Equal("× 1", candidates.Items[1].CountText);
        Assert.Equal("1 台で 見本の溶湯 30", candidates.Items[1].PerMachineText);
        Assert.True(candidates.Items[1].IsLocked);
        Assert.True(candidates.Items[2].IsManual);
        Assert.Equal("", candidates.HiddenText);
    }

    // 不足しているときは，届いていない分だけを数える．
    [Fact]
    public void Inlet_Shortage_CountsOnlyTheMissingAmount()
    {
        var (editor, casterId) = SmelterToCasters(smelters: 1);

        var candidates = Press(editor, Input(Node(editor, casterId), "Sample_Melt"));

        Assert.Equal("× 1", candidates.Items[0].CountText);
        Assert.Equal("見本の溶湯 6", candidates.Items[1].Detail);
    }

    // 足りている入口は 1 台を勧め，手入力の行は出さない．
    [Fact]
    public void Inlet_Balanced_OffersOneMachine_NoManualRow()
    {
        var (editor, casterId) = SmelterToCasters(smelters: 2);

        var candidates = Press(editor, Input(Node(editor, casterId), "Sample_Melt"));

        var smelter = Assert.Single(candidates.Items);
        Assert.Equal("見本の炉", smelter.Title);
        Assert.Equal("× 1", smelter.CountText);
    }

    // 作るレシピが無くても，手入力の行は出る．
    [Fact]
    public void Inlet_NoProducers_OnlyManualRow()
    {
        var (_, editor) = TwoSmelters();

        var candidates = Press(editor, Input(Node(editor, "n1"), "Sample_Ore"));

        var manual = Assert.Single(candidates.Items);
        Assert.True(manual.IsManual);
        Assert.Equal("見本の鉱石 48", manual.Detail);
        Assert.Equal("選ぶと箱が足され，線がつながる．", candidates.Hint);
        Assert.Equal("", candidates.HiddenText);
    }

    // 割り切れない量は，手入力の行では小数第 1 位に切り上げる．
    [Fact]
    public void Inlet_Fraction_RoundsManualAmount()
    {
        var state = CreateState();
        var bench = Add(state, "SampleBench", "SamplePartFromPlate");
        var editor = new EditorViewModel(state);

        var candidates = Press(editor, Input(Node(editor, bench), "Sample_Plate"));

        Assert.Equal("× 1", candidates.Items[0].CountText);
        Assert.Equal("1 台で 見本の板 12", candidates.Items[0].PerMachineText);
        Assert.Equal("見本の板 4.3", candidates.Items[1].Detail);
        Assert.Equal("未解放の 1 件は隠している．", candidates.HiddenText);
    }

    // 捨てる入口は 1 台を勧め，手入力の行は出さない．
    [Fact]
    public void DisposalInlet_OffersOneMachine_NoManualRow()
    {
        var state = CreateState();
        var vent = Add(state, "SampleVent", "SampleVentFume");
        var editor = new EditorViewModel(state);

        var candidates = Press(editor, Input(Node(editor, vent), "Sample_Fume"));

        var smelter = Assert.Single(candidates.Items);
        Assert.False(smelter.IsManual);
        Assert.Equal("見本の炉", smelter.Title);
        Assert.Equal("× 1", smelter.CountText);
        Assert.Equal("1 台で 見本の煙 12", smelter.PerMachineText);
    }

    // 出口を押すと，使うレシピが 1 台で出る．手入力の行は無い．
    [Fact]
    public void Outlet_ListsConsumers_CountOne_NoManualRow()
    {
        var (_, editor) = TwoSmelters();

        var candidates = Press(editor, Output(Node(editor, "n1"), "Sample_Melt"));

        Assert.Equal("見本の溶湯 を使うレシピ", candidates.Title);
        var caster = Assert.Single(candidates.Items);
        Assert.Equal("見本の鋳型", caster.Title);
        Assert.Equal("× 1", caster.CountText);
        Assert.Equal("1 台で 見本の溶湯 12", caster.PerMachineText);
    }

    // 出口の候補には，捨てるレシピも入る．
    [Fact]
    public void Outlet_ToDisposal_IsListed()
    {
        var (_, editor) = TwoSmelters();

        var candidates = Press(editor, Output(Node(editor, "n1"), "Sample_Fume"));

        var vent = Assert.Single(candidates.Items);
        Assert.Equal("見本の排気口", vent.Title);
        Assert.Equal("1 台で 見本の煙 45", vent.PerMachineText);
    }

    // 使うレシピが無ければ，行が無いことを知らせて開く．
    [Fact]
    public void Outlet_NoConsumers_ShowsNone()
    {
        var state = CreateState();
        var vent = Add(state, "SampleVent", "SampleVentFume");
        var editor = new EditorViewModel(state);

        var candidates = Press(editor, Output(Node(editor, vent), "Sample_Haze"));

        Assert.True(candidates.IsOpen);
        Assert.Empty(candidates.Items);
        Assert.Equal("当てはまるレシピがありません．", candidates.Hint);
    }

    // つなげない口（量が決まっていない口，幻の丸）では開かない．
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Port_ThatCannotConnect_DoesNotOpen(bool phantom)
    {
        var state = CreateState();
        var mixer = Add(state, "SampleMixer", "SampleMixGel");
        var missing = Add(state, "Nope", "NopeRecipe");
        var caster = Add(state, "SampleCaster", "SampleCastPlate");
        Link(state, missing, caster, "Sample_Melt");
        var editor = new EditorViewModel(state);
        var port = phantom
            ? Output(Node(editor, missing), "Sample_Melt")
            : Output(Node(editor, mixer), "Sample_Lump");
        Assert.False(port.CanConnect);

        var candidates = Press(editor, port);

        Assert.False(candidates.IsOpen);
    }

    // 丸を押すと開き，そのときの丸の位置を覚える．
    [Fact]
    public void PortClicked_OpensCandidates_AndCopiesAnchor()
    {
        var (_, editor) = TwoCasters();
        var port = Input(Node(editor, "n1"), "Sample_Melt");
        port.Anchor = new Point(500, 300);

        editor.Pending.StartedCommand.Execute(port);
        editor.Pending.CompletedCommand.Execute(port);

        Assert.True(editor.Candidates.IsOpen);
        Assert.Same(port, editor.Candidates.Port);
        Assert.Equal(new Point(500, 300), editor.Candidates.Anchor);
    }

    // 見えている範囲が動くと，出した場所がずれるので閉じる．
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Closes_WhenViewportMoves(bool zoom)
    {
        var (_, editor) = TwoCasters();
        var candidates = Press(editor, Input(Node(editor, "n1"), "Sample_Melt"));

        if (zoom)
        {
            editor.ViewportZoom = 1.5;
        }
        else
        {
            editor.ViewportLocation = new Point(10, 0);
        }

        Assert.False(candidates.IsOpen);
    }

    // 行には，入出力の絵と量が並ぶ．手入力の行は，入れる製品だけ．
    [Fact]
    public void Items_CarryRecipeItems()
    {
        var (_, editor) = TwoCasters();

        var candidates = Press(editor, Input(Node(editor, "n1"), "Sample_Melt"));

        var smelter = candidates.Items[0];
        Assert.Equal(["見本の鉱石", "見本の燃料"], smelter.Inputs.Select(item => item.Name));
        Assert.Equal(["24", "6"], smelter.Inputs.Select(item => item.AmountText));
        Assert.Equal(3, smelter.Outputs.Length);
        var manual = candidates.Items[1];
        Assert.Empty(manual.Inputs);
        var output = Assert.Single(manual.Outputs);
        Assert.Equal("見本の溶湯", output.Name);
        Assert.EndsWith("Sample_Melt.png", output.IconPath);
        Assert.Equal("24", output.AmountText);
    }

    // 作るレシピを選ぶと，左に足して線をつなぎ，選んで閉じる．1 回で元に戻る．
    [Fact]
    public void Choose_Producer_AddsLinkedNodeOnTheLeft_Selects_Closes()
    {
        var (state, editor) = TwoCasters(400, 200);
        var candidates = Press(editor, Input(Node(editor, "n1"), "Sample_Melt"));

        candidates.ChooseCommand.Execute(candidates.Items[0]);

        var added = Assert.IsType<MachineNode>(state.Plan.FindNode("n2"));
        Assert.Equal(("SampleSmelter", "SampleSmeltOre", 2), (added.BuildingId, added.RecipeId, added.Count));
        Assert.Equal((120d, 200d), (added.X, added.Y));
        Assert.Equal([MeltLink("n2", "n1")], state.Plan.Links);
        Assert.Same(Node(editor, "n2"), Assert.Single(editor.SelectedNodes));
        Assert.False(candidates.IsOpen);
        Assert.Equal(BadgeKind.None, Input(Node(editor, "n1"), "Sample_Melt").Badge);
        Assert.True(state.History.Undo());
        Assert.Equal(["n1"], state.Plan.Nodes.Select(node => node.Id));
        Assert.Empty(state.Plan.Links);
    }

    // 手入力の行を選ぶと，足りない量を出す手入力の箱を左に足す．
    [Fact]
    public void Choose_Manual_AddsManualSource()
    {
        var (state, editor) = TwoCasters(400, 200);
        var candidates = Press(editor, Input(Node(editor, "n1"), "Sample_Melt"));

        candidates.ChooseCommand.Execute(candidates.Items[1]);

        var manual = Assert.IsType<ManualNode>(state.Plan.FindNode("n2"));
        Assert.Equal("手入力", manual.Title);
        Assert.Empty(manual.Inputs);
        Assert.Equal([new ManualItem("Sample_Melt", 24)], manual.Outputs);
        Assert.Equal((120d, 200d), (manual.X, manual.Y));
        Assert.Equal([MeltLink("n2", "n1")], state.Plan.Links);
        Assert.Same(Node(editor, "n2"), Assert.Single(editor.SelectedNodes));
    }

    // 使うレシピを選ぶと，右に 1 台足して線をつなぐ．
    [Fact]
    public void Choose_Consumer_AddsLinkedNodeOnTheRight()
    {
        var (state, editor) = TwoSmelters();
        var candidates = Press(editor, Output(Node(editor, "n1"), "Sample_Melt"));

        candidates.ChooseCommand.Execute(candidates.Items[0]);

        var added = Assert.IsType<MachineNode>(state.Plan.FindNode("n2"));
        Assert.Equal(("SampleCaster", "SampleCastPlate", 1), (added.BuildingId, added.RecipeId, added.Count));
        Assert.Equal((280d, 0d), (added.X, added.Y));
        Assert.Equal([MeltLink("n1", "n2")], state.Plan.Links);
        Assert.Same(Node(editor, "n2"), Assert.Single(editor.SelectedNodes));
        Assert.False(candidates.IsOpen);
    }

    // 置きたい所に箱があれば，その下へ下げる．
    [Fact]
    public void Choose_AvoidsOccupiedPlace()
    {
        var (state, editor) = TwoCasters(400, 200);
        Add(state, "SampleBench", "SamplePartFromPlate", 1, 120, 200);
        var candidates = Press(editor, Input(Node(editor, "n1"), "Sample_Melt"));

        candidates.ChooseCommand.Execute(candidates.Items[0]);

        var added = Assert.IsType<MachineNode>(state.Plan.FindNode("n3"));
        Assert.Equal((120d, 340d), (added.X, added.Y));
    }

    // 計画・言語・「解放済みだけ」・データのどれが変わっても閉じる．
    [Theory]
    [InlineData("plan")]
    [InlineData("language")]
    [InlineData("filter")]
    [InlineData("dataset")]
    public void Closes_OnAnyRefresh(string change)
    {
        var (state, editor) = TwoCasters();
        var candidates = Press(editor, Input(Node(editor, "n1"), "Sample_Melt"));
        Assert.True(candidates.IsOpen);

        switch (change)
        {
            case "plan":
                state.Apply(PlanEdits.SetCount(state.Plan, "n1", 3));
                break;
            case "language":
                state.Loc.Language = UiLanguage.English;
                break;
            case "filter":
                state.UnlockedOnly = false;
                break;
            default:
                state.SetDataset(state.Dataset);
                break;
        }

        Assert.False(candidates.IsOpen);
    }

    // 英語にすると，候補の文字も英語になる．
    [Fact]
    public void English_UsesEnglishTexts()
    {
        var (state, editor) = TwoCasters();
        state.Loc.Language = UiLanguage.English;

        var candidates = Press(editor, Input(Node(editor, "n1"), "Sample_Melt"));

        Assert.Equal("Recipes that make Sample melt", candidates.Title);
        Assert.Equal("18 Sample melt per machine", candidates.Items[0].PerMachineText);
        Assert.Equal("Supply from a manual box", candidates.Items[1].Title);
        Assert.Equal("24 Sample melt", candidates.Items[1].Detail);
    }

    // 開いたまま別の丸を押すと，中身を入れ替える（前の行は残さない）．
    [Fact]
    public void Open_Again_ReplacesTheContent()
    {
        var (_, editor) = TwoSmelters();
        Press(editor, Input(Node(editor, "n1"), "Sample_Ore"));

        var candidates = Press(editor, Output(Node(editor, "n1"), "Sample_Melt"));

        Assert.Equal("見本の溶湯 を使うレシピ", candidates.Title);
        Assert.Equal("見本の鋳型", Assert.Single(candidates.Items).Title);
    }

    // 閉じたあとや，開き直す前の行を選んでも，何もしない．
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Choose_StaleRow_DoesNothing(bool reopen)
    {
        var (state, editor) = TwoSmelters();
        var candidates = Press(editor, Output(Node(editor, "n1"), "Sample_Melt"));
        var stale = candidates.Items[0];
        if (reopen)
        {
            Press(editor, Output(Node(editor, "n1"), "Sample_Fume"));
        }
        else
        {
            candidates.IsOpen = false;
        }

        var plan = state.Plan;
        candidates.ChooseCommand.Execute(stale);

        Assert.Same(plan, state.Plan);
    }

    // 「押す」: 丸の候補を開く．
    private static CandidatesViewModel Press(EditorViewModel editor, PortViewModel port)
    {
        editor.Candidates.Open(port);
        return editor.Candidates;
    }

    // 鋳型 × 2 だけ（n1）．
    private static (PlannerState State, EditorViewModel Editor) TwoCasters(double x = 0, double y = 0)
    {
        var state = CreateState();
        Add(state, "SampleCaster", "SampleCastPlate", 2, x, y);
        return (state, new EditorViewModel(state));
    }

    // 炉 × 2 だけ（n1）．
    private static (PlannerState State, EditorViewModel Editor) TwoSmelters()
    {
        var state = CreateState();
        AddSmelter(state, 2);
        return (state, new EditorViewModel(state));
    }

    // 炉 × smelters の溶湯を，鋳型 × 2 へ．
    private static (EditorViewModel Editor, string Caster) SmelterToCasters(int smelters)
    {
        var state = CreateState();
        var smelter = AddSmelter(state, smelters);
        var caster = Add(state, "SampleCaster", "SampleCastPlate", 2);
        Link(state, smelter, caster, "Sample_Melt");
        return (new EditorViewModel(state), caster);
    }
}
