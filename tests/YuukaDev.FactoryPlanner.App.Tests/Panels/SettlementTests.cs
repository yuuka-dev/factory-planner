using System.Text.Json.Nodes;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.App.State;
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

        state.History.Reset(PlanEdits.SetSettlement(Plan.Empty,
            SettlementInput.Empty with { Population = 250, HousingId = "SampleHouse" }));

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
            state.History.Reset(PlanEdits.SetSettlement(Plan.Empty, input));
        }

        return (state, new SettlementViewModel(state));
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

    private static void Population(SettlementViewModel settlement, string typed)
    {
        settlement.PopulationText = typed;
        settlement.CommitPopulationCommand.Execute(null);
    }

    private static void AssertNoData(SettlementViewModel settlement)
    {
        Assert.False(settlement.HasData);
        Assert.Empty(settlement.HousingChoices);
        Assert.Empty(settlement.FoodGroups);
        Assert.Empty(settlement.NeedRows);
        Assert.Empty(settlement.HospitalChoices);
        Assert.Empty(settlement.MedicineChoices);
        Assert.Empty(settlement.Results);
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
