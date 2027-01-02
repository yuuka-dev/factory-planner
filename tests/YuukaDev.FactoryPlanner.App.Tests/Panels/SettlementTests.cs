using System.Text.Json.Nodes;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.State;
using YuukaDev.FactoryPlanner.Core.Chains;
using YuukaDev.FactoryPlanner.Core.Settlements;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>「集落」のページの裏側のテスト．数字は見本のデータ（架空）のもの．</summary>
public sealed class SettlementTests
{
    // ----- 初めの状態 -----

    // 何も入れていなければ，人口 0・住宅なし・何も選ばず，結果は出さない．
    [Fact]
    public void Defaults_NothingSelected_NoResults()
    {
        var (state, settlement) = Create();

        Assert.True(settlement.HasData);
        Assert.Equal("0", settlement.PopulationText);
        Assert.Equal("なし", settlement.SelectedHousing?.Label);
        Assert.Equal(["なし", "見本の住宅", "見本の小屋"], Labels(settlement.HousingChoices));
        Assert.Equal(["見本のたんぱく質", "見本の主食"], settlement.FoodGroups.Select(group => group.Title).ToArray());
        Assert.Equal(["見本の豆", "見本の穀物", "見本の根菜"], Foods(settlement).Select(row => row.Name).ToArray());
        Assert.All(Foods(settlement), row => Assert.False(row.IsSelected));

        // 食事の需要は食料の欄が，医療は病院の欄が受け持つので，需要の行には出さない
        Assert.Equal(["見本の日用品", "見本の電力", "見本の給水"], settlement.NeedRows.Select(row => row.Name).ToArray());
        Assert.All(settlement.NeedRows, row =>
        {
            Assert.False(row.IsSelected);
            Assert.False(row.ShowsChoice);
        });
        Assert.True(settlement.HasMedical);
        Assert.Equal("なし", settlement.SelectedHospital?.Label);
        Assert.Equal("なし", settlement.SelectedMedicine?.Label);
        Assert.False(settlement.CanChooseMedicine);
        Assert.Empty(settlement.Results);
        Assert.False(settlement.HasResults);
        Assert.False(state.History.IsDirty);
    }

    // 解放していない施設には印が付く（施設が 1 つで，選ぶ欄の無い行）．
    [Fact]
    public void LockedModule_IsMarked()
    {
        var (_, settlement) = Create();

        Assert.Equal([true, false, false], settlement.NeedRows.Select(row => row.IsLocked).ToArray());
    }

    // ----- 入力と結果 -----

    // 人口だけでも，ごみは目安として出る．
    [Fact]
    public void PopulationOnly_ShowsLandfill()
    {
        var (state, settlement) = Create();

        Population(settlement, "4000");

        Assert.Equal(4000, state.Plan.Settlement.Population);
        Assert.True(state.History.IsDirty);
        Assert.Equal([("出てくる物", "見本のごみ（目安）", "80")], Results(settlement));
    }

    // 入力を変えるたびに，計画と結果が変わる．欄の順は，食料・水や電力など・医療・出てくる物．
    [Fact]
    public void Inputs_ChangePlanAndResults()
    {
        var (state, settlement) = Create();
        Population(settlement, "4000");

        foreach (var food in Foods(settlement).ToList())
        {
            food.IsSelected = true;
        }

        foreach (var need in settlement.NeedRows.ToList())
        {
            need.IsSelected = true;
        }

        settlement.SelectedHospital = settlement.HospitalChoices.Single(choice => choice.Id == "SampleClinic");
        Assert.True(settlement.CanChooseMedicine);
        settlement.SelectedMedicine = settlement.MedicineChoices.Single(choice => choice.Id == "Sample_Tonic");

        var input = state.Plan.Settlement;
        Assert.Equal(["Sample_Bean", "Sample_Grain", "Sample_Root"], input.FoodProductIds.ToArray());
        Assert.Equal("SampleWaterPost", input.ModuleByNeed["SampleNeedWater"]);
        Assert.Equal("SampleGoodsShop", input.ModuleByNeed["SampleNeedGoods"]);
        Assert.Equal("SampleClinic", input.HospitalId);
        Assert.Equal("Sample_Tonic", input.MedicalProductId);
        Assert.Equal(
            [
                ("食料", "見本の豆", "50"), ("食料", "見本の穀物", "40"), ("食料", "見本の根菜", "60"),
                ("水・電力など", "見本の日用品", "48"), ("水・電力など", "見本の水", "250"), ("水・電力など", "電力", "1200 kW"),
                ("医療", "見本の飲み薬", "24"),
                ("出てくる物", "見本の汚水", "200"), ("出てくる物", "見本のごみ（目安）", "80"),
            ],
            Results(settlement));

        // 住宅の増加率（電力 +20%，給水 +10%）が掛かる
        settlement.SelectedHousing = settlement.HousingChoices.Single(choice => choice.Id == "SampleHouse");

        Assert.Equal("SampleHouse", state.Plan.Settlement.HousingId);
        Assert.Contains(("水・電力など", "見本の水", "275"), Results(settlement));
        Assert.Contains(("水・電力など", "電力", "1440 kW"), Results(settlement));
        Assert.Contains(("出てくる物", "見本の汚水", "220"), Results(settlement));

        // 電力の行だけ，絵が無い
        var rows = settlement.Results.SelectMany(group => group.Rows).ToList();
        Assert.Equal(["電力"], rows.Where(row => !row.HasIcon).Select(row => row.Name).ToArray());

        // 外すと，行が消える
        settlement.NeedRows.Single(row => row.Id == "SampleNeedPower").IsSelected = false;
        Assert.DoesNotContain(Results(settlement), row => row.Name == "電力");
        Assert.False(state.Plan.Settlement.ModuleByNeed.ContainsKey("SampleNeedPower"));

        settlement.SelectedHousing = settlement.HousingChoices.Single(choice => choice.Id is null);
        Assert.Null(state.Plan.Settlement.HousingId);
    }

    // 画面の部品を作り直さないように，入力を変えても行は同じもののまま（キーボードのフォーカスを保つ）．
    [Fact]
    public void Rows_AreKeptWhenThePlanChanges()
    {
        var (_, settlement) = Create();
        var food = Foods(settlement).First();
        var need = settlement.NeedRows[0];
        var group = settlement.FoodGroups[0];
        var housing = settlement.HousingChoices[1];

        food.IsSelected = true;
        need.IsSelected = true;
        Population(settlement, "100");

        Assert.Same(group, settlement.FoodGroups[0]);
        Assert.Same(food, Foods(settlement).First());
        Assert.Same(need, settlement.NeedRows[0]);
        Assert.Same(housing, settlement.HousingChoices[1]);
        Assert.True(food.IsSelected);
    }

