namespace YuukaDev.FactoryPlanner.Core.Tests;

public class FactoryImportJsonWriterTests
{
    private static FactoryImportDto Sample()
    {
        var import = new FactoryImportDto { CreatedAtUtc = "2027-01-02T12:34:56Z" };
        import.Boxes.Add(new FactoryImportBoxDto { BuildingId = "Sample_Furnace", RecipeId = "Sample_Smelt", Count = 4 });
        import.Boxes.Add(new FactoryImportBoxDto { BuildingId = "Sample_Press", RecipeId = "Sample_\"見本\"", Count = 1 });
        import.Links.Add(new FactoryImportLinkDto { From = 0, To = 1, ProductId = "Sample_Bar" });
        import.Report.MachinesWithoutRecipe = 2;
        import.Report.MachinesWithSeveralRecipes = 1;
        import.Report.OtherBuildings.Add(new FactoryImportOtherBuildingDto { Id = "Sample_Reactor", Count = 3 });
        import.Report.Truncated = true;
        return import;
    }

    // 書いた文字列を読み手で読むと，同じ中身になる
    [Fact]
    public void Write_ReadsBack()
    {
        var import = FactoryImportReader.Read(FactoryImportJsonWriter.Write(Sample()));

        Assert.Equal(new DateTime(2027, 1, 2, 12, 34, 56, DateTimeKind.Utc), import.CreatedAtUtc);
        Assert.Equal(
            [new ImportBox("Sample_Furnace", "Sample_Smelt", 4), new ImportBox("Sample_Press", "Sample_\"見本\"", 1)],
            import.Boxes);
        Assert.Equal([new ImportLink(0, 1, "Sample_Bar")], import.Links);
        Assert.Equal(2, import.Report.MachinesWithoutRecipe);
        Assert.Equal(1, import.Report.MachinesWithSeveralRecipes);
        Assert.Equal([new ImportOtherBuilding("Sample_Reactor", 3)], import.Report.OtherBuildings);
        Assert.True(import.Report.Truncated);
    }

    // 文字列の形: 版と時刻が先頭で，改行は \n，最後の行のあとには付けない
    [Fact]
    public void Write_Shape()
    {
        var import = new FactoryImportDto { CreatedAtUtc = "2027-01-02T12:34:56Z" };

        Assert.Equal("""
            {
              "formatVersion": 1,
              "createdAtUtc": "2027-01-02T12:34:56Z",
              "boxes": [],
              "links": [],
              "report": {
                "machinesWithoutRecipe": 0,
                "machinesWithSeveralRecipes": 0,
                "otherBuildings": [],
                "truncated": false
              }
            }
            """.ReplaceLineEndings("\n"), FactoryImportJsonWriter.Write(import));
    }
}
