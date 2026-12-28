namespace YuukaDev.FactoryPlanner.Core.Tests;

public class IconStampTests
{
    // 版と長辺と，ID の順に並べた MOD を，改行でつなぐ
    [Fact]
    public void Compose_Format() =>
        Assert.Equal(
            "factory-planner-icons 1\nside 128\ngame 1.0\nmod a 1\nmod b 2",
            IconStamp.Compose("1.0", [Mod("b", "2"), Mod("a", "1")], 128));

    // MOD を渡す順は，結果に関係しない
    [Fact]
    public void Compose_IgnoresModOrder() =>
        Assert.Equal(
            IconStamp.Compose("1.0", [Mod("a", "1"), Mod("b", "2")], 128),
            IconStamp.Compose("1.0", [Mod("b", "2"), Mod("a", "1")], 128));

    // ゲームの版，MOD の版，長辺のどれを変えても，違う印になる
    [Fact]
    public void Compose_DiffersByVersionAndSide()
    {
        var stamp = IconStamp.Compose("1.0", [Mod("a", "1")], 128);

        Assert.NotEqual(stamp, IconStamp.Compose("1.1", [Mod("a", "1")], 128));
        Assert.NotEqual(stamp, IconStamp.Compose("1.0", [Mod("a", "2")], 128));
        Assert.NotEqual(stamp, IconStamp.Compose("1.0", [Mod("a", "1")], 256));
    }

    // 印のファイルが無い，フォルダが無いときは，一致しない
    [Fact]
    public void Matches_NoFile_IsFalse()
    {
        using var temp = new TempFolder();
        var stamp = IconStamp.Compose("1.0", [Mod("a", "1")], 128);

        Assert.False(IconStamp.Matches(temp.Path, stamp));
        Assert.False(IconStamp.Matches(temp.File("nothing"), stamp));
    }

    // 印のファイルが読めないときは，例外にせず，一致しないとする
    [Fact]
    public void Matches_Unreadable_IsFalse()
    {
        using var temp = new TempFolder();
        var stamp = IconStamp.Compose("1.0", [Mod("a", "1")], 128);
        IconStamp.Write(temp.Path, stamp);

        using var locked = new FileStream(temp.File("icons.stamp"), FileMode.Open, FileAccess.Read, FileShare.None);

        Assert.False(IconStamp.Matches(temp.Path, stamp));
    }

    // 書いた印とは一致し，違う印とは一致しない
    [Fact]
    public void Write_ThenMatches()
    {
        using var temp = new TempFolder();
        var stamp = IconStamp.Compose("1.0", [Mod("a", "1")], 128);

        IconStamp.Write(temp.Path, stamp);

        Assert.True(IconStamp.Matches(temp.Path, stamp));
        Assert.False(IconStamp.Matches(temp.Path, IconStamp.Compose("1.1", [Mod("a", "1")], 128)));
    }

    // 消したあとは一致しない．無いものを消しても，何も起きない
    [Fact]
    public void Clear_RemovesStamp()
    {
        using var temp = new TempFolder();
        var stamp = IconStamp.Compose("1.0", [Mod("a", "1")], 128);
        IconStamp.Write(temp.Path, stamp);

        IconStamp.Clear(temp.Path);

        Assert.False(IconStamp.Matches(temp.Path, stamp));
        IconStamp.Clear(temp.Path);
        IconStamp.Clear(temp.File("nothing"));
    }

    // MOD の ID と版の組
    private static KeyValuePair<string, string> Mod(string id, string version) => new(id, version);
}
