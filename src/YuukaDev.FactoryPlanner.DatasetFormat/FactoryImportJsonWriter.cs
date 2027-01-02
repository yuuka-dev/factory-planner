using JsonText = YuukaDev.FactoryPlanner.DatasetFormat.DatasetJsonWriter.JsonText;

namespace YuukaDev.FactoryPlanner.DatasetFormat;

/// <summary>入れ物（<see cref="FactoryImportDto"/>）を，取り込みのファイルの文字列にする．</summary>
public static class FactoryImportJsonWriter
{
    /// <summary>JSON の文字列にする．書き方（字下げ，改行，文字の逃がし方）は <see cref="DatasetJsonWriter"/> と同じ．</summary>
    public static string Write(FactoryImportDto import)
    {
        var json = new JsonText();
        json.BeginObject();
        json.Property(FactoryImportFields.FormatVersion, import.FormatVersion);
        json.Property(FactoryImportFields.CreatedAtUtc, import.CreatedAtUtc);
        DatasetJsonWriter.WriteArray(json, FactoryImportFields.Boxes, import.Boxes, WriteBox);
        DatasetJsonWriter.WriteArray(json, FactoryImportFields.Links, import.Links, WriteLink);
        WriteReport(json, import.Report);
        json.EndObject();
        return json.ToString();
    }

    private static void WriteBox(JsonText json, FactoryImportBoxDto box)
    {
        json.BeginObject();
        json.Property(FactoryImportFields.BuildingId, box.BuildingId);
        json.Property(FactoryImportFields.RecipeId, box.RecipeId);
        json.Property(FactoryImportFields.Count, box.Count);
        json.EndObject();
    }

    private static void WriteLink(JsonText json, FactoryImportLinkDto link)
    {
        json.BeginObject();
        json.Property(FactoryImportFields.From, link.From);
        json.Property(FactoryImportFields.To, link.To);
        json.Property(FactoryImportFields.ProductId, link.ProductId);
        json.EndObject();
    }

    private static void WriteReport(JsonText json, FactoryImportReportDto report)
    {
        json.BeginObject(FactoryImportFields.Report);
        json.Property(FactoryImportFields.MachinesWithoutRecipe, report.MachinesWithoutRecipe);
        json.Property(FactoryImportFields.MachinesWithSeveralRecipes, report.MachinesWithSeveralRecipes);
        DatasetJsonWriter.WriteArray(json, FactoryImportFields.OtherBuildings, report.OtherBuildings, WriteOtherBuilding);
        json.Property(FactoryImportFields.Truncated, report.Truncated);
        json.EndObject();
    }

    private static void WriteOtherBuilding(JsonText json, FactoryImportOtherBuildingDto building)
    {
        json.BeginObject();
        json.Property(FactoryImportFields.Id, building.Id);
        json.Property(FactoryImportFields.Count, building.Count);
        json.EndObject();
    }
}
