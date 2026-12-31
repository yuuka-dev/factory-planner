using System.Text.Json.Nodes;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Chains;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>「ライン」のページの裏側のテスト．数字は見本のデータ（架空）のもの．</summary>
public sealed class ChainTests
{
    // ----- 目標を足す・変える・消す -----

    // 何も無ければ，結果は出さない．
    [Fact]
    public void Empty_ShowsNothing()
    {
        var (state, chain) = Create();

        Assert.True(chain.HasData);
        Assert.Empty(chain.Targets);
        Assert.True(chain.Results.IsEmpty);
        Assert.Empty(chain.Results.Steps);
        Assert.Empty(chain.Results.Issues);
        Assert.False(chain.Results.MakeAllCommand.CanExecute(null));
        Assert.False(chain.Results.ExternalAllCommand.CanExecute(null));
        Assert.False(chain.Results.AppendCommand.CanExecute(null));
        Assert.False(chain.AddCommand.CanExecute(null));
        Assert.False(chain.IsPickerOpen);
        Assert.False(state.History.IsDirty);
    }

    // 選べるのは，作る工程のある製品だけ（電力も選べる）．表示言語の名前で絞り込める．
    [Fact]
    public void Picker_ListsProducibleProducts_AndFiltersByName()
    {
        var (state, chain) = Create();

        chain.IsPickerOpen = true;
        // 機械で作れる物と電力に加えて，農場と畜産でとれる物（見本の穀物 など）も並ぶ
        var names = chain.Matches.Select(option => option.Name).ToHashSet();
        Assert.Superset(
            new HashSet<string> { "見本のかす", "見本のもや", "見本の回転力", "見本の板", "見本の溶湯", "見本の煙", "見本の蒸気", "見本の部品", "電力", "見本の穀物" },
            names);
        Assert.Equal(names.Count, chain.Matches.Count());
        Assert.False(chain.Matches.Single(option => option.ProductId == ChainProducts.Electricity).HasIcon);

        chain.SearchText = "板";
        Assert.Equal(["見本の板"], chain.Matches.Select(option => option.Name).ToArray());
        chain.SearchText = "どこにも無い";
        Assert.Empty(chain.Matches);
        Assert.True(chain.HasNoMatch);

        state.Loc.Language = UiLanguage.English;
        chain.SearchText = "plate";
        Assert.Equal(["Sample plate"], chain.Matches.Select(option => option.Name).ToArray());
        chain.SearchText = "power";
        Assert.Equal(["Power"], chain.Matches.Select(option => option.Name).ToArray());
    }

    // 選んで「足す」と，目標が 1 台分の量で入り，工程の行が出る．
    [Fact]
    public void Add_AddsATargetOfOneMachine()
    {
        var (state, chain) = Create();
        chain.SearchText = "板";
        Assert.True(chain.IsPickerOpen);

        chain.PickCommand.Execute(chain.Matches[0]);
        Assert.False(chain.IsPickerOpen);
        Assert.Equal("見本の板", chain.SearchText);
        chain.AddCommand.Execute(null);

        Assert.Equal([new ChainTarget("Sample_Plate", 12)], state.Plan.Chain.Targets);
        Assert.Equal("", chain.SearchText);
        var target = Assert.Single(chain.Targets);
        Assert.Equal(("見本の板", "12", "/月"), (target.Name, target.Amount, target.Unit));
        var step = Assert.Single(chain.Results.Steps);
        Assert.Equal("1 台 → 1 台", step.Machines);
        Assert.False(chain.Results.IsEmpty);

        // 同じ製品は，2 つにしない
        chain.SearchText = "板";
        chain.SubmitCommand.Execute(null);
        chain.SubmitCommand.Execute(null);
        Assert.Single(state.Plan.Chain.Targets);
    }

    // Enter は，まだ選んでいなければ先頭を選び，もう一度で足す．
    [Fact]
    public void Submit_PicksThenAdds()
    {
        var (state, chain) = Create();
        chain.SearchText = "部品";

        chain.SubmitCommand.Execute(null);
        Assert.Equal("見本の部品", chain.Picked?.Name);
        Assert.Empty(state.Plan.Chain.Targets);

        chain.SubmitCommand.Execute(null);
        Assert.Equal("Sample_Part", Assert.Single(state.Plan.Chain.Targets).ProductId);
    }

    // 電力の目標は kW で，絵が無い．
    [Fact]
    public void Electricity_Target()
    {
        var (_, chain) = Create();
        chain.SearchText = "電力";
        chain.SubmitCommand.Execute(null);
        chain.SubmitCommand.Execute(null);

        var target = Assert.Single(chain.Targets);
        Assert.Equal(("電力", "450", "kW"), (target.Name, target.Amount, target.Unit));
        Assert.False(target.HasIcon);
        var step = Assert.Single(chain.Results.Steps);
        var assignment = Assert.Single(step.Assignments);
        Assert.Equal(("電力", "450 kW", false), (assignment.Name, assignment.Amount, assignment.HasIcon));
        Assert.Equal("発電 450 kW", step.Generated);
    }

