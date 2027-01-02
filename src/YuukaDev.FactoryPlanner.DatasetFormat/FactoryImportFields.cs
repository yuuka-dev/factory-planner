namespace YuukaDev.FactoryPlanner.DatasetFormat;

/// <summary>
/// 取り込みのファイル（ゲームで囲った範囲を書き出したもの）の項目の名前と，決まった値．
/// 書き手（MOD）も読み手（アプリ）もこの定数を使う．項目の意味は，入れ物（<see cref="FactoryImportDto"/> など）のコメントに書く．
/// </summary>
public static class FactoryImportFields
{
    /// <summary>いまの形式の版．項目を足すだけなら上げない．意味が変わるときに上げる．</summary>
    public const int CurrentFormatVersion = 1;

    /// <summary>取り込みのファイルを置くフォルダの名前（データセットのフォルダの下）．</summary>
    public const string ImportsFolder = "imports";

    /// <summary>取り込み終えたファイルを移すフォルダの名前（<see cref="ImportsFolder"/> の下）．</summary>
    public const string DoneFolder = "done";

    /// <summary>取り込みのファイルの拡張子．</summary>
    public const string FileExtension = ".json";

    // 項目の名前
    public const string FormatVersion = "formatVersion";
    public const string CreatedAtUtc = "createdAtUtc";
    public const string Boxes = "boxes";
    public const string BuildingId = "buildingId";
    public const string RecipeId = "recipeId";
    public const string Count = "count";
    public const string Links = "links";
    public const string From = "from";
    public const string To = "to";
    public const string ProductId = "productId";
    public const string Report = "report";
    public const string MachinesWithoutRecipe = "machinesWithoutRecipe";
    public const string MachinesWithSeveralRecipes = "machinesWithSeveralRecipes";
    public const string OtherBuildings = "otherBuildings";
    public const string Id = "id";
    public const string Truncated = "truncated";
}
