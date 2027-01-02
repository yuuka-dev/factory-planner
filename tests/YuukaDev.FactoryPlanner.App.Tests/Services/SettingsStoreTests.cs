using YuukaDev.FactoryPlanner.App.Services;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class SettingsStoreTests
{
    private static readonly DateTime Now = new(2026, 1, 2, 3, 4, 5, 678);

    private static (AppPaths Paths, AppLog Log, SettingsStore Store) Create(string root)
    {
        var paths = new AppPaths(root);
        var log = new AppLog(paths, () => Now);
        return (paths, log, new SettingsStore(paths, log));
    }

    private static AppSettings LoadJson(TempFolder temp, string json)
    {
        var (paths, _, store) = Create(temp.Path);
        File.WriteAllText(paths.SettingsFile, json);
        return store.Load();
    }

    private static void AssertDefault(AppSettings settings)
    {
        Assert.Null(settings.Language);
        Assert.Null(settings.Theme);
        Assert.Null(settings.LastDatasetFolder);
        Assert.Empty(settings.RecentFiles);
        Assert.Null(settings.Window);
    }

    private static int ErrorLines(AppLog log) =>
        File.ReadAllLines(log.CurrentFile).Count(line => line.Contains("[ERROR]", StringComparison.Ordinal));

    // ファイルが無ければ，既定．ログは書かない．
    [Fact]
    public void Load_MissingFile_ReturnsDefault_NoLog()
    {
        using var temp = new TempFolder();
        var (_, log, store) = Create(temp.Path);

        AssertDefault(store.Load());
        Assert.False(File.Exists(log.CurrentFile));
    }

    // 壊れている（JSON でない・根がオブジェクトでない）ものは，既定にして，ログに 1 行書く．
    [Theory]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("")]
    [InlineData("null")]
    public void Load_BrokenJson_ReturnsDefault_AndLogs(string json)
    {
        using var temp = new TempFolder();
        var (_, log, _) = Create(temp.Path);

        AssertDefault(LoadJson(temp, json));
        Assert.Equal(1, ErrorLines(log));
    }

    // 型の違う項目は，その項目だけ既定にする．
    [Fact]
    public void Load_WrongTypes_FallBackPerField()
    {
        using var temp = new TempFolder();

        var settings = LoadJson(temp, """{"language":5,"lastDatasetFolder":"C:\\d","recentFiles":"x","window":{"left":"a"}}""");

        Assert.Null(settings.Language);
        Assert.Equal(@"C:\d", settings.LastDatasetFolder);
        Assert.Empty(settings.RecentFiles);
        Assert.Null(settings.Window);
    }

    // 知らない言語は，既定．
    [Fact]
    public void Load_UnknownLanguage_IsNull()
    {
        using var temp = new TempFolder();

        Assert.Null(LoadJson(temp, """{"language":"xx"}""").Language);
    }

    // 対応している言語は，そのまま読む．
    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    [InlineData("fr")]
    [InlineData("zh-Hans")]
    public void Load_KnownLanguage_IsKept(string code)
    {
        using var temp = new TempFolder();

        Assert.Equal(code, LoadJson(temp, $$"""{"language":"{{code}}"}""").Language);
    }

    // テーマは，一覧にある ID だけを覚える（大文字・小文字は区別せず，一覧の書き方にそろえる）．ほかは，決めていない扱い．
    [Theory]
    [InlineData("\"jirai\"", "jirai")]
    [InlineData("\"Menhera-Pink\"", "menhera-pink")]
    [InlineData("\"neon\"", null)]
    [InlineData("\"\"", null)]
    [InlineData("3", null)]
    [InlineData("null", null)]
    public void Load_Theme_KeepsOnlyKnownIds(string json, string? expected)
    {
        using var temp = new TempFolder();

        Assert.Equal(expected, LoadJson(temp, $$"""{"theme":{{json}}}""").Theme);
    }

    // 最近開いたファイルは，文字列でないものと空を除き，重なりは最初のものを残して，10 件まで．
    [Fact]
    public void Load_RecentFiles_DropsJunk_Dedups_KeepsTen()
    {
        using var temp = new TempFolder();

        var settings = LoadJson(temp, """{"recentFiles":["a",5,"","A","b","c","d","e","f","g","h","i","j","k","l","m"]}""");

        string[] expected = ["a", "b", "c", "d", "e", "f", "g", "h", "i", "j"];
        Assert.Equal(expected, settings.RecentFiles);
    }

    // 窓の値がおかしければ，窓だけを既定にする．
    [Theory]
    [InlineData("""{"left":1,"top":2,"width":0,"height":800}""")]
    [InlineData("""{"left":1,"top":2,"width":800,"height":-5}""")]
    [InlineData("""{"left":1,"top":2,"width":1e999,"height":800}""")]
    [InlineData("""{"left":1,"top":2,"width":800}""")]
    [InlineData("""{"left":"1","top":2,"width":800,"height":800}""")]
    public void Load_Window_InvalidIsNull(string window)
    {
        using var temp = new TempFolder();

        var settings = LoadJson(temp, $$"""{"language":"en","window":{{window}}}""");

        Assert.Null(settings.Window);
        Assert.Equal("en", settings.Language);
    }

    // 大きさの境目は 200（ちょうどは使う）．
    [Theory]
    [InlineData("200", true)]
    [InlineData("199.9", false)]
    public void Load_Window_SizeEdge(string size, bool kept)
    {
        using var temp = new TempFolder();

        var settings = LoadJson(temp, $$$"""{"window":{"left":0,"top":0,"width":{{{size}}},"height":{{{size}}}}}""");

        Assert.Equal(kept, settings.Window is not null);
    }

    // maximized が無い・真偽値でないときは，false（窓の位置と大きさは使う）．
    [Theory]
    [InlineData("")]
    [InlineData(""","maximized":"yes" """)]
    public void Load_Window_MaximizedNotBool_IsFalse(string maximized)
    {
        using var temp = new TempFolder();

        var settings = LoadJson(temp, $$$"""{"window":{"left":1,"top":2,"width":800,"height":600{{{maximized}}}}}""");

        Assert.Equal(new WindowPlacement(1, 2, 800, 600, false), settings.Window);
    }

    // 決まった形のファイルを，全部の項目で読める（項目の名前を固定する）．
    [Fact]
    public void Load_DocumentedShape_ReadsEveryField()
    {
        using var temp = new TempFolder();

        var settings = LoadJson(temp, """
            {
              "language": "ja",
              "theme": "white",
              "lastDatasetFolder": "C:\\Users\\someone\\AppData\\Local\\FactoryPlanner\\datasets\\Sample",
              "recentFiles": ["C:\\plans\\a.fplan"],
              "window": { "left": 100, "top": 80, "width": 1400, "height": 860, "maximized": true }
            }
            """);

        Assert.Equal("ja", settings.Language);
        Assert.Equal("white", settings.Theme);
        Assert.Equal(@"C:\Users\someone\AppData\Local\FactoryPlanner\datasets\Sample", settings.LastDatasetFolder);
        string[] files = [@"C:\plans\a.fplan"];
        Assert.Equal(files, settings.RecentFiles);
        Assert.Equal(new WindowPlacement(100, 80, 1400, 860, true), settings.Window);
    }

    // 文字にできない \u 書きは，その項目だけ既定にする（例外を出さない）．
    [Fact]
    public void Load_InvalidSurrogate_FallsBackPerField()
    {
        using var temp = new TempFolder();

        var settings = LoadJson(temp, """{"language":"ja","lastDatasetFolder":"\ud800","recentFiles":["\udc00","a"]}""");

        Assert.Equal("ja", settings.Language);
        Assert.Null(settings.LastDatasetFolder);
        string[] files = ["a"];
        Assert.Equal(files, settings.RecentFiles);
    }

    // 保存して読むと，同じ中身になる．
    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        using var temp = new TempFolder();
        var (_, _, store) = Create(temp.Path);
        var saved = new AppSettings(
            "en",
            @"C:\データ\Sample",
            [@"C:\plans\b.fplan", @"C:\plans\a.fplan", @"C:\plans\c.fplan"],
            new WindowPlacement(100.5, -80, 1400, 860, true))
        {
            Theme = "menhera-pink",
        };

        store.Save(saved);
        var loaded = store.Load();

        Assert.Equal(saved.Language, loaded.Language);
        Assert.Equal(saved.Theme, loaded.Theme);
        Assert.Equal(saved.LastDatasetFolder, loaded.LastDatasetFolder);
        Assert.Equal(saved.RecentFiles, loaded.RecentFiles);
        Assert.Equal(saved.Window, loaded.Window);
    }

    // 窓の値が有限でないとき（まだ出していない窓の NaN など）は，窓の項目だけを書かない．ほかの項目は保存する．
    [Theory]
    [InlineData(double.NaN, 80, 1400, 860)]
    [InlineData(100, double.PositiveInfinity, 1400, 860)]
    [InlineData(100, 80, double.NaN, 860)]
    [InlineData(100, 80, 1400, double.NegativeInfinity)]
    public void Save_NonFiniteWindow_DropsOnlyTheWindow(double left, double top, double width, double height)
    {
        using var temp = new TempFolder();
        var (paths, log, store) = Create(temp.Path);
        var saved = new AppSettings("en", @"C:\data\Sample", [@"C:\plans\a.fplan"], new WindowPlacement(left, top, width, height, false));

        store.Save(saved);
        var loaded = store.Load();

        Assert.Equal("en", loaded.Language);
        Assert.Equal(saved.LastDatasetFolder, loaded.LastDatasetFolder);
        Assert.Equal(saved.RecentFiles, loaded.RecentFiles);
        Assert.Null(loaded.Window);
        Assert.False(File.Exists(log.CurrentFile));
        Assert.False(File.Exists(paths.SettingsFile + ".tmp"));
    }

    // 2 回目の保存は，前のファイルを置き換える．
    [Fact]
    public void Save_ReplacesExistingFile()
    {
        using var temp = new TempFolder();
        var (paths, _, store) = Create(temp.Path);

        store.Save(AppSettings.Default with { Language = "ja" });
        store.Save(AppSettings.Default with { Language = "en" });

        Assert.Equal("en", store.Load().Language);
        Assert.False(File.Exists(paths.SettingsFile + ".tmp"));
    }

    // 根のフォルダが無ければ作る．BOM は付けない．一時ファイルは残らない．
    [Fact]
    public void Save_CreatesRootFolder_NoBom_NoTempLeft()
    {
        using var temp = new TempFolder();
        var (paths, _, store) = Create(temp.File("not-yet"));

        store.Save(AppSettings.Default);

        Assert.True(File.Exists(paths.SettingsFile));
        Assert.Equal((byte)'{', File.ReadAllBytes(paths.SettingsFile)[0]);
        Assert.False(File.Exists(paths.SettingsFile + ".tmp"));
    }

    // 保存に失敗しても，例外を出さず，ログに書く．
    [Fact]
    public void Save_Failure_DoesNotThrow_AndLogs()
    {
        using var temp = new TempFolder();
        var (paths, log, store) = Create(temp.Path);
        Directory.CreateDirectory(paths.SettingsFile);

        store.Save(AppSettings.Default);

        Assert.Equal(1, ErrorLines(log));
        Assert.False(File.Exists(paths.SettingsFile + ".tmp"));
    }

    // ほかが開いていて読めないときは，既定．
    [Fact]
    public void Load_FileLocked_ReturnsDefault()
    {
        using var temp = new TempFolder();
        var (paths, log, store) = Create(temp.Path);
        File.WriteAllText(paths.SettingsFile, """{"language":"en"}""");

        using var locked = new FileStream(paths.SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        AssertDefault(store.Load());
        Assert.Equal(1, ErrorLines(log));
    }
}
