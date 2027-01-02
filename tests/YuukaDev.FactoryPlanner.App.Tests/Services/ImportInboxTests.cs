using System.Text;
using YuukaDev.FactoryPlanner.App.Services;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>取り込みのファイルの受け取り（<see cref="ImportInbox"/>）．置き場所の根は一時フォルダ．</summary>
public sealed class ImportInboxTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly AppPaths _paths;
    private readonly ImportInbox _inbox;

    public ImportInboxTests()
    {
        _paths = new AppPaths(_temp.Path);
        _inbox = new ImportInbox(_paths, new AppLog(_paths, () => new DateTime(2027, 1, 2, 12, 0, 0)));
    }

    public void Dispose() => _temp.Dispose();

    private string Dataset => Path.Combine(_paths.DatasetsRoot, "A-factory");

    private string Imports => Path.Combine(Dataset, FactoryImportFields.ImportsFolder);

    private string Done => Path.Combine(Imports, FactoryImportFields.DoneFolder);

    // ----- 一覧 -----

    // imports が無ければ空で，何も作らない．
    [Fact]
    public void Pending_NoImportsFolder_IsEmpty_AndCreatesNothing()
    {
        Assert.Empty(_inbox.Pending(Dataset));

        Assert.False(Directory.Exists(_paths.DatasetsRoot));
    }

    // imports の直下の *.json を，名前の順で返す．done の中，*.bad，書きかけ（*.json.tmp）は返さない．
    [Fact]
    public void Pending_ReturnsJsonFilesInNameOrder()
    {
        var second = Put("20270102-000002.json");
        var first = Put("20270102-000001.json");
        Put("20270102-000000.json.bad");
        Put("20270102-000003.json.tmp");
        Directory.CreateDirectory(Done);
        File.WriteAllText(Path.Combine(Done, "20270101-000000.json"), "{}");

        Assert.Equal([first, second], _inbox.Pending(Dataset));
    }

    // ----- 取る -----

    // done へ移して，読む．
    [Fact]
    public void Take_MovesToDone_AndReads()
    {
        var path = ImportFiles.Write(Dataset, "a.json", ImportFiles.Chain());

        var result = _inbox.Take(path);

        Assert.Equal(ImportTakeStatus.Taken, result.Status);
        Assert.Equal(3, result.Import!.Boxes.Length);
        Assert.Equal(2, result.Import.Links.Length);
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(Path.Combine(Done, "a.json")));
        Assert.Empty(_inbox.Pending(Dataset));
    }

    // BOM のあるファイルも読める．
    [Fact]
    public void Take_FileWithBom_IsRead()
    {
        var path = Put("a.json");
        File.WriteAllText(path, FactoryImportJsonWriter.Write(ImportFiles.Chain()),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        Assert.Equal(ImportTakeStatus.Taken, _inbox.Take(path).Status);
    }

    // 壊れたファイルと，版が新しいファイルは，imports の .bad になり，次の一覧に出ない．
    [Theory]
    [InlineData("{ \"formatVersion\": 1, \"boxes\": [")]
    [InlineData("{ \"formatVersion\": 99 }")]
    [InlineData("")]
    public void Take_Unreadable_IsRenamedToBad(string text)
    {
        var path = ImportFiles.WriteText(Dataset, "a.json", text);

        var result = _inbox.Take(path);

        Assert.Equal(ImportTakeStatus.Bad, result.Status);
        Assert.Null(result.Import);
        Assert.False(File.Exists(path));
        Assert.Equal(text, File.ReadAllText(path + ".bad"));
        Assert.False(File.Exists(Path.Combine(Done, "a.json")));
        Assert.Empty(_inbox.Pending(Dataset));
    }

    // 前の .bad があっても，上書きしない．
    [Fact]
    public void Take_Unreadable_DoesNotOverwriteAnEarlierBadFile()
    {
        _inbox.Take(ImportFiles.WriteText(Dataset, "a.json", "first"));

        _inbox.Take(ImportFiles.WriteText(Dataset, "a.json", "second"));

        var bad = Directory.GetFiles(Imports, "*.bad").Select(File.ReadAllText).Order(StringComparer.Ordinal);
        Assert.Equal(["first", "second"], bad);
    }

    // ファイルがもう無ければ Gone で，例外を出さず，何も作らない．
    [Fact]
    public void Take_MissingFile_IsGone()
    {
        var result = _inbox.Take(Path.Combine(Imports, "gone.json"));

        Assert.Equal(ImportTakeStatus.Gone, result.Status);
        Assert.Null(result.Import);
        Assert.False(Directory.Exists(_paths.DatasetsRoot));
    }

    // 2 回取ると，2 回目は Gone．
    [Fact]
    public void Take_Twice_SecondIsGone()
    {
        var path = ImportFiles.Write(Dataset, "a.json", ImportFiles.Chain());

        Assert.Equal(ImportTakeStatus.Taken, _inbox.Take(path).Status);
        Assert.Equal(ImportTakeStatus.Gone, _inbox.Take(path).Status);
    }

    // ほかが開いているファイルは，Locked で，そのままにする（.bad にしない）．閉じたあとで取れる．
    [Fact]
    public void Take_LockedFile_IsLeftInPlace()
    {
        var path = ImportFiles.Write(Dataset, "a.json", ImportFiles.Chain());
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = _inbox.Take(path);

            Assert.Equal(ImportTakeStatus.Locked, result.Status);
        }

        Assert.Equal([path], _inbox.Pending(Dataset));
        Assert.Equal(ImportTakeStatus.Taken, _inbox.Take(path).Status);
    }

    // done が作れない（同じ名前のファイルがある）ときは Stuck で，ファイルはそのまま．
    [Fact]
    public void Take_DoneCannotBeCreated_IsStuck()
    {
        var path = ImportFiles.Write(Dataset, "a.json", ImportFiles.Chain());
        File.WriteAllText(Done, "");

        var result = _inbox.Take(path);

        Assert.Equal(ImportTakeStatus.Stuck, result.Status);
        Assert.Null(result.Import);
        Assert.Equal([path], _inbox.Pending(Dataset));
    }

    // よけた .bad も，名前の新しい順に 20 個だけ残す．このアプリが付ける名前でないファイルは消さない．
    [Fact]
    public void Take_KeepsOnlyTheNewestTwentyBadFiles()
    {
        Directory.CreateDirectory(Imports);
        File.WriteAllText(Path.Combine(Imports, "0.bad"), "");
        File.WriteAllText(Path.Combine(Imports, "0.txt.bad"), "");
        var names = Enumerable.Range(1, 22).Select(n => $"20270102-{n:D6}.json").ToList();

        foreach (var name in names)
        {
            Assert.Equal(ImportTakeStatus.Bad, _inbox.Take(ImportFiles.WriteText(Dataset, name, "broken")).Status);
        }

        Assert.Equal(
            ["0.bad", "0.txt.bad", .. names.Skip(2).Select(name => name + ".bad")],
            Directory.GetFiles(Imports).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    // 同じ名前が重なって番号の付いた .bad も，数に入る．
    [Fact]
    public void Take_CountsNumberedBadFiles()
    {
        for (var n = 0; n < 22; n++)
        {
            _inbox.Take(ImportFiles.WriteText(Dataset, "a.json", "broken"));
        }

        Assert.Equal(20, Directory.GetFiles(Imports, "*.bad").Length);
    }

    // done に同じ名前があっても，上書きせず，重ならない名前で移す．
    [Fact]
    public void Take_SameNameInDone_DoesNotOverwrite()
    {
        Directory.CreateDirectory(Done);
        var earlier = Path.Combine(Done, "a.json");
        File.WriteAllText(earlier, "earlier");

        var result = _inbox.Take(ImportFiles.Write(Dataset, "a.json", ImportFiles.Chain()));

        Assert.Equal(ImportTakeStatus.Taken, result.Status);
        Assert.Equal("earlier", File.ReadAllText(earlier));
        Assert.Equal(2, Directory.GetFiles(Done).Length);
    }

    // done には，名前の新しい順に 20 個だけ残す．
    [Fact]
    public void Take_KeepsOnlyTheNewestTwentyInDone()
    {
        var names = Enumerable.Range(1, 21).Select(n => $"20270102-{n:D6}.json").ToList();
        foreach (var name in names)
        {
            Assert.Equal(ImportTakeStatus.Taken, _inbox.Take(ImportFiles.Write(Dataset, name, ImportFiles.Chain())).Status);
        }

        Assert.Equal(names.Skip(1), Directory.GetFiles(Done).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    // done がいっぱいのときに古いファイルを戻しても，読んでから消す．
    [Fact]
    public void Take_RestoredOldFile_IsReadBeforeTrimming()
    {
        Directory.CreateDirectory(Done);
        for (var n = 1; n <= 20; n++)
        {
            File.WriteAllText(Path.Combine(Done, $"20270102-{n:D6}.json"), "{}");
        }

        var result = _inbox.Take(ImportFiles.Write(Dataset, "20270101-000000.json", ImportFiles.Chain()));

        Assert.Equal(ImportTakeStatus.Taken, result.Status);
        Assert.Equal(3, result.Import!.Boxes.Length);
        Assert.Equal(20, Directory.GetFiles(Done).Length);
    }

    // 同じファイルを 2 つが同時に取りに行っても，取れるのは 1 つだけ（アプリを 2 つ起動したとき）．
    [Fact]
    public void Take_Concurrently_EachFileIsTakenOnce()
    {
        const int files = 200;
        const int takers = 4;
        var paths = Enumerable.Range(0, files)
            .Select(n => ImportFiles.Write(Dataset, $"{n:D4}.json", ImportFiles.Chain()))
            .ToList();
        var taken = new int[files];
        var bad = 0;
        using var start = new Barrier(takers);
        var threads = Enumerable.Range(0, takers)
            .Select(_ => new Thread(() =>
            {
                for (var i = 0; i < files; i++)
                {
                    start.SignalAndWait();
                    var status = _inbox.Take(paths[i]).Status;
                    if (status == ImportTakeStatus.Taken)
                    {
                        Interlocked.Increment(ref taken[i]);
                    }
                    else if (status == ImportTakeStatus.Bad)
                    {
                        Interlocked.Increment(ref bad);
                    }
                }
            }))
            .ToList();

        threads.ForEach(thread => thread.Start());
        threads.ForEach(thread => thread.Join());

        Assert.All(taken, count => Assert.Equal(1, count));
        Assert.Equal(0, bad);
    }

    // ----- ほかのゲーム -----

    // 開いているもの以外で，取り込みが届いているデータセットのフォルダ．
    [Fact]
    public void OtherGamesWithPending_ListsOnlyOtherDatasetsWithFiles()
    {
        var open = DatasetFolder("A-factory");
        var other = DatasetFolder("B-factory");
        DatasetFolder("C-empty");
        var notDataset = Path.Combine(_paths.DatasetsRoot, "D-leftover");
        ImportFiles.Write(open, "a.json", ImportFiles.Chain());
        ImportFiles.Write(other, "b.json", ImportFiles.Chain());
        ImportFiles.Write(notDataset, "d.json", ImportFiles.Chain());

        Assert.Equal([other], _inbox.OtherGamesWithPending(open.ToUpperInvariant() + Path.DirectorySeparatorChar));
        Assert.Equal([open, other], _inbox.OtherGamesWithPending(null));
    }

    [Fact]
    public void OtherGamesWithPending_NoDatasetsFolder_IsEmpty()
    {
        Assert.Empty(_inbox.OtherGamesWithPending(null));
        Assert.False(Directory.Exists(_paths.DatasetsRoot));
    }

    // データセットのフォルダ（中身は見ないので，dataset.json は空でよい）
    private string DatasetFolder(string name)
    {
        var folder = Path.Combine(_paths.DatasetsRoot, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, DatasetFields.FileName), "{}");
        return folder;
    }

    private string Put(string name)
    {
        Directory.CreateDirectory(Imports);
        var path = Path.Combine(Imports, name);
        File.WriteAllText(path, "{}");
        return path;
    }
}
