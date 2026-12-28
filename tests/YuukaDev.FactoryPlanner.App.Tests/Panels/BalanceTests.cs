using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class BalanceTests
{
    // 計画 P は，4 つの欄が順に出て，量と内訳，合計が合う．
    [Fact]
    public void PlanP_ShowsFourGroupsInOrder()
    {
        var (_, balance) = Create(PlanP());

        Assert.Equal(["不足", "外から要る", "余る・できる", "捨てる"], balance.Groups.Select(group => group.Title).ToArray());
        Assert.Equal(
            [
                BalanceGroupKind.Shortage, BalanceGroupKind.External,
                BalanceGroupKind.Surplus, BalanceGroupKind.Disposal,
            ],
            balance.Groups.Select(group => group.Kind).ToArray());
        Assert.Equal(
            [("見本の鉱石", "−18", "作る 30・使う 48"), ("見本の溶湯", "−12", "作る 36・使う 48")],
            Rows(balance, BalanceGroupKind.Shortage));
        Assert.Equal(
            [("見本の鉱石", "30", "手入力の箱から"), ("見本の燃料", "12", "")],
            Rows(balance, BalanceGroupKind.External));
        Assert.Equal(
            [("見本の板", "+48", ""), ("見本のもや", "+15", ""), ("見本のかす", "+12", "")],
            Rows(balance, BalanceGroupKind.Surplus));
        Assert.Equal([("見本の煙", "24", "余力 21")], Rows(balance, BalanceGroupKind.Disposal));

        var ore = balance.Groups[0].Rows[0];
        Assert.Equal("Sample_Ore", ore.ProductId);
        Assert.EndsWith("Sample_Ore.png", ore.IconPath);

        Assert.Equal("7 台", balance.Machines);
        Assert.Equal("20 人", balance.Workers);
        Assert.Equal("160 kW", balance.PowerConsumed);
        Assert.Equal("0 kW", balance.PowerGenerated);
        Assert.False(balance.IsEmpty);
    }

    // 建設コストは，個数の多い順 → 名前の順で，3 桁ごとに区切る．不明な機械があるときだけ注記が出る．
    [Fact]
    public void BuildCost_ShowsRowsAndUnknownNote()
    {
        var (withSmelter, _) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", count: 30);
        var (_, balance) = Create(withSmelter);

        Assert.True(balance.HasBuildCost);
        Assert.False(balance.HasUnknownCost);
        Assert.Equal("", balance.UnknownCostNote);
        Assert.Equal(
            [("見本の板", "1,200"), ("見本の部品", "300")],
            balance.BuildCostRows.Select(row => (row.Name, row.QuantityText)).ToArray());

        var (withMixer, _) = Plans.Machine(withSmelter, "SampleMixer", "SampleMixGel", count: 3);
        (_, balance) = Create(withMixer);

        Assert.True(balance.HasUnknownCost);
        Assert.Equal("3 台はコストが不明です（MOD を新しくして書き出し直すと出ます）", balance.UnknownCostNote);
    }

    // 同じ個数なら，いまの言語の名前の順．言語を変えると，名前と並びが変わる．
    [Fact]
    public void BuildCost_SameQuantity_FollowsLanguageNames()
    {
        // 板と部品が 25 個ずつ
        var (plan, _) = Plans.Machine(Plan.Empty, "SampleBoiler", "SampleBoil");
        var (state, balance) = Create(plan);

        Assert.Equal(["見本の板", "見本の部品"], balance.BuildCostRows.Select(row => row.Name).ToArray());

        state.Loc.Language = UiLanguage.English;

        // Sample part → Sample plate の順
        Assert.Equal(["Sample part", "Sample plate"], balance.BuildCostRows.Select(row => row.Name).ToArray());
    }

    // ただで建つ機械だけ・空の計画では，欄を出さない．不明な機械だけなら，注記のために出す．
    [Fact]
    public void BuildCost_HiddenWhenNothingToShow()
    {
        var (_, empty) = Create(Plan.Empty);
        Assert.False(empty.HasBuildCost);

        var (vent, _) = Plans.Machine(Plan.Empty, "SampleVent", "SampleVentFume");
        var (_, free) = Create(vent);
        Assert.False(free.HasBuildCost);

        var (mixer, _) = Plans.Machine(Plan.Empty, "SampleMixer", "SampleMixGel");
        var (_, unknown) = Create(mixer);
        Assert.True(unknown.HasBuildCost);
        Assert.Empty(unknown.BuildCostRows);
    }

    // 行の無い欄は出さない．
    [Fact]
    public void EmptyGroups_AreHidden()
    {
        var (_, balance) = Create(SmelterIntoCaster());

        Assert.Equal(
            [BalanceGroupKind.External, BalanceGroupKind.Surplus],
            balance.Groups.Select(group => group.Kind).ToArray());
        Assert.Equal(
            [("見本の鉱石", "48", ""), ("見本の燃料", "12", "")],
            Rows(balance, BalanceGroupKind.External));
        Assert.Equal(
            [("見本の煙", "+24", ""), ("見本の板", "+24", ""), ("見本のかす", "+12", ""), ("見本の溶湯", "+12", "")],
            Rows(balance, BalanceGroupKind.Surplus));
    }

    // 外から要る量のうち，一部が手入力の箱から来るときは，その分を内訳に出す．
    [Fact]
    public void External_PartlyManual_ShowsPart()
    {
        var (plan, manual) = Plans.Manual(Plan.Empty, "鉱山", outputs: "Sample_Ore:30");
        var (withFirst, first) = Plans.Machine(plan, "SampleSmelter", "SampleSmeltOre");
        var (withSecond, _) = Plans.Machine(withFirst, "SampleSmelter", "SampleSmeltOre");

        var (_, balance) = Create(Plans.Link(withSecond, manual, first, "Sample_Ore"));

        Assert.Equal(
            [("見本の鉱石", "48", "うち手入力の箱から 24"), ("見本の燃料", "12", "")],
            Rows(balance, BalanceGroupKind.External));
    }

    // 捨てる側が足りていないときは，余力は 0 で，あふれた分は余りに出る．
    [Fact]
    public void Disposal_Full_ShowsZeroHeadroom()
    {
        var (plan, smelter) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", count: 4);
        var (withVent, vent) = Plans.Machine(plan, "SampleVent", "SampleVentFume");

        var (_, balance) = Create(Plans.Link(withVent, smelter, vent, "Sample_Fume"));

        Assert.Equal([("見本の煙", "45", "余力 0")], Rows(balance, BalanceGroupKind.Disposal));
        Assert.Contains(("見本の煙", "+3", ""), Rows(balance, BalanceGroupKind.Surplus));
    }

    // 発電する建物があるときは，発電の合計が出る．台数と労働者も足し合わせる．
    [Fact]
    public void Generator_ShowsGeneratedPower()
    {
        var (plan, boiler) = Plans.Machine(Plan.Empty, "SampleBoiler", "SampleBoil");
        var (withTurbine, turbine) = Plans.Machine(plan, "SampleTurbine", "SampleSpin");
        var (withDynamo, dynamo) = Plans.Machine(withTurbine, "SampleDynamo", "SampleGenerate", count: 2);
        var linked = Plans.Link(withDynamo, boiler, turbine, "Sample_Steam");

        var (_, balance) = Create(Plans.Link(linked, turbine, dynamo, "Sample_Torque"));

        Assert.Equal("900 kW", balance.PowerGenerated);
        Assert.Equal("0 kW", balance.PowerConsumed);
        Assert.Equal("4 台", balance.Machines);
        Assert.Equal("6 人", balance.Workers);
        Assert.Equal([("見本の回転力", "−500", "作る 500・使う 1000")], Rows(balance, BalanceGroupKind.Shortage));
    }

    // 端数のある量は小数第 1 位で出し，電力と労働者も合計する．
    [Fact]
    public void Fractions_AndPower()
    {
        var (plan, _) = Plans.Machine(Plan.Empty, "SampleMixer", "SampleMixGel", count: 2);
        var (withBench, _) = Plans.Machine(plan, "SampleBench", "SamplePartFromPlate");

        var (_, balance) = Create(withBench);

        Assert.Equal(
            [("見本の水", "50", ""), ("見本の鉱石", "10", ""), ("見本の板", "4.3", "")],
            Rows(balance, BalanceGroupKind.External));
        Assert.Equal(
            [("見本のゲル", "+30", ""), ("見本の部品", "+2.6", "")],
            Rows(balance, BalanceGroupKind.Surplus));
        Assert.Equal("110 kW", balance.PowerConsumed);
        Assert.Equal("8 人", balance.Workers);
    }

    // 箱が無い計画は空で，欄は出ず，台数は 0．
    [Fact]
    public void EmptyPlan_IsEmpty()
    {
        var (_, balance) = Create(Plan.Empty);

        Assert.True(balance.IsEmpty);
        Assert.Empty(balance.Groups);
        Assert.Equal("0 台", balance.Machines);
    }

    // データに無い箱は，台数などに数えない（例外にもしない）．
    [Fact]
    public void MissingNode_IsNotCounted()
    {
        var (plan, missing) = Plans.Machine(Plan.Empty, "Nope", "Nope", count: 3);
        var (withCaster, caster) = Plans.Machine(plan, "SampleCaster", "SampleCastPlate");

        var (_, balance) = Create(Plans.Link(withCaster, missing, caster, "Sample_Melt"));

        Assert.Equal("1 台", balance.Machines);
        Assert.Equal("2 人", balance.Workers);
        Assert.Equal("40 kW", balance.PowerConsumed);
        Assert.Equal([("見本の溶湯", "12", "")], Rows(balance, BalanceGroupKind.External));
    }

    // 英語では，欄の題・台数・名前が英語になる．
    [Fact]
    public void English_UsesEnglishTexts()
    {
        var (state, balance) = Create(SmelterIntoCaster());

        state.Loc.Language = UiLanguage.English;

        Assert.Equal(["Needed from outside", "Surplus / produced"], balance.Groups.Select(group => group.Title).ToArray());
        Assert.Equal("4", balance.Machines);
        Assert.Equal("16", balance.Workers);
        Assert.Equal("Sample ore", balance.Groups[0].Rows[0].Name);
    }

    // 計画と言語が変わるたびに作り直し，知らせが上がる．
    [Fact]
    public void Refresh_FollowsPlanAndLanguage()
    {
        var (state, balance) = Create(Plan.Empty);
        var raised = new List<string?>();
        balance.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        Assert.True(balance.IsEmpty);

        var (plan, id) = Plans.Machine(state.Plan, "SampleSmelter", "SampleSmeltOre");
        state.Apply(plan);

        Assert.False(balance.IsEmpty);
        Assert.Contains(nameof(BalanceViewModel.Groups), raised);
        Assert.Contains(nameof(BalanceViewModel.IsEmpty), raised);
        Assert.Equal("1 台", balance.Machines);

        // 建設コストも，計画を変えたら出し直す
        Assert.Contains(nameof(BalanceViewModel.BuildCostRows), raised);
        Assert.Contains(nameof(BalanceViewModel.HasBuildCost), raised);
        Assert.NotEmpty(balance.BuildCostRows);
        Assert.True(balance.HasBuildCost);
        Assert.False(balance.HasUnknownCost);

        raised.Clear();
        var (withMixer, mixerId) = Plans.Machine(state.Plan, "SampleMixer", "SampleMixGel", count: 2);
        state.Apply(withMixer);

        Assert.Contains(nameof(BalanceViewModel.HasUnknownCost), raised);
        Assert.Contains(nameof(BalanceViewModel.UnknownCostNote), raised);
        Assert.True(balance.HasUnknownCost);
        Assert.StartsWith("2 台はコストが不明", balance.UnknownCostNote, StringComparison.Ordinal);
        state.Apply(PlanEdits.RemoveNodes(state.Plan, [mixerId]));
        Assert.False(balance.HasUnknownCost);

        state.Loc.Language = UiLanguage.English;

        Assert.Equal("Needed from outside", balance.Groups[0].Title);

        raised.Clear();
        state.Apply(PlanEdits.RemoveNodes(state.Plan, [id]));

        Assert.True(balance.IsEmpty);
        Assert.Empty(balance.Groups);
        Assert.Contains(nameof(BalanceViewModel.IsEmpty), raised);
        Assert.Contains(nameof(BalanceViewModel.BuildCostRows), raised);
        Assert.Empty(balance.BuildCostRows);
        Assert.False(balance.HasBuildCost);
    }

    // データを外しても，箱が残っていれば空の案内にはせず，数えられる箱が無いので欄は出ない．
    [Fact]
    public void DatasetRemoved_KeepsNotEmpty_ButNoGroups()
    {
        var (state, balance) = Create(SmelterIntoCaster());

        state.SetDataset(null);

        Assert.False(balance.IsEmpty);
        Assert.Empty(balance.Groups);
        Assert.Equal("0 台", balance.Machines);
    }

    // 計画 P: 手入力（出口 鉱石 30）→ 炉 × 2．炉の溶湯 → 鋳型 × 4．炉の煙 → 排気口 × 1．
    private static Plan PlanP()
    {
        var (plan, manual) = Plans.Manual(Plan.Empty, "鉱山", outputs: "Sample_Ore:30");
        var (withSmelter, smelter) = Plans.Machine(plan, "SampleSmelter", "SampleSmeltOre", count: 2);
        var (withCaster, caster) = Plans.Machine(withSmelter, "SampleCaster", "SampleCastPlate", count: 4);
        var (withVent, vent) = Plans.Machine(withCaster, "SampleVent", "SampleVentFume");

        var linked = Plans.Link(withVent, manual, smelter, "Sample_Ore");
        linked = Plans.Link(linked, smelter, caster, "Sample_Melt");
        return Plans.Link(linked, smelter, vent, "Sample_Fume");
    }

    // 炉 × 2 の溶湯 → 鋳型 × 2．
    private static Plan SmelterIntoCaster()
    {
        var (plan, smelter) = Plans.Machine(Plan.Empty, "SampleSmelter", "SampleSmeltOre", count: 2);
        var (withCaster, caster) = Plans.Machine(plan, "SampleCaster", "SampleCastPlate", count: 2);
        return Plans.Link(withCaster, smelter, caster, "Sample_Melt");
    }

    // 見本のデータを選び，計画を当ててから，収支を作る（日本語）．
    private static (PlannerState State, BalanceViewModel Balance) Create(Plan plan)
    {
        var state = new PlannerState(new Loc());
        state.SetDataset(SampleData.Load());
        state.Apply(plan);
        return (state, new BalanceViewModel(state));
    }

    // 欄の行を，（名前，量，内訳）の並びにする．
    private static (string Name, string Value, string Note)[] Rows(BalanceViewModel balance, BalanceGroupKind kind) =>
        balance.Groups.Single(group => group.Kind == kind).Rows.Select(row => (row.Name, row.Value, row.Note)).ToArray();
}
