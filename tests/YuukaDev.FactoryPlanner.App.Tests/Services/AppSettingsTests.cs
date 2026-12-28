using YuukaDev.FactoryPlanner.App.Services;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class AppSettingsTests
{
    private static readonly Rect Screen = new(0, 0, 1920, 1080);

    private static WindowPlacement Window(double left, double top, double width = 1400, double height = 860) =>
        new(left, top, width, height, false);

    // 足したファイルは，フルパスにして先頭に置く．
    [Fact]
    public void WithRecentFile_PutsNewestFirst()
    {
        var settings = AppSettings.Default.WithRecentFile("a").WithRecentFile("b");

        string[] expected = [Path.GetFullPath("b"), Path.GetFullPath("a")];
        Assert.Equal(expected, settings.RecentFiles);
    }

    // 大文字・小文字が違っても同じファイル．新しい書き方が先頭に来る．
    [Fact]
    public void WithRecentFile_SameFileDifferentCase_MovesToFront()
    {
        var settings = AppSettings.Default
            .WithRecentFile(@"C:\x\a.fplan")
            .WithRecentFile("b")
            .WithRecentFile(@"c:\X\A.FPLAN");

        string[] expected = [@"c:\X\A.FPLAN", Path.GetFullPath("b")];
        Assert.Equal(expected, settings.RecentFiles);
    }

    // 残すのは，新しい 10 件．
    [Fact]
    public void WithRecentFile_KeepsTen()
    {
        var settings = Enumerable.Range(1, 12)
            .Aggregate(AppSettings.Default, (current, i) => current.WithRecentFile($@"C:\plans\{i}.fplan"));

        Assert.Equal(Enumerable.Range(3, 10).Reverse().Select(i => $@"C:\plans\{i}.fplan"), settings.RecentFiles);
    }

    // 消すときも，大文字・小文字を区別しない．
    [Fact]
    public void WithoutRecentFile_Removes_CaseInsensitive()
    {
        var settings = AppSettings.Default.WithRecentFile(@"C:\x\a.fplan").WithoutRecentFile(@"C:\X\A.FPLAN");

        Assert.Empty(settings.RecentFiles);
    }

    // パスとして読めない文字があるものも，同じ文字で外せる．例外を出さない．
    [Fact]
    public void WithoutRecentFile_UnusablePath_DoesNotThrow()
    {
        var settings = AppSettings.Default with { RecentFiles = ["C:\\x\\a\0b.fplan"] };

        var removed = settings.WithoutRecentFile("C:\\x\\a\0b.fplan");

        Assert.Empty(removed.RecentFiles);
    }

    // 画面の中にある窓は，そのまま．
    [Fact]
    public void FitTo_InsideScreen_IsUnchanged()
    {
        var window = Window(100, 80);

        Assert.Equal(window, window.FitTo(Screen));
    }

    // 見えている部分が 100 × 100 に満たなければ，使わない．
    [Theory]
    [InlineData(5000, 80)]
    [InlineData(-1350, 80)]
    [InlineData(100, 1030)]
    public void FitTo_OffScreen_IsNull(double left, double top)
    {
        Assert.Null(Window(left, top).FitTo(Screen));
    }

    // 一部でも 100 × 100 以上見えていれば，そのまま．
    [Fact]
    public void FitTo_PartlyVisible_IsKept()
    {
        var window = Window(-1200, 80);

        Assert.Equal(window, window.FitTo(Screen));
    }

    // 見えている部分の境目は，幅も高さもちょうど 100（4 つの辺のそれぞれ）．
    [Theory]
    [InlineData(-1300, 80, true)]
    [InlineData(-1301, 80, false)]
    [InlineData(1820, 80, true)]
    [InlineData(1821, 80, false)]
    [InlineData(100, -760, true)]
    [InlineData(100, -761, false)]
    [InlineData(100, 980, true)]
    [InlineData(100, 981, false)]
    public void FitTo_VisibleEdge(double left, double top, bool kept)
    {
        Assert.Equal(kept, Window(left, top).FitTo(Screen) is not null);
    }

    // 画面より大きい窓は，画面の大きさまで縮める．
    [Fact]
    public void FitTo_LargerThanScreen_Shrinks()
    {
        var fitted = Window(0, 0, 3000, 2000).FitTo(new Rect(0, 0, 1280, 720));

        Assert.NotNull(fitted);
        Assert.Equal(1280, fitted.Width);
        Assert.Equal(720, fitted.Height);
    }

    // 縮めると画面の外になる窓は，使わない（画面の外に開かない）．
    [Fact]
    public void FitTo_LargerThanScreen_OffScreenAfterShrink_IsNull()
    {
        Assert.Null(Window(-2000, 0, 3000, 2000).FitTo(new Rect(0, 0, 1280, 720)));
    }

    // 上にはみ出した窓は，上端を画面の上端に合わせる（タイトルバーが画面の外だと，マウスで動かせない）．
    [Fact]
    public void FitTo_AboveTheScreen_MovesDownToTheTop()
    {
        Assert.Equal(Window(100, 0), Window(100, -760).FitTo(Screen));
    }

    // 上に別の画面があるとき（画面の上端が負）は，その中にある窓を動かさない．
    [Fact]
    public void FitTo_MonitorAbove_IsKept()
    {
        var window = Window(100, -500);

        Assert.Equal(window, window.FitTo(new Rect(0, -1080, 1920, 2160)));
    }

    // 左にある 2 台目の画面の窓は，そのまま．
    [Fact]
    public void FitTo_SecondMonitorOnTheLeft_IsKept()
    {
        var window = Window(-1800, 100);

        Assert.Equal(window, window.FitTo(new Rect(-1920, 0, 3840, 1080)));
    }
}
