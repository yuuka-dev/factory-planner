using YuukaDev.FactoryPlanner.App.Editor;
using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Shell;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.App.Tests;

// MainViewModelTests のうち，ゲームからの取り込み
public sealed partial class MainViewModelTests
{
    private const string ImportDone = "ゲームから取り込みました（箱 3・線 2）";

    // 書き出した時刻を，この PC の時刻で出したタブの名前
    private static string ImportTabName =>
        "取り込み " + ImportFiles.CreatedAtUtc.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);

    // 起動の前に届いていた取り込みは，新しいタブになり，選ばれる．前のタブは変わらない．
    [Fact]
    public void Start_PendingImport_BecomesANewSelectedTab()
    {
        var a = AddDataset("A-factory");
        var path = ImportFiles.Write(a, "a.json", ImportFiles.Chain());

        var viewModel = Launch();

        Assert.Equal(2, viewModel.State.Book.Tabs.Count);
        Assert.Same(Plan.Empty, viewModel.State.Book.Tabs[0].Plan);
        var tab = viewModel.State.Book.Tabs[1];
        Assert.Equal(tab.Id, viewModel.State.ActiveTabId);
        Assert.Equal(ImportTabName, tab.Name);
        Assert.Equal(3, tab.Plan.Nodes.Count);
        Assert.Equal(2, tab.Plan.Links.Count);
        Assert.Equal(3, viewModel.Editor.Nodes.Count);
        Assert.Equal(ImportDone, viewModel.Notice);
        Assert.True(viewModel.State.History.IsDirty);
        Assert.False(File.Exists(path));

        // 元に戻す 1 回で，タブが消える
        viewModel.UndoCommand.Execute(null);
        Assert.Single(viewModel.State.Book.Tabs);
        Assert.False(viewModel.State.History.CanUndo);
    }

    // 起動の引数のファイルがあるときは，開いたあとに取り込む（取り込んだタブが，開くことで消えない）．
    [Fact]
    public void Start_WithFileAndPendingImport_AppendsAfterTheOpenedPlan()
    {
        var a = AddDataset("A-factory");
        ImportFiles.Write(a, "a.json", ImportFiles.Chain());
        var file = PlanFileWith("a.fplan");

        var viewModel = Launch(fileToOpen: file);

        Assert.Equal(2, viewModel.State.Book.Tabs.Count);
        Assert.Single(viewModel.State.Book.Tabs[0].Plan.Nodes);
        Assert.Equal(3, viewModel.State.Plan.Nodes.Count);
        Assert.Equal(ImportDone, viewModel.Notice);
    }

    // 2 つ届いていれば，タブが 2 つ．同じ名前にはしない．
    [Fact]
    public void CheckImports_TwoFiles_AddTwoTabs_WithDistinctNames()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        ImportFiles.Write(a, "a.json", ImportFiles.Chain());
        ImportFiles.Write(a, "b.json", ImportFiles.Chain());

        Assert.True(viewModel.CheckImports());

        Assert.Equal(["", ImportTabName, ImportTabName + " (2)"], viewModel.State.Book.Tabs.Select(tab => tab.Name));
        Assert.Equal(viewModel.State.Book.Tabs[2].Id, viewModel.State.ActiveTabId);
        Assert.Equal(ImportDone, viewModel.Notice);
    }

    // 続けて 2 回呼んでも，同じファイルは 1 回だけ．
    [Fact]
    public void CheckImports_Twice_AddsOneTab()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        ImportFiles.Write(a, "a.json", ImportFiles.Chain());

        viewModel.CheckImports();
        viewModel.CheckImports();

        Assert.Equal(2, viewModel.State.Book.Tabs.Count);
        Assert.Equal(ImportDone, viewModel.Notice);
    }

    // 読めないファイルはよけて知らせ，ほかのファイルは取り込む．
    [Theory]
    [InlineData("0-bad.json", "z-good.json")]
    [InlineData("z-bad.json", "0-good.json")]
    public void CheckImports_BadAndGood_ImportsTheGoodOne_AndTellsBoth(string badName, string goodName)
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        var bad = ImportFiles.WriteText(a, badName, "{ broken");
        ImportFiles.Write(a, goodName, ImportFiles.Chain());

        viewModel.CheckImports();

        Assert.Equal(2, viewModel.State.Book.Tabs.Count);
        Assert.Equal($"{ImportDone} 取り込みのファイルを読めませんでした: {badName}", viewModel.Notice);
        Assert.True(File.Exists(bad + ".bad"));
        Assert.Empty(_dialogs.Errors);
    }

    // 読めないファイルだけなら，タブは作らず，知らせる．
    [Fact]
    public void CheckImports_OnlyBad_NoTab()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        ImportFiles.WriteText(a, "a.json", "{ \"formatVersion\": 99 }");

        viewModel.CheckImports();

        Assert.Single(viewModel.State.Book.Tabs);
        Assert.Equal("取り込みのファイルを読めませんでした: a.json", viewModel.Notice);
        Assert.False(viewModel.State.History.IsDirty);
    }

    // 箱が全部データに無ければ，タブを作らない．
    [Fact]
    public void CheckImports_AllBoxesDropped_NoTab()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        var import = ImportFiles.Empty();
        import.Boxes.Add(ImportFiles.Box("Sample_Nothing", "Sample_NoRecipe", 1));
        import.Boxes.Add(ImportFiles.Box("SampleSmelter", "Sample_NoRecipe", 1));
        import.Links.Add(ImportFiles.Link(0, 1, "Sample_Melt"));
        ImportFiles.Write(a, "a.json", import);

        viewModel.CheckImports();

        Assert.Single(viewModel.State.Book.Tabs);
        Assert.False(viewModel.State.History.CanUndo);
        Assert.Equal(
            "取り込める箱がありませんでした．MOD で書き出し直してください データに無い箱 2 個と線 1 本は，除きました",
            viewModel.Notice);
    }

    // 除いたもの・箱にしなかったもの・途中までの知らせを，続けて出す．
    [Fact]
    public void CheckImports_NoticeListsWhatWasLeftOut()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        var import = ImportFiles.Chain();
        import.Boxes.Add(ImportFiles.Box("Sample_Nothing", "Sample_NoRecipe", 1));
        import.Links.Add(ImportFiles.Link(3, 1, "Sample_Melt"));
        import.Report.MachinesWithoutRecipe = 2;
        import.Report.MachinesWithSeveralRecipes = 1;
        import.Report.OtherBuildings.Add(new FactoryImportOtherBuildingDto { Id = "Sample_Depot", Count = 3 });
        import.Report.OtherBuildings.Add(new FactoryImportOtherBuildingDto { Id = "Sample_Reactor", Count = 1 });
        import.Report.Truncated = true;
        ImportFiles.Write(a, "a.json", import);

        viewModel.CheckImports();

        Assert.Equal(
            ImportDone
            + " データに無い箱 1 個と線 1 本は，除きました"
            + " 箱にしなかったもの: レシピなしの機械 2，ほかの建物 4．複数レシピの機械 1 台は，割って数えました"
            + " 建物が多すぎたので，途中までを取り込みました",
            viewModel.Notice);
    }

    // 英語の知らせと，タブの名前．
    [Fact]
    public void CheckImports_English()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        viewModel.SelectedLanguage = viewModel.Languages.Single(option => option.Language == UiLanguage.English);
        var import = ImportFiles.Chain();
        import.Report.MachinesWithoutRecipe = 1;
        ImportFiles.Write(a, "a.json", import);

        viewModel.CheckImports();

        Assert.StartsWith("Import ", viewModel.State.Book.Tabs[1].Name, StringComparison.Ordinal);
        Assert.Equal(
            "Imported from the game (3 boxes, 2 links) Not imported: 1 machines without a recipe, 0 other buildings. "
            + "0 multi-recipe machines were split",
            viewModel.Notice);
    }

    // 並べ方は「整列」と同じ見積もり（札の行があっても，押して動かない）．
    [Fact]
    public void CheckImports_LaysOutLikeTheArrangeCommand()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        var import = ImportFiles.Empty();
        import.Boxes.Add(ImportFiles.Box("SampleSmelter", "SampleSmeltOre", 1));
        import.Boxes.Add(ImportFiles.Box("SampleCaster", "SampleCastPlate", 10));
        import.Boxes.Add(ImportFiles.Box("SampleCaster", "SampleCastPlate", 10));
        import.Links.Add(ImportFiles.Link(0, 1, "Sample_Melt"));
        import.Links.Add(ImportFiles.Link(0, 2, "Sample_Melt"));
        ImportFiles.Write(a, "a.json", import);
        viewModel.CheckImports();
        var plan = viewModel.State.Plan;
        Assert.Contains(viewModel.Editor.Nodes[1].Inputs, port => port.HasHint);

        viewModel.ArrangeCommand.Execute(null);

        Assert.Same(plan, viewModel.State.Plan);
    }

    // 打ちかけを前のタブへ確定してから足し，「計画」のページにする．
    [Fact]
    public void CheckImports_CommitsTypedValuesFirst_AndShowsThePlanPage()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        viewModel.Page = MainPage.Settlement;
        var tabsAtSwitching = new List<int>();
        viewModel.PlanTabs.Switching += () => tabsAtSwitching.Add(viewModel.State.Book.Tabs.Count);
        ImportFiles.Write(a, "a.json", ImportFiles.Chain());

        viewModel.CheckImports();

        Assert.Equal([1], tabsAtSwitching);
        Assert.Equal(MainPage.Plan, viewModel.Page);
    }

    // ----- ほかのゲーム・データセット -----

    // 開いているものと違うゲームに届いていれば，取り込まずに知らせて，ファイルを残す．
    [Fact]
    public void CheckImports_OtherGame_OnlyTells_AndSwitchingImports()
    {
        var a = AddDataset("A-factory");
        var b = AddDataset("B-factory", gameName: "別の工場");
        var path = ImportFiles.Write(b, "b.json", ImportFiles.Chain());

        var viewModel = Launch(lastDataset: a);

        Assert.Single(viewModel.State.Book.Tabs);
        Assert.Equal("別の工場 の取り込みが届いています．データセットを切り替えると取り込みます", viewModel.Notice);
        Assert.True(File.Exists(path));

        viewModel.SelectedDataset = Option(viewModel, b);

        Assert.Equal(2, viewModel.State.Book.Tabs.Count);
        Assert.Equal(ImportDone, viewModel.Notice);
        Assert.False(File.Exists(path));
    }

    // 計画を開いてデータセットが切り替わったら，そのゲームの取り込みをする．
    [Fact]
    public void OpenFile_SwitchingDataset_Imports()
    {
        var a = AddDataset("A-factory");
        var b = AddDataset("B-factory", gameName: "別の工場");
        var viewModel = Launch(lastDataset: a);
        ImportFiles.Write(b, "b.json", ImportFiles.Chain());

        Assert.True(viewModel.OpenFile(PlanFileWith("b.fplan", gameName: "別の工場")));

        Assert.Equal(2, viewModel.State.Book.Tabs.Count);
        Assert.Single(viewModel.State.Book.Tabs[0].Plan.Nodes);
        Assert.Equal(ImportDone, viewModel.Notice);
    }

    // データを読み直して選べるようになったら，取り込む．
    [Fact]
    public void Reload_NewlyAvailableDataset_Imports()
    {
        var viewModel = Launch();
        var a = AddDataset("A-factory");
        ImportFiles.Write(a, "a.json", ImportFiles.Chain());

        viewModel.ReloadDatasetsCommand.Execute(null);

        Assert.Equal(2, viewModel.State.Book.Tabs.Count);
        Assert.Equal(ImportDone, viewModel.Notice);
    }

    // データセットが無ければ，何もしない．起動と見張りだけでは，datasets を作らない．
    [Fact]
    public void NoDataset_DoesNothing_AndCreatesNothing() => Sta.Run(() =>
    {
        var viewModel = Launch();

        viewModel.WatchImports();
        viewModel.OnActivated();
        Assert.True(viewModel.CheckImports());
        Pump.For(TimeSpan.FromMilliseconds(500));
        viewModel.StopWatchingImports();

        Assert.False(Directory.Exists(_paths.DatasetsRoot));
        Assert.Single(viewModel.State.Book.Tabs);
        Assert.Equal("", viewModel.Notice);
    });

    // ----- 使用中・移せない -----

    // ほかが開いている間はタブを足さず，見張りのやり直しで，閉じたあとに取り込む．
    [Fact]
    public void WatchImports_LockedFile_IsImportedAfterRelease() => Sta.Run(() =>
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        viewModel.WatchImports();
        try
        {
            var path = ImportFiles.Write(a, "a.json", ImportFiles.Chain());
            using (Lock(path))
            {
                Pump.For(TimeSpan.FromMilliseconds(500));

                Assert.Single(viewModel.State.Book.Tabs);
                Assert.Equal("", viewModel.Notice);
                Assert.True(File.Exists(path));
            }

            // 新しい知らせは無くても，やり直しで取り込む
            Assert.True(Pump.Until(() => viewModel.State.Book.Tabs.Count == 2));
            Assert.Equal(ImportDone, viewModel.Notice);
        }
        finally
        {
            viewModel.StopWatchingImports();
        }
    });

    // ずっと開かれていれば，5 回で諦めて知らせ，ファイルは残す．次の確認で取り込む．
    [Fact]
    public void WatchImports_StillLocked_GivesUpAfterFiveAttempts() => Sta.Run(() =>
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        viewModel.WatchImports();
        try
        {
            var path = ImportFiles.Write(a, "a.json", ImportFiles.Chain());
            using (Lock(path))
            {
                Assert.True(Pump.Until(() => viewModel.Notice.Length > 0));
                Pump.For(TimeSpan.FromMilliseconds(1000));

                Assert.Equal("取り込みのファイルを開けませんでした（ほかのプログラムが使用中）: a.json", viewModel.Notice);
                Assert.Equal(5, File.ReadAllLines(_log.CurrentFile)
                    .Count(line => line.Contains("使用中", StringComparison.Ordinal)));
                Assert.Single(viewModel.State.Book.Tabs);
                Assert.True(File.Exists(path));
            }

            viewModel.CheckImports();

            Assert.Equal(2, viewModel.State.Book.Tabs.Count);
        }
        finally
        {
            viewModel.StopWatchingImports();
        }
    });

    // 起動のときに使用中だったものは，見張り始めたときにやり直す．
    [Fact]
    public void WatchImports_RetriesAFileLockedAtStartup() => Sta.Run(() =>
    {
        var a = AddDataset("A-factory");
        var path = ImportFiles.Write(a, "a.json", ImportFiles.Chain());
        var held = Lock(path);
        var viewModel = Launch();
        held.Dispose();
        Assert.Single(viewModel.State.Book.Tabs);

        viewModel.WatchImports();
        try
        {
            Assert.True(Pump.Until(() => viewModel.State.Book.Tabs.Count == 2));
        }
        finally
        {
            viewModel.StopWatchingImports();
        }
    });

    // 取り込めたものの知らせは残して，使用中の知らせを後ろに付ける（同じ文は重ねない）．
    [Fact]
    public void CheckImports_GoodAndLocked_KeepsTheImportNotice()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        ImportFiles.Write(a, "a.json", ImportFiles.Chain());
        var path = ImportFiles.Write(a, "b.json", ImportFiles.Chain());
        using var held = Lock(path);
        var locked = $"{ImportDone} 取り込みのファイルを開けませんでした（ほかのプログラムが使用中）: b.json";

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            viewModel.CheckImports();
            Assert.Equal(ImportDone, viewModel.Notice);
        }

        viewModel.CheckImports();
        Assert.Equal(locked, viewModel.Notice);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            viewModel.CheckImports();
        }

        Assert.Equal(locked, viewModel.Notice);
    }

    // done へ移せないファイルは，1 回だけ知らせる（ファイルは残る）．
    [Fact]
    public void CheckImports_CannotMove_TellsOnce()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        var path = ImportFiles.Write(a, "a.json", ImportFiles.Chain());
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, FactoryImportFields.DoneFolder), "");

        viewModel.CheckImports();

        Assert.Equal("取り込みのファイルを読めませんでした: a.json", viewModel.Notice);
        Assert.Single(viewModel.State.Book.Tabs);
        Assert.True(File.Exists(path));

        AddBox(viewModel);
        viewModel.CheckImports();

        Assert.Equal("", viewModel.Notice);
    }

    // ----- データの知らせを残す -----

    // 開いたファイルのデータが無いという知らせは，取り込みの知らせで消さず，後ろに付ける．
    [Theory]
    [InlineData("A-factory", ImportDone)]
    [InlineData("B-factory", "別の工場 の取り込みが届いています．データセットを切り替えると取り込みます")]
    public void Start_MissingDatasetWarning_IsKeptBeforeTheImportNotice(string arrivesIn, string importNotice)
    {
        var a = AddDataset("A-factory");
        AddDataset("B-factory", gameName: "別の工場");
        ImportFiles.Write(Path.Combine(_paths.DatasetsRoot, arrivesIn), "a.json", ImportFiles.Chain());

        var viewModel = Launch(lastDataset: a, fileToOpen: PlanFileWith("c.fplan", gameName: "無い工場"));

        Assert.Equal($"計画のデータ「無い工場」が無いので，「見本の工場」で開きました． {importNotice}", viewModel.Notice);
    }

    // ほかが開いているファイル（共有を許さない）
    private static FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    // ----- 見張りから -----

    // 起動している間に届いたファイルは，見張りが取り込む．
    [Fact]
    public void WatchImports_ImportsAFileThatArrives() => Sta.Run(() =>
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        viewModel.WatchImports();
        try
        {
            ImportFiles.Write(a, "a.json", ImportFiles.Chain());

            Assert.True(Pump.Until(() => viewModel.State.Book.Tabs.Count == 2));
            Pump.For(TimeSpan.FromMilliseconds(800));

            // done への移動で見張りがもう一度呼んでも，知らせはそのまま
            Assert.Equal(2, viewModel.State.Book.Tabs.Count);
            Assert.Equal(ImportDone, viewModel.Notice);
        }
        finally
        {
            viewModel.StopWatchingImports();
        }
    });

    // MOD がデータも書き出し直していたら，読み直してから取り込む（古いデータで箱を落とさない）．
    [Fact]
    public void WatchImports_ReloadsAChangedDatasetFirst() => Sta.Run(() =>
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        viewModel.WatchImports();
        try
        {
            Rewrite(a, "\"SampleBench\"", "\"SampleBenchNew\"");
            File.SetLastWriteTimeUtc(Path.Combine(a, DatasetFields.FileName), DateTime.UtcNow.AddMinutes(1));
            var import = ImportFiles.Empty();
            import.Boxes.Add(ImportFiles.Box("SampleBenchNew", "SamplePartFromPlate", 1));
            ImportFiles.Write(a, "a.json", import);

            Assert.True(Pump.Until(() => viewModel.State.Book.Tabs.Count == 2));
            Assert.Equal("ゲームから取り込みました（箱 1・線 0）", viewModel.Notice);
        }
        finally
        {
            viewModel.StopWatchingImports();
        }
    });

    // 窓で返事を待っている間（未保存の確認など）に届いても，その間は足さない．返事のあとで取り込むので，
    // 「保存しない」で新規にしても，取り込みは消えない．
    [Fact]
    public void ImportArrivingWhileAsking_IsImportedAfterTheOperation() => Sta.Run(() =>
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        AddBox(viewModel);
        viewModel.WatchImports();
        try
        {
            var tabsWhileAsking = 0;
            var checkedWhileAsking = true;
            _dialogs.NextSaveChoice = SaveChoice.Discard;
            _dialogs.WhileConfirmingSave = () =>
            {
                ImportFiles.Write(a, "a.json", ImportFiles.Chain());
                Pump.For(TimeSpan.FromMilliseconds(1000));
                checkedWhileAsking = viewModel.CheckImports();
                tabsWhileAsking = viewModel.State.Book.Tabs.Count;
            };

            viewModel.NewCommand.Execute(null);

            Assert.False(checkedWhileAsking);
            Assert.Equal(1, tabsWhileAsking);
            Assert.True(Pump.Until(() => viewModel.State.Book.Tabs.Count == 2));
            Assert.Same(Plan.Empty, viewModel.State.Book.Tabs[0].Plan);
            Assert.Equal(3, viewModel.State.Plan.Nodes.Count);
        }
        finally
        {
            viewModel.StopWatchingImports();
        }
    });

    // 見張りが知らせなかったファイルも，窓が前に出たときに取り込む．
    [Fact]
    public void OnActivated_ImportsPendingFiles()
    {
        var a = AddDataset("A-factory");
        var viewModel = Launch();
        ImportFiles.Write(a, "a.json", ImportFiles.Chain());

        viewModel.OnActivated();

        Assert.Equal(2, viewModel.State.Book.Tabs.Count);
    }
}
