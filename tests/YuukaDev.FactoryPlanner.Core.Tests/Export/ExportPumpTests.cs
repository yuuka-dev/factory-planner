using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace YuukaDev.FactoryPlanner.Core.Tests;

public class ExportPumpTests
{
    private const string GameFolder = "見本のゲーム";

    private const string ReadFailed = "FactoryPlannerExport: ゲームの値を読めませんでした．この回の書き出しをあきらめます．";

    private const string WriteFailed = "FactoryPlannerExport: 書き出しに失敗しました．前回のデータは，そのまま残っています．";

    private const string ReportFailed = "FactoryPlannerExport: 報告のファイル（export-report.txt）を書けませんでした．";

    private static readonly DateTime ExportedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    /// <summary>絵を描けない理由．</summary>
    public enum NotDrawn
    {
        RenderThrows,
        NoPicture,
        WriteFails,
    }

    // 最初のフレームで書いた dataset.json を，アプリの読み手が読める
    [Fact]
    public void FirstFrame_WritesDataset()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var pump = new ExportPump(options, new FakeHost(), new InlineWorker());

        Frames(pump, 3);

        var folder = DatasetFolder(options);
        Assert.True(File.Exists(Path.Combine(folder, "dataset.json")));
        Assert.Equal(2, DatasetReader.Read(folder).Buildings.Length);
        Assert.Equal(DatasetEntryStatus.Ok, Assert.Single(DatasetCatalog.List(options.DatasetsRoot)).Status);
    }

    // 何フレーム進めても，読むのは 1 回
    [Fact]
    public void FirstFrame_ReadsOnce()
    {
        using var temp = new TempFolder();
        var host = new FakeHost();
        var pump = new ExportPump(Options(temp), host, new InlineWorker());

        Frames(pump, 10);

        Assert.Equal(1, host.ReadCount);
    }

    // 成功のログは 1 件で，数と時間とフォルダが入る
    [Fact]
    public void Success_LogsOnce()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        var pump = new ExportPump(options, host, new InlineWorker());

        Frames(pump, 10);

        var success = Assert.Single(host.Infos, info => info.Contains("書き出しました"));
        Assert.Matches(@"^FactoryPlannerExport: 書き出しました（建物 2，レシピ 2，製品 3．読み取り \d+ ms，書き込み \d+ ms）: ", success);
        Assert.EndsWith(": " + DatasetFolder(options), success);
        Assert.Empty(host.Errors);
    }

    // 書き出した時刻は，設定の時計から来る
    [Fact]
    public void ExportedAt_ComesFromOptions()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var pump = new ExportPump(options, new FakeHost(), new InlineWorker());

        Frames(pump, 1);

        Assert.Equal(new DateTimeOffset(ExportedAt), DatasetReader.Read(DatasetFolder(options)).ExportedAtUtc);
    }

    // ゲームの名前は，フォルダの名前に使える形にする．置き場所の外には何も作らない
    [Fact]
    public void GameName_IsSanitizedForFolder()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        host.Snapshot.GameName = "A/B:C";

        Frames(new ExportPump(options, host, new InlineWorker()), 10);

        Assert.Equal(options.DatasetsRoot, Assert.Single(Directory.GetFileSystemEntries(temp.Path)));
        var folder = DatasetFolder(options, "A_B_C");
        Assert.Equal(folder, Assert.Single(Directory.GetFileSystemEntries(options.DatasetsRoot)));
        Assert.True(File.Exists(Path.Combine(folder, "dataset.json")));
    }

    // ゲームの名前が空なら，unknown のフォルダに書く
    [Fact]
    public void EmptyGameName_UsesUnknown()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        host.Snapshot.GameName = "";

        Frames(new ExportPump(options, host, new InlineWorker()), 10);

        Assert.True(File.Exists(Path.Combine(DatasetFolder(options, "unknown"), "dataset.json")));
    }

    // 置き場所が空か相対パスなら受け付けない（ゲームのフォルダの中に書いてしまうため）
    [Theory]
    [InlineData("")]
    [InlineData("datasets")]
    public void Constructor_RejectsEmptyOrRelativeRoot(string root)
    {
        var options = new ExportPumpOptions { DatasetsRoot = root };

        Assert.Throws<ArgumentException>(() => new ExportPump(options, new FakeHost(), new InlineWorker()));
        Assert.False(Directory.Exists(Path.GetFullPath("datasets")));
    }

    // アイコンは 1 フレームに少しずつ描いて，icons フォルダに書く
    [Fact]
    public void Icons_AFewPerFrame()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.IconsPerFrame = 2;
        var host = new FakeHost();
        var pump = new ExportPump(options, host, new InlineWorker());

        var perFrame = new List<int>();
        for (var frame = 0; frame < 10; frame++)
        {
            var before = host.RenderedPaths.Count;
            pump.OnFrame(0);
            perFrame.Add(host.RenderedPaths.Count - before);
        }

        Assert.All(perFrame, count => Assert.InRange(count, 0, 2));
        Assert.Equal([2, 2, 1], perFrame.Where(count => count > 0));
        Assert.Equal(5, IconFiles(options).Length);
        foreach (var id in ExportSamples.IconIds)
        {
            Assert.Equal(FakeHost.BytesFor(ExportSamples.IconPathFor(id)), File.ReadAllBytes(IconFile(options, id)));
        }
    }

    // 全部書けたら，印を置いて，数を 1 回だけログに書く
    [Fact]
    public void Icons_Done_WritesStampAndLogs()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.IconMaxSide = 64;
        var host = new FakeHost();
        var pump = new ExportPump(options, host, new InlineWorker());

        RunToIdle(pump);

        Assert.True(File.Exists(StampFile(options)));
        // 印の中身は，ゲームの版，有効な MOD と版，絵の長辺から作る
        Assert.True(IconStamp.Matches(
            DatasetFolder(options), IconStamp.Compose("1.0", [new("sample-core", "1.0"), new("sample-mod", "2.0")], 64)));
        Assert.Single(host.Infos, info => info == IconsDone(5, 0, 0, 0));
        Assert.True(pump.IsIdle);
    }

    // 条件が同じで絵もそろっていれば，次の実行では描かない
    [Fact]
    public void Icons_SecondRun_SkipsExisting()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        RunToIdle(new ExportPump(options, new FakeHost(), new InlineWorker()));
        var host = new FakeHost();

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Empty(host.RenderedPaths);
        Assert.Contains(IconsDone(0, 5, 0, 0), host.Infos);
    }

    // 条件が同じなら，無くなった絵だけを描き直す
    [Fact]
    public void Icons_SecondRun_RendersMissingOnly()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        RunToIdle(new ExportPump(options, new FakeHost(), new InlineWorker()));
        File.Delete(IconFile(options, "Sample_Plate"));
        var host = new FakeHost();

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Equal(ExportSamples.IconPathFor("Sample_Plate"), Assert.Single(host.RenderedPaths));
        Assert.True(File.Exists(IconFile(options, "Sample_Plate")));
        Assert.Contains(IconsDone(1, 4, 0, 0), host.Infos);
    }

    // MOD の版が変われば，全部を描き直す
    [Fact]
    public void Icons_CompositionChanged_RendersAll()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        RunToIdle(new ExportPump(options, new FakeHost(), new InlineWorker()));
        var host = new FakeHost();
        host.Snapshot.Mods[1].Version = "2.1";

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Equal(5, host.RenderedPaths.Count);
        Assert.Contains(IconsDone(5, 0, 0, 0), host.Infos);
    }

    // 構成が変わった回に描けなかった絵は，古いファイルを残さない．次の回は，その 1 個だけを描く
    [Theory]
    [InlineData(NotDrawn.RenderThrows)]
    [InlineData(NotDrawn.NoPicture)]
    [InlineData(NotDrawn.WriteFails)]
    public void Icons_CompositionChanged_NotDrawn_RemovesOldIcon(NotDrawn reason)
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        RunToIdle(new ExportPump(options, new FakeHost(), new InlineWorker()));   // 1 回目は全部書ける
        var host = ChangedModHost();
        var plate = ExportSamples.IconPathFor("Sample_Plate");
        FileStream? held = null;
        switch (reason)
        {
            case NotDrawn.RenderThrows:
                host.FailingPaths.Add(plate);
                break;
            case NotDrawn.NoPicture:
                host.NullPaths.Add(plate);
                break;
            default:
                // 一時ファイルが開いたままなので書けないが，古い絵は消せる
                var tempFile = IconFile(options, "Sample_Plate") + AtomicFile.TempSuffix;
                File.WriteAllBytes(tempFile, []);
                held = HoldOpen(tempFile);
                break;
        }

        using (held)
        {
            RunToIdle(new ExportPump(options, host, new InlineWorker()));
        }

        Assert.False(File.Exists(IconFile(options, "Sample_Plate")));
        Assert.True(IconStamp.Matches(DatasetFolder(options), ChangedStamp));

        var next = ChangedModHost();
        RunToIdle(new ExportPump(options, next, new InlineWorker()));

        Assert.Equal(plate, Assert.Single(next.RenderedPaths));
        Assert.True(File.Exists(IconFile(options, "Sample_Plate")));
    }

    // 古い絵を消せないときは印を書かず，次の回に全部を描き直す．消せなかったことは報告に残す
    [Theory]
    [InlineData(NotDrawn.RenderThrows)]
    [InlineData(NotDrawn.NoPicture)]
    [InlineData(NotDrawn.WriteFails)]
    public void Icons_CompositionChanged_OldIconStays_NoStamp(NotDrawn reason)
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        RunToIdle(new ExportPump(options, new FakeHost(), new InlineWorker()));
        var host = ChangedModHost();
        var plate = ExportSamples.IconPathFor("Sample_Plate");
        if (reason == NotDrawn.RenderThrows)
        {
            host.FailingPaths.Add(plate);
        }
        else if (reason == NotDrawn.NoPicture)
        {
            host.NullPaths.Add(plate);
        }

        // 置き先を削除の共有なしで開いておくので，書き換えることも消すこともできない
        using (HoldOpen(IconFile(options, "Sample_Plate")))
        {
            RunToIdle(new ExportPump(options, host, new InlineWorker()));
        }

        Assert.False(File.Exists(StampFile(options)));
        Assert.Contains("Sample_Plate.png: 古い絵を消せませんでした: System.IO.IOException", ReadReport(options));
        Assert.Empty(host.Errors);   // ログの文は足さない

        var next = ChangedModHost();
        RunToIdle(new ExportPump(options, next, new InlineWorker()));

        Assert.Equal(5, next.RenderedPaths.Count);
        Assert.True(IconStamp.Matches(DatasetFolder(options), ChangedStamp));
    }

    // 古い絵を消せなかったことは，失敗の行が 20 件を超えていても報告に残る
    [Fact]
    public void Report_KeepsOldIconLine_BeyondTheFailureLimit()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.MaxConsecutiveIconFailures = 1000;
        var first = new FakeHost();
        ExportSamples.AddBuildings(first.Snapshot, 25);   // アイコンは 30 個
        RunToIdle(new ExportPump(options, first, new InlineWorker()));
        var host = ChangedModHost();
        ExportSamples.AddBuildings(host.Snapshot, 25);
        host.FailsOnCall = static _ => true;

        using (HoldOpen(IconFile(options, "Sample_Press")))   // 描く順の最後
        {
            RunToIdle(new ExportPump(options, host, new InlineWorker()));
        }

        var report = ReadReport(options);
        Assert.Contains("失敗 30\r\n", report);
        Assert.DoesNotContain("Sample_Press.png: System.InvalidOperationException", report);   // 失敗の行は 20 件で打ち切る
        Assert.Contains("Sample_Press.png: 古い絵を消せませんでした", report);
    }

    // 絵が無いものは，失敗にせず，ファイルを作らない
    [Fact]
    public void Icons_Null_IsNotFailure()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        host.NullPaths.Add(ExportSamples.IconPathFor("Sample_Plate"));

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.False(File.Exists(IconFile(options, "Sample_Plate")));
        Assert.Equal("Sample_Plate.png", DatasetReader.Read(DatasetFolder(options)).FindProduct("Sample_Plate")?.Icon);
        Assert.True(File.Exists(StampFile(options)));
        Assert.Contains(IconsDone(4, 0, 1, 0), host.Infos);
        Assert.Empty(host.Errors);
    }

    // 1 つが例外でもほかは書き，次の実行でその 1 つだけをやり直す
    [Fact]
    public void Icons_OneThrows_OthersWritten()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        host.FailingPaths.Add(ExportSamples.IconPathFor("Sample_Plate"));

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Equal(4, IconFiles(options).Length);
        Assert.True(File.Exists(StampFile(options)));
        Assert.Contains(IconsDone(4, 0, 0, 1), host.Infos);
        Assert.Empty(host.Errors);
        Assert.Contains("Sample_Plate.png: System.InvalidOperationException: Sample_render_2\r\n", ReadReport(options));

        var next = new FakeHost();
        RunToIdle(new ExportPump(options, next, new InlineWorker()));

        Assert.Equal(ExportSamples.IconPathFor("Sample_Plate"), Assert.Single(next.RenderedPaths));
    }

    // 1 つも描けないまま例外が続いたらやめて，エラーを 1 回だけ書く．印は置かず，dataset.json は残る
    [Fact]
    public void Icons_ManyThrow_Aborts()
    {
        using var temp = new TempFolder();
        var (options, host, pump) = AlwaysFailing(temp);

        RunToIdle(pump);

        Assert.Equal(3, host.RenderedPaths.Count);
        var error = Assert.Single(host.Errors);
        Assert.Equal("FactoryPlannerExport: アイコンの書き出しを途中でやめました（続けて 3 回失敗）．", error.Message);
        Assert.Equal("Sample_render_3", error.Exception.Message);
        Assert.DoesNotContain(host.Infos, info => info.Contains("アイコンを書きました"));
        Assert.False(File.Exists(StampFile(options)));
        Assert.True(File.Exists(Path.Combine(DatasetFolder(options), "dataset.json")));
        Assert.True(pump.IsIdle);
        var report = ReadReport(options);
        Assert.Contains("アイコン: 書いた 0，すでにあった 0，絵が無い 0，失敗 3（途中でやめました）\r\n", report);
        Assert.Contains("Sample_Ore.png: System.InvalidOperationException: Sample_render_1\r\n", report);
    }

    // 途中でやめたアイコンは，同じ読み込みの中ではやり直さない
    [Fact]
    public void Icons_Aborted_NotRetriedInSameSession()
    {
        using var temp = new TempFolder();
        var (_, host, pump) = AlwaysFailing(temp);
        RunToIdle(pump);

        ChangeAndRun(pump, 1000);

        Assert.Equal(2, host.ReadCount);
        Assert.Equal(3, host.RenderedPaths.Count);
        Assert.Single(host.Errors);
    }

    // やめる前に例外でない 1 個があれば，その回はもうやめない（例外，例外，成功の繰り返しでは，やめない）
    [Fact]
    public void Icons_FewFailuresBeforeFirstSuccess_DoNotAbort()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.MaxConsecutiveIconFailures = 3;
        var host = new FakeHost { FailsOnCall = static call => call % 3 != 0 };
        ExportSamples.AddBuildings(host.Snapshot, 5);

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Equal(10, host.RenderedPaths.Count);
        Assert.True(File.Exists(StampFile(options)));
        Assert.Empty(host.Errors);
        Assert.Contains(IconsDone(3, 0, 0, 7), host.Infos);
    }

    // 1 個でも描けた回は，そのあと例外が何回続いても打ち切らない．残りを全部試して，印を置く
    [Fact]
    public void Icons_FailuresAfterFirstSuccess_DoNotAbort()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.MaxConsecutiveIconFailures = 3;
        var host = new FakeHost { FailsOnCall = static call => call is >= 2 and <= 5 };
        ExportSamples.AddBuildings(host.Snapshot, 1);   // アイコンは 6 個

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Equal(6, host.RenderedPaths.Count);
        Assert.Equal(ExportSamples.IconPathFor("Sample_Ore"), host.RenderedPaths[0]);
        Assert.Equal(ExportSamples.IconPathFor("Sample_Press"), host.RenderedPaths[5]);
        Assert.True(File.Exists(IconFile(options, "Sample_Ore")));
        Assert.True(File.Exists(IconFile(options, "Sample_Press")));
        Assert.True(File.Exists(StampFile(options)));
        Assert.Empty(host.Errors);
        Assert.Contains(IconsDone(2, 0, 0, 4), host.Infos);
        Assert.DoesNotContain("途中でやめました", ReadReport(options));
    }

    // 絵が無い（null）で戻ったものも「描けた」に数える
    [Fact]
    public void Icons_NullThenFailures_DoNotAbort()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.MaxConsecutiveIconFailures = 3;
        var host = new FakeHost { FailsOnCall = static call => call is >= 2 and <= 5 };
        ExportSamples.AddBuildings(host.Snapshot, 1);   // アイコンは 6 個
        host.NullPaths.Add(ExportSamples.IconPathFor("Sample_Ore"));   // 描く順の 1 個目

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Equal(6, host.RenderedPaths.Count);
        Assert.Equal(ExportSamples.IconPathFor("Sample_Ore"), host.RenderedPaths[0]);
        Assert.True(File.Exists(IconFile(options, "Sample_Press")));
        Assert.True(File.Exists(StampFile(options)));
        Assert.Empty(host.Errors);
        Assert.Contains(IconsDone(1, 0, 1, 4), host.Infos);
    }

    // 1 つが書けなくても，ほかは書く．書けないことは失敗に数える
    [Fact]
    public void Icons_WriteFails_CountsAsFailure_AndContinues()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.MaxConsecutiveIconFailures = 1;   // 書き込みの失敗は「続いた数」に入らないので，1 でもやめない
        Directory.CreateDirectory(IconFile(options, "Sample_Plate"));   // 置き先がフォルダなので，書けない
        var host = new FakeHost();

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Equal(4, IconFiles(options).Length);
        Assert.Contains(IconsDone(4, 0, 0, 1), host.Infos);
        Assert.True(File.Exists(StampFile(options)));
        Assert.Empty(host.Errors);
    }

    // 解放の変化は，静かになってから書き出す
    [Fact]
    public void UnlockChange_WaitsForQuiet()
    {
        using var temp = new TempFolder();
        var host = new FakeHost();
        var pump = new ExportPump(Options(temp), host, new InlineWorker());
        RunToIdle(pump);

        pump.NotifyUnlockChanged();
        foreach (var now in new long[] { 1000, 2000, 3000, 3999 })
        {
            pump.OnFrame(now);
        }

        Assert.Equal(1, host.ReadCount);
        pump.OnFrame(4000);
        Assert.Equal(2, host.ReadCount);
    }

    // 変化が続けて来たら，最後の変化から数え直す
    [Fact]
    public void UnlockChange_Burst_ExtendsWait()
    {
        using var temp = new TempFolder();
        var host = new FakeHost();
        var pump = new ExportPump(Options(temp), host, new InlineWorker());
        RunToIdle(pump);

        pump.NotifyUnlockChanged();
        pump.OnFrame(1000);
        pump.NotifyUnlockChanged();
        pump.OnFrame(3000);
        pump.OnFrame(5999);

        Assert.Equal(1, host.ReadCount);
        pump.OnFrame(6000);
        Assert.Equal(2, host.ReadCount);
    }

    // 解放の変化では dataset.json だけを書き直す．報告のアイコンの結果は，直前のまま
    [Fact]
    public void UnlockChange_WritesDatasetOnly()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        host.FailingPaths.Add(ExportSamples.IconPathFor("Sample_Plate"));
        var pump = new ExportPump(options, host, new InlineWorker());
        RunToIdle(pump);
        var rendered = host.RenderedPaths.Count;
        ExportSamples.AddBuildings(host.Snapshot, 1);

        pump.NotifyUnlockChanged();
        pump.OnFrame(1000);
        pump.NotifyUnlockChanged();
        pump.OnFrame(3000);
        pump.OnFrame(6000);
        RunToIdle(pump, 6000);

        Assert.Equal(rendered, host.RenderedPaths.Count);
        Assert.Equal(3, DatasetReader.Read(DatasetFolder(options)).Buildings.Length);
        var report = ReadReport(options);
        Assert.Contains("建物: 3 個\r\n", report);
        Assert.Contains("アイコン: 書いた 4，すでにあった 0，絵が無い 0，失敗 1\r\n", report);
        Assert.Contains("Sample_Plate.png: System.InvalidOperationException", report);
    }

    // 書き込みの最中に変化が来ても，読み取りは重ならず，終わったあとに 1 回だけ書き出し直す
    [Fact]
    public void UnlockChange_DuringWrite_ExportsOnceAfter()
    {
        using var temp = new TempFolder();
        var host = new FakeHost();
        var worker = new ManualWorker();
        var pump = new ExportPump(Options(temp), host, worker);
        pump.OnFrame(0);   // 読んで，書き込みを渡す（まだ動かない）

        pump.NotifyUnlockChanged();
        foreach (var now in new long[] { 1000, 4000, 10000 })
        {
            pump.OnFrame(now);
        }

        Assert.Equal(1, host.ReadCount);

        // 書き込みのあとのアイコンの仕事も ManualWorker にたまるので，「動かして，進める」を繰り返す
        for (var step = 0; step < 10; step++)
        {
            worker.RunAll();
            pump.OnFrame(11000 + step);
        }

        Assert.Equal(2, host.ReadCount);

        // そのあと時間が過ぎても，増えない
        for (var step = 1; step <= 10; step++)
        {
            worker.RunAll();
            pump.OnFrame(11000 + (step * 5000));
        }

        Assert.Equal(2, host.ReadCount);
    }

    // アイコンを書いている間に変化が来たら，アイコンを全部書いてから書き出し直す
    [Fact]
    public void UnlockChange_DuringIcons_ExportsAfterIcons()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.IconsPerFrame = 1;
        var host = new FakeHost();
        var pump = new ExportPump(options, host, new InlineWorker());
        long now = 0;
        pump.OnFrame(now);            // 読んで書く
        pump.OnFrame(now += 5000);    // アイコンの 1 個目
        Assert.Single(host.RenderedPaths);

        pump.NotifyUnlockChanged();
        for (var frame = 0; frame < 20 && host.RenderedPaths.Count < 5; frame++)
        {
            pump.OnFrame(now += 5000);
            Assert.Equal(1, host.ReadCount);
        }

        Assert.Equal(5, host.RenderedPaths.Count);
        for (var frame = 0; frame < 3; frame++)
        {
            pump.OnFrame(now += 5000);
        }

        Assert.Equal(2, host.ReadCount);
    }

    // 最初の書き出しより前の変化は，最初の書き出しに含まれる
    [Fact]
    public void UnlockChange_BeforeFirstFrame_IsCoveredByFirstExport()
    {
        using var temp = new TempFolder();
        var host = new FakeHost();
        var pump = new ExportPump(Options(temp), host, new InlineWorker());

        pump.NotifyUnlockChanged();
        RunToIdle(pump);
        foreach (var now in new long[] { 3000, 10000, 100000 })
        {
            pump.OnFrame(now);
        }

        Assert.Equal(1, host.ReadCount);
    }

    // 読めないときはログに書いてあきらめ，次の変化でやり直す．アイコンもそのときに書く
    [Fact]
    public void ReadFails_LogsAndRetriesOnNextChange()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost { ReadThrows = true };
        var pump = new ExportPump(options, host, new InlineWorker());

        Frames(pump, 10);
        pump.OnFrame(100000);

        Assert.Equal(1, host.ReadCount);
        var error = Assert.Single(host.Errors);
        Assert.Equal(ReadFailed, error.Message);
        Assert.Equal("Sample_read", error.Exception.Message);
        Assert.False(File.Exists(Path.Combine(DatasetFolder(options), "dataset.json")));

        host.ReadThrows = false;
        ChangeAndRun(pump, 200000);

        Assert.Equal(2, host.ReadCount);
        Assert.True(File.Exists(Path.Combine(DatasetFolder(options), "dataset.json")));
        Assert.Equal(5, IconFiles(options).Length);
        Assert.Single(host.Errors);
    }

    // 置き換えられないときは古いファイルが残り，次の変化で書き直せる
    [Fact]
    public void WriteFails_KeepsOldFile()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.WriteAttempts = 1;
        var host = new FakeHost();
        var pump = new ExportPump(options, host, new InlineWorker());
        RunToIdle(pump);
        var folder = DatasetFolder(options);
        var path = Path.Combine(folder, "dataset.json");
        var old = File.ReadAllBytes(path);
        ExportSamples.AddBuildings(host.Snapshot, 1);

        using (HoldOpen(path))
        {
            ChangeAndRun(pump, 1000);
        }

        Assert.Equal(WriteFailed, Assert.Single(host.Errors).Message);
        Assert.Equal(old, File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));

        ChangeAndRun(pump, 10000);

        Assert.Equal(3, DatasetReader.Read(folder).Buildings.Length);
    }

    // 1 回目が書けなければ，アイコンは次に書けた回に付ける
    [Fact]
    public void FirstWriteFails_IconsComeWithNextExport()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.WriteAttempts = 1;
        var folder = DatasetFolder(options);
        var path = Path.Combine(folder, "dataset.json");
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, "Sample_old");
        var host = new FakeHost();
        var pump = new ExportPump(options, host, new InlineWorker());

        using (HoldOpen(path))
        {
            pump.OnFrame(0);
        }

        RunToIdle(pump);

        Assert.Equal(WriteFailed, Assert.Single(host.Errors).Message);
        Assert.Empty(host.RenderedPaths);
        Assert.Equal("Sample_old", File.ReadAllText(path));

        ChangeAndRun(pump, 1000);

        Assert.Equal(2, DatasetReader.Read(folder).Buildings.Length);
        Assert.Equal(5, IconFiles(options).Length);
    }

    // 書き込みを試す回数と待ち時間は，設定のとおり
    [Fact]
    public void WriteOptions_AreUsed()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.WriteAttempts = 2;
        options.WriteRetryDelayMilliseconds = 1500;
        var host = new FakeHost();
        var pump = new ExportPump(options, host, new InlineWorker());
        RunToIdle(pump);   // 先に 1 回書いて，初回だけかかる時間（JIT）を，計る区間から外す
        var path = Path.Combine(DatasetFolder(options), "dataset.json");
        var old = File.ReadAllBytes(path);
        ExportSamples.AddBuildings(host.Snapshot, 1);
        pump.NotifyUnlockChanged();
        pump.OnFrame(1000);

        using (HoldOpen(path))
        {
            var watch = Stopwatch.StartNew();
            pump.OnFrame(4000);   // InlineWorker なので，この中で試して，あきらめる
            // 2 回なら 1500 ms を 1 回待つ．回数を無視すると（5 回）6000 ms，待ち時間を無視すると（200 ms）200 ms ほど，
            // 両方を無視すると（5 回・200 ms）800 ms ほどになり，どれもこの範囲に入らない
            Assert.InRange(watch.ElapsedMilliseconds, 1300, 3000);
        }

        pump.OnFrame(4000);   // 失敗の知らせを受ける

        Assert.Equal(WriteFailed, Assert.Single(host.Errors).Message);
        Assert.Equal(old, File.ReadAllBytes(path));
    }

    // 報告は BOM の無い UTF-8 で改行は \r\n．読み取りの注記と，数と，アイコンの結果が入る
    [Fact]
    public void Report_IsWritten()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        host.Snapshot.Notes.Add("Sample_Note: 見本の読み取りの注記");
        var pump = new ExportPump(options, host, new InlineWorker());

        pump.OnFrame(0);   // dataset.json まで

        Assert.Contains("アイコン: まだ書いていません\r\n", ReadReport(options));

        RunToIdle(pump);

        var bytes = File.ReadAllBytes(Path.Combine(DatasetFolder(options), "export-report.txt"));
        Assert.False(bytes is [0xEF, 0xBB, 0xBF, ..]);
        // かかった時間は毎回違うので，そろえてから比べる
        Assert.Equal(
            string.Join(
                "\r\n",
                "Factory Planner Export の報告",
                "時刻（UTC）: 2026-01-02T03:04:05Z",
                "ゲーム: 見本のゲーム（1.0）",
                "言語: ja-JP, en-US",
                "MOD: 2 個",
                "建物: 2 個",
                "レシピ: 2 件",
                "製品: 3 個",
                "読み取り: N ms",
                "組み立てと書き込み: N ms",
                "アイコン: 書いた 5，すでにあった 0，絵が無い 0，失敗 0",
                "",
                "[読み取りで分かったこと]",
                "Sample_Note: 見本の読み取りの注記",
                "",
                "[組み立てで分かったこと]",
                "（なし）",
                "",
                "[アイコンで分かったこと]",
                "（なし）",
                ""),
            Regex.Replace(Encoding.UTF8.GetString(bytes), @"\d+ ms", "N ms"));
    }

    // 止めたあとは，変化を知らせても，フレームを進めても，何もしない
    [Fact]
    public void Stop_DoesNothingAfter()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        var pump = new ExportPump(options, host, new InlineWorker());
        RunToIdle(pump);

        pump.Stop();
        pump.NotifyUnlockChanged();
        pump.OnFrame(1000);
        pump.OnFrame(100000);

        Assert.Equal(1, host.ReadCount);

        // 始める前に止めたら，一度も読まない
        var untouched = new FakeHost();
        var stopped = new ExportPump(options, untouched, new InlineWorker());
        stopped.Stop();
        stopped.OnFrame(0);

        Assert.Equal(0, untouched.ReadCount);
    }

    // ログが例外を出しても，OnFrame の外へ出さず，進行も止めない
    [Fact]
    public void HostInfoThrows_DoesNotEscape()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost { InfoThrows = true };

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Equal(5, IconFiles(options).Length);
        Assert.Equal(2, host.Infos.Count);   // 書き出しと，アイコン
    }

    // 本物の裏のスレッドで最後まで書ける．ゲームの側を呼ぶのは OnFrame のスレッドだけ（タイミングに依存する）
    [Fact]
    public void RealWorker_EndToEnd()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        var errors = new List<Exception>();
        using var worker = new SerialWorker(errors.Add);
        var pump = new ExportPump(options, host, worker);
        var watch = Stopwatch.StartNew();

        while (!pump.IsIdle && watch.ElapsedMilliseconds < 10_000)
        {
            pump.OnFrame(watch.ElapsedMilliseconds);
            Thread.Sleep(1);
        }

        Assert.True(pump.IsIdle, "10 秒たっても終わらない");
        Assert.True(worker.WaitUntilIdle(5000));
        Assert.Empty(errors);
        Assert.Empty(host.Errors);
        Assert.Equal(2, DatasetReader.Read(DatasetFolder(options)).Buildings.Length);
        Assert.Equal(5, IconFiles(options).Length);
        Assert.True(File.Exists(StampFile(options)));
        Assert.Contains("アイコン: 書いた 5，", ReadReport(options));
        Assert.Equal(Environment.CurrentManagedThreadId, Assert.Single(host.CallerThreads));
    }

    // ---- ここから下は，指示書の表に無い確認（進行の決まりの境目と，失敗の経路） ----

    // options，host，worker のどれかが null なら受け付けない
    [Fact]
    public void Constructor_RejectsNull()
    {
        using var temp = new TempFolder();

        Assert.Throws<ArgumentNullException>(() => new ExportPump(null!, new FakeHost(), new InlineWorker()));
        Assert.Throws<ArgumentNullException>(() => new ExportPump(Options(temp), null!, new InlineWorker()));
        Assert.Throws<ArgumentNullException>(() => new ExportPump(Options(temp), new FakeHost(), null!));
    }

    // 失敗のログが例外を出しても，OnFrame の外へ出さず，進行も止めない
    [Fact]
    public void HostErrorThrows_DoesNotEscape()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.MaxConsecutiveIconFailures = 1;
        var host = new FakeHost { ErrorThrows = true, ReadThrows = true, FailsOnCall = static _ => true };
        var pump = new ExportPump(options, host, new InlineWorker());

        pump.OnFrame(0);             // 読めない
        host.ReadThrows = false;
        ChangeAndRun(pump, 1000);    // 書けて，アイコンは途中でやめる

        Assert.Equal(2, host.Errors.Count);
        Assert.True(File.Exists(Path.Combine(DatasetFolder(options), "dataset.json")));
    }

    // 裏の係が仕事を受け付けずに例外を出しても，OnFrame の外へ出さず，次の変化でやり直す
    [Fact]
    public void WorkerPostThrows_DoesNotEscape_AndRetriesOnNextChange()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        var worker = new RefusingWorker { Refuses = true };
        var pump = new ExportPump(options, host, worker);

        Frames(pump, 10);   // 例外が外へ出れば，ここで落ちる

        Assert.Equal(1, host.ReadCount);
        var error = Assert.Single(host.Errors);
        Assert.Equal(WriteFailed, error.Message);
        Assert.Same(worker.Failure, error.Exception);   // Post の例外を受けられるのは，OnFrame の外側の受け口だけ
        Assert.True(pump.IsIdle);

        worker.Refuses = false;
        ChangeAndRun(pump, 1000);

        Assert.Equal(2, host.ReadCount);
        Assert.True(File.Exists(Path.Combine(DatasetFolder(options), "dataset.json")));
        Assert.Equal(5, IconFiles(options).Length);   // 1 回目は書けていないので，アイコンもこの回に付く
        Assert.Single(host.Errors);
    }

    // 絵が無いもの（null）も例外でない 1 個なので，そのあとはやめない
    [Fact]
    public void Icons_FewFailuresBeforeFirstNull_DoNotAbort()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.MaxConsecutiveIconFailures = 3;
        var host = new FakeHost { FailsOnCall = static call => call % 3 != 0 };
        ExportSamples.AddBuildings(host.Snapshot, 5);
        host.NullPaths.UnionWith(host.Snapshot.Products.Select(product => product.IconPath!));
        host.NullPaths.UnionWith(host.Snapshot.Buildings.Select(building => building.IconPath!));

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Equal(10, host.RenderedPaths.Count);
        Assert.Empty(host.Errors);
        Assert.Contains(IconsDone(0, 0, 3, 7), host.Infos);
    }

    // 1 フレームの数が 0 以下でも，1 個ずつ進んで終わる（終わらないと，以後の書き出しもできない）
    [Fact]
    public void Icons_ZeroPerFrame_StillFinishes()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.IconsPerFrame = 0;
        var host = new FakeHost();

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Equal(5, host.RenderedPaths.Count);
    }

    // 古い印を消せないときは絵を書き換えず，飛ばしたことをログに出す．dataset.json の書き出しは成功のまま
    [Fact]
    public void Icons_StampCannotBeCleared_SkipsIcons()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        Directory.CreateDirectory(DatasetFolder(options));
        File.WriteAllText(StampFile(options), "Sample_old_stamp");
        var host = new FakeHost();
        var pump = new ExportPump(options, host, new InlineWorker());

        using (HoldOpen(StampFile(options)))
        {
            RunToIdle(pump);
        }

        Assert.Empty(host.RenderedPaths);
        var error = Assert.Single(host.Errors);
        Assert.Contains("アイコンを書き出せませんでした", error.Message);
        Assert.IsType<IOException>(error.Exception);   // 対象を決めるところで出た例外
        Assert.Contains("書き出しました", Assert.Single(host.Infos));
        Assert.Equal("Sample_old_stamp", File.ReadAllText(StampFile(options)));
        var report = ReadReport(options);
        Assert.Contains("アイコン: まだ書いていません\r\n", report);
        Assert.Contains("icons.stamp: System.IO.IOException", report);
    }

    // 印を書けなくてもアイコンの回は終わる（次の実行で全部を描き直す）
    [Fact]
    public void Icons_StampCannotBeWritten_StillFinishes()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.WriteAttempts = 1;
        Directory.CreateDirectory(StampFile(options));   // 印の置き先がフォルダなので，書けない
        var host = new FakeHost();

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        Assert.Contains(IconsDone(5, 0, 0, 0), host.Infos);
        Assert.Empty(host.Errors);
        Assert.Contains("icons.stamp: System.", ReadReport(options));
    }

    // 描いている最中に止めたら，同じフレームでもそれ以上は描かず，印も置かない
    [Fact]
    public void Stop_WhileRenderingIcons_StopsCalling()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        var pump = new ExportPump(options, host, new InlineWorker());
        host.OnRender = pump.Stop;

        Frames(pump, 10);

        Assert.Single(host.RenderedPaths);
        Assert.False(File.Exists(StampFile(options)));
    }

    // 報告を書けなくても，書き出しは成功とする．書けなかったことは，OnFrame の中でログに書く
    [Fact]
    public void Report_CannotBeWritten_StillSucceeds()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.WriteAttempts = 1;
        Directory.CreateDirectory(Path.Combine(DatasetFolder(options), "export-report.txt"));   // 置き先がフォルダ
        var host = new FakeHost();
        var worker = new ManualWorker();
        var pump = new ExportPump(options, host, worker);

        pump.OnFrame(0);
        worker.RunAll();
        Assert.Empty(host.Errors);   // 裏の仕事からは，ホストを呼ばない

        for (var step = 0; step < 10; step++)
        {
            pump.OnFrame(0);
            worker.RunAll();
        }

        // 報告を書くたび（dataset.json の回と，アイコンの回）に 1 件
        Assert.Equal(2, host.Errors.Count);
        Assert.All(host.Errors, error =>
        {
            Assert.Equal(ReportFailed, error.Message);
            Assert.True(error.Exception is IOException or UnauthorizedAccessException);
        });
        Assert.Contains(IconsDone(5, 0, 0, 0), host.Infos);
        Assert.Equal(2, host.Infos.Count);
        Assert.True(File.Exists(Path.Combine(DatasetFolder(options), "dataset.json")));
    }

    // 止める前に裏へ渡した仕事は，そのまま済ませる
    [Fact]
    public void Stop_PendingWorkStillCompletes()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        var host = new FakeHost();
        var worker = new ManualWorker();
        var pump = new ExportPump(options, host, worker);
        pump.OnFrame(0);   // 書き込みを渡す（まだ動かない）

        pump.Stop();
        worker.RunAll();
        pump.OnFrame(1000);

        Assert.True(File.Exists(Path.Combine(DatasetFolder(options), "dataset.json")));
        Assert.Empty(host.Infos);   // 止めたあとは，知らせも受けない
        Assert.Empty(host.RenderedPaths);
    }

    // 報告に並べるアイコンの失敗は 20 件まで（数は全部数える）
    [Fact]
    public void Report_ListsAtMostTwentyIconFailures()
    {
        using var temp = new TempFolder();
        var options = Options(temp);
        options.MaxConsecutiveIconFailures = 1000;
        var host = new FakeHost { FailsOnCall = static _ => true };
        ExportSamples.AddBuildings(host.Snapshot, 25);   // アイコンは 30 個

        RunToIdle(new ExportPump(options, host, new InlineWorker()));

        var report = ReadReport(options);
        Assert.Contains("失敗 30\r\n", report);
        Assert.Equal(20, report.Split("\r\n").Count(line => line.Contains(".png: System.InvalidOperationException: ")));
    }

    private static ExportPumpOptions Options(TempFolder temp) =>
        new() { DatasetsRoot = temp.File("datasets"), UtcNow = static () => ExportedAt };

    private static string DatasetFolder(ExportPumpOptions options, string name = GameFolder) =>
        Path.Combine(options.DatasetsRoot, name);

    private static string IconFile(ExportPumpOptions options, string id) =>
        Path.Combine(DatasetFolder(options), "icons", id + ".png");

    private static string[] IconFiles(ExportPumpOptions options) =>
        Directory.GetFiles(Path.Combine(DatasetFolder(options), "icons"));

    private static string StampFile(ExportPumpOptions options) => Path.Combine(DatasetFolder(options), "icons.stamp");

    private static string ReadReport(ExportPumpOptions options) =>
        File.ReadAllText(Path.Combine(DatasetFolder(options), "export-report.txt"));

    private static string IconsDone(int written, int existing, int missing, int failed) =>
        $"FactoryPlannerExport: アイコンを書きました（書いた {written}，すでにあった {existing}，絵が無い {missing}，失敗 {failed}）";

    // 削除も置き換えも許さずに開いておく読み手
    private static FileStream HoldOpen(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    // MOD の版を変えたホスト（印が合わなくなり，全部を描き直す回になる）
    private static FakeHost ChangedModHost()
    {
        var host = new FakeHost();
        host.Snapshot.Mods[1].Version = "2.1";
        return host;
    }

    // ChangedModHost の構成の印
    private static string ChangedStamp =>
        IconStamp.Compose("1.0", [new("sample-core", "1.0"), new("sample-mod", "2.1")], ExportPumpOptions.DefaultIconMaxSide);

    // 時刻を進めずに count 回呼ぶ
    private static void Frames(ExportPump pump, int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            pump.OnFrame(0);
        }
    }

    // することが無くなるまで，時刻を進めずに呼ぶ（InlineWorker 用）
    private static void RunToIdle(ExportPump pump, long now = 0)
    {
        for (var frame = 0; frame < 100 && !pump.IsIdle; frame++)
        {
            pump.OnFrame(now);
        }

        Assert.True(pump.IsIdle, "100 回呼んでも終わらない");
    }

    // 解放の変化を知らせ，静かになる時間（既定の 3000 ms）が過ぎたことにして，終わるまで呼ぶ
    private static void ChangeAndRun(ExportPump pump, long now)
    {
        pump.NotifyUnlockChanged();
        pump.OnFrame(now);
        RunToIdle(pump, now + 3000);
    }

    // アイコンが 10 個で，描くと全部例外になる組．3 回続いたらやめる
    private static (ExportPumpOptions Options, FakeHost Host, ExportPump Pump) AlwaysFailing(TempFolder temp)
    {
        var options = Options(temp);
        options.MaxConsecutiveIconFailures = 3;
        var host = new FakeHost { FailsOnCall = static _ => true };
        ExportSamples.AddBuildings(host.Snapshot, 5);
        return (options, host, new ExportPump(options, host, new InlineWorker()));
    }
}