    // 元に戻す・やり直しで，画面の入力も戻る．
    [Fact]
    public void Undo_RestoresTheInputs()
    {
        var (state, settlement) = Create();
        Population(settlement, "4000");
        Foods(settlement).First().IsSelected = true;
        settlement.SelectedHousing = settlement.HousingChoices.Single(choice => choice.Id == "SampleHut");

        state.History.Undo();
        Assert.Equal("なし", settlement.SelectedHousing?.Label);

        state.History.Undo();
        Assert.False(Foods(settlement).First().IsSelected);

        state.History.Undo();
        Assert.Equal("0", settlement.PopulationText);
        Assert.Empty(settlement.Results);
        Assert.False(state.History.IsDirty);

        state.History.Redo();
        Assert.Equal("4000", settlement.PopulationText);
        Assert.NotEmpty(settlement.Results);
    }

    // 計画を入れ替える（新規・開く）と，画面もその計画になる．
    [Fact]
    public void HistoryReset_ShowsTheNewPlan()
    {
        var (state, settlement) = Create();
        Population(settlement, "4000");

        state.Reset(PlanBook.Single(PlanEdits.SetSettlement(Plan.Empty,
            SettlementInput.Empty with { Population = 250, HousingId = "SampleHouse" })));

        Assert.Equal("250", settlement.PopulationText);
        Assert.Equal("SampleHouse", settlement.SelectedHousing?.Id);
    }

    // 言語を変えると，名前と文言が変わる．
    [Fact]
    public void Language_ChangesNames()
    {
        var (state, settlement) = Create();
        Population(settlement, "4000");
        Foods(settlement).First().IsSelected = true;
        settlement.NeedRows.Single(row => row.Id == "SampleNeedPower").IsSelected = true;

        state.Loc.Language = UiLanguage.English;

        Assert.Equal(["None", "Sample house", "Sample hut"], Labels(settlement.HousingChoices));
        Assert.Equal("None", settlement.SelectedHousing?.Label);
        Assert.Equal("Sample protein", settlement.FoodGroups[0].Title);
        Assert.Equal("Sample bean", Foods(settlement).First().Name);
        Assert.True(Foods(settlement).First().IsSelected);
        Assert.Equal("Sample goods", settlement.NeedRows[0].Name);
        Assert.Equal(["Food", "Water, power, etc.", "Produced"], settlement.Results.Select(group => group.Title).ToArray());
        Assert.Contains(("Water, power, etc.", "Power", "1200 kW"), Results(settlement));
        Assert.Contains(("Produced", "Sample trash (estimate)", "80"), Results(settlement));
    }

    // ----- 人口の欄 -----

