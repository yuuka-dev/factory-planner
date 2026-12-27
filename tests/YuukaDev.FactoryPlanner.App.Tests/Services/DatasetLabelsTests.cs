using YuukaDev.FactoryPlanner.App.Localization;
using YuukaDev.FactoryPlanner.App.Services;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class DatasetLabelsTests
{
    // 時差は，テストを動かす PC に左右されないように決める
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(9), "t", "t");

    private static readonly DateTimeOffset Exported = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static DatasetChoice Ok(string gameName, int mods, DateTimeOffset? exported, string folder = "folder", bool isSample = false) =>
        new(Path.Combine(@"C:\datasets", folder), gameName, mods, exported, DatasetEntryStatus.Ok, isSample);

    // 読めなかったものは，ゲームの名前がフォルダの名前で，MOD の数は 0，時刻は無い
    private static DatasetChoice Unusable(string folder, DatasetEntryStatus status) =>
        new(Path.Combine(@"C:\datasets", folder), folder, 0, null, status, false);

    private static string Label(DatasetChoice choice, UiLanguage language = UiLanguage.Japanese) =>
        DatasetLabels.For(choice, new Loc(language), Zone);

    // ゲーム名と，MOD の数と，その時差での書き出した時刻を出す．
    [Theory]
    [InlineData(UiLanguage.Japanese, "見本の工場（MOD 1・1/1 09:00 書き出し）")]
    [InlineData(UiLanguage.English, "見本の工場 (mods: 1, exported 1/1 09:00)")]
    public void Ok_ShowsNameModsAndLocalTime(UiLanguage language, string expected)
    {
        Assert.Equal(expected, Label(Ok("見本の工場", 1, Exported), language));
    }

    // 時刻が分からなければ，出さない．
    [Theory]
    [InlineData(UiLanguage.Japanese, "見本の工場（MOD 1）")]
    [InlineData(UiLanguage.English, "見本の工場 (mods: 1)")]
    public void Ok_NoTime(UiLanguage language, string expected)
    {
        Assert.Equal(expected, Label(Ok("見本の工場", 1, null), language));
    }

    // 古い形式．
    [Fact]
    public void TooOld()
    {
        Assert.Equal("old-one（形式が古い．ゲームで読み込み直す）", Label(Unusable("old-one", DatasetEntryStatus.TooOld)));
    }

    // 新しい形式．
    [Fact]
    public void TooNew()
    {
        Assert.Equal("new-one（形式が新しい．アプリが古い）", Label(Unusable("new-one", DatasetEntryStatus.TooNew)));
    }

    // 読めない．
    [Fact]
    public void Broken()
    {
        Assert.Equal("bad-one（読めない）", Label(Unusable("bad-one", DatasetEntryStatus.Broken)));
    }

    // 見本には，印を付ける．
    [Fact]
    public void Sample_IsMarked()
    {
        Assert.Equal("見本の工場（MOD 1・1/1 09:00 書き出し）［見本］", Label(Ok("見本の工場", 1, Exported, isSample: true)));
    }

    // ゲーム名が空なら，フォルダの名前を出す．
    [Fact]
    public void EmptyGameName_UsesFolderName()
    {
        Assert.Equal("My Save（MOD 0・1/1 09:00 書き出し）", Label(Ok("", 0, Exported, "My Save")));
    }
}
