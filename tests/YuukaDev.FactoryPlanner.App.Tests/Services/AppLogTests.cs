using System.Text;
using YuukaDev.FactoryPlanner.App.Services;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class AppLogTests
{
    private static readonly DateTime Now = new(2026, 1, 2, 3, 4, 5, 678);

    private static AppLog Create(TempFolder temp) => new(new AppPaths(temp.Path), () => Now);

    // 1 行は，時刻と種類と文．改行は \r\n で，BOM は付けない．
    [Fact]
    public void Info_WritesLineWithTimeAndLevel()
    {
        using var temp = new TempFolder();
        var paths = new AppPaths(temp.Path);
        var log = Create(temp);

        log.Info("始めました");

        var file = Path.Combine(paths.LogsFolder, "app-20260102.log");
        Assert.Equal(file, log.CurrentFile);
        Assert.Equal(Encoding.UTF8.GetBytes("2026-01-02 03:04:05.678 [INFO] 始めました\r\n"), File.ReadAllBytes(file));
    }

    // 例外があれば，次の行から中身を書く．
    [Fact]
    public void Error_WritesExceptionText()
    {
        using var temp = new TempFolder();
        var log = Create(temp);

        log.Error("失敗", new InvalidOperationException("理由"));

        var lines = File.ReadAllLines(log.CurrentFile);
        Assert.Equal("2026-01-02 03:04:05.678 [ERROR] 失敗", lines[0]);
        Assert.Contains("System.InvalidOperationException: 理由", lines[1]);
    }

    // 追記する．
    [Fact]
    public void Write_Appends()
    {
        using var temp = new TempFolder();
        var log = Create(temp);

        log.Info("1");
        log.Info("2");

        Assert.Equal(2, File.ReadAllLines(log.CurrentFile).Length);
    }

    // 書けない（ログのフォルダの場所がファイル）でも，例外を出さない．
    [Fact]
    public void Write_FolderIsAFile_DoesNotThrow()
    {
        using var temp = new TempFolder();
        var paths = new AppPaths(temp.Path);
        File.WriteAllText(paths.LogsFolder, "x");
        var log = Create(temp);

        log.Info("a");
        log.Error("b", new InvalidOperationException("理由"));

        Assert.Equal("x", File.ReadAllText(paths.LogsFolder));
    }

    // 最初に書くときに，今日のものを含めて 10 個になるまで，古い順に消す．
    [Fact]
    public void FirstWrite_KeepsNewestTenFiles()
    {
        using var temp = new TempFolder();
        var paths = new AppPaths(temp.Path);
        Directory.CreateDirectory(paths.LogsFolder);
        for (var day = 1; day <= 12; day++)
        {
            File.WriteAllText(Path.Combine(paths.LogsFolder, $"app-202501{day:00}.log"), "x");
        }

        Create(temp).Info("a");

        string[] expected = [.. Enumerable.Range(4, 9).Select(day => $"app-202501{day:00}.log"), "app-20260102.log"];
        Assert.Equal(expected, Directory.GetFiles(paths.LogsFolder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    // 時計が戻っていて，今日より新しい名前のものがあっても，今日のログは消さない．
    [Fact]
    public void FirstWrite_KeepsTodayEvenWhenOtherNamesAreNewer()
    {
        using var temp = new TempFolder();
        var paths = new AppPaths(temp.Path);
        Directory.CreateDirectory(paths.LogsFolder);
        for (var day = 1; day <= 10; day++)
        {
            File.WriteAllText(Path.Combine(paths.LogsFolder, $"app-202701{day:00}.log"), "x");
        }

        File.WriteAllText(Path.Combine(paths.LogsFolder, "app-20260102.log"), "前の行\r\n");

        Create(temp).Info("a");

        Assert.Equal(2, File.ReadAllLines(Path.Combine(paths.LogsFolder, "app-20260102.log")).Length);
        Assert.Equal(AppLog.MaxFiles, Directory.GetFiles(paths.LogsFolder).Length);
        Assert.False(File.Exists(Path.Combine(paths.LogsFolder, "app-20270101.log")));
    }

    // どのスレッドから呼んでも，行は消えない．
    [Fact]
    public void Write_FromManyThreads_KeepsEveryLine()
    {
        using var temp = new TempFolder();
        var log = Create(temp);

        Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => log.Info($"行 {i}"));

        Assert.Equal(200, File.ReadAllLines(log.CurrentFile).Length);
    }
}
