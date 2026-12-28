using YuukaDev.FactoryPlanner.App.Services;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class IconCacheTests
{
    private const string Ore = "Sample_Ore.png";
    private const string Fuel = "Sample_Fuel.png";
    private const string Melt = "Sample_Melt.png";

    private static string SampleIcon(string name) => Path.Combine(SampleData.Folder, "icons", name);

    // 見本の絵を一時フォルダへ写して使う（書き換えてもよいように）．
    private static string CopyIcon(TempFolder temp, string name)
    {
        var target = temp.File(name);
        File.Copy(SampleIcon(name), target, overwrite: true);
        return target;
    }

    // 同じパスには，同じ凍らせた画像を返す．
    [Fact]
    public void Get_ReturnsFrozenImage_AndRemembers() => Sta.Run(() =>
    {
        using var temp = new TempFolder();
        var cache = new IconCache();
        var path = CopyIcon(temp, Ore);

        var first = cache.Get(path);
        var second = cache.Get(path);

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.True(first.IsFrozen);
        Assert.Equal(1, cache.Count);
    });

    // 読んだファイルは，あとで消せる・置き換えられる．
    [Fact]
    public void Get_DoesNotHoldFile() => Sta.Run(() =>
    {
        using var temp = new TempFolder();
        var cache = new IconCache();
        var removed = CopyIcon(temp, Ore);
        var replaced = CopyIcon(temp, Fuel);
        var other = CopyIcon(temp, Melt);
        Assert.NotNull(cache.Get(removed));
        Assert.NotNull(cache.Get(replaced));

        File.Delete(removed);
        File.Move(other, replaced, overwrite: true);

        Assert.False(File.Exists(removed));
        Assert.Equal(File.ReadAllBytes(SampleIcon(Melt)), File.ReadAllBytes(replaced));
    });

    // 書き出す側が開いたままでも，読める．
    [Fact]
    public void Get_WhileWriterHasItOpen_StillReads() => Sta.Run(() =>
    {
        using var temp = new TempFolder();
        var path = CopyIcon(temp, Ore);
        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        Assert.NotNull(new IconCache().Get(path));
    });

    // 無いもの・絵でないもの・空のファイルは null．
    [Theory]
    [InlineData("missing")]
    [InlineData("text")]
    [InlineData("empty")]
    public void Get_MissingOrNotAnImage_IsNull(string kind) => Sta.Run(() =>
    {
        using var temp = new TempFolder();
        var path = temp.File("x.png");
        if (kind == "text")
        {
            File.WriteAllText(path, "これは絵ではない");
        }
        else if (kind == "empty")
        {
            File.WriteAllBytes(path, []);
        }

        Assert.Null(new IconCache().Get(path));
    });

    // パスが無ければ null で，覚えない．
    [Fact]
    public void Get_NullOrEmpty_IsNull_NotRemembered() => Sta.Run(() =>
    {
        var cache = new IconCache();

        Assert.Null(cache.Get(null));
        Assert.Null(cache.Get(""));
        Assert.Equal(0, cache.Count);
    });

    // 読めなかったことも覚える（忘れるまで，読み直さない）．
    [Fact]
    public void Get_Failure_IsRemembered_UntilClear() => Sta.Run(() =>
    {
        using var temp = new TempFolder();
        var cache = new IconCache();
        var path = temp.File(Ore);
        Assert.Null(cache.Get(path));
        File.Copy(SampleIcon(Ore), path);

        Assert.Null(cache.Get(path));
        Assert.Equal(1, cache.Count);
        cache.Clear();
        Assert.NotNull(cache.Get(path));
    });

    // 忘れたあとは，ファイルを読み直す．
    [Fact]
    public void Clear_ForgetsImages() => Sta.Run(() =>
    {
        using var temp = new TempFolder();
        var cache = new IconCache();
        var path = CopyIcon(temp, Ore);
        var first = cache.Get(path);
        File.Copy(SampleIcon(Fuel), path, overwrite: true);

        cache.Clear();
        var second = cache.Get(path);

        Assert.NotNull(second);
        Assert.NotSame(first, second);
        Assert.Equal(1, cache.Count);
    });

    // パスの大文字・小文字は区別しない．
    [Fact]
    public void Get_PathCaseDoesNotMatter() => Sta.Run(() =>
    {
        using var temp = new TempFolder();
        var cache = new IconCache();
        var path = CopyIcon(temp, Ore);

        var first = cache.Get(path.ToLowerInvariant());
        var second = cache.Get(path.ToUpperInvariant());

        Assert.NotNull(first);
        Assert.Same(first, second);
    });
}
