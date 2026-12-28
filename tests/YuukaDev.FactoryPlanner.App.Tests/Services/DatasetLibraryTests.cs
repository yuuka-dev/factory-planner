using YuukaDev.FactoryPlanner.App.Services;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class DatasetLibraryTests
{
    private static (AppPaths Paths, AppLog Log, DatasetLibrary Library) Create(TempFolder temp)
    {
        var paths = new AppPaths(temp.Path);
        var log = new AppLog(paths, () => new DateTime(2026, 1, 2, 3, 4, 5, 678));
        return (paths, log, new DatasetLibrary(paths, log));
    }

    private static string ReadLog(AppLog log) => File.Exists(log.CurrentFile) ? File.ReadAllText(log.CurrentFile) : "";

    // dataset.json の中身を指定して，データセットのフォルダを置く．
    private static string Place(AppPaths paths, string folderName, string json)
    {
        var folder = Path.Combine(paths.DatasetsRoot, folderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, DatasetFields.FileName), json);
        return folder;
    }

    private static string SampleFolder(AppPaths paths) => Path.Combine(paths.SampleRoot, DatasetLibrary.SampleFolderName);

    // 何も置いていなければ，空．
    [Fact]
    public void List_NoRoot_IsEmpty()
    {
        using var temp = new TempFolder();
        var (_, _, library) = Create(temp);

        Assert.Empty(library.List());
    }

    // 名前の順（大文字・小文字を区別しない）に並び，取り出した見本は最後に来る．
    [Fact]
    public void List_NameOrder_ThenSample()
    {
        using var temp = new TempFolder();
        var (paths, _, library) = Create(temp);
        SampleData.CopyTo(paths.DatasetsRoot, "b-factory");
        SampleData.CopyTo(paths.DatasetsRoot, "A-factory");
        library.ExtractSample();

        var list = library.List();

        string[] folders = ["A-factory", "b-factory", DatasetLibrary.SampleFolderName];
        Assert.Equal(folders, list.Select(choice => Path.GetFileName(choice.FolderPath)));
        bool[] samples = [false, false, true];
        Assert.Equal(samples, list.Select(choice => choice.IsSample));
        Assert.All(list, choice =>
        {
            Assert.True(choice.IsUsable);
            Assert.Equal("見本の工場", choice.GameName);
            Assert.Equal(1, choice.ThirdPartyModCount);
        });
    }

    // 読めないものは理由を分けて出し，ログには同じものを 1 回だけ書く．
    [Fact]
    public void List_MarksUnusable_AndLogsEachOnce()
    {
        using var temp = new TempFolder();
        var (paths, log, library) = Create(temp);
        string[] folders =
        [
            Place(paths, "a-old", """{"formatVersion":0}"""),
            Place(paths, "b-new", """{"formatVersion":2}"""),
            Place(paths, "c-broken", "not json"),
        ];

        library.List();
        var list = library.List();

        DatasetEntryStatus[] statuses = [DatasetEntryStatus.TooOld, DatasetEntryStatus.TooNew, DatasetEntryStatus.Broken];
        Assert.Equal(statuses, list.Select(choice => choice.Status));
        string[] names = ["a-old", "b-new", "c-broken"];
        Assert.Equal(names, list.Select(choice => choice.GameName));
        Assert.All(list, choice => Assert.False(choice.IsUsable));
        var text = ReadLog(log);
        Assert.All(folders, folder => Assert.Equal(1, text.Split(folder).Length - 1));
    }

    // 置き場所がファイルでも，例外を出さない．
    [Fact]
    public void List_RootIsAFile_IsEmpty()
    {
        using var temp = new TempFolder();
        var (paths, _, library) = Create(temp);
        File.WriteAllText(paths.DatasetsRoot, "x");

        Assert.Empty(library.List());
    }

    // 置いたデータセットを読める．
    [Fact]
    public void Load_ReadsDataset()
    {
        using var temp = new TempFolder();
        var (paths, _, library) = Create(temp);
        var folder = SampleData.CopyTo(paths.DatasetsRoot, "one");

        var dataset = library.Load(folder);

        Assert.NotNull(dataset);
        Assert.Equal("見本の工場", dataset.GameName);
        Assert.Equal(folder, dataset.FolderPath);
    }

    // 読めなければ null にして，ログに書く．
    [Fact]
    public void Load_Broken_IsNull_AndLogs()
    {
        using var temp = new TempFolder();
        var (paths, log, library) = Create(temp);
        var folder = Place(paths, "bad", "not json");

        Assert.Null(library.Load(folder));
        Assert.Contains("[ERROR]", ReadLog(log));
    }

    // EXE に入れた見本を取り出すと，絵も揃う．
    [Fact]
    public void ExtractSample_WritesDatasetAndIcons()
    {
        using var temp = new TempFolder();
        var (paths, _, library) = Create(temp);

        var choice = library.ExtractSample();

        var folder = SampleFolder(paths);
        Assert.NotNull(choice);
        Assert.True(choice.IsSample);
        Assert.True(choice.IsUsable);
        Assert.Equal(folder, choice.FolderPath);
        Assert.True(File.Exists(Path.Combine(folder, DatasetFields.FileName)));
        Assert.Equal(19, Directory.GetFiles(Path.Combine(folder, DatasetFields.IconsFolder), "*.png").Length);
        var dataset = library.Load(choice.FolderPath);
        Assert.NotNull(dataset);
        Assert.NotNull(dataset.ResolveIconPath("Sample_Ore.png"));
    }

    // 前に取り出したものが壊れていても，上書きする．
    [Fact]
    public void ExtractSample_OverwritesBrokenCopy()
    {
        using var temp = new TempFolder();
        var (paths, _, library) = Create(temp);
        library.ExtractSample();
        File.WriteAllText(Path.Combine(SampleFolder(paths), DatasetFields.FileName), "x");

        var choice = library.ExtractSample();

        Assert.NotNull(choice);
        Assert.NotNull(library.Load(choice.FolderPath));
    }

    // 取り出せなければ null にして，ログに書く．
    [Fact]
    public void ExtractSample_Failure_IsNull_AndLogs()
    {
        using var temp = new TempFolder();
        var (paths, log, library) = Create(temp);
        File.WriteAllText(paths.SampleRoot, "x");

        Assert.Null(library.ExtractSample());
        Assert.Contains("[ERROR]", ReadLog(log));
    }

    // 途中で止まったときは，読める見本に見えない（dataset.json を最後に書き，前の回のものは残さない）．
    [Fact]
    public void ExtractSample_StopsHalfway_LeavesNoReadableSample()
    {
        using var temp = new TempFolder();
        var (paths, _, library) = Create(temp);
        library.ExtractSample();
        var icons = Path.Combine(SampleFolder(paths), DatasetFields.IconsFolder);
        Directory.Delete(icons, recursive: true);
        File.WriteAllText(icons, "x");   // 絵のフォルダが作れないので，途中で失敗する

        Assert.Null(library.ExtractSample());

        Assert.False(File.Exists(Path.Combine(SampleFolder(paths), DatasetFields.FileName)));
        Assert.Empty(library.List());
    }

    // 何も変わっていなければ，同じ文字列．
    [Fact]
    public void Signature_SameWhenNothingChanged()
    {
        using var temp = new TempFolder();
        var (paths, _, library) = Create(temp);
        SampleData.CopyTo(paths.DatasetsRoot, "one");

        var first = library.Signature();

        Assert.NotEqual("", first);
        Assert.Equal(first, library.Signature());
    }

    // フォルダの中のファイルが増えた・新しくなったら，分かる．
    [Theory]
    [InlineData("add")]
    [InlineData("touch")]
    public void Signature_ChangesWhenFileInFolderChanges(string change)
    {
        using var temp = new TempFolder();
        var (paths, _, library) = Create(temp);
        var folder = SampleData.CopyTo(paths.DatasetsRoot, "one");
        var before = library.Signature();

        if (change == "add")
        {
            File.WriteAllText(Path.Combine(folder, "export-report.txt"), "x");
        }
        else
        {
            File.SetLastWriteTimeUtc(Path.Combine(folder, DatasetFields.FileName), DateTime.UtcNow.AddMinutes(1));
        }

        Assert.NotEqual(before, library.Signature());
    }

    // データセットのフォルダが増えた・減ったら，分かる．
    [Fact]
    public void Signature_ChangesWhenFolderAddedOrRemoved()
    {
        using var temp = new TempFolder();
        var (paths, _, library) = Create(temp);
        SampleData.CopyTo(paths.DatasetsRoot, "one");
        var before = library.Signature();

        var added = SampleData.CopyTo(paths.DatasetsRoot, "two");
        var withTwo = library.Signature();
        Directory.Delete(added, recursive: true);

        Assert.NotEqual(before, withTwo);
        Assert.NotEqual(withTwo, library.Signature());
    }

    // 見本の置き場所も見る．
    [Fact]
    public void Signature_ChangesWhenSampleIsExtracted()
    {
        using var temp = new TempFolder();
        var (_, _, library) = Create(temp);
        var before = library.Signature();

        library.ExtractSample();

        Assert.NotEqual(before, library.Signature());
    }

    // 何も置いていなければ，空文字．
    [Fact]
    public void Signature_NoRoot_IsEmpty()
    {
        using var temp = new TempFolder();
        var (_, _, library) = Create(temp);

        Assert.Equal("", library.Signature());
    }
}
