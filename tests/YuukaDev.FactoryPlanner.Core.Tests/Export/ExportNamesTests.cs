namespace YuukaDev.FactoryPlanner.Core.Tests;

public class ExportNamesTests
{
    // InlineData に書けない長い入力（定数でないため）
    public static TheoryData<string, string> LongGameNames => new()
    {
        { new string('a', 150), new string('a', 100) },
        { new string('a', 99) + "\U0001F600b", new string('a', 99) },   // サロゲートの組は，途中で切らずに組ごと落とす
        { new string('a', 99) + ".b", new string('a', 99) },            // 切ったあとに末尾に来たドットも落とす
    };

    // 使えない字は「_」にし，前後の空白と末尾のドットを落とし，100 文字に切り，予約名には「_」を付ける．空なら unknown
    [Theory]
    [InlineData("My Factory", "My Factory")]
    [InlineData("工場 その1", "工場 その1")]
    [InlineData("A/B:C*D?E\"F<G>H|I\\J", "A_B_C_D_E_F_G_H_I_J")]
    [InlineData("tab\tname", "tab_name")]
    [InlineData("  spaced  ", "spaced")]
    [InlineData("dots...", "dots")]
    [InlineData("dot. . ", "dot")]
    [InlineData("", "unknown")]
    [InlineData("   ", "unknown")]
    [InlineData("...", "unknown")]
    [InlineData("..\\..\\evil", ".._.._evil")]
    [InlineData("nul", "_nul")]
    [InlineData("COM1", "_COM1")]
    [InlineData("LPT9.txt", "_LPT9.txt")]
    [InlineData("COM0", "_COM0")]
    [InlineData("lpt0.txt", "_lpt0.txt")]
    [InlineData("COM\u00b9", "_COM\u00b9")]           // 上付きの 1・2・3 も，数字と同じ扱いの予約名
    [InlineData("com\u00b2.log", "_com\u00b2.log")]
    [InlineData("LPT\u00b3", "_LPT\u00b3")]
    [InlineData("COM10", "COM10")]                    // 2 桁は予約名ではない
    [InlineData("console", "console")]
    [MemberData(nameof(LongGameNames))]
    public void FolderNameFor_MakesSafeFolderName(string gameName, string expected) =>
        Assert.Equal(expected, ExportNames.FolderNameFor(gameName));

    // データセットのフォルダは，置き場所の下の，ゲームの名前を使える形にしたフォルダ
    [Theory]
    [InlineData("Sample_game", "Sample_game")]
    [InlineData("Sample:game", "Sample_game")]
    [InlineData("..", "unknown")]
    public void DatasetFolderFor_CombinesRootAndSafeName(string gameName, string expected) =>
        Assert.Equal(Path.Combine("Sample_root", expected), ExportNames.DatasetFolderFor("Sample_root", gameName));

    // U+007F も置き換える．予約名かどうかは，最初のドットより前の，末尾の空白を除いた部分で見る
    [Theory]
    [InlineData("a\u007fb", "a_b")]
    [InlineData("nul .txt", "_nul .txt")]
    public void SafeFileName_HandlesDeleteCharAndSpaceBeforeDot(string name, string expected) =>
        Assert.Equal(expected, ExportNames.SafeFileName(name));

    // 前に出したアイコンの名前とは，大文字・小文字を区別せずに重ならない
    [Fact]
    public void Allocate_NeverRepeatsAFileName()
    {
        var names = new IconNameAllocator();
        Assert.Equal("Sample_Ore.png", names.Allocate("Sample_Ore"));
        Assert.Equal("Sample_Ore~2.png", names.Allocate("Sample_Ore"));
        Assert.Equal("sample_ore~3.png", names.Allocate("sample_ore"));
        Assert.Equal("A_B.png", names.Allocate("A/B"));
        Assert.Equal("A_B~2.png", names.Allocate("A:B"));
        Assert.Equal("_.png", names.Allocate(""));
        Assert.Equal("_nul.png", names.Allocate("nul"));
    }

    // 置き場所は，アプリが読む場所と同じ
    [Fact]
    public void DefaultDatasetsRoot_MatchesTheApp() =>
        Assert.Equal(DatasetCatalog.DefaultRoot, ExportNames.DefaultDatasetsRoot());
}
