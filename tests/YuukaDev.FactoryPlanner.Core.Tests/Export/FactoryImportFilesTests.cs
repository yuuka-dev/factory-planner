namespace YuukaDev.FactoryPlanner.Core.Tests;

public class FactoryImportFilesTests
{
    private static readonly DateTime Now = new(2027, 1, 2, 12, 34, 56, 789, DateTimeKind.Utc);

    // 名前は UTC の時刻で，imports の下
    [Fact]
    public void NewFilePath_IsTimestampUnderImports()
    {
        var path = FactoryImportFiles.NewFilePath("Sample_folder", Now, _ => false);

        Assert.Equal(Path.Combine("Sample_folder", "imports", "20270102-123456-789.json"), path);
    }

    // 重なると -2，もう 1 回重なると -3
    [Theory]
    [InlineData(1, "20270102-123456-789-2.json")]
    [InlineData(2, "20270102-123456-789-3.json")]
    public void NewFilePath_NumbersDuplicates(int taken, string expected)
    {
        var asked = new List<string>();

        var path = FactoryImportFiles.NewFilePath("Sample_folder", Now, candidate =>
        {
            asked.Add(candidate);
            return asked.Count <= taken;
        });

        Assert.Equal(Path.Combine("Sample_folder", "imports", expected), path);
        Assert.Equal(taken + 1, asked.Count);
    }

    // フォルダが無くても書けて，アプリの読み手で読める
    [Fact]
    public void Write_CreatesFolderAndReaderCanReadIt()
    {
        using var temp = new TempFolder();
        var folder = Path.Combine(temp.Path, "Sample_game");
        var import = Sample();

        var path = FactoryImportFiles.Write(folder, import, Now);

        Assert.Equal(Path.Combine(folder, "imports", "20270102-123456-789.json"), path);
        var read = FactoryImportReader.Read(File.ReadAllText(path));
        Assert.Equal(new ImportBox("Sample_Building", "Sample_Recipe", 2), Assert.Single(read.Boxes));
        Assert.False(File.Exists(path + AtomicFile.TempSuffix));
    }

    // 同じ時刻に 2 回書くと，前のファイルは残る
    [Fact]
    public void Write_SameTimeKeepsBothFiles()
    {
        using var temp = new TempFolder();

        var first = FactoryImportFiles.Write(temp.Path, Sample(), Now);
        var second = FactoryImportFiles.Write(temp.Path, Sample(), Now);

        Assert.NotEqual(first, second);
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
    }

    // 箱が 1 つ以上なら，まとめて書き出し，台数・箱・線の数を返す
    [Fact]
    public void Export_WritesFileAndCounts()
    {
        using var temp = new TempFolder();
        var selection = new RawSelection();
        selection.Entities.Add(Machine(1, inArea: true, "Sample_Recipe"));
        selection.Entities.Add(Machine(2, inArea: true, "Sample_Recipe"));
        // レシピの無い機械と，四角の外の機械は，台数に数えない
        selection.Entities.Add(Machine(3, inArea: true));
        selection.Entities.Add(Machine(4, inArea: false, "Sample_Recipe"));

        var result = FactoryImportFiles.Export(selection, temp.Path, Now);

        Assert.Equal(2, result.Machines);
        Assert.Equal(1, result.Boxes);
        Assert.Equal(0, result.Links);
        Assert.NotNull(result.Path);
        Assert.Single(FactoryImportReader.Read(File.ReadAllText(result.Path!)).Boxes);
    }

    // 箱が 1 つも無ければ，ファイルもフォルダも作らない
    [Fact]
    public void Export_NoBoxes_WritesNothing()
    {
        using var temp = new TempFolder();
        var selection = new RawSelection();
        selection.Entities.Add(Machine(1, inArea: true));

        var result = FactoryImportFiles.Export(selection, temp.Path, Now);

        Assert.Null(result.Path);
        Assert.Equal(0, result.Boxes);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "imports")));
    }

    private static FactoryImportDto Sample()
    {
        var import = new FactoryImportDto { CreatedAtUtc = "2027-01-02T12:34:56Z" };
        import.Boxes.Add(new FactoryImportBoxDto { BuildingId = "Sample_Building", RecipeId = "Sample_Recipe", Count = 2 });
        return import;
    }

    private static RawSelectionEntity Machine(int id, bool inArea, params string[] recipeIds)
    {
        var entity = new RawSelectionEntity
        {
            Id = id,
            Kind = RawEntityKind.Machine,
            ProtoId = "Sample_Building",
            InArea = inArea,
        };
        entity.RecipeIds.AddRange(recipeIds);
        return entity;
    }
}