    // 量は，確定で反映する．おかしい値は元に戻す．
    [Fact]
    public void Amount_CommitsAndReverts()
    {
        var (state, chain) = Create([("Sample_Plate", 12)]);
        var target = Assert.Single(chain.Targets);

        Amount(target, "２４");

        Assert.Equal(24, state.Plan.Chain.Targets[0].PerMonth);
        Assert.Same(target, chain.Targets[0]);
        Assert.Equal("2 台 → 2 台", chain.Results.Steps[0].Machines);

        foreach (var bad in new[] { "abc", "0", "-1", "", "1e3", "1000000000" })
        {
            Amount(target, bad);
            Assert.Equal("24", target.Amount);
            Assert.Equal(24, state.Plan.Chain.Targets[0].PerMonth);
        }

        target.Amount = "99";
        target.RevertCommand.Execute(null);
        Assert.Equal("24", target.Amount);
    }

    // 欄の文字を変えずに確定しても，計画の細かい量は丸めない．
    [Fact]
    public void Amount_UnchangedText_KeepsThePlan()
    {
        var (state, chain) = Create([("Sample_Plate", Rational.FromDecimal(0.333333m))]);
        var target = Assert.Single(chain.Targets);
        var plan = state.Plan;

        target.CommitCommand.Execute(null);

        Assert.Equal("0.3333", target.Amount);
        Assert.Same(plan, state.Plan);
    }

    // 消すと，目標も結果も消える．元に戻すと戻る．
    [Fact]
    public void Remove_AndUndo()
    {
        var (state, chain) = Create([("Sample_Plate", 24), ("Sample_Part", 3)]);

        chain.Targets[0].RemoveCommand.Execute(null);

        Assert.Equal(["Sample_Part"], state.Plan.Chain.Targets.Select(target => target.ProductId).ToArray());
        Assert.Equal(["見本の部品"], chain.Targets.Select(target => target.Name).ToArray());

        state.History.Undo();

        Assert.Equal(["見本の板", "見本の部品"], chain.Targets.Select(target => target.Name).ToArray());
        Assert.Equal(["24", "3"], chain.Targets.Select(target => target.Amount).ToArray());
    }

    // 消えた行の欄があとから確定しても（別の計画を開いたあとなど），ほかの目標を書き換えない．
    [Fact]
    public void Amount_CommitOfARemovedRow_DoesNothing()
    {
        var (state, chain) = Create([("Sample_Plate", 24), ("Sample_Part", 3)]);
        var removed = chain.Targets[0];
        removed.Amount = "99";
        state.Reset(PlanBook.Single(PlanEdits.SetChain(Plan.Empty, Input([("Sample_Melt", 18)]))));
        var plan = state.Plan;

        removed.CommitCommand.Execute(null);
        removed.RemoveCommand.Execute(null);

        Assert.Same(plan, state.Plan);
    }

    // ----- 工程の行 -----

    // 目標だけなら，入力は外から．行には台数・労働者・電力・入力が出る．
    [Fact]
    public void Step_ShowsMachinesWorkersPowerAndInputs()
    {
        var (_, chain) = Create([("Sample_Plate", 24)]);

        var step = Assert.Single(chain.Results.Steps);
        var assignment = Assert.Single(step.Assignments);
        Assert.Equal(("見本の板", "24"), (assignment.Name, assignment.Amount));
        Assert.Equal("2 台 → 2 台", step.Machines);
        Assert.Equal("労働者 4", step.Workers);
        Assert.Equal("電力 80 kW", step.Power);
        Assert.Equal("", step.Generated);
        Assert.False(step.IsIdle);
        Assert.Equal(0, step.Indent.Left);
        var input = Assert.Single(step.Inputs);
        Assert.Equal(("見本の溶湯", "24", true, false), (input.Name, input.Amount, input.CanMake, input.IsChosen));
        Assert.True(input.MakeCommand.CanExecute(null));
        Assert.Empty(step.Byproducts);
        Assert.Equal([("電力", "80 kW", true), ("見本の溶湯", "24", true)], External(chain));
        Assert.Empty(chain.Results.Surplus);
    }

    // 「作る」で，入力の工程が 1 段深く出る．副産物と余る物，合計も出る．
    [Fact]
    public void Make_AddsTheNextStep()
    {
        var (state, chain) = Create([("Sample_Plate", 24)]);

        chain.Results.Steps[0].Inputs[0].MakeCommand.Execute(null);

        Assert.Equal(new ProcessKey("SampleSmelter", "SampleSmeltOre"), state.Plan.Chain.Choices["Sample_Melt"]);
        Assert.Equal(2, chain.Results.Steps.Length);
        var smelter = chain.Results.Steps[1];
        Assert.Equal(16, smelter.Indent.Left);
        Assert.Equal("1.33 台 → 2 台", smelter.Machines);
        Assert.Equal("労働者 12", smelter.Workers);
        Assert.Equal("", smelter.Power);
        Assert.Equal([("見本の鉱石", "32"), ("見本の燃料", "8")], smelter.Inputs.Select(row => (row.Name, row.Amount)).ToArray());
        Assert.All(smelter.Inputs, row => Assert.False(row.CanMake));
        Assert.Equal([("見本のかす", "8"), ("見本の煙", "16")], smelter.Byproducts.Select(row => (row.Name, row.Amount)).ToArray());

        // もう選んである入力の「作る」は押せない
        var melt = chain.Results.Steps[0].Inputs[0];
        Assert.True(melt.IsChosen);
        Assert.False(melt.MakeCommand.CanExecute(null));

        Assert.Equal([("電力", "80 kW", true), ("見本の鉱石", "32", false), ("見本の燃料", "8", false)], External(chain));
        Assert.Equal([("見本の煙", "16"), ("見本のかす", "8")], chain.Results.Surplus.Select(row => (row.Name, row.Amount)).ToArray());
        Assert.Equal("4", chain.Results.Built);
        Assert.Equal("16 人", chain.Results.Workers);
        Assert.Equal("80 kW", chain.Results.PowerConsumed);
        Assert.Equal("0 kW", chain.Results.PowerGenerated);
        Assert.Equal([("見本の板", "120"), ("見本の部品", "20")],
            chain.Results.BuildCostRows.Select(row => (row.Name, row.QuantityText)).ToArray());
        Assert.False(chain.Results.HasUnknownCost);

        state.History.Undo();
        Assert.Single(chain.Results.Steps);
    }

