namespace YuukaDev.FactoryPlanner.Core.Tests;

public class DatasetCatalogTests
{
    // 置き場所が無ければ，一覧は空
    [Fact]
    public void List_MissingRoot_IsEmpty()
    {
        using var temp = new TempFolder();

        Assert.Empty(DatasetCatalog.List(temp.File("nothing")));
    }

    // フォルダの名前の順（大文字・小文字を区別しない）に，読めないものも理由を付けて並べる
    [Fact]
    public void List_ReturnsEntriesInFolderNameOrder()
    {
        using var temp = new TempFolder();
        Place(temp, "B", """
            { "formatVersion": 1, "exportedAtUtc": "2026-12-27T13:27:00Z", "game": { "name": "Save B" },
              "mods": [ { "id": "x", "kind": "thirdParty" }, { "id": "y", "kind": "thirdParty" }, { "id": "z", "kind": "core" } ] }
            """);
        Place(temp, "a", """{ "formatVersion": 1, "game": { "name": "Save a" } }""");
        Place(temp, "broken", "{");
        Directory.CreateDirectory(temp.File("empty"));
        Place(temp, "new", """{ "formatVersion": 2 }""");
        Place(temp, "old", """{ "formatVersion": 0 }""");

        var entries = DatasetCatalog.List(temp.Path);

        Assert.Equal(["a", "B", "broken", "new", "old"], entries.Select(entry => entry.FolderName));
        Assert.Equal(
            [DatasetEntryStatus.Ok, DatasetEntryStatus.Ok, DatasetEntryStatus.Broken, DatasetEntryStatus.TooNew, DatasetEntryStatus.TooOld],
            entries.Select(entry => entry.Status));
        Assert.Equal(temp.File("B"), entries[1].FolderPath);
        Assert.Equal("Save B", entries[1].GameName);
        Assert.Equal(2, entries[1].ThirdPartyModCount);
        Assert.Equal(new DateTimeOffset(2026, 12, 27, 13, 27, 0, TimeSpan.Zero), entries[1].ExportedAtUtc);
        Assert.Equal("broken", entries[2].GameName);
        Assert.Equal(0, entries[2].ThirdPartyModCount);
        Assert.Null(entries[2].ExportedAtUtc);
    }

    // 既定の置き場所は %LOCALAPPDATA%\FactoryPlanner\datasets
    [Fact]
    public void DefaultRoot_IsUnderLocalAppData() =>
        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FactoryPlanner", "datasets"),
            DatasetCatalog.DefaultRoot);

    // temp の下にフォルダを作り，dataset.json を置く
    private static void Place(TempFolder temp, string folderName, string json)
    {
        var folder = temp.File(folderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "dataset.json"), json);
    }
}
