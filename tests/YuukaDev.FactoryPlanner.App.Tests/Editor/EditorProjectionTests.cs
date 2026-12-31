using System.ComponentModel;
using System.Diagnostics;
using YuukaDev.FactoryPlanner.App.Editor;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class EditorProjectionTests
{
    // 作った時点で，もう計画にある箱が出ている（知らせを待たない）．
    [Fact]
    public void Constructor_ShowsExistingPlan()
    {
        var state = CreateState();
        AddSmelter(state);

        var editor = new EditorViewModel(state);

        Assert.Single(editor.Nodes);
    }

    // 機械の箱は，建物の名前・要約・詳しい説明・絵・台数と，レシピの順の口を出す．
    [Fact]
    public void Machine_ShowsNameSummaryIconCountAndPorts()
    {
        var state = CreateState();
        var id = AddSmelter(state, 2, 100, 40);

        var node = Node(new EditorViewModel(state), id);

        Assert.Equal(NodeKind.Machine, node.Kind);
        Assert.Equal("見本の炉", node.Title);
        Assert.Equal("見本の鉱石 + 見本の燃料 → 見本の溶湯", node.Subtitle);
        Assert.Equal("見本の鉱石 24 + 見本の燃料 6 → 見本の溶湯 18 + 見本のかす 6 + 見本の煙 12", node.Detail);
        Assert.EndsWith(@"icons\SampleSmelter.png", node.IconPath);
        Assert.True(node.HasCount);
        Assert.True(node.IsCountEditable);
        Assert.Equal("2", node.CountText);
        Assert.Equal(new Point(100, 40), node.Location);
        Assert.Equal(["Sample_Ore", "Sample_Fuel"], node.Inputs.Select(port => port.ProductId));
        Assert.Equal(["Sample_Melt", "Sample_Dross", "Sample_Fume"], node.Outputs.Select(port => port.ProductId));
        var ore = node.Inputs[0];
        Assert.Equal("見本の鉱石", ore.Name);
        Assert.EndsWith(@"icons\Sample_Ore.png", ore.IconPath);
        Assert.Equal(new Size(280, 188), node.EstimatedSize);
    }

    // 炉 × 2 → 鋳型 × 2: 量と札と，線の上の量が出る．線の端は，箱の口そのもの．
    [Fact]
    public void ScenarioA_QuantitiesBadgesAndLinkLabel()
    {
        var state = CreateState();
        var (smelterId, casterId) = ScenarioA(state);

        var editor = new EditorViewModel(state);

        var smelter = Node(editor, smelterId);
        AssertPort(Input(smelter, "Sample_Ore"), "48", BadgeKind.External, "外から");
        AssertPort(Input(smelter, "Sample_Fuel"), "12", BadgeKind.External, "外から");
        AssertPort(Output(smelter, "Sample_Melt"), "36", BadgeKind.Surplus, "余り +12");
        AssertPort(Output(smelter, "Sample_Dross"), "12", BadgeKind.Surplus, "余り +12");
        AssertPort(Output(smelter, "Sample_Fume"), "24", BadgeKind.Surplus, "余り +24");

        var caster = Node(editor, casterId);
        AssertPort(Input(caster, "Sample_Melt"), "24", BadgeKind.None, "");
        AssertPort(Output(caster, "Sample_Plate"), "24", BadgeKind.Surplus, "余り +24");

        var link = Assert.Single(editor.Links);
        Assert.Equal("24", link.Label);
        Assert.False(link.IsDisposal);
        Assert.False(link.IsInactive);
        Assert.Same(Output(smelter, "Sample_Melt"), link.Source);
        Assert.Same(Input(caster, "Sample_Melt"), link.Target);
    }

    // 足りない入口には，不足の札と「あと何台」が出る．
    [Fact]
    public void Shortage_ShowsBadgeAndHint()
    {
        var state = CreateState();
        var smelterId = AddSmelter(state);
        var casterId = Add(state, "SampleCaster", "SampleCastPlate", 2);
        Link(state, smelterId, casterId, "Sample_Melt");

        var editor = new EditorViewModel(state);

        var caster = Node(editor, casterId);
        var melt = Input(caster, "Sample_Melt");
        AssertPort(melt, "24", BadgeKind.Shortage, "不足 −6");
        Assert.Equal("見本の炉をあと 1 台で足りる", melt.Hint);
        Assert.True(melt.HasHint);
        AssertPort(Output(Node(editor, smelterId), "Sample_Melt"), "18", BadgeKind.None, "");
        Assert.Equal(new Size(280, 130), caster.EstimatedSize);
    }

    // 捨てる入口は「届いた量 / 捨てられる量」と，余力を出す．
    [Fact]
    public void DisposalInlet_ShowsDeliveredOverCapacity()
    {
        var state = CreateState();
        var smelterId = AddSmelter(state, 2);
        var ventId = Add(state, "SampleVent", "SampleVentFume");
        Link(state, smelterId, ventId, "Sample_Fume");

        var editor = new EditorViewModel(state);

        var vent = Node(editor, ventId);
        var fume = Input(vent, "Sample_Fume");
        AssertPort(fume, "24 / 45", BadgeKind.Headroom, "余力 21");
        Assert.True(fume.IsDisposal);
        AssertPort(Output(vent, "Sample_Haze"), "15", BadgeKind.Surplus, "余り +15");
        var link = Assert.Single(editor.Links);
        Assert.Equal("24", link.Label);
        Assert.True(link.IsDisposal);
    }

    // 線の無い捨てる入口は，届いた量が 0 で，全部が余力．
    [Fact]
    public void DisposalInlet_Alone()
    {
        var state = CreateState();
        var ventId = Add(state, "SampleVent", "SampleVentFume");

        var vent = Node(new EditorViewModel(state), ventId);

        AssertPort(Input(vent, "Sample_Fume"), "0 / 45", BadgeKind.Headroom, "余力 45");
    }

    // 捨てる入口がいっぱいなら札は無く，捨てきれない分は出口の余りになる．
    [Fact]
    public void DisposalInlet_Full()
    {
        var state = CreateState();
        var smelterId = AddSmelter(state, 4);
        var ventId = Add(state, "SampleVent", "SampleVentFume");
        Link(state, smelterId, ventId, "Sample_Fume");

        var editor = new EditorViewModel(state);

        AssertPort(Input(Node(editor, ventId), "Sample_Fume"), "45 / 45", BadgeKind.None, "");
        AssertPort(Output(Node(editor, smelterId), "Sample_Fume"), "48", BadgeKind.Surplus, "余り +3");
    }

    // 手入力の箱は，題と説明と口を出す．台数は無く，絵は出す製品のもの．
    [Fact]
    public void Manual_ShowsTitleSubtitleAndPorts()
    {
        var state = CreateState();
        var (plan, manualId) = Plans.Manual(state.Plan, "買う", outputs: "Sample_Ore:60");
        state.Apply(plan);
        var smelterId = AddSmelter(state, 2);
        Link(state, manualId, smelterId, "Sample_Ore");

        var editor = new EditorViewModel(state);

        var manual = Node(editor, manualId);
        Assert.Equal(NodeKind.Manual, manual.Kind);
        Assert.True(manual.IsManual);
        Assert.Equal("買う", manual.Title);
        Assert.Equal("製品と量を手で入れる箱", manual.Subtitle);
        Assert.False(manual.HasCount);
        Assert.EndsWith(@"icons\Sample_Ore.png", manual.IconPath);
        AssertPort(Output(manual, "Sample_Ore"), "60", BadgeKind.Surplus, "余り +12");
        AssertPort(Input(Node(editor, smelterId), "Sample_Ore"), "48", BadgeKind.None, "");
    }

    // 手入力の箱の絵は，出口の最初の製品．出口が無ければ，入口の最初の製品．行が無ければ無い．
    [Theory]
    [InlineData("Sample_Melt:10, Sample_Ore:5", "Sample_Fuel:1", "Sample_Melt")]
    [InlineData("", "Sample_Fuel:1, Sample_Ore:5", "Sample_Fuel")]
    [InlineData("", "", null)]
    public void Manual_IconIsTheFirstProductItSupplies(string outputs, string inputs, string? product)
    {
        var state = CreateState();
        var (plan, id) = Plans.Manual(state.Plan, "買う", outputs, inputs);
        state.Apply(plan);

        var node = Node(new EditorViewModel(state), id);

        if (product is null)
        {
            Assert.Null(node.IconPath);
        }
        else
        {
            Assert.EndsWith($@"icons\{product}.png", node.IconPath);
        }
    }

    // 題が空白だけなら既定の題を出し，同じ製品の行は 1 つの口にまとめる．
    [Fact]
    public void Manual_EmptyTitle_UsesDefault_AndMergesSameProduct()
    {
        var state = CreateState();
        var (plan, id) = Plans.Manual(state.Plan, "  ", inputs: "Sample_Ore:10, Sample_Ore:5");
        state.Apply(plan);

        var node = Node(new EditorViewModel(state), id);

        Assert.Equal("手入力", node.Title);
        Assert.Equal("15", Assert.Single(node.Inputs).QuantityText);
    }

    // 量が決まっていない口は「?」で，線をつなげない．
    [Fact]
    public void UnknownQuantity_ShowsQuestionMark_CannotConnect()
    {
        var state = CreateState();
        var id = Add(state, "SampleMixer", "SampleMixGel", 2);

        var node = Node(new EditorViewModel(state), id);

        var lump = Output(node, "Sample_Lump");
        AssertPort(lump, "?", BadgeKind.None, "");
        Assert.False(lump.CanConnect);
        var gel = Output(node, "Sample_Gel");
        AssertPort(gel, "30", BadgeKind.Surplus, "余り +30");
        Assert.True(gel.CanConnect);
    }

    // 割り切れない量は，小数第 1 位で出す．
    [Fact]
    public void Fractions_AreShownWithOneDecimal()
    {
        var state = CreateState();
        var id = Add(state, "SampleBench", "SamplePartFromPlate");

        var node = Node(new EditorViewModel(state), id);

        AssertPort(Input(node, "Sample_Plate"), "4.3", BadgeKind.External, "外から");
        AssertPort(Output(node, "Sample_Part"), "2.6", BadgeKind.Surplus, "余り +2.6");
    }

    // データに無い箱は消さずに出し，線の端には幻の丸を足して線も残す．
    [Fact]
    public void MissingMachine_IsKept_WithPhantomPortAndInactiveLink()
    {
        var state = CreateState();
        var missingId = Add(state, "Nope", "NopeRecipe", 3);
        var casterId = Add(state, "SampleCaster", "SampleCastPlate");
        Link(state, missingId, casterId, "Sample_Melt");

        var editor = new EditorViewModel(state);

        var missing = Node(editor, missingId);
        Assert.Equal(NodeKind.Missing, missing.Kind);
        Assert.True(missing.IsMissing);
        Assert.Equal("Nope", missing.Title);
        Assert.Equal("このデータに無い", missing.Subtitle);
        Assert.Equal("", missing.Detail);
        Assert.True(missing.HasCount);
        Assert.False(missing.IsCountEditable);
        Assert.Equal("3", missing.CountText);
        Assert.Null(missing.IconPath);
        Assert.Empty(missing.Inputs);
        var phantom = Assert.Single(missing.Outputs);
        Assert.Equal("Sample_Melt", phantom.ProductId);
        Assert.Equal("見本の溶湯", phantom.Name);
        Assert.True(phantom.IsPhantom);
        Assert.False(phantom.CanConnect);
        Assert.Equal("", phantom.QuantityText);
        Assert.Equal(BadgeKind.None, phantom.Badge);
        Assert.Null(phantom.Result);
        var link = Assert.Single(editor.Links);
        Assert.True(link.IsInactive);
        Assert.Equal("", link.Label);
        AssertPort(Input(Node(editor, casterId), "Sample_Melt"), "12", BadgeKind.External, "外から");
    }

    // レシピだけが無いときは，建物の名前と絵は出せる．
    [Fact]
    public void MissingRecipe_UsesBuildingNameAndIcon()
    {
        var state = CreateState();
        var id = Add(state, "SampleSmelter", "Nope");

        var node = Node(new EditorViewModel(state), id);

        Assert.Equal(NodeKind.Missing, node.Kind);
        Assert.Equal("見本の炉", node.Title);
        Assert.EndsWith(@"icons\SampleSmelter.png", node.IconPath);
    }

    // 知らない種類の箱は，種類の名前を題にして，灰色で出す．
    [Fact]
    public void UnknownKindNode_IsShownAsMissing()
    {
        var state = CreateState();
        var editor = new EditorViewModel(state);
        var document = PlanFile.Deserialize(
            "{\"formatVersion\":1,\"nodes\":[{\"id\":\"n1\",\"kind\":\"group\",\"x\":40,\"y\":60}],\"links\":[]}");

        state.Reset(PlanBook.Single(document.Plan));

        var node = Assert.Single(editor.Nodes);
        Assert.Equal(NodeKind.Missing, node.Kind);
        Assert.Equal("group", node.Title);
        Assert.False(node.HasCount);
        Assert.Equal(new Point(40, 60), node.Location);
    }

    // 箱はあるが口が無い線は，両端に幻の丸を足して描く．
    [Fact]
    public void LinkToPortThatNodeLacks_GetsPhantomPorts()
    {
        var state = CreateState();
        var smelterId = AddSmelter(state);
        var casterId = Add(state, "SampleCaster", "SampleCastPlate");
        AddRawLink(state, smelterId, casterId, "Sample_Gel");

        var editor = new EditorViewModel(state);

        var smelter = Node(editor, smelterId);
        Assert.Equal(4, smelter.Outputs.Count);
        Assert.Equal("Sample_Gel", smelter.Outputs[^1].ProductId);
        Assert.True(smelter.Outputs[^1].IsPhantom);
        var caster = Node(editor, casterId);
        Assert.Equal(2, caster.Inputs.Count);
        Assert.Equal("Sample_Gel", caster.Inputs[^1].ProductId);
        Assert.True(caster.Inputs[^1].IsPhantom);
        Assert.True(Assert.Single(editor.Links).IsInactive);
    }

    // 端の箱が無い線は描かないが，計画からは消さない．
    [Fact]
    public void DanglingLink_IsNotDrawn_ButStaysInPlan()
    {
        var state = CreateState();
        var smelterId = AddSmelter(state);
        AddRawLink(state, smelterId, "n9", "Sample_Melt");

        var editor = new EditorViewModel(state);

        Assert.Empty(editor.Links);
        Assert.Single(state.Plan.Links);
        Assert.False(Output(Node(editor, smelterId), "Sample_Melt").IsConnected);
    }

    // 出どころの箱が無い線は描かないが，行き先の箱に無い口は幻の丸にして出し，線は計画に残す．
    [Fact]
    public void PhantomPort_ForLinkWhoseOtherEndIsMissing()
    {
        var state = CreateState();
        var casterId = Add(state, "SampleCaster", "SampleCastPlate");
        AddRawLink(state, "n9", casterId, "Sample_Gel");

        var editor = new EditorViewModel(state);

        var phantom = Assert.Single(Node(editor, casterId).Inputs, port => port.IsPhantom);
        Assert.Equal("Sample_Gel", phantom.ProductId);
        Assert.Empty(editor.Links);
        Assert.Single(state.Plan.Links);
    }

    // まったく同じ線が 2 本あっても，描くのは 1 本．
    [Fact]
    public void DuplicateLinks_AreDrawnOnce()
    {
        var state = CreateState();
        var (smelterId, casterId) = ScenarioA(state);
        AddRawLink(state, smelterId, casterId, "Sample_Melt");

        var editor = new EditorViewModel(state);

        Assert.Equal(2, state.Plan.Links.Count);
        Assert.Single(editor.Links);
    }

    // 台数を変えても，箱と口は同じインスタンスのままで，値だけが変わる．
    [Fact]
    public void Refresh_KeepsInstances_AndUpdatesValues()
    {
        var state = CreateState();
        var id = AddSmelter(state, 2);
        var editor = new EditorViewModel(state);
        var node = Node(editor, id);
        var inputs = node.Inputs.ToArray();
        var outputs = node.Outputs.ToArray();

        state.Apply(PlanEdits.SetCount(state.Plan, id, 3));

        Assert.Same(node, Node(editor, id));
        Assert.Equal(inputs, node.Inputs);
        Assert.Equal(outputs, node.Outputs);
        Assert.Equal("3", node.CountText);
        Assert.Equal("72", Input(node, "Sample_Ore").QuantityText);
    }

    // 値が変わったプロパティは，知らせを上げる（画面の結び付けが追いかけられるように）．
    [Fact]
    public void Refresh_RaisesPropertyChanged_ForChangedValues()
    {
        var state = CreateState();
        var smelterId = AddSmelter(state);
        var casterId = Add(state, "SampleCaster", "SampleCastPlate", 2);
        Link(state, smelterId, casterId, "Sample_Melt");
        var editor = new EditorViewModel(state);
        var smelter = Node(editor, smelterId);
        var melt = Input(Node(editor, casterId), "Sample_Melt");
        var smelterChanges = Watch(smelter);
        var meltChanges = Watch(melt);
        var linkChanges = Watch(Assert.Single(editor.Links));

        state.Apply(PlanEdits.SetCount(state.Plan, smelterId, 2));

        Assert.Contains(nameof(NodeViewModel.CountText), smelterChanges);
        Assert.Contains(nameof(PortViewModel.Badge), meltChanges);
        Assert.Contains(nameof(PortViewModel.BadgeText), meltChanges);
        Assert.Contains(nameof(PortViewModel.Hint), meltChanges);
        Assert.Contains(nameof(PortViewModel.HasHint), meltChanges);
        Assert.Contains(nameof(LinkViewModel.Label), linkChanges);
    }

    // Nodify が書く丸の位置も，知らせを上げる（線の端が追いかけるため）．
    [Fact]
    public void Anchor_RaisesPropertyChanged()
    {
        var state = CreateState();
        var id = AddSmelter(state);
        var port = Node(new EditorViewModel(state), id).Inputs[0];
        var changes = Watch(port);

        port.Anchor = new Point(10, 20);

        Assert.Equal(new Point(10, 20), port.Anchor);
        Assert.Equal([nameof(PortViewModel.Anchor)], changes);
    }

    // 元に戻したあと，同じ ID が別の箱に使われたら，別のインスタンスにする．
    [Fact]
    public void Refresh_ReplacesInstance_WhenIdIsReusedByAnotherRecipe()
    {
        var state = CreateState();
        AddSmelter(state);
        var editor = new EditorViewModel(state);
        var smelter = Assert.Single(editor.Nodes);

        state.History.Undo();
        Add(state, "SampleCaster", "SampleCastPlate");

        var node = Assert.Single(editor.Nodes);
        Assert.NotSame(smelter, node);
        Assert.Equal("見本の鋳型", node.Title);
    }

    // 1 回の変更で同じ ID が別の箱になっても，別のインスタンスにし，線と選択も付け替える．
    [Fact]
    public void Refresh_ReplacesInstance_WhenSameIdBecomesAnotherBoxAtOnce()
    {
        var state = CreateState();
        var (smelterId, casterId) = ScenarioA(state);
        var editor = new EditorViewModel(state);
        var caster = Node(editor, casterId);
        var oldLink = Assert.Single(editor.Links);
        editor.SelectedNodes.Add(caster);
        editor.SelectedLinks.Add(oldLink);

        var manual = new ManualNode(casterId, "受ける", [new ManualItem("Sample_Melt", 5)], [], 0, 0);
        state.Apply(state.Plan with { Nodes = state.Plan.Nodes.SetItem(1, manual) });

        var replaced = Node(editor, casterId);
        Assert.NotSame(caster, replaced);
        var link = Assert.Single(editor.Links);
        Assert.NotSame(oldLink, link);
        Assert.Same(Input(replaced, "Sample_Melt"), link.Target);
        Assert.Same(Output(Node(editor, smelterId), "Sample_Melt"), link.Source);
        Assert.Empty(editor.SelectedNodes);
        Assert.Empty(editor.SelectedLinks);
    }

    // 1 回の変更で同じ ID の箱が別の建物・レシピの機械になったら，別のインスタンスにする．
    [Fact]
    public void Refresh_ReplacesInstance_WhenSameIdBecomesAnotherMachine()
    {
        var state = CreateState();
        var id = AddSmelter(state);
        var editor = new EditorViewModel(state);
        var smelter = Node(editor, id);

        var caster = new MachineNode(id, "SampleCaster", "SampleCastPlate", 1, 0, 0);
        state.Apply(state.Plan with { Nodes = state.Plan.Nodes.SetItem(0, caster) });

        var node = Node(editor, id);
        Assert.NotSame(smelter, node);
        Assert.Equal("見本の鋳型", node.Title);
    }

    // 消えた箱と線は，選択からも外す．
    [Fact]
    public void Refresh_DropsVanishedItemsFromSelection()
    {
        var state = CreateState();
        var (_, casterId) = ScenarioA(state);
        var editor = new EditorViewModel(state);
        editor.SelectedNodes.Add(Node(editor, casterId));
        editor.SelectedLinks.Add(Assert.Single(editor.Links));

        state.Apply(PlanEdits.RemoveNodes(state.Plan, [casterId]));

        Assert.Empty(editor.SelectedNodes);
        Assert.Empty(editor.SelectedLinks);
    }

    // 丸の「つながっている」は，線の有無に合わせて変わる．
    [Fact]
    public void IsConnected_FollowsLinks()
    {
        var state = CreateState();
        var smelterId = AddSmelter(state, 2);
        var casterId = Add(state, "SampleCaster", "SampleCastPlate", 2);
        var editor = new EditorViewModel(state);
        var source = Output(Node(editor, smelterId), "Sample_Melt");
        var target = Input(Node(editor, casterId), "Sample_Melt");
        Assert.False(source.IsConnected);
        Assert.False(target.IsConnected);

        Link(state, smelterId, casterId, "Sample_Melt");

        Assert.True(source.IsConnected);
        Assert.True(target.IsConnected);

        state.Apply(PlanEdits.RemoveLinks(state.Plan, state.Plan.Links));

        Assert.False(source.IsConnected);
        Assert.False(target.IsConnected);
    }

    // 言語を変えると，インスタンスはそのままで，文字だけが変わる．
    [Fact]
    public void Language_UpdatesTextsInPlace()
    {
        var state = CreateState();
        var (smelterId, _) = ScenarioA(state);
        var editor = new EditorViewModel(state);
        var smelter = Node(editor, smelterId);
        var ore = Input(smelter, "Sample_Ore");
        var melt = Output(smelter, "Sample_Melt");
        var link = Assert.Single(editor.Links);

        state.Loc.Language = UiLanguage.English;

        Assert.Same(smelter, Node(editor, smelterId));
        Assert.Same(ore, Input(smelter, "Sample_Ore"));
        Assert.Same(melt, Output(smelter, "Sample_Melt"));
        Assert.Same(link, Assert.Single(editor.Links));
        Assert.Equal("Sample smelter", smelter.Title);
        Assert.Equal("Sample ore + Sample fuel → Sample melt", smelter.Subtitle);
        Assert.Equal("Sample ore", ore.Name);
        Assert.Equal("external", ore.BadgeText);
        Assert.Equal("surplus +12", melt.BadgeText);
    }

    // データを外すと全部が「データに無い」箱になり，戻すと元どおりになる．
    [Fact]
    public void Dataset_Removed_TurnsNodesMissing_AndBack()
    {
        var state = CreateState();
        var (smelterId, casterId) = ScenarioA(state);
        var editor = new EditorViewModel(state);

        state.SetDataset(null);

        Assert.Equal(2, editor.Nodes.Count);
        Assert.All(editor.Nodes, node => Assert.Equal(NodeKind.Missing, node.Kind));
        var broken = Assert.Single(editor.Links);
        Assert.True(broken.Source.IsPhantom);
        Assert.True(broken.Target.IsPhantom);
        Assert.True(broken.IsInactive);

        state.SetDataset(SampleData.Load());

        Assert.Equal(NodeKind.Machine, Node(editor, smelterId).Kind);
        Assert.Equal(NodeKind.Machine, Node(editor, casterId).Kind);
        Assert.Equal("24", Assert.Single(editor.Links).Label);
    }

    // 同じデータを入れ直しても（読み直し），箱と線は作り直し，選択は空になる（絵も名前も作り直すため）．
    [Fact]
    public void SetDataset_SameDataset_RebuildsAllInstances()
    {
        var state = CreateState();
        var (smelterId, casterId) = ScenarioA(state);
        var editor = new EditorViewModel(state);
        var smelter = Node(editor, smelterId);
        var caster = Node(editor, casterId);
        var link = Assert.Single(editor.Links);
        editor.SelectedNodes.Add(smelter);
        editor.SelectedLinks.Add(link);

        state.SetDataset(state.Dataset);

        Assert.NotSame(smelter, Node(editor, smelterId));
        Assert.NotSame(caster, Node(editor, casterId));
        Assert.NotSame(link, Assert.Single(editor.Links));
        Assert.Empty(editor.SelectedNodes);
        Assert.Empty(editor.SelectedLinks);
    }

    // 箱を動かした計画を当てると，同じ箱が動く．
    [Fact]
    public void Location_FollowsPlan()
    {
        var state = CreateState();
        var id = AddSmelter(state);
        var editor = new EditorViewModel(state);
        var node = Node(editor, id);
        var changes = Watch(node);

        state.Apply(PlanEdits.MoveNodes(state.Plan,
            new Dictionary<string, (double X, double Y)> { [id] = (200, 80) }));

        Assert.Same(node, Node(editor, id));
        Assert.Equal(new Point(200, 80), node.Location);
        Assert.Contains(nameof(NodeViewModel.Location), changes);
    }

    // 箱の並びは，計画の順．
    [Fact]
    public void Order_FollowsPlan()
    {
        var state = CreateState();
        var editor = new EditorViewModel(state);

        AddSmelter(state);
        Add(state, "SampleCaster", "SampleCastPlate");
        Add(state, "SampleBench", "SamplePartFromPlate");

        Assert.Equal(["n1", "n2", "n3"], editor.Nodes.Select(node => node.Id));
    }

    // まん中の箱を消して元に戻すと，元の位置に戻る（残りの箱はインスタンスのまま）．
    [Fact]
    public void Order_FollowsPlan_AfterRemoveAndUndo()
    {
        var state = CreateState();
        AddSmelter(state);
        var casterId = Add(state, "SampleCaster", "SampleCastPlate");
        Add(state, "SampleBench", "SamplePartFromPlate");
        var editor = new EditorViewModel(state);
        var first = editor.Nodes[0];
        var last = editor.Nodes[2];

        state.Apply(PlanEdits.RemoveNodes(state.Plan, [casterId]));
        state.History.Undo();

        Assert.Equal(["n1", "n2", "n3"], editor.Nodes.Select(node => node.Id));
        Assert.Same(first, editor.Nodes[0]);
        Assert.Same(last, editor.Nodes[2]);
    }

    // 手入力の箱の行を入れ替えると，口も同じインスタンスのまま並びが変わる．
    [Fact]
    public void ManualRowsReordered_ReorderPorts()
    {
        var state = CreateState();
        var (plan, id) = Plans.Manual(state.Plan, "買う", outputs: "Sample_Ore:60, Sample_Fuel:5");
        state.Apply(plan);
        var editor = new EditorViewModel(state);
        var node = Node(editor, id);
        var ore = node.Outputs[0];
        var fuel = node.Outputs[1];

        state.Apply(PlanEdits.UpdateManualNode(state.Plan, id, "買う", [],
            [new ManualItem("Sample_Fuel", 5), new ManualItem("Sample_Ore", 60)]));

        Assert.Equal([fuel, ore], node.Outputs);
    }

    // 保存した見え方（移動と拡大率）を戻せる．
    [Fact]
    public void View_RoundTrips()
    {
        var editor = new EditorViewModel(CreateState());

        editor.SetView(new PlanView(120, -40, 0.5));

        Assert.Equal(new Point(120, -40), editor.ViewportLocation);
        Assert.Equal(0.5, editor.ViewportZoom);
        Assert.Equal(new PlanView(120, -40, 0.5), editor.GetView());
    }

    // 倍率は範囲に収め，有限でない値があれば既定の見え方にする．
    [Theory]
    [InlineData(10.0, 20.0, 9.0, 10.0, 20.0, 2.0)]
    [InlineData(10.0, 20.0, 0.01, 10.0, 20.0, 0.25)]
    [InlineData(double.NaN, 20.0, 0.5, 0.0, 0.0, 1.0)]
    [InlineData(10.0, 20.0, double.PositiveInfinity, 0.0, 0.0, 1.0)]
    public void View_ClampsZoom_AndRejectsNonFinite(double x, double y, double zoom, double expectedX, double expectedY,
        double expectedZoom)
    {
        var editor = new EditorViewModel(CreateState());

        editor.SetView(new PlanView(x, y, zoom));

        Assert.Equal(new Point(expectedX, expectedY), editor.ViewportLocation);
        Assert.Equal(expectedZoom, editor.ViewportZoom);
    }

    // 倍率は，直に入れても範囲に収める．
    [Fact]
    public void ViewportZoom_Setter_Clamps()
    {
        var editor = new EditorViewModel(CreateState());

        editor.ViewportZoom = 5;

        Assert.Equal(2, editor.ViewportZoom);
    }

    // 数でない倍率は無視して，いまの倍率を保つ．
    [Fact]
    public void ViewportZoom_IgnoresNaN()
    {
        var editor = new EditorViewModel(CreateState()) { ViewportZoom = 1.5 };

        editor.ViewportZoom = double.NaN;

        Assert.Equal(1.5, editor.ViewportZoom);
    }

    // 箱 200・線 400 の計画でも，編集 1 回の作り直しが，画面を止めるほど遅くならない．
    [Fact]
    public void LargePlan_RefreshStaysFast()
    {
        var state = CreateState();
        var plan = state.Plan;
        var smelters = new List<string>();
        var casters = new List<string>();
        for (var i = 0; i < 100; i++)
        {
            (plan, var smelter) = Plans.Machine(plan, "SampleSmelter", "SampleSmeltOre");
            (plan, var caster) = Plans.Machine(plan, "SampleCaster", "SampleCastPlate");
            smelters.Add(smelter);
            casters.Add(caster);
        }

        for (var i = 0; i < 100; i++)
        {
            for (var j = 0; j < 4; j++)
            {
                plan = Plans.Link(plan, smelters[i], casters[(i + j) % 100], "Sample_Melt");
            }
        }

        state.Apply(plan);
        var editor = new EditorViewModel(state);
        var next = PlanEdits.SetCount(state.Plan, smelters[0], 3);

        var watch = Stopwatch.StartNew();
        state.Apply(next);
        watch.Stop();

        TestContext.Current.TestOutputHelper?.WriteLine($"Apply: {watch.ElapsedMilliseconds} ms");
        Assert.Equal(200, editor.Nodes.Count);
        Assert.Equal(400, editor.Links.Count);
        Assert.True(watch.ElapsedMilliseconds < 1500, $"Apply に {watch.ElapsedMilliseconds} ms かかった");
    }

    internal static PlannerState CreateState()
    {
        var state = new PlannerState(new Loc());
        state.SetDataset(SampleData.Load());
        return state;
    }

    internal static string Add(PlannerState state, string buildingId, string recipeId, int count = 1,
        double x = 0, double y = 0)
    {
        var (plan, id) = Plans.Machine(state.Plan, buildingId, recipeId, count, x, y);
        state.Apply(plan);
        return id;
    }

    internal static string AddSmelter(PlannerState state, int count = 1, double x = 0, double y = 0) =>
        Add(state, "SampleSmelter", "SampleSmeltOre", count, x, y);

    internal static void Link(PlannerState state, string fromId, string toId, string productId) =>
        state.Apply(Plans.Link(state.Plan, fromId, toId, productId));

    // PlanEdits を通さずに線を足す（口や箱が無くても足せる．読み込んだファイルにありうる形）．
    private static void AddRawLink(PlannerState state, string fromId, string toId, string productId) =>
        state.Apply(state.Plan with
        {
            Links = state.Plan.Links.Add(new PlanLink(new PortRef(fromId, productId), new PortRef(toId, productId))),
        });

    // シナリオ A: 炉 × 2 の溶湯を，鋳型 × 2 へ．
    private static (string Smelter, string Caster) ScenarioA(PlannerState state)
    {
        var smelter = AddSmelter(state, 2);
        var caster = Add(state, "SampleCaster", "SampleCastPlate", 2);
        Link(state, smelter, caster, "Sample_Melt");
        return (smelter, caster);
    }

    internal static NodeViewModel Node(EditorViewModel editor, string id) => editor.Nodes.Single(node => node.Id == id);

    internal static PortViewModel Input(NodeViewModel node, string productId) =>
        node.Inputs.Single(port => port.ProductId == productId);

    internal static PortViewModel Output(NodeViewModel node, string productId) =>
        node.Outputs.Single(port => port.ProductId == productId);

    private static void AssertPort(PortViewModel port, string quantity, BadgeKind badge, string badgeText)
    {
        Assert.Equal(quantity, port.QuantityText);
        Assert.Equal(badge, port.Badge);
        Assert.Equal(badgeText, port.BadgeText);
    }

    internal static List<string?> Watch(INotifyPropertyChanged source)
    {
        var changes = new List<string?>();
        source.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        return changes;
    }
}