    // 目標の行の先頭の項目は「既定」で，選ぶと選択を外す（工程は既定のまま）．
    // ほかの行の先頭は「外から入れる」で，選ぶと行が消える．
    [Fact]
    public void Choice_DefaultAndExternal()
    {
        var (state, chain) = Create([("Sample_Plate", 24)]);
        chain.Results.Steps[0].Inputs[0].MakeCommand.Execute(null);

        var plate = chain.Results.Steps[0].Assignments[0].Choice;
        Assert.Equal(["既定", "見本の鋳型 · 見本の溶湯"], plate.Options.Select(option => option.Label).ToArray());
        Assert.Equal("見本の鋳型 · 見本の溶湯", plate.Selected.Label);

        var melt = chain.Results.Steps[1].Assignments[0].Choice;
        Assert.Equal(["外から入れる", "見本の炉 · 見本の鉱石, 見本の燃料"], melt.Options.Select(option => option.Label).ToArray());
        Assert.Same(melt.Options[1], melt.Selected);

        melt.Selected = melt.Options[0];

        Assert.False(state.Plan.Chain.Choices.ContainsKey("Sample_Melt"));
        Assert.Single(chain.Results.Steps);
    }

    // 解放済みだけを外すと，未解放の候補も印つきで選べる．選んだまま「解放済みだけ」にしても，行に残る．
    [Fact]
    public void Choice_LockedAlternative()
    {
        var (state, chain) = Create([("Sample_Melt", 18)]);
        Assert.Equal(2, chain.Results.Steps[0].Assignments[0].Choice.Options.Length);

        state.UnlockedOnly = false;
        var choice = chain.Results.Steps[0].Assignments[0].Choice;
        Assert.Equal(3, choice.Options.Length);
        Assert.Equal("見本の炉 · 見本の鉱石, 見本の燃料（未解放）", choice.Options[2].Label);

        choice.Selected = choice.Options[2];
        Assert.Equal("SampleSmeltOreRich", state.Plan.Chain.Choices["Sample_Melt"].RecipeId);

        state.UnlockedOnly = true;
        var locked = chain.Results.Steps[0].Assignments[0].Choice;
        Assert.EndsWith("（未解放）", locked.Selected.Label);
    }

    // 余る物は「処理」を選べる．処理の行の先頭は「そのまま余らせる」．
    [Fact]
    public void Surplus_Processing()
    {
        var (state, chain) = Create([("Sample_Plate", 24)], ("Sample_Melt", "SampleSmelter", "SampleSmeltOre"));
        var fume = chain.Results.Surplus[0];
        Assert.True(fume.HasChoice);
        Assert.Equal(["そのまま余らせる", "見本の排気口 · 見本の煙"], fume.Choice!.Options.Select(option => option.Label).ToArray());
        Assert.False(chain.Results.Surplus[1].HasChoice);    // かすを使うレシピは無い

        fume.Choice.Selected = fume.Choice.Options[1];

        Assert.Equal("SampleVent", state.Plan.Chain.Choices["Sample_Fume"].BuildingId);
        var vent = chain.Results.Steps[^1];
        var assignment = Assert.Single(vent.Assignments);
        Assert.True(assignment.IsProcessing);
        Assert.Equal(("見本の煙", "16"), (assignment.Name, assignment.Amount));
        Assert.Equal("0.36 台 → 1 台", vent.Machines);
        Assert.Equal([("見本のもや", "5.3")], vent.Byproducts.Select(row => (row.Name, row.Amount)).ToArray());
        Assert.Equal("そのまま余らせる", assignment.Choice.Options[0].Label);

        assignment.Choice.Selected = assignment.Choice.Options[0];
        Assert.False(state.Plan.Chain.Choices.ContainsKey("Sample_Fume"));
    }

    // 副産物で足りている工程は，0 台で残して，そう示す．
    [Fact]
    public void Step_CoveredByByproducts_IsIdle()
    {
        using var temp = new TempFolder();
        var (state, chain) = Create([("Sample_Melt", 90), ("Sample_Dross", 10)], ("Sample_Dross", "SampleCrusher", "SampleCrush"));
        state.SetDataset(SettlementTests.LoadChanged(temp, AddCrusher));

        var idle = Assert.Single(chain.Results.Steps, step => step.IsIdle);
        Assert.Equal("0 台 → 0 台", idle.Machines);
        Assert.Equal("Sample_Dross", idle.Assignments[0].ProductId);
        Assert.Empty(idle.Inputs);
        Assert.Equal("", idle.Workers);
        Assert.Contains(chain.Results.Surplus, row => row.ProductId == "Sample_Dross" && row.Amount == "20");
    }

    // ----- 農場と畜産 -----

