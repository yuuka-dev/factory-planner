using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Panels;
using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class PlannerStateTests
{
    // 作った直後は，空の計画で，データは選んでおらず，「解放済みだけ」がオン．
    [Fact]
    public void Starts_EmptyPlan_NoDataset_UnlockedOnly()
    {
        var state = Create();

        Assert.Same(Plan.Empty, state.Plan);
        Assert.False(state.HasDataset);
        Assert.Same(PlannerState.NoDataset, state.Dataset);
        Assert.True(state.UnlockedOnly);
        Assert.Empty(state.Result.Nodes);
    }

    // 箱を足すと，計算し直して，Plan の知らせが 1 回上がる．
    [Fact]
    public void Apply_Recalculates_AndRaisesPlanOnce()
    {
        var state = CreateWithSample();
        var reasons = Watch(state);

        var id = AddSmelter(state, 2);

        Assert.Equal([RefreshReason.Plan], reasons);
        Assert.Equal(2, state.Result.Totals.Machines);
        Assert.Contains(id, state.Result.Nodes.Keys);
    }

    // 同じ計画を当てても，何も上がらない．
    [Fact]
    public void Apply_SamePlan_RaisesNothing()
    {
        var state = CreateWithSample();
        var reasons = Watch(state);

        state.Apply(state.Plan);

        Assert.Empty(reasons);
    }

    // 「保存した」の印を付けただけでは，作り直さない．
    [Fact]
    public void MarkSaved_DoesNotRaiseRefreshed()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        var reasons = Watch(state);

        state.History.MarkSaved();

        Assert.False(state.History.IsDirty);
        Assert.Empty(reasons);
    }

    // 元に戻す・やり直しで，Plan の知らせが上がり，Result も戻る．
    [Fact]
    public void UndoRedo_RaisePlan_AndResultFollows()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        var reasons = Watch(state);

        Assert.True(state.History.Undo());
        Assert.Equal([RefreshReason.Plan], reasons);
        Assert.Empty(state.Result.Nodes);

        Assert.True(state.History.Redo());
        Assert.Equal([RefreshReason.Plan, RefreshReason.Plan], reasons);
        Assert.Single(state.Result.Nodes);
    }

    // 新規・開くの Reset でも，Plan の知らせが上がる．
    [Fact]
    public void Reset_RaisesPlan()
    {
        var state = CreateWithSample();
        AddSmelter(state, 1);
        var reasons = Watch(state);

        state.Reset(PlanBook.Single(Plan.Empty));

        Assert.Equal([RefreshReason.Plan], reasons);
        Assert.Empty(state.Result.Nodes);
    }

    // データを選ぶと，同じ計画を，そのデータで計算し直す．
    [Fact]
    public void SetDataset_Recalculates_AndRaisesDataset()
    {
        var state = Create();
        var id = AddSmelter(state, 1);
        Assert.Equal(NodeStatus.MissingInDataset, state.Result.Nodes[id].Status);
        var reasons = Watch(state);

        state.SetDataset(SampleData.Load());

        Assert.Equal(NodeStatus.Ok, state.Result.Nodes[id].Status);
        Assert.Equal([RefreshReason.Dataset], reasons);
        Assert.True(state.HasDataset);
    }

    // 読み直しのために，同じインスタンスを選び直しても，Dataset の知らせが上がる．
    [Fact]
    public void SetDataset_SameInstance_StillRaises()
    {
        var state = Create();
        var dataset = SampleData.Load();
        state.SetDataset(dataset);
        var reasons = Watch(state);

        state.SetDataset(dataset);

        Assert.Equal([RefreshReason.Dataset], reasons);
    }

    // null を選ぶと，データなしに戻る．
    [Fact]
    public void SetDataset_Null_GoesBackToNoDataset()
    {
        var state = CreateWithSample();

        state.SetDataset(null);

        Assert.False(state.HasDataset);
        Assert.Same(PlannerState.NoDataset, state.Dataset);
    }

    // 言語を変えると，Language の知らせが上がり，名前もその言語になる．
    [Fact]
    public void Language_Change_RaisesLanguage_AndNamesFollow()
    {
        var state = CreateWithSample();
        Assert.Equal("見本の鉱石", state.ProductName("Sample_Ore"));
        Assert.Equal("見本の炉", state.BuildingName("SampleSmelter"));
        var reasons = Watch(state);

        state.Loc.Language = UiLanguage.English;

        Assert.Equal([RefreshReason.Language], reasons);
        Assert.Equal("Sample ore", state.ProductName("Sample_Ore"));
        Assert.Equal("Sample smelter", state.BuildingName("SampleSmelter"));
    }

    // その言語の名前が無ければほかの言語，データに無ければ ID．
    [Fact]
    public void Names_FallBackToOtherLanguage_ThenId()
    {
        var state = CreateWithSample();
        state.Loc.Language = UiLanguage.English;

        Assert.Equal("見本のかたまり", state.ProductName("Sample_Lump"));
        Assert.Equal("Nope", state.ProductName("Nope"));
        Assert.Equal("Nope", state.BuildingName("Nope"));
    }

    // データを選ぶと，そのデータの言語が Loc に伝わり，名前を引く言語が決まる．
    [Fact]
    public void SetDataset_TellsLocTheDatasetLanguages()
    {
        var state = Create();
        state.Loc.Language = UiLanguage.FromCode("de")!;
        Assert.Equal("en-US", state.Loc.DataLanguage);

        state.SetDataset(WithLanguages(SampleData.Load(), "de-DE", "en-US"));

        Assert.Equal("de-DE", state.Loc.DataLanguage);

        // 見本の名前は ja-JP と en-US だけなので，英語の名前になる
        Assert.Equal("Sample ore", state.ProductName("Sample_Ore"));

        state.SetDataset(null);

        Assert.Equal("en-US", state.Loc.DataLanguage);
    }

    // 言語が日本語で，データに日本語があれば，日本語の名前（今までどおり）．
    [Fact]
    public void SetDataset_Japanese_KeepsJapaneseNames()
    {
        var state = CreateWithSample();

        Assert.Equal("ja-JP", state.Loc.DataLanguage);
        Assert.Equal("見本の鉱石", state.ProductName("Sample_Ore"));
    }

    // 名前が日本語だけのデータをドイツ語の画面で開くと，引く言語は en-US になり，日本語の名前が出る．
    [Fact]
    public void JapaneseOnlyDataset_GermanUi_ShowsJapaneseNames()
    {
        var state = Create();
        state.Loc.Language = UiLanguage.FromCode("de")!;

        state.SetDataset(WithNames(SampleData.Load(), ["ja-JP"],
            names => new LocalizedNames(names.ByLanguage.Where(pair => pair.Key == "ja-JP"))));

        Assert.Equal("en-US", state.Loc.DataLanguage);
        Assert.Equal("見本の鉱石", state.ProductName("Sample_Ore"));
        Assert.Equal("見本の炉", state.BuildingName("SampleSmelter"));
    }

    // ドイツ語と英語のデータは，ドイツ語の画面ではドイツ語，日本語の画面では英語の名前．
    [Fact]
    public void GermanAndEnglishDataset_NamesFollowTheUi()
    {
        var state = Create();
        state.Loc.Language = UiLanguage.FromCode("de")!;

        state.SetDataset(WithNames(SampleData.Load(), ["de-DE", "en-US"], names => new LocalizedNames(
        [
            .. names.ByLanguage.Where(pair => pair.Key == "en-US"),
            KeyValuePair.Create("de-DE", "de: " + names.ByLanguage.GetValueOrDefault("en-US")),
        ])));

        Assert.Equal("de: Sample ore", state.ProductName("Sample_Ore"));
        Assert.Equal("de: Sample smelter", state.BuildingName("SampleSmelter"));

        state.Loc.Language = UiLanguage.Japanese;

        Assert.Equal("en-US", state.Loc.DataLanguage);
        Assert.Equal("Sample ore", state.ProductName("Sample_Ore"));
        Assert.Equal("Sample smelter", state.BuildingName("SampleSmelter"));
    }

    // 見本のデータの，言語の一覧と，製品・建物の名前を差し替えたもの
    private static Dataset WithNames(Dataset source, string[] languages, Func<LocalizedNames, LocalizedNames> rename) => new(
        source.FolderPath, source.FormatVersion, source.ExportedAtUtc, source.GameName, source.GameVersion,
        [.. languages], source.Mods,
        [.. source.Products.Select(product => product with { Names = rename(product.Names) })],
        [.. source.Buildings.Select(building => building with { Names = rename(building.Names) })],
        source.Warnings);

    // データの言語の書き方がおかしくても，名前で並べる所は，例外を出さない．
    [Fact]
    public void InvalidDatasetLanguage_SortingByName_DoesNotThrow()
    {
        var state = Create();
        state.Loc.Language = UiLanguage.FromCode("de")!;
        state.SetDataset(WithLanguages(SampleData.Load(), "de-!!", "en-US"));
        var chain = new ChainViewModel(state);

        chain.IsPickerOpen = true;
        var cost = DisplayText.BuildCostItems([("Sample_Ore", 1L), ("Sample_Fuel", 1L)], state);

        Assert.Equal("de-!!", state.Loc.DataLanguage);
        Assert.NotEmpty(chain.Matches);
        Assert.Equal(2, cost.Length);
    }

    // 見本のデータの，言語の一覧だけを差し替えたもの
    private static Dataset WithLanguages(Dataset source, params string[] languages) => new(
        source.FolderPath, source.FormatVersion, source.ExportedAtUtc, source.GameName, source.GameVersion,
        [.. languages], source.Mods, source.Products, source.Buildings, source.Warnings);

    // 「解放済みだけ」は，値が変わったときだけ，Filter の知らせが上がる．
    [Fact]
    public void UnlockedOnly_RaisesFilter_OnlyWhenChanged()
    {
        var state = Create();
        var reasons = Watch(state);

        state.UnlockedOnly = false;
        state.UnlockedOnly = false;
        state.UnlockedOnly = true;

        Assert.Equal([RefreshReason.Filter, RefreshReason.Filter], reasons);
        Assert.True(state.UnlockedOnly);
    }

    // 絵は，データセットのフォルダの中にあるファイルだけ．指定が無い・データに無い・ファイルが無いは null．
    [Fact]
    public void IconPaths_ResolveInsideDatasetFolder()
    {
        var state = CreateWithSample();

        var ore = state.ProductIconPath("Sample_Ore");

        Assert.NotNull(ore);
        Assert.EndsWith(@"icons\Sample_Ore.png", ore, StringComparison.Ordinal);
        Assert.True(File.Exists(ore));
        Assert.Null(state.ProductIconPath("Sample_Lump"));
        Assert.Null(state.ProductIconPath("Nope"));
        Assert.Null(state.BuildingIconPath("SampleMixer"));
        Assert.Null(state.BuildingIconPath("SampleLab"));
    }

    // 絵の場所は，データを選び直すまで覚えている（表示を作り直すたびに，ファイルの有無を見に行かない）．選び直すと，見直す．
    [Fact]
    public void IconPaths_AreRemembered_UntilDatasetIsSetAgain()
    {
        using var temp = new TempFolder();
        var dataset = DatasetReader.Read(SampleData.CopyTo(temp.Path, "copy"));
        var state = Create();
        state.SetDataset(dataset);
        var ore = state.ProductIconPath("Sample_Ore");
        var smelter = state.BuildingIconPath("SampleSmelter");
        Assert.NotNull(ore);
        Assert.NotNull(smelter);

        File.Delete(ore);
        File.Delete(smelter);

        Assert.Equal(ore, state.ProductIconPath("Sample_Ore"));
        Assert.Equal(smelter, state.BuildingIconPath("SampleSmelter"));

        state.SetDataset(dataset);

        Assert.Null(state.ProductIconPath("Sample_Ore"));
        Assert.Null(state.BuildingIconPath("SampleSmelter"));
    }

    // 建物の絵も，ファイルがあれば場所が返る．
    [Fact]
    public void BuildingIconPath_ReturnsExistingFile()
    {
        var state = CreateWithSample();

        var smelter = state.BuildingIconPath("SampleSmelter");

        Assert.NotNull(smelter);
        Assert.EndsWith(@"icons\SampleSmelter.png", smelter, StringComparison.Ordinal);
        Assert.True(File.Exists(smelter));
    }

    // 知らせが上がる時点で，Result は作り直してある（Plan でも Dataset でも）．
    [Fact]
    public void Refreshed_ComesAfterResultIsRebuilt()
    {
        var state = Create();
        var seen = new List<(RefreshReason Reason, NodeStatus? Status)>();
        state.Refreshed += reason => seen.Add((reason, state.Result.Nodes.Values.SingleOrDefault()?.Status));

        AddSmelter(state, 1);
        state.SetDataset(SampleData.Load());

        Assert.Equal(
            [(RefreshReason.Plan, NodeStatus.MissingInDataset), (RefreshReason.Dataset, NodeStatus.Ok)],
            seen);
    }

    // 知らせの中でさらに編集しても，あとから知らせを受ける側も，いまの計画の Result を見る．
    [Fact]
    public void Apply_FromRefreshedHandler_KeepsResultInStep()
    {
        var state = CreateWithSample();
        var added = false;
        var machines = new List<long>();
        state.Refreshed += _ =>
        {
            if (!added)
            {
                added = true;
                AddSmelter(state, 3);
            }
        };
        state.Refreshed += _ => machines.Add(state.Result.Totals.Machines);

        AddSmelter(state, 2);

        Assert.Equal(5, state.Result.Totals.Machines);
        Assert.Equal([5L, 5L], machines);
    }

    private static PlannerState Create() => new(new Loc());

    private static PlannerState CreateWithSample()
    {
        var state = Create();
        state.SetDataset(SampleData.Load());
        return state;
    }

    private static List<RefreshReason> Watch(PlannerState state)
    {
        var reasons = new List<RefreshReason>();
        state.Refreshed += reasons.Add;
        return reasons;
    }

    private static string AddSmelter(PlannerState state, int count)
    {
        var (plan, id) = Plans.Machine(state.Plan, "SampleSmelter", "SampleSmeltOre", count);
        state.Apply(plan);
        return id;
    }
}
