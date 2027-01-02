using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>
/// 取り込みのフォルダの見張り（<see cref="ImportWatcher"/>）．置き場所の根は一時フォルダ．
/// 知らせは，作ったスレッドに戻るので，ディスパッチャを回して待つ．
/// </summary>
public sealed class ImportWatcherTests : IDisposable
{
    // 知らせが来ないことを確かめるときに待つ時間（まとめる時間の 3 倍より長く）
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(1000);

    private readonly TempFolder _temp = new();
    private readonly AppPaths _paths;
    private readonly AppLog _log;

    public ImportWatcherTests()
    {
        _paths = new AppPaths(_temp.Path);
        _log = new AppLog(_paths, () => new DateTime(2027, 1, 2, 12, 0, 0));
    }

    public void Dispose() => _temp.Dispose();

    private string Dataset => Path.Combine(_paths.DatasetsRoot, "A-factory");

    // ファイルを置くと，作ったスレッドで Changed が出る．続けて 3 つ置いても，1〜3 回にまとまる．
    [Fact]
    public void Files_RaiseChanged_OnTheCreatingThread() => Sta.Run(() =>
    {
        Directory.CreateDirectory(_paths.DatasetsRoot);
        var threads = new List<int>();
        using var watcher = new ImportWatcher(_paths.DatasetsRoot, _log);
        watcher.Changed += () => threads.Add(Environment.CurrentManagedThreadId);

        ImportFiles.Write(Dataset, "a.json", ImportFiles.Chain());
        Assert.True(Pump.Until(() => threads.Count > 0));
        Pump.For(Quiet);
        Assert.Equal([Environment.CurrentManagedThreadId], threads);

        threads.Clear();
        ImportFiles.Write(Dataset, "b.json", ImportFiles.Chain());
        ImportFiles.Write(Dataset, "c.json", ImportFiles.Chain());
        ImportFiles.Write(Dataset, "d.json", ImportFiles.Chain());
        Assert.True(Pump.Until(() => threads.Count > 0));
        Pump.For(Quiet);

        Assert.InRange(threads.Count, 1, 3);
        Assert.All(threads, id => Assert.Equal(Environment.CurrentManagedThreadId, id));
    });

    // 取り込みでないもの（データの書き出し，done への移動，よけた .bad，書きかけ）では，知らせない．
    [Fact]
    public void OtherFiles_DoNotRaiseChanged() => Sta.Run(() =>
    {
        var imports = Path.Combine(Dataset, FactoryImportFields.ImportsFolder);
        var done = Path.Combine(imports, FactoryImportFields.DoneFolder);
        Directory.CreateDirectory(done);
        var existing = Path.Combine(imports, "old.json");
        File.WriteAllText(existing, "{}");
        var raised = 0;
        using var watcher = new ImportWatcher(_paths.DatasetsRoot, _log);
        watcher.Changed += () => raised++;

        File.WriteAllText(Path.Combine(Dataset, DatasetFields.FileName), "{}");
        File.Move(existing, Path.Combine(done, "old.json"));
        File.WriteAllText(Path.Combine(imports, "x.json.bad"), "{}");
        File.WriteAllText(Path.Combine(imports, "y.json.tmp"), "{}");
        Pump.For(Quiet);

        Assert.Equal(0, raised);
    });

    // datasets が無ければ，何もしない（作らない）．できたあとの Ensure で，見張り始める．
    [Fact]
    public void NoDatasetsFolder_CreatesNothing_UntilEnsure() => Sta.Run(() =>
    {
        var raised = 0;
        using var watcher = new ImportWatcher(_paths.DatasetsRoot, _log);
        watcher.Changed += () => raised++;

        watcher.Ensure();
        Assert.False(Directory.Exists(_paths.DatasetsRoot));

        Directory.CreateDirectory(_paths.DatasetsRoot);
        watcher.Ensure();
        ImportFiles.Write(Dataset, "a.json", ImportFiles.Chain());

        Assert.True(Pump.Until(() => raised > 0));
    });

    // 見張っている間にフォルダが消えても，落ちない．作り直されたあとの Ensure で，また知らせる．
    [Fact]
    public void FolderDeletedWhileWatching_ResumesAfterEnsure() => Sta.Run(() =>
    {
        Directory.CreateDirectory(Dataset);
        var raised = 0;
        using var watcher = new ImportWatcher(_paths.DatasetsRoot, _log);
        watcher.Changed += () => raised++;

        Directory.Delete(_paths.DatasetsRoot, recursive: true);
        Pump.For(Quiet);
        watcher.Ensure();
        Directory.CreateDirectory(_paths.DatasetsRoot);
        watcher.Ensure();
        raised = 0;
        ImportFiles.Write(Dataset, "a.json", ImportFiles.Chain());

        Assert.True(Pump.Until(() => raised > 0));
    });

    // Retry は，少し置いて 1 回知らせる．
    [Fact]
    public void Retry_RaisesChangedLater() => Sta.Run(() =>
    {
        var raised = 0;
        using var watcher = new ImportWatcher(_paths.DatasetsRoot, _log);
        watcher.Changed += () => raised++;

        watcher.Retry();
        Assert.Equal(0, raised);

        Assert.True(Pump.Until(() => raised > 0));
        Pump.For(Quiet);
        Assert.Equal(1, raised);
    });

    // Dispose のあとは，まとめている途中のものも，知らせない．
    [Fact]
    public void Dispose_StopsNotifications() => Sta.Run(() =>
    {
        Directory.CreateDirectory(_paths.DatasetsRoot);
        var raised = 0;
        var watcher = new ImportWatcher(_paths.DatasetsRoot, _log);
        watcher.Changed += () => raised++;
        ImportFiles.Write(Dataset, "a.json", ImportFiles.Chain());

        watcher.Dispose();
        ImportFiles.Write(Dataset, "b.json", ImportFiles.Chain());
        watcher.Retry();
        watcher.Ensure();
        watcher.Dispose();
        Pump.For(Quiet);

        Assert.Equal(0, raised);
    });

    // 知らせを受けた側の例外は，画面のスレッドへ出さず，ログに書く．
    [Fact]
    public void ExceptionFromChanged_IsLogged_NotThrown() => Sta.Run(() =>
    {
        var raised = 0;
        using var watcher = new ImportWatcher(_paths.DatasetsRoot, _log);
        watcher.Changed += () =>
        {
            raised++;
            throw new InvalidOperationException("Sample_Failure");
        };

        watcher.Retry();

        Assert.True(Pump.Until(() => raised > 0));
        Assert.Contains("Sample_Failure", File.ReadAllText(_log.CurrentFile), StringComparison.Ordinal);
    });
}
