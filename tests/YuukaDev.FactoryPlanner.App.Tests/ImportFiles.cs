using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>テストで，取り込みのファイル（MOD が書き出すもの）を作るための補助．中身は見本のデータの ID だけ．</summary>
internal static class ImportFiles
{
    /// <summary>テストの取り込みの，書き出した時刻（UTC）．</summary>
    public static readonly DateTime CreatedAtUtc = new(2027, 1, 2, 12, 34, 0, DateTimeKind.Utc);

    /// <summary>炉 2 台 → 鋳型 3 台 → 作業台 1 台（線 2 本）の取り込み．</summary>
    public static FactoryImportDto Chain()
    {
        var import = Empty();
        import.Boxes.Add(Box("SampleSmelter", "SampleSmeltOre", 2));
        import.Boxes.Add(Box("SampleCaster", "SampleCastPlate", 3));
        import.Boxes.Add(Box("SampleBench", "SamplePartFromPlate", 1));
        import.Links.Add(Link(0, 1, "Sample_Melt"));
        import.Links.Add(Link(1, 2, "Sample_Plate"));
        return import;
    }

    /// <summary>箱も線も無い取り込み．</summary>
    public static FactoryImportDto Empty() => new() { CreatedAtUtc = "2027-01-02T12:34:00Z" };

    public static FactoryImportBoxDto Box(string buildingId, string recipeId, int count) =>
        new() { BuildingId = buildingId, RecipeId = recipeId, Count = count };

    public static FactoryImportLinkDto Link(int from, int to, string productId) =>
        new() { From = from, To = to, ProductId = productId };

    /// <summary><c>&lt;datasetFolder&gt;\imports\&lt;name&gt;</c> に，MOD と同じように，一時ファイルに書いてから名前を変えて置く．</summary>
    /// <returns>置いたファイルの場所．</returns>
    public static string Write(string datasetFolder, string name, FactoryImportDto import) =>
        WriteText(datasetFolder, name, FactoryImportJsonWriter.Write(import));

    /// <summary><see cref="Write"/> の，中身を文字列で指定する版．</summary>
    public static string WriteText(string datasetFolder, string name, string text)
    {
        var folder = Path.Combine(datasetFolder, FactoryImportFields.ImportsFolder);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllText(path + ".tmp", text);
        File.Move(path + ".tmp", path);
        return path;
    }
}