    // 数でない・負・大きすぎる値は，元の値に戻して，計画を変えない．
    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("1e3")]
    [InlineData("")]
    [InlineData("1000000001")]
    [InlineData("99999999999999999999")]
    public void Population_Invalid_Reverts(string typed)
    {
        var (state, settlement) = Create();
        Population(settlement, "300");
        var plan = state.Plan;

        Population(settlement, typed);

        Assert.Equal("300", settlement.PopulationText);
        Assert.Same(plan, state.Plan);
    }

    // 0 と上限はそのまま使える．全角の数字と前後の空白，先頭の 0 は，直して読む．
    [Theory]
    [InlineData("1000000000", 1000000000L)]
    [InlineData("0", 0L)]
    [InlineData(" １２００ ", 1200L)]
    [InlineData("0300", 300L)]
    public void Population_Valid_IsApplied(string typed, long expected)
    {
        var (state, settlement) = Create();
        Population(settlement, "300");

        Population(settlement, typed);

        Assert.Equal(expected, state.Plan.Settlement.Population);
        Assert.Equal(expected.ToString(CultureInfo.InvariantCulture), settlement.PopulationText);
    }

    // 同じ値を確定しても，未保存にならない．取り消し（Esc）は，打ちかけを捨てる．
    [Fact]
    public void Population_SameValueAndRevert_DoNotTouchThePlan()
    {
        var (state, settlement) = Create();

        Population(settlement, "0");
        Assert.False(state.History.IsDirty);

        settlement.PopulationText = "55";
        settlement.RevertPopulationCommand.Execute(null);

        Assert.Equal("0", settlement.PopulationText);
        Assert.False(state.History.IsDirty);
    }

    // 打ちかけの人口は，ほかの入力を変えても消えない（計画の人口が変わったときだけ書き直す）．
    [Fact]
    public void Population_TypedText_SurvivesOtherEdits()
    {
        var (_, settlement) = Create();
        settlement.PopulationText = "12";

        Foods(settlement).First().IsSelected = true;

        Assert.Equal("12", settlement.PopulationText);
    }

    // ----- 人口の上下のボタン -----

    // 10 の倍数にそろえて上下する．1 回押すごとに履歴が 1 つ．
    [Theory]
    [InlineData(true, 1240L)]
    [InlineData(false, 1230L)]
    public void PopulationStep_SnapsToTens_WithOneHistoryEntry(bool up, long expected)
    {
        var (state, settlement) = Create();
        Population(settlement, "1234");
        var before = state.Plan;

        Step(settlement, up);

        Assert.Equal(expected, state.Plan.Settlement.Population);
        Assert.Equal(expected.ToString(CultureInfo.InvariantCulture), settlement.PopulationText);
        state.History.Undo();
        Assert.Same(before, state.Plan);
    }

    // 下限と上限では，計画も履歴も変えない．
    [Theory]
    [InlineData("0", false)]
    [InlineData("1000000000", true)]
    public void PopulationStep_AtTheLimit_KeepsPlan(string population, bool up)
    {
        var (state, settlement) = Create();
        Population(settlement, population);
        var plan = state.Plan;
        var canUndo = state.History.CanUndo;

        Step(settlement, up);

        Assert.Same(plan, state.Plan);
        Assert.Equal(canUndo, state.History.CanUndo);
        Assert.Equal(population, settlement.PopulationText);
    }

    // もとにするのは，打ちかけが読めればその値，読めなければ計画の値．
    [Theory]
    [InlineData("95", false, 90L)]
    [InlineData("９５", true, 100L)]
    [InlineData("abc", true, 310L)]
    [InlineData("-1", false, 290L)]
    [InlineData("301", false, 300L)]
    public void PopulationStep_UsesTheTypedValue(string typed, bool up, long expected)
    {
        var (state, settlement) = Create();
        Population(settlement, "300");
        settlement.PopulationText = typed;

        Step(settlement, up);

        Assert.Equal(expected, state.Plan.Settlement.Population);
        Assert.Equal(expected.ToString(CultureInfo.InvariantCulture), settlement.PopulationText);
    }

    // 空の計画では，今の人口から上下して，その値が計画に入る．
    [Theory]
    [InlineData(true, 1240L)]
    [InlineData(false, 1230L)]
    public void PopulationStep_FromTheCurrentPopulation(bool up, long expected)
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, 1234);

        Step(settlement, up);

        Assert.Equal(SettlementInput.Empty with { Population = expected }, state.Plan.Settlement);
        state.History.Undo();
        Assert.True(state.Plan.Settlement.IsEmpty);
        Assert.False(state.History.CanUndo);
        Assert.Equal("1234", settlement.PopulationText);
    }

    // 今の人口が上限のときに上を押しても，計画に入れない．下を押して 0 になると入力が空に戻るので，また今の人口が出る．
    [Theory]
    [InlineData(1_000_000_000L, true)]
    [InlineData(5L, false)]
    public void PopulationStep_NoChangeFromTheCurrentPopulation_LeavesThePlan(long current, bool up)
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, current);
        var plan = state.Plan;

        Step(settlement, up);

        Assert.Same(plan, state.Plan);
        Assert.False(state.History.CanUndo);
        Assert.Equal(current.ToString(CultureInfo.InvariantCulture), settlement.PopulationText);
    }

    // 下のボタンは，入力が空に戻って既定の人口がまた出る所では，何もしない（押し続けると，輪になって履歴が増え続ける）．
    [Theory]
    [InlineData(10L)]
    [InlineData(5L)]
    public void PopulationDown_ThatWouldBringBackTheDefault_DoesNothing(long population)
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, 1234);
        state.Apply(PlanEdits.SetSettlement(state.Plan, SettlementInput.Empty with { Population = population }));
        var book = state.Book;

        Step(settlement, up: false);

        Assert.Same(book, state.Book);
        Assert.Equal(population.ToString(CultureInfo.InvariantCulture), settlement.PopulationText);

        // 履歴も増えていない（1 回戻すと，空になる）
        state.History.Undo();
        Assert.True(state.Plan.Settlement.IsEmpty);
        Assert.False(state.History.CanUndo);
    }

    // 今の人口の無いデータでは，下のボタンで 0 まで下がる．
    [Fact]
    public void PopulationDown_WithoutCurrentPopulation_ReachesZero()
    {
        var (state, settlement) = Create();
        Population(settlement, "10");

        Step(settlement, up: false);

        Assert.Equal(0, state.Plan.Settlement.Population);
        Assert.Equal("0", settlement.PopulationText);
    }

    // 住宅なども入れてあれば，入力は空にならないので，下のボタンで 0 まで下がる．
    [Fact]
    public void PopulationDown_WithOtherInputs_ReachesZero()
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, 1234);
        state.Apply(PlanEdits.SetSettlement(state.Plan,
            SettlementInput.Empty with { Population = 10, HousingId = "SampleHouse" }));

        Step(settlement, up: false);

        Assert.Equal(SettlementInput.Empty with { HousingId = "SampleHouse" }, state.Plan.Settlement);
        Assert.Equal("0", settlement.PopulationText);
    }

    // ----- 集落の情報なし -----

    // データを選んでいなければ，入力も結果も出さない．計画の中身は残る．
    [Fact]
    public void NoDataset_HasNoData()
    {
        var (state, settlement) = Create();
        Population(settlement, "4000");
        Foods(settlement).First().IsSelected = true;
        var plan = state.Plan;

        state.SetDataset(null);

        AssertNoData(settlement);
        Assert.Same(plan, state.Plan);
    }

    // 集落の情報の無いデータでも同じ．データを選び直すと，入力が戻る．
    [Fact]
    public void DatasetWithoutSettlement_HasNoData()
    {
        using var temp = new TempFolder();
        var (state, settlement) = Create();
        Population(settlement, "4000");
        var plan = state.Plan;

        state.SetDataset(LoadChanged(temp, root => root.Remove("settlement")));

        AssertNoData(settlement);
        Assert.Same(plan, state.Plan);

        state.SetDataset(SampleData.Load());

        Assert.True(settlement.HasData);
        Assert.Equal("4000", settlement.PopulationText);
        Assert.NotEmpty(settlement.Results);
    }

    // ----- データに無い ID -----

    // 人口 0（結果が空）でも，データに無い ID は「不明: ID」として入力の欄に出て，外せる．ほかの編集では消えない．
    [Fact]
    public void UnknownIds_AreShownAndRemovable()
    {
        var (state, settlement) = Create(UnknownInput());

        Assert.Equal("不明: Gone_House", settlement.SelectedHousing?.Label);
        var food = Foods(settlement).Single(row => row.Id == "Gone_Food");
        Assert.Equal("不明: Gone_Food", food.Name);
        Assert.True(food.IsSelected);
        var water = settlement.NeedRows.Single(row => row.Id == "SampleNeedWater");
        Assert.True(water.IsSelected);
        Assert.True(water.ShowsChoice);
        Assert.Equal("不明: Gone_Post", water.SelectedModule?.Label);
        var gone = settlement.NeedRows.Single(row => row.Id == "Gone_Need");
        Assert.Equal("不明: Gone_Module", gone.Name);
        Assert.True(gone.IsSelected);
        Assert.False(gone.ShowsChoice);
        Assert.Equal("不明: Gone_Hospital", settlement.SelectedHospital?.Label);
        Assert.Equal("不明: Gone_Medicine", settlement.SelectedMedicine?.Label);
        Assert.True(settlement.CanChooseMedicine);
        Assert.False(state.History.IsDirty);

        // ほかの入力を変えても，データに無い ID は消えない
        Population(settlement, "4000");
        Foods(settlement).First().IsSelected = true;
        Assert.Equal("Gone_House", state.Plan.Settlement.HousingId);
        Assert.Contains("Gone_Food", state.Plan.Settlement.FoodProductIds);
        Assert.Equal("Gone_Post", state.Plan.Settlement.ModuleByNeed["SampleNeedWater"]);
        Assert.Equal("Gone_Module", state.Plan.Settlement.ModuleByNeed["Gone_Need"]);
        Assert.Equal("Gone_Hospital", state.Plan.Settlement.HospitalId);
        Assert.Equal("Gone_Medicine", state.Plan.Settlement.MedicalProductId);

        // 外す
        settlement.SelectedHousing = settlement.HousingChoices[0];
        food.IsSelected = false;
        water.IsSelected = false;
        gone.IsSelected = false;
        settlement.SelectedMedicine = settlement.MedicineChoices[0];
        Assert.Null(state.Plan.Settlement.MedicalProductId);
        Assert.Equal("Gone_Hospital", state.Plan.Settlement.HospitalId);
        settlement.SelectedHospital = settlement.HospitalChoices[0];

        Assert.Equal(SettlementInput.Empty with
        {
            Population = 4000,
            FoodProductIds = SettlementInput.Empty.FoodProductIds.Add("Sample_Bean"),
        }, state.Plan.Settlement);
        Assert.DoesNotContain(Foods(settlement), row => row.Id == "Gone_Food");
        Assert.DoesNotContain(settlement.NeedRows, row => row.Id == "Gone_Need");
        Assert.DoesNotContain(settlement.HousingChoices, choice => choice.Id == "Gone_House");
        Assert.False(water.IsSelected);
        Assert.False(water.ShowsChoice);
    }

    // ----- Unity -----

    // 住宅の増加率，満たしている需要ごとの行，食料の種類の行，合計（小数 2 桁まで）．人口には比例しない．
    [Fact]
    public void Unity_ShowsRowsAndTotal()
    {
        var (state, settlement) = Create(Supplied() with { Population = 0 });

        Assert.True(settlement.HasUnity);
        Assert.Equal("+15%", settlement.UnityBonus);
        Assert.Equal(
            [("見本の食事", "1.15"), ("見本の医療", "0.58"), ("見本の電力", "0.58"), ("見本の給水", "1.73"), ("食料の種類", "0.75")],
            Unity(settlement));
        Assert.Equal("4.78", settlement.UnityTotal);

        state.Loc.Language = UiLanguage.English;
        Assert.Equal("Sample food", Unity(settlement)[0].Name);
        Assert.Equal("Food variety", Unity(settlement)[^1].Name);

        state.Reset(PlanBook.Single(Plan.Empty));
        Assert.False(settlement.HasUnity);
        Assert.Empty(settlement.UnityRows);
    }

    // ----- ライン -----

    // 消費は目標（電力も），出てくる物は供給になる．入力を変えると，ラインも変わる．
    [Fact]
    public void Chain_TargetsAreTheConsumption_SuppliesAreTheProduction()
    {
        var (_, settlement) = Create(Supplied() with { HousingId = null, HospitalId = null, MedicalProductId = null });
        var chain = settlement.Chain;

        var made = chain.Steps.SelectMany(step => step.Assignments).Select(row => (row.ProductId, row.Amount)).ToList();
        Assert.Contains(("Sample_Bean", "50"), made);
        Assert.Contains(("Sample_Grain", "80"), made);
        Assert.Contains(("@electricity", "1200 kW"), made);
        // 集落の消費は自分で足した目標ではないので，作るレシピが無くても赤い行にしない（「外から要る物」に出る）
        Assert.Empty(chain.Issues);
        Assert.Contains(chain.External, row => row.ProductId == "Sample_Water");
        var surplus = chain.Surplus.Select(row => (row.Name, row.Amount)).ToList();
        Assert.Contains(("見本の汚水", "200"), surplus);
        Assert.Contains(("見本のごみ", "80"), surplus);

        Population(settlement, "8000");

        Assert.Contains(("Sample_Grain", "160"),
            chain.Steps.SelectMany(step => step.Assignments).Select(row => (row.ProductId, row.Amount)));
    }

    // 選択は，ラインのページと同じ（計画の Chain.Choices）．目標は足さない．
    [Fact]
    public void Chain_SharesTheChoicesWithTheLinePage()
    {
        var (state, settlement) = Create(Supplied());
        var line = new ChainViewModel(state);

        settlement.Chain.Steps.SelectMany(step => step.Inputs).First(row => row.ProductId == "Sample_Torque")
            .MakeCommand.Execute(null);

        Assert.True(state.Plan.Chain.Choices.ContainsKey("Sample_Torque"));
        Assert.Empty(state.Plan.Chain.Targets);
        Assert.Empty(line.Targets);
        Assert.Empty(line.Results.Steps);
    }

    // 集落の入力が空なら，集落向けの案内文を出す．
    [Fact]
    public void Chain_Empty_ShowsSettlementHint()
    {
        var (state, settlement) = Create();

        Assert.True(settlement.Chain.IsEmpty);
        Assert.Equal("人口と供給する物を入れると，ここにラインが出ます．", settlement.Chain.EmptyText);
        Assert.Empty(settlement.Chain.Steps);
        Assert.False(settlement.Chain.MakeAllCommand.CanExecute(null));

        state.Loc.Language = UiLanguage.English;

        Assert.Equal("Enter the population and what you supply to see the production lines here.", settlement.Chain.EmptyText);
    }

    // 使えない選択の気づきは，集落のページでも出す．
    [Fact]
    public void Chain_ShowsUnknownChoice()
    {
        var (state, settlement) = Create(Supplied());

        state.Apply(PlanEdits.SetChain(state.Plan, state.Plan.Chain with
        {
            Choices = state.Plan.Chain.Choices.Add("Sample_Grain", new ProcessKey("Gone_Farm", "Gone_Recipe")),
        }));

        var issue = Assert.Single(settlement.Chain.Issues);
        Assert.True(issue.CanRemove);
    }

    // 集落の入力に関係の無い編集（箱を足す・動かす，ラインの選択）では，欄を作り直さない．
    [Fact]
    public void OtherEdits_DoNotRebuildThePage()
    {
        var (state, settlement) = Create(Supplied());
        var results = settlement.Results;
        var unity = settlement.UnityRows;
        var raised = new List<string?>();
        settlement.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        var (plan, box) = Plans.Machine(state.Plan, "SampleCaster", "SampleCastPlate");
        state.Apply(plan);
        state.Apply(PlanEdits.MoveNodes(state.Plan, new Dictionary<string, (double X, double Y)> { [box] = (50, 60) }));

        Assert.Empty(raised);
        Assert.True(results == settlement.Results);
        Assert.True(unity == settlement.UnityRows);

        state.History.Undo();
        state.History.Undo();
        Population(settlement, "8000");
        Assert.False(results == settlement.Results);
    }

    // ----- 農場と肥料の切り替え -----

    // 選ぶ欄は「そのまま」が初め．両方「そのまま」なら押せない．
    [Fact]
    public void Farm_Choices()
    {
        var (state, settlement) = Create(Supplied());

        Assert.True(settlement.HasFarms);
        Assert.Equal(["そのまま", "見本の畑", "見本の温室（未解放）"], Labels(settlement.FarmChoices));
        Assert.Equal(["そのまま", "肥料なし", "見本の堆肥", "見本の鉱物肥料"], Labels(settlement.FertilizerChoices));
        Assert.Equal("そのまま", settlement.SelectedFarm?.Label);
        Assert.Equal("そのまま", settlement.SelectedFertilizer?.Label);
        Assert.False(settlement.ReplaceFarmCommand.CanExecute(null));

        settlement.SelectedFertilizer = settlement.FertilizerChoices[1];
        Assert.True(settlement.ReplaceFarmCommand.CanExecute(null));
        Assert.False(state.History.IsDirty);

        settlement.SelectedFertilizer = settlement.FertilizerChoices[0];
        Assert.False(settlement.ReplaceFarmCommand.CanExecute(null));

        state.Loc.Language = UiLanguage.English;
        Assert.Equal("Keep", settlement.FarmChoices[0].Label);
        Assert.Equal("No fertilizer", settlement.FertilizerChoices[1].Label);
    }

    // 「替える」は，結果に出ている作物の工程（既定で選ばれている物も）を入れ替える．1 回で元に戻る．ほかの選択はそのまま．
    [Fact]
    public void Farm_Replace_SwapsTheCropProcesses()
    {
        var (state, settlement) = Create(Supplied());
        state.Apply(PlanEdits.SetChain(state.Plan, state.Plan.Chain with
        {
            Choices = state.Plan.Chain.Choices.Add("Sample_Torque", new ProcessKey("SampleTurbine", "SampleSpin")),
        }));
        var before = state.Plan;

        settlement.SelectedFarm = settlement.FarmChoices[2];
        settlement.ReplaceFarmCommand.Execute(null);

        var choices = state.Plan.Chain.Choices;
        Assert.Equal(new ProcessKey("SampleGreenhouse", "crop:SampleCropGrain+fert:Sample_Mineral"), choices["Sample_Grain"]);
        Assert.Equal(new ProcessKey("SampleGreenhouse", "crop:SampleCropBean+fert:Sample_Mineral"), choices["Sample_Bean"]);
        Assert.Equal("SampleTurbine", choices["Sample_Torque"].BuildingId);
        Assert.Equal(3, choices.Count);
        Assert.Contains(settlement.Chain.Steps.SelectMany(step => step.Assignments),
            row => row.Choice.Selected.Label.StartsWith("見本の温室・", StringComparison.Ordinal));

        state.History.Undo();
        Assert.Equal(before.Chain, state.Plan.Chain);

        settlement.SelectedFarm = settlement.FarmChoices[0];
        settlement.SelectedFertilizer = settlement.FertilizerChoices[1];
        settlement.ReplaceFarmCommand.Execute(null);

        Assert.Equal(new ProcessKey("SampleField", "crop:SampleCropGrain"), state.Plan.Chain.Choices["Sample_Grain"]);
        Assert.Equal(new ProcessKey("SampleField", "crop:SampleCropBean"), state.Plan.Chain.Choices["Sample_Bean"]);
    }

    // 同じ農場を選んで替えても，何も替わらなければ計画は変えない（既定の工程を選択に固定しない）．使えない選択も残す．
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Farm_Replace_NothingChanges_LeavesThePlan(bool hasUnusableChoice)
    {
        var (state, settlement) = Create(Supplied());
        if (hasUnusableChoice)
        {
            state.Reset(PlanBook.Single(PlanEdits.SetChain(state.Plan, ChainInput.Empty with
            {
                Choices = ChainInput.Empty.Choices.Add("Sample_Grain", new ProcessKey("Gone_Farm", "Gone_Recipe")),
            })));
        }

        var before = state.Plan;

        settlement.SelectedFarm = settlement.FarmChoices[1];
        settlement.ReplaceFarmCommand.Execute(null);

        Assert.Same(before, state.Plan);
        Assert.False(state.History.IsDirty);
        Assert.Equal("", settlement.ReplaceNotice);
        Assert.False(settlement.HasReplaceNotice);
    }

    // 一部だけ替わるとき，替わらなかった作物は選択に入れない．替えられなかった作物の数を知らせ，
    // 選び直すか，もう一度替えるか，計画の選択が変わると消える．
    [Fact]
    public void Farm_Replace_PartOnly_DoesNotPinTheRest_AndTells()
    {
        var (state, settlement) = Create(Supplied() with
        {
            FoodProductIds = SettlementInput.Empty.FoodProductIds.Add("Sample_Grain").Add("Sample_Root"),
        });
        state.UnlockedOnly = false;
        var before = state.Plan;

        // 根菜は温室でしか育たない．畑にすると，根菜は替えられず，穀物はもう畑なので，何も替わらない
        settlement.SelectedFarm = settlement.FarmChoices[1];
        settlement.ReplaceFarmCommand.Execute(null);

        Assert.Same(before, state.Plan);
        Assert.True(settlement.HasReplaceNotice);

        // 肥料なしも選ぶと，穀物だけが替わる
        settlement.SelectedFertilizer = settlement.FertilizerChoices[1];
        Assert.False(settlement.HasReplaceNotice);
        settlement.ReplaceFarmCommand.Execute(null);

        var choices = state.Plan.Chain.Choices;
        Assert.Equal("SampleField", choices["Sample_Grain"].BuildingId);
        Assert.False(choices.ContainsKey("Sample_Root"));
        Assert.True(settlement.HasReplaceNotice);
        Assert.Equal("1 つの作物は，選んだ農場・肥料では育てられないので，そのままです．", settlement.ReplaceNotice);

        state.Loc.Language = UiLanguage.English;
        Assert.Equal("1 crop(s) cannot be grown with the chosen farm and fertilizer, so they were left as they are.",
            settlement.ReplaceNotice);
        state.Loc.Language = UiLanguage.Japanese;

        settlement.SelectedFarm = settlement.FarmChoices[2];
        Assert.False(settlement.HasReplaceNotice);

        // もう一度畑にすると，同じ知らせが出て，元に戻すと消える
        state.History.Undo();
        settlement.SelectedFarm = settlement.FarmChoices[1];
        settlement.ReplaceFarmCommand.Execute(null);
        Assert.True(settlement.HasReplaceNotice);
        state.History.Undo();
        Assert.False(settlement.HasReplaceNotice);

        // 集落の入力が変わっても（ラインの選択は同じまま），知らせは消える
        settlement.SelectedFarm = settlement.FarmChoices[1];
        settlement.ReplaceFarmCommand.Execute(null);
        Assert.True(settlement.HasReplaceNotice);
        state.Apply(PlanEdits.SetSettlement(state.Plan, state.Plan.Settlement with { Population = 1 }));
        Assert.False(settlement.HasReplaceNotice);
    }

    // 農場の情報の無いデータでは，切り替えの欄を出さない．
    [Fact]
    public void Farm_NoFarmingData_HidesTheSwitch()
    {
        using var temp = new TempFolder();
        var (state, settlement) = Create(Supplied());

        state.SetDataset(LoadChanged(temp, root => root.Remove("farming")));

        Assert.False(settlement.HasFarms);
        Assert.Empty(settlement.FarmChoices);
        Assert.False(settlement.ReplaceFarmCommand.CanExecute(null));
    }

    // 集落のページの「計画に入れる」でも，「計画」のページへ移る．
    [Fact]
    public void MainViewModel_AppendFromSettlement_ShowsThePlanPage()
    {
        using var temp = new TempFolder();
        var viewModel = Launch(temp);
        SampleData.CopyTo(new AppPaths(temp.Path).DatasetsRoot, "A-factory");
        viewModel.ReloadDatasetsCommand.Execute(null);
        viewModel.IsSettlementPage = true;
        viewModel.State.Apply(PlanEdits.SetSettlement(viewModel.State.Plan, Supplied()));

        viewModel.Settlement.Chain.AppendCommand.Execute(null);

        Assert.Equal(MainPage.Plan, viewModel.Page);
        Assert.NotEmpty(viewModel.State.Plan.Nodes);
    }

    // ----- タブの切り替え -----

    // 人口の打ちかけは持ち越さない（2 つのタブの人口が同じでも）．あとから確定しても，どちらのタブも変わらない．
    [Theory]
    [InlineData(4000)]
    [InlineData(250)]
    public void Tab_Change_DiscardsTheTypedPopulation(int secondPopulation)
    {
        var (state, settlement, second) = TwoTabs(Supplied() with { Population = secondPopulation });
        settlement.PopulationText = "123";

        state.SelectTab(second);

        var shown = secondPopulation.ToString(CultureInfo.InvariantCulture);
        Assert.Equal(shown, settlement.PopulationText);
        var book = state.Book;
        settlement.CommitPopulationCommand.Execute(null);
        Assert.Same(book, state.Book);
    }

    // 「農場・肥料を替える」の選択と，「替えられなかった」の知らせは，前のタブから持ち越さない（入力が同じタブでも）．
    [Fact]
    public void Tab_Change_ClearsTheFarmSwitchAndTheNotice()
    {
        var input = Supplied() with
        {
            FoodProductIds = SettlementInput.Empty.FoodProductIds.Add("Sample_Grain").Add("Sample_Root"),
        };
        var (state, settlement, second) = TwoTabs(input, input);
        state.UnlockedOnly = false;
        var book = state.Book;

        // 畑と，いまと同じ肥料を選ぶ．根菜は替えられず，穀物はそのままなので，計画は変わらない
        settlement.SelectedFarm = settlement.FarmChoices[1];
        settlement.SelectedFertilizer = settlement.FertilizerChoices[3];
        settlement.ReplaceFarmCommand.Execute(null);
        Assert.Same(book, state.Book);
        Assert.True(settlement.HasReplaceNotice);

        state.SelectTab(second);

        Assert.Equal("そのまま", settlement.SelectedFarm?.Label);
        Assert.Equal("そのまま", settlement.SelectedFertilizer?.Label);
        Assert.False(settlement.ReplaceFarmCommand.CanExecute(null));
        Assert.False(settlement.HasReplaceNotice);
    }

    // 行は作り直し，前の行のチェックと施設の選択があとから呼ばれても，どちらのタブも変わらない
    // （切り替えても，選んでいるタブを消しても）．
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tab_Change_StaleRowsDoNothing(bool remove)
    {
        using var temp = new TempFolder();
        var (state, settlement, second) = TwoTabs(Supplied());
        state.SetDataset(LoadChanged(temp, AddLockedWaterPost));
        state.SelectTab(second);
        var food = Foods(settlement).First();
        var need = settlement.NeedRows.Single(row => row.Id == "SampleNeedWater");
        var lockedPost = need.Choices[0];

        if (remove)
        {
            state.RemoveTab(second);
        }
        else
        {
            state.SelectTab(PlanBook.FirstTabId);
        }

        Assert.NotSame(food, Foods(settlement).First());
        Assert.NotSame(need, settlement.NeedRows.Single(row => row.Id == "SampleNeedWater"));
        var book = state.Book;

        food.IsSelected = !food.IsSelected;
        Assert.Same(book, state.Book);
        need.SelectedModule = lockedPost;
        Assert.Same(book, state.Book);
        need.IsSelected = false;
        Assert.Same(book, state.Book);
    }

    // ----- 選ぶ欄のある行 -----

    // 施設が 2 つ以上ある需要は，選ぶ欄を出す．チェックを入れたときは，解放済みのものを先に使う．
    [Fact]
    public void Need_WithTwoModules_ShowsChoice()
    {
        using var temp = new TempFolder();
        var (state, settlement) = Create();
        state.SetDataset(LoadChanged(temp, AddLockedWaterPost));

        var water = settlement.NeedRows.Single(row => row.Id == "SampleNeedWater");
        Assert.True(water.ShowsChoice);
        Assert.False(water.IsLocked);
        Assert.Equal(["見本の古い給水所（未解放）", "見本の給水所"], Labels(water.Choices));
        Assert.Equal("SampleWaterPost", water.SelectedModule?.Id);

        water.IsSelected = true;
        Assert.Equal("SampleWaterPost", state.Plan.Settlement.ModuleByNeed["SampleNeedWater"]);

        water.SelectedModule = water.Choices[0];
        Assert.Equal("SampleAWaterPost", state.Plan.Settlement.ModuleByNeed["SampleNeedWater"]);

        state.History.Undo();
        Assert.Equal("SampleWaterPost", water.SelectedModule?.Id);
    }

    // 病院を替えると，その病院で使えない医療品は外れる．使える医療品が 1 つだけなら，それになる．
    [Fact]
    public void Hospital_Change_AdjustsTheMedicine()
    {
        using var temp = new TempFolder();
        var (state, settlement) = Create();
        state.SetDataset(LoadChanged(temp, AddSecondHospital));
        SettlementChoice Hospital(string? id) => settlement.HospitalChoices.Single(choice => choice.Id == id);

        settlement.SelectedHospital = Hospital("SampleClinic");
        Assert.Null(state.Plan.Settlement.MedicalProductId);

        settlement.SelectedMedicine = settlement.MedicineChoices.Single(choice => choice.Id == "Sample_Salve");
        settlement.SelectedHospital = Hospital("SampleWard");
        Assert.Equal("Sample_Tonic", state.Plan.Settlement.MedicalProductId);
        Assert.Equal(["なし", "見本の飲み薬"], Labels(settlement.MedicineChoices));

        // 両方で使える医療品は，そのまま
        settlement.SelectedHospital = Hospital("SampleClinic");
        Assert.Equal("Sample_Tonic", state.Plan.Settlement.MedicalProductId);

        settlement.SelectedHospital = Hospital(null);
        Assert.Null(state.Plan.Settlement.HospitalId);
        Assert.Null(state.Plan.Settlement.MedicalProductId);
        Assert.False(settlement.CanChooseMedicine);
    }

    // ----- 今の人口（書き出したときの人口）を既定にする -----

    // 空の計画では，今の人口が欄と結果に出る．出しただけでは，計画も履歴も変わらない．
    [Fact]
    public void CurrentPopulation_IsShownAndUsed_WithoutChangingThePlan()
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, 1234);

        Assert.Equal("1234", settlement.PopulationText);
        Assert.Equal([("出てくる物", "見本のごみ（目安）", "24.7")], Results(settlement));

        // ラインも，使う入力で組む
        Assert.Contains(("見本のごみ", "24.7"), settlement.Chain.Surplus.Select(row => (row.Name, row.Amount)));
        Assert.True(state.Plan.Settlement.IsEmpty);
        Assert.False(state.History.CanUndo);
        Assert.False(state.History.IsDirty);
    }

    // 使う入力のまま，人口のほかを変えると，既定の人口も一緒に計画に入る．元に戻すと，計画は空で，表示は今の人口のまま．
    [Theory]
    [InlineData("housing")]
    [InlineData("food")]
    [InlineData("need")]
    [InlineData("hospital")]
    public void CurrentPopulation_IsPinnedWithTheFirstChange(string change)
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, 1234);

        var expected = SettlementInput.Empty with { Population = 1234 };
        switch (change)
        {
            case "housing":
                settlement.SelectedHousing = settlement.HousingChoices.Single(choice => choice.Id == "SampleHouse");
                expected = expected with { HousingId = "SampleHouse" };
                break;
            case "food":
                Foods(settlement).Single(row => row.Id == "Sample_Bean").IsSelected = true;
                expected = expected with { FoodProductIds = expected.FoodProductIds.Add("Sample_Bean") };
                break;
            case "need":
                settlement.NeedRows.Single(row => row.Id == "SampleNeedWater").IsSelected = true;
                expected = expected with { ModuleByNeed = expected.ModuleByNeed.Add("SampleNeedWater", "SampleWaterPost") };
                break;
            default:
                settlement.SelectedHospital = settlement.HospitalChoices.Single(choice => choice.Id == "SampleClinic");
                expected = expected with { HospitalId = "SampleClinic" };
                break;
        }

        Assert.Equal(expected, state.Plan.Settlement);
        Assert.Equal("1234", settlement.PopulationText);

        state.History.Undo();

        Assert.True(state.Plan.Settlement.IsEmpty);
        Assert.False(state.History.CanUndo);
        Assert.Equal("1234", settlement.PopulationText);
        Assert.Equal([("出てくる物", "見本のごみ（目安）", "24.7")], Results(settlement));
    }

    // 人口を打ち替えると，その値が計画に入る．元に戻すと，また今の人口が出る．
    [Fact]
    public void CurrentPopulation_Typed_IsApplied_AndUndoShowsTheCurrentAgain()
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, 1234);

        Population(settlement, "500");

        Assert.Equal(SettlementInput.Empty with { Population = 500 }, state.Plan.Settlement);
        Assert.Equal("500", settlement.PopulationText);

        state.History.Undo();

        Assert.True(state.Plan.Settlement.IsEmpty);
        Assert.Equal("1234", settlement.PopulationText);
    }

    // 既定のままの値を確定しても（欄を出入りしただけでも起きる），取り消しても，0 にしても，計画は変えない．
    [Theory]
    [InlineData("1234")]
    [InlineData(" １２３４ ")]
    [InlineData("0")]
    [InlineData("abc")]
    public void CurrentPopulation_NoRealChange_LeavesThePlan(string typed)
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, 1234);
        var plan = state.Plan;

        Population(settlement, typed);

        Assert.Same(plan, state.Plan);
        Assert.False(state.History.CanUndo);
        Assert.Equal("1234", settlement.PopulationText);

        settlement.PopulationText = "55";
        settlement.RevertPopulationCommand.Execute(null);

        Assert.Equal("1234", settlement.PopulationText);
        Assert.Same(plan, state.Plan);
    }

    // 空でない計画は，人口 0 でも，計画の値を出す．入力が空に戻ると，また今の人口が出る．
    [Fact]
    public void CurrentPopulation_NonEmptyPlan_KeepsItsOwnValue()
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, 1234);
        state.Apply(PlanEdits.SetSettlement(state.Plan, SettlementInput.Empty with { HousingId = "SampleHouse" }));

        Assert.Equal("0", settlement.PopulationText);
        Assert.Empty(settlement.Results);

        settlement.SelectedHousing = settlement.HousingChoices[0];

        Assert.True(state.Plan.Settlement.IsEmpty);
        Assert.Equal("1234", settlement.PopulationText);
    }

    // 今の人口が無いか 0 のデータでは，いままでと同じ（人口 0 で，結果は無い）．
    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public void CurrentPopulation_Missing_ShowsZero(long? current)
    {
        using var temp = new TempFolder();
        var (_, settlement) = CreateWithCurrent(temp, current);

        Assert.Equal("0", settlement.PopulationText);
        Assert.Empty(settlement.Results);
        Assert.True(settlement.Chain.IsEmpty);
    }

    // タブを切り替えると，そのタブの使う入力の人口になる（打ちかけは持ち越さない）．
    [Theory]
    [InlineData(80L, "80")]
    [InlineData(null, "1234")]
    public void CurrentPopulation_TabChange_ShowsThatTabsValue(long? secondPopulation, string shown)
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, 1234);
        var second = state.AddTab("食料");
        if (secondPopulation is { } population)
        {
            state.Apply(PlanEdits.SetSettlement(state.Plan, SettlementInput.Empty with { Population = population }));
        }

        state.SelectTab(PlanBook.FirstTabId);
        Assert.Equal("1234", settlement.PopulationText);
        settlement.PopulationText = "12";

        state.SelectTab(second);
        Assert.Equal(shown, settlement.PopulationText);

        settlement.PopulationText = "34";
        state.SelectTab(PlanBook.FirstTabId);
        Assert.Equal("1234", settlement.PopulationText);
        Assert.True(state.Plan.Settlement.IsEmpty);
    }

    // データを入れ替えると，欄と結果は，そのデータの今の人口になる．
    [Fact]
    public void CurrentPopulation_DatasetChange_ShowsTheNewValue()
    {
        using var temp = new TempFolder();
        var (state, settlement) = CreateWithCurrent(temp, 1234);

        state.SetDataset(LoadChanged(temp, root => root["settlement"]!["currentPopulation"] = 5000));
        Assert.Equal("5000", settlement.PopulationText);
        Assert.Equal([("出てくる物", "見本のごみ（目安）", "100")], Results(settlement));

        state.SetDataset(SampleData.Load());
        Assert.Equal("0", settlement.PopulationText);
        Assert.Empty(settlement.Results);
        Assert.True(state.Plan.Settlement.IsEmpty);
    }

    // ----- 中央のページ（MainViewModel） -----

    // 切り替えは計画に残さない．案内は「計画」のページのときだけで，集落の入力がある計画は空としない．
    [Fact]
    public void MainViewModel_PageAndGuide()
    {
        using var temp = new TempFolder();
        var viewModel = Launch(temp);
        var raised = new List<string?>();
        viewModel.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        Assert.Equal(MainPage.Plan, viewModel.Page);
        Assert.True(viewModel.IsPlanPage);
        Assert.True(viewModel.ShowsGuide);

        viewModel.IsSettlementPage = true;

        Assert.Equal(MainPage.Settlement, viewModel.Page);
        Assert.False(viewModel.IsPlanPage);
        Assert.False(viewModel.ShowsGuide);
        Assert.Contains(nameof(MainViewModel.IsSettlementPage), raised);
        Assert.Contains(nameof(MainViewModel.IsPlanPage), raised);
        Assert.Contains(nameof(MainViewModel.ShowsGuide), raised);
        Assert.False(viewModel.State.History.IsDirty);

        viewModel.IsPlanPage = true;
        Assert.True(viewModel.ShowsGuide);

        viewModel.State.Apply(PlanEdits.SetSettlement(viewModel.State.Plan,
            SettlementInput.Empty with { Population = 10 }));

        Assert.False(viewModel.ShowsGuide);
    }

    // 何も選んでいないときの読み直しで，集落の入力だけの計画を，黙って別のゲームのデータで計算しない．
    [Fact]
    public void MainViewModel_Reload_SettlementOnlyPlan_StaysUnselected()
    {
        using var temp = new TempFolder();
        var viewModel = Launch(temp);
        var path = temp.File("a.fplan");
        var plan = PlanEdits.SetSettlement(Plan.Empty, SettlementInput.Empty with { Population = 10 });
        PlanFile.Save(path, new PlanDocument(plan, "どこかの工場", PlanView.Default));
        Assert.True(viewModel.OpenFile(path));
        SampleData.CopyTo(new AppPaths(temp.Path).DatasetsRoot, "A-factory");

        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Null(viewModel.SelectedDataset);
        Assert.False(viewModel.State.HasDataset);
        Assert.Single(viewModel.Datasets);
    }

    // ----- 補助 -----

    // 見本のデータを選び，日本語で，集落のページの裏側を作る．
    private static (PlannerState State, SettlementViewModel Settlement) Create(SettlementInput? input = null)
    {
        var state = new PlannerState(new Loc());
        state.SetDataset(SampleData.Load());
        if (input is not null)
        {
            state.Reset(PlanBook.Single(PlanEdits.SetSettlement(Plan.Empty, input)));
        }

        return (state, new SettlementViewModel(state));
    }

    // 今の人口を入れた見本のデータ（null なら入れない）で，空の計画の，集落のページの裏側を作る．
    private static (PlannerState State, SettlementViewModel Settlement) CreateWithCurrent(TempFolder temp, long? current)
    {
        var state = new PlannerState(new Loc());
        state.SetDataset(LoadChanged(temp, root => root["settlement"]!["currentPopulation"] = current));
        return (state, new SettlementViewModel(state));
    }

    // 1 つ目のタブに Supplied()（first を渡せば，それ）を，2 つ目に second の入力を置き，1 つ目を選んだ状態で作る．
    private static (PlannerState State, SettlementViewModel Settlement, string Second) TwoTabs(SettlementInput second,
        SettlementInput? first = null)
    {
        var state = new PlannerState(new Loc());
        state.SetDataset(SampleData.Load());
        state.Apply(PlanEdits.SetSettlement(state.Plan, first ?? Supplied()));
        var tabId = state.AddTab("食料");
        state.Apply(PlanEdits.SetSettlement(state.Plan, second));
        state.SelectTab(PlanBook.FirstTabId);
        return (state, new SettlementViewModel(state), tabId);
    }

    private static MainViewModel Launch(TempFolder temp)
    {
        var paths = new AppPaths(temp.Path);
        var log = new AppLog(paths);
        var settings = new SettingsStore(paths, log);
        settings.Save(new AppSettings("ja", null, [], null));
        var viewModel = new MainViewModel(new PlannerState(new Loc()), new DatasetLibrary(paths, log), settings,
            new IconCache(), log, new FakeDialogs());
        viewModel.Start(null);
        return viewModel;
    }

    private static SettlementInput UnknownInput() => SettlementInput.Empty with
    {
        HousingId = "Gone_House",
        FoodProductIds = SettlementInput.Empty.FoodProductIds.Add("Gone_Food"),
        ModuleByNeed = SettlementInput.Empty.ModuleByNeed
            .Add("SampleNeedWater", "Gone_Post")
            .Add("Gone_Need", "Gone_Module"),
        HospitalId = "Gone_Hospital",
        MedicalProductId = "Gone_Medicine",
    };

    // 食料 2 つ・電力と給水・病院と医療品を選んだ，4000 人の入力
    internal static SettlementInput Supplied() => SettlementInput.Empty with
    {
        Population = 4000,
        HousingId = "SampleHouse",
        FoodProductIds = SettlementInput.Empty.FoodProductIds.Add("Sample_Bean").Add("Sample_Grain"),
        ModuleByNeed = SettlementInput.Empty.ModuleByNeed
            .Add("SampleNeedWater", "SampleWaterPost")
            .Add("SampleNeedPower", "SamplePowerPost"),
        HospitalId = "SampleClinic",
        MedicalProductId = "Sample_Tonic",
    };

    private static (string Name, string Value)[] Unity(SettlementViewModel settlement) =>
        settlement.UnityRows.Select(row => (row.Name, row.Value)).ToArray();

    private static void Population(SettlementViewModel settlement, string typed)
    {
        settlement.PopulationText = typed;
        settlement.CommitPopulationCommand.Execute(null);
    }

    private static void Step(SettlementViewModel settlement, bool up) =>
        (up ? settlement.IncreasePopulationCommand : settlement.DecreasePopulationCommand).Execute(null);

    private static void AssertNoData(SettlementViewModel settlement)
    {
        Assert.False(settlement.HasData);
        Assert.Empty(settlement.HousingChoices);
        Assert.Empty(settlement.FoodGroups);
        Assert.Empty(settlement.NeedRows);
        Assert.Empty(settlement.HospitalChoices);
        Assert.Empty(settlement.MedicineChoices);
        Assert.Empty(settlement.Results);
        Assert.False(settlement.HasUnity);
        Assert.False(settlement.HasFarms);
        Assert.Empty(settlement.FarmChoices);
        Assert.Empty(settlement.Chain.Steps);
    }

    private static IEnumerable<SettlementCheckRow> Foods(SettlementViewModel settlement) =>
        settlement.FoodGroups.SelectMany(group => group.Rows);

    private static string[] Labels(IEnumerable<SettlementChoice> choices) => choices.Select(choice => choice.Label).ToArray();

    private static (string Group, string Name, string Value)[] Results(SettlementViewModel settlement) =>
        settlement.Results.SelectMany(group => group.Rows.Select(row => (group.Title, row.Name, row.Value))).ToArray();

    // 見本のデータの写しを書き換えて読む．
    internal static Dataset LoadChanged(TempFolder temp, Action<JsonObject> change)
    {
        var folder = SampleData.CopyTo(temp.Path, "changed");
        var file = Path.Combine(folder, DatasetFields.FileName);
        var root = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        change(root);
        File.WriteAllText(file, root.ToJsonString());
        return DatasetReader.Read(folder);
    }

    // 給水の施設をもう 1 つ（未解放．ID の順で先）足す
    internal static void AddLockedWaterPost(JsonObject root) =>
        root["settlement"]!["modules"]!.AsArray().Insert(0, JsonNode.Parse(
            """
            { "id": "SampleAWaterPost", "names": { "ja-JP": "見本の古い給水所", "en-US": "Sample old water post" },
              "isUnlocked": false, "need": "SampleNeedWater", "input": { "product": "Sample_Water", "perPopPerMonth": 0.06 } }
            """));

    // 飲み薬だけを使う病院を足す
    private static void AddSecondHospital(JsonObject root) =>
        root["settlement"]!["hospitals"]!.AsArray().Add(JsonNode.Parse(
            """
            { "id": "SampleWard", "names": { "ja-JP": "見本の病棟", "en-US": "Sample ward" }, "isUnlocked": true,
              "need": "SampleNeedHealth", "supplies": [ "Sample_Tonic" ], "perHundredPopsPerMonth": 0.5 }
            """));
}