    // 農場の工程は「農場の名前・作物の名前」（肥料つきは肥料の名前も），アイコンは農場のもの．建物の ID は出さない．
    [Fact]
    public void Farm_ProcessesAreNamedByFarmCropAndFertilizer()
    {
        var (state, chain) = Create([("Sample_Grain", 100)]);

        var step = Assert.Single(chain.Results.Steps);
        var choice = step.Assignments[0].Choice;
        Assert.Equal("見本の畑・見本の穀物の作物 + 見本の鉱物肥料", choice.Selected.Label);
        Assert.True(choice.Selected.HasIcon);
        Assert.Equal(
            new[]
            {
                "既定", "見本の畑・見本の穀物の作物", "見本の畑・見本の穀物の作物 + 見本の堆肥",
                "見本の畑・見本の穀物の作物 + 見本の鉱物肥料",
            }.Order(),
            choice.Options.Select(option => option.Label).Order());
        Assert.False(choice.Options[0].HasIcon);
        Assert.Contains("見本の穀物", choice.Selected.Detail, StringComparison.Ordinal);

        state.Loc.Language = UiLanguage.English;

        Assert.Equal("Sample field · Sample grain crop + Sample mineral fertilizer",
            chain.Results.Steps[0].Assignments[0].Choice.Selected.Label);
    }

    // 畜産は，畜産の名前だけ．使えない選択の気づきでも，農場は名前で出す．
    [Fact]
    public void AnimalFarm_IsNamed()
    {
        var (_, chain) = Create([("Sample_Egg", 8)]);

        Assert.Equal("見本の飼育小屋", chain.Results.Steps[0].Assignments[0].Choice.Selected.Label);

        // 穀物を作らない工程を選んでいることにする
        var (_, wrong) = Create([("Sample_Grain", 10)], ("Sample_Grain", "SampleField", "crop:SampleCropBean"));
        Assert.Equal("見本の穀物 の選択（見本の畑・見本の豆の作物）が使えません．", wrong.Results.Issues[0].Text);
    }

    // 農場の台数は「面」，畜産は「棟」で出す．機械は「台」のまま．
    [Fact]
    public void Farm_Units_AreFieldsAndBuildings()
    {
        var (state, chain) = Create([("Sample_Grain", 100), ("Sample_Egg", 8), ("Sample_Plate", 24)]);
        string Unit(string productId) =>
            chain.Results.Steps.Single(step => step.Assignments[0].ProductId == productId).Machines;

        Assert.EndsWith(" 面", Unit("Sample_Grain"), StringComparison.Ordinal);
        Assert.Contains(" 面 → ", Unit("Sample_Grain"), StringComparison.Ordinal);
        Assert.Equal("1 棟 → 1 棟", Unit("Sample_Egg"));
        Assert.Equal("2 台 → 2 台", Unit("Sample_Plate"));

        state.Loc.Language = UiLanguage.English;

        Assert.EndsWith(" fields", Unit("Sample_Grain"), StringComparison.Ordinal);
        Assert.Equal("1 → 1 buildings", Unit("Sample_Egg"));
    }

    // 見えていないページの部品は解かずにおき，そのページを出すときに解く．
    [Fact]
    public void HiddenPages_AreSolvedWhenShown()
    {
        using var temp = new TempFolder();
        var viewModel = Launch(temp);

        viewModel.State.Apply(PlanEdits.SetChain(viewModel.State.Plan, Input([("Sample_Plate", 24)])));
        viewModel.State.Apply(PlanEdits.SetSettlement(viewModel.State.Plan, SettlementTests.Supplied()));

        Assert.Empty(viewModel.Chain.Results.Steps);
        Assert.Empty(viewModel.Settlement.Chain.Steps);
        Assert.Single(viewModel.Chain.Targets);    // 目標の編集の行は，いつも合わせる

        viewModel.IsChainPage = true;
        Assert.Single(viewModel.Chain.Results.Steps);
        Assert.Empty(viewModel.Settlement.Chain.Steps);

        viewModel.IsSettlementPage = true;
        Assert.NotEmpty(viewModel.Settlement.Chain.Steps);

        // 隠れている間に言語を変えても，出したときに合っている
        viewModel.SelectedLanguage = viewModel.Languages.Single(option => option.Language == UiLanguage.English);
        viewModel.IsChainPage = true;
        Assert.Equal("Sample plate", viewModel.Chain.Results.Steps[0].Assignments[0].Name);
    }

    // 「計画に入れる」と，農場の工程は手入力の箱になり，題は同じ名前．同じ農場の 2 つの作物も取り違えない．
    [Fact]
    public void Append_FarmStepsBecomeManualBoxesWithTheirNames()
    {
        var (state, chain) = Create([("Sample_Grain", 100), ("Sample_Bean", 20), ("Sample_Egg", 8)]);

        chain.Results.AppendCommand.Execute(null);

        var boxes = state.Plan.Nodes.Cast<ManualNode>().ToList();
        string Title(string productId) =>
            boxes.Single(box => box.Outputs.Any(item => item.ProductId == productId)).Title;
        Assert.Equal("見本の畑・見本の穀物の作物 + 見本の鉱物肥料", Title("Sample_Grain"));
        Assert.Equal("見本の畑・見本の豆の作物 + 見本の鉱物肥料", Title("Sample_Bean"));
        Assert.Equal("見本の飼育小屋", Title("Sample_Egg"));
    }

    // ----- 作付け -----

    // 作物の工程があると，農場と肥料の組ごとの作付けが出る．行は，作物ごとの面数・需要・できる量．
    [Fact]
    public void Rotation_ShowsFieldsAndCrops()
    {
        var (state, chain) = Create([("Sample_Grain", 100), ("Sample_Bean", 20)]);

        Assert.True(chain.Results.HasRotations);
        var group = Assert.Single(chain.Results.RotationRows);
        Assert.Equal("見本の畑（肥料: 見本の鉱物肥料）", group.Title);
        Assert.Equal(["見本の豆の作物", "見本の穀物の作物"], group.Crops.Select(row => row.Name).ToArray());
        Assert.Equal(["20", "100"], group.Crops.Select(row => row.Demand).ToArray());
        var rotation = Assert.Single(chain.Results.Rotations).Rotation;
        Assert.Equal(rotation.Crops.Select(row => DisplayText.Machines(row.FieldsNeeded)), group.Crops.Select(row => row.Needed));
        Assert.Equal(rotation.Crops.Select(row => DisplayText.Machines(row.FieldsActual)), group.Crops.Select(row => row.Actual));
        Assert.Equal(rotation.Crops.Select(row => DisplayText.Amount(row.Output)), group.Crops.Select(row => row.Output));
        Assert.Equal("面 1", group.Fields[0].Label);
        Assert.Contains("見本の穀物の作物", string.Join(' ', group.Fields.Select(field => field.Crops)), StringComparison.Ordinal);
        Assert.Equal(rotation.Fields.Length, group.Fields.Sum(field => field.FieldCount));
        Assert.StartsWith("肥料 ", group.Fertilizer, StringComparison.Ordinal);
        Assert.StartsWith("水 ", group.Water, StringComparison.Ordinal);
        Assert.False(group.IsShort);

        state.Loc.Language = UiLanguage.English;

        Assert.Equal("Sample field (fertilizer: Sample mineral fertilizer)", chain.Results.RotationRows[0].Title);
        Assert.Equal("Field 1", chain.Results.RotationRows[0].Fields[0].Label);
    }

    // 同じ作付けの面は「× 3」のようにまとめ，番号は続きから数える．
    [Fact]
    public void Rotation_GroupsSameFields()
    {
        var (_, chain) = Create([("Sample_Grain", 1000)]);

        var group = Assert.Single(chain.Results.RotationRows);
        var fields = Assert.Single(chain.Results.Rotations).Rotation.Fields;
        var line = Assert.Single(group.Fields);
        Assert.True(fields.Length > 1);
        Assert.Equal(("面 1", $"× {fields.Length}", "見本の穀物の作物"), (line.Label, line.Count, line.Crops));
    }

    // 面を作れないほどの需要は，「足りない」と示す．
    [Fact]
    public void Rotation_Unsatisfied_IsMarked()
    {
        var (_, chain) = Create([("Sample_Grain", 10_000_000)]);

        var group = Assert.Single(chain.Results.RotationRows);
        Assert.True(group.IsShort);
        Assert.Empty(group.Fields);
    }

    // 作物の工程が無ければ，欄は無い．結果が変わらなければ，作付けは決め直さない．
    [Fact]
    public void Rotation_HiddenWithoutCrops_AndKeptWhileTheResultIsSame()
    {
        var (_, plates) = Create([("Sample_Plate", 24)]);
        Assert.False(plates.Results.HasRotations);
        Assert.Empty(plates.Results.RotationRows);

        var (state, chain) = Create([("Sample_Grain", 100)]);
        var rotations = chain.Results.Rotations;

        state.Apply(Plans.Machine(state.Plan, "SampleCaster", "SampleCastPlate").Plan);
        state.Loc.Language = UiLanguage.English;
        Assert.True(rotations == chain.Results.Rotations);

        state.Reset(PlanBook.Single(Plan.Empty));
        Assert.False(chain.Results.HasRotations);
    }

    // ----- 全部作る・全部外から -----

    [Fact]
    public void MakeAll_AndExternalAll()
    {
        var (state, chain) = Create([("Sample_Part", 3)]);
        Assert.False(chain.Results.ExternalAllCommand.CanExecute(null));

        chain.Results.MakeAllCommand.Execute(null);

        Assert.True(state.Plan.Chain.Choices.Count >= 2);
        Assert.Contains("Sample_Plate", state.Plan.Chain.Choices.Keys);
        Assert.Contains("Sample_Melt", state.Plan.Chain.Choices.Keys);
        Assert.False(chain.Results.MakeAllCommand.CanExecute(null));
        Assert.True(chain.Results.ExternalAllCommand.CanExecute(null));
        Assert.Equal(3, state.Plan.Chain.Targets[0].PerMonth);

        chain.Results.ExternalAllCommand.Execute(null);

        Assert.Empty(state.Plan.Chain.Choices);
        Assert.Single(chain.Results.Steps);
        Assert.Single(state.Plan.Chain.Targets);
    }

    // ----- 目標の出どころ（4 段目から使う形） -----

    // 目標と供給を外から渡せる．供給の処理は，同じ選択を使う．
    [Fact]
    public void Results_TakeGoalsFromOutside()
    {
        var state = NewState();
        state.Apply(PlanEdits.SetChain(state.Plan, ChainInput.Empty with
        {
            Choices = ChainInput.Empty.Choices.Add("Sample_Fume", new ProcessKey("SampleVent", "SampleVentFume")),
        }));
        var goals = new ChainGoals([new ChainTarget("Sample_Plate", 24)], [new ChainFlow("Sample_Fume", 135)]);
        var results = new ChainResultViewModel(state, () => goals);

        Assert.Equal(["Sample_Plate", "Sample_Fume"],
            results.Steps.Select(step => step.Assignments[0].ProductId).Order(StringComparer.Ordinal).Reverse().ToArray());
        var vent = results.Steps.Single(step => step.Assignments[0].IsProcessing);
        Assert.Equal("3 台 → 3 台", vent.Machines);
    }

    // ----- 解き直さない -----

    // 目標も選択も変わらなければ（箱を足しただけ，言語を変えただけ），解き直さない．
    [Fact]
    public void SameInput_IsNotSolvedAgain()
    {
        var (state, chain) = Create([("Sample_Plate", 24)]);
        var result = chain.Results.Result;
        var steps = chain.Results.Steps;

        state.Apply(Plans.Machine(state.Plan, "SampleCaster", "SampleCastPlate").Plan);
        Assert.Same(result, chain.Results.Result);
        Assert.True(steps == chain.Results.Steps);    // 行も作り直さない

        state.Loc.Language = UiLanguage.English;
        Assert.Same(result, chain.Results.Result);
        Assert.Equal("Sample plate", chain.Results.Steps[0].Assignments[0].Name);

        state.UnlockedOnly = false;
        Assert.NotSame(result, chain.Results.Result);
    }

    // ----- タブの切り替え -----

    // 別のタブに同じ製品・同じ量の目標があっても，行は作り直し，打ちかけは残さない．
    // 前の行の確定と削除があとから呼ばれても，どちらのタブも変わらない（切り替えても，選んでいるタブを消しても）．
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tab_Change_RebuildsTargetRows_AndStaleRowsDoNothing(bool remove)
    {
        var (state, chain, second) = TwoTabs(12, 12);
        state.SelectTab(second);
        var old = Assert.Single(chain.Targets);
        old.Amount = "99";

        if (remove)
        {
            state.RemoveTab(second);
        }
        else
        {
            state.SelectTab(PlanBook.FirstTabId);
        }

        var row = Assert.Single(chain.Targets);
        Assert.NotSame(old, row);
        Assert.Equal("12", row.Amount);
        var book = state.Book;

        old.Amount = "99";
        old.CommitCommand.Execute(null);
        old.RemoveCommand.Execute(null);

        Assert.Same(book, state.Book);
    }

    // 探す欄，選んでいる製品，開いている一覧は，前のタブから持ち越さない．
    [Fact]
    public void Tab_Change_ClearsTheSearchAndThePick()
    {
        var (state, chain, second) = TwoTabs(12, 24);
        chain.SearchText = "部品";
        chain.PickCommand.Execute(chain.Matches[0]);
        chain.IsPickerOpen = true;
        Assert.True(chain.AddCommand.CanExecute(null));

        state.SelectTab(second);

        Assert.Equal("", chain.SearchText);
        Assert.Null(chain.Picked);
        Assert.False(chain.IsPickerOpen);
        Assert.Empty(chain.Matches);
        Assert.False(chain.AddCommand.CanExecute(null));
    }

    // 2 つのタブの入力が同じでも，切り替えたら解き直して，行を作り直す．
    [Fact]
    public void Tab_Change_SameInput_IsSolvedAgain()
    {
        var (state, chain, second) = TwoTabs(24, 24);
        var result = chain.Results.Result;
        var steps = chain.Results.Steps;

        state.SelectTab(second);

        Assert.NotSame(result, chain.Results.Result);
        Assert.False(steps == chain.Results.Steps);
    }

    // 見えていない間に切り替えたら，出すときに，いまのタブの結果にする．間にほかの編集が挟まっても同じ．
    [Theory]
    [InlineData(24, false)]
    [InlineData(12, false)]
    [InlineData(12, true)]
    public void Tab_Change_WhileHidden_ShowsTheNewTabLater(int secondAmount, bool editsAfter)
    {
        var (state, chain, second) = TwoTabs(12, secondAmount);
        var result = chain.Results.Result;
        chain.Results.IsActive = false;

        state.SelectTab(second);
        if (editsAfter)
        {
            state.Apply(Plans.Machine(state.Plan, "SampleCaster", "SampleCastPlate").Plan);
        }

        Assert.Same(result, chain.Results.Result);   // 見えていない間は解かない
        chain.Results.IsActive = true;

        Assert.NotSame(result, chain.Results.Result);
        Assert.Equal(secondAmount == 12 ? "1 台 → 1 台" : "2 台 → 2 台", Assert.Single(chain.Results.Steps).Machines);
    }

    // ----- 言語・データ -----

    [Fact]
    public void Language_ChangesNames()
    {
        var (state, chain) = Create([("Sample_Plate", 24)], ("Sample_Melt", "SampleSmelter", "SampleSmeltOre"));
        var target = chain.Targets[0];

        state.Loc.Language = UiLanguage.English;

        Assert.Same(target, chain.Targets[0]);
        Assert.Equal(("Sample plate", "/month"), (target.Name, target.Unit));
        Assert.Equal("Default", chain.Results.Steps[0].Assignments[0].Choice.Options[0].Label);
        Assert.Equal("Supply from outside", chain.Results.Steps[1].Assignments[0].Choice.Options[0].Label);
        Assert.Equal("1.33 → 2 machines", chain.Results.Steps[1].Machines);
        Assert.Equal("Workers 12", chain.Results.Steps[1].Workers);
        Assert.Contains(("Power", "80 kW", true), External(chain));
    }

    [Fact]
    public void NoDataset_HasNoData()
    {
        var (state, chain) = Create([("Sample_Plate", 24)]);
        var plan = state.Plan;

        state.SetDataset(null);

        Assert.False(chain.HasData);
        Assert.Empty(chain.Results.Steps);
        Assert.Empty(chain.Results.Issues);
        Assert.Same(plan, state.Plan);

        state.SetDataset(SampleData.Load());
        Assert.Single(chain.Results.Steps);
    }

    // ----- 気づき -----

    // 作る工程の無い目標（データに無いものも）は，気づきに出し，目標の行から消せる．
    [Fact]
    public void Issue_NoProducer()
    {
        var (state, chain) = Create([("Sample_Ore", 5), ("Gone_Thing", 1)]);

        Assert.Equal(["見本の鉱石", "不明: Gone_Thing"], chain.Targets.Select(target => target.Name).ToArray());
        Assert.Equal(["見本の鉱石 を作るレシピがありません．", "不明: Gone_Thing を作るレシピがありません．"],
            chain.Results.Issues.Select(issue => issue.Text).ToArray());

        chain.Targets[1].RemoveCommand.Execute(null);
        Assert.Single(state.Plan.Chain.Targets);
    }

    // データに無い選択は，消さずに残して気づきに出し，そこから外せる．
    [Fact]
    public void Issue_UnknownChoice_CanBeRemoved()
    {
        var (state, chain) = Create([("Sample_Plate", 24)], ("Sample_Melt", "Gone_Building", "Gone_Recipe"));

        var issue = Assert.Single(chain.Results.Issues);
        Assert.Equal("見本の溶湯 の選択（Gone_Building · Gone_Recipe）が使えません．", issue.Text);
        Assert.True(issue.CanRemove);
        // 使えない選択の製品は，「作る」で入れ替えられる
        Assert.False(chain.Results.Steps[0].Inputs[0].IsChosen);

        Amount(chain.Targets[0], "12");
        Assert.Equal("Gone_Building", state.Plan.Chain.Choices["Sample_Melt"].BuildingId);

        chain.Results.Issues[0].RemoveCommand!.Execute(null);
        Assert.Empty(state.Plan.Chain.Choices);
        Assert.Empty(chain.Results.Issues);
    }

    // 計算できない組み合わせでは結果を出さないが，目標の一覧と「全部外から」と元に戻すは使える．
    [Fact]
    public void Issue_Unsolvable()
    {
        using var temp = new TempFolder();
        var (state, chain) = Create([("Sample_Sewage", 10)]);
        state.SetDataset(SettlementTests.LoadChanged(temp, AddLoop));
        Assert.Single(chain.Results.Steps);

        chain.Results.Steps[0].Inputs[0].MakeCommand.Execute(null);

        var issue = Assert.Single(chain.Results.Issues);
        Assert.StartsWith("この組み合わせは計算できません", issue.Text);
        Assert.False(issue.CanRemove);
        Assert.Empty(chain.Results.Steps);
        Assert.Empty(chain.Results.External);
        Assert.False(chain.Results.MakeAllCommand.CanExecute(null));
        Assert.False(chain.Results.AppendCommand.CanExecute(null));
        Assert.True(chain.Results.ExternalAllCommand.CanExecute(null));
        Assert.Single(chain.Targets);

        chain.Results.ExternalAllCommand.Execute(null);
        Assert.Single(chain.Results.Steps);
    }

    // ----- 計画に入れる・ページ -----

    // 箱と線が 1 回で足され，「計画」のページへ移って，足した箱を見せる．元に戻すと全部消える．
    [Fact]
    public void Append_AddsBoxes_AndShowsThePlanPage()
    {
        using var temp = new TempFolder();
        var viewModel = Launch(temp);
        viewModel.IsChainPage = true;
        Assert.Equal(MainPage.Chain, viewModel.Page);
        viewModel.State.Apply(PlanEdits.SetChain(viewModel.State.Plan, Input([("Sample_Plate", 24)],
            ("Sample_Melt", "SampleSmelter", "SampleSmeltOre"), ("Sample_Fume", "SampleVent", "SampleVentFume"))));
        var appended = viewModel.Chain.Results.AppendCommand;
        Assert.True(appended.CanExecute(null));

        appended.Execute(null);

        Assert.Equal(MainPage.Plan, viewModel.Page);
        Assert.Equal(3, viewModel.State.Plan.Nodes.Count);
        Assert.Equal(2, viewModel.State.Plan.Links.Count);
        Assert.Equal([2, 2, 1], viewModel.State.Plan.Nodes.Cast<MachineNode>().Select(node => node.Count).ToArray());
        Assert.Equal(3, viewModel.Editor.SelectedNodes.Count);
        var left = viewModel.State.Plan.Nodes.Min(node => node.X);
        Assert.Equal(left - 40, viewModel.Editor.ViewportLocation.X);
        Assert.Single(viewModel.State.Plan.Chain.Targets);

        viewModel.UndoCommand.Execute(null);
        Assert.Empty(viewModel.State.Plan.Nodes);
        Assert.Empty(viewModel.State.Plan.Links);
    }

    // ラインの入力だけの計画は空としない（案内を出さず，黙って別のデータで計算しない）．
    [Fact]
    public void MainViewModel_ChainOnlyPlan_IsNotBlank()
    {
        using var temp = new TempFolder();
        var viewModel = Launch(temp, withDataset: false);
        var path = temp.File("a.fplan");
        PlanFile.Save(path, new PlanDocument(
            PlanEdits.SetChain(Plan.Empty, Input([("Sample_Plate", 24)])), "どこかの工場", PlanView.Default));
        Assert.True(viewModel.ShowsGuide);

        Assert.True(viewModel.OpenFile(path));
        Assert.False(viewModel.ShowsGuide);
        SampleData.CopyTo(new AppPaths(temp.Path).DatasetsRoot, "A-factory");
        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Null(viewModel.SelectedDataset);
    }

    // 左の一覧から箱を足したら，「ライン」からも「計画」のページへ移る．
    [Fact]
    public void AddFromLeftList_SwitchesFromTheChainPage()
    {
        using var temp = new TempFolder();
        var viewModel = Launch(temp);
        viewModel.IsChainPage = true;

        viewModel.RecipeList.AddCommand.Execute(viewModel.RecipeList.Rows[0]);

        Assert.Equal(MainPage.Plan, viewModel.Page);
    }

    // 台数の小数は 2 桁まで．
    [Theory]
    [InlineData(2, 1, "2")]
    [InlineData(4, 3, "1.33")]
    [InlineData(1, 2, "0.5")]
    [InlineData(1, 1000, "<0.01")]
    [InlineData(199, 100, "1.99")]
    [InlineData(1999, 1000, "2")]
    [InlineData(0, 1, "0")]
    public void Machines_Format(int numerator, int denominator, string expected)
    {
        Assert.Equal(expected, DisplayText.Machines(new Rational(numerator, denominator)));
    }

    // ----- 補助 -----

    private static PlannerState NewState()
    {
        var state = new PlannerState(new Loc());
        state.SetDataset(SampleData.Load());
        return state;
    }

    // 見本のデータで，目標と選択の入った計画を開いた状態を作る．
    private static (PlannerState State, ChainViewModel Chain) Create((string ProductId, Rational PerMonth)[]? targets = null,
        params (string ProductId, string BuildingId, string RecipeId)[] choices)
    {
        var state = NewState();
        state.Reset(PlanBook.Single(PlanEdits.SetChain(Plan.Empty, Input(targets ?? [], choices))));
        return (state, new ChainViewModel(state));
    }

    // 2 つのタブに見本の板の目標を置き，1 つ目を選んだ状態で，ページの裏側を作る．
    private static (PlannerState State, ChainViewModel Chain, string Second) TwoTabs(int firstAmount, int secondAmount)
    {
        var state = NewState();
        state.Apply(PlanEdits.SetChain(state.Plan, Input([("Sample_Plate", firstAmount)])));
        var second = state.AddTab("食料");
        state.Apply(PlanEdits.SetChain(state.Plan, Input([("Sample_Plate", secondAmount)])));
        state.SelectTab(PlanBook.FirstTabId);
        return (state, new ChainViewModel(state), second);
    }

    internal static ChainInput Input((string ProductId, Rational PerMonth)[] targets,
        params (string ProductId, string BuildingId, string RecipeId)[] choices) => ChainInput.Empty with
    {
        Targets = [.. targets.Select(target => new ChainTarget(target.ProductId, target.PerMonth))],
        Choices = ChainInput.Empty.Choices.AddRange(choices.Select(choice =>
            KeyValuePair.Create(choice.ProductId, new ProcessKey(choice.BuildingId, choice.RecipeId)))),
    };

    private static void Amount(ChainTargetRow target, string typed)
    {
        target.Amount = typed;
        target.CommitCommand.Execute(null);
    }

    private static (string Name, string Amount, bool CanMake)[] External(ChainViewModel chain) =>
        chain.Results.External.Select(row => (row.Name, row.Amount, row.CanMake)).ToArray();

    private static MainViewModel Launch(TempFolder temp, bool withDataset = true)
    {
        var paths = new AppPaths(temp.Path);
        var log = new AppLog(paths);
        var settings = new SettingsStore(paths, log);
        settings.Save(new AppSettings("ja", null, [], null));
        if (withDataset)
        {
            SampleData.CopyTo(paths.DatasetsRoot, "A-factory");
        }

        var viewModel = new MainViewModel(new PlannerState(new Loc()), new DatasetLibrary(paths, log), settings,
            new IconCache(), log, new FakeDialogs());
        viewModel.Start(null);
        return viewModel;
    }

    // かすだけを作る建物を足す
    internal static void AddCrusher(JsonObject root) => root["buildings"]!.AsArray().Add(JsonNode.Parse(
        """
        { "id": "SampleCrusher", "names": { "ja-JP": "見本の砕き機", "en-US": "Sample crusher" }, "isUnlocked": true,
          "workers": 1, "recipes": [
            { "id": "SampleCrush", "isUnlocked": true, "durationTicks": 600,
              "inputs": [ { "product": "Sample_Ore", "quantity": 10 } ],
              "outputs": [ { "product": "Sample_Dross", "quantity": 6 } ] } ] }
        """));

    // 汚水とかたまりを行き来するだけの建物を足す（両方を「作る」にすると解けない）
    private static void AddLoop(JsonObject root) => root["buildings"]!.AsArray().Add(JsonNode.Parse(
        """
        { "id": "SampleLoop", "names": { "ja-JP": "見本の循環機", "en-US": "Sample loop" }, "isUnlocked": true,
          "workers": 1, "recipes": [
            { "id": "SampleLoopA", "isUnlocked": true, "durationTicks": 600,
              "inputs": [ { "product": "Sample_Lump", "quantity": 1 } ],
              "outputs": [ { "product": "Sample_Sewage", "quantity": 1 } ] },
            { "id": "SampleLoopB", "isUnlocked": true, "durationTicks": 600,
              "inputs": [ { "product": "Sample_Sewage", "quantity": 1 } ],
              "outputs": [ { "product": "Sample_Lump", "quantity": 1 } ] } ] }
        """));
}
