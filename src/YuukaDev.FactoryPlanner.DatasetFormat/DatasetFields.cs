namespace YuukaDev.FactoryPlanner.DatasetFormat;

/// <summary>
/// <c>dataset.json</c> の項目の名前と，決まった値．ここが唯一の定義で，書き手（MOD）も読み手（アプリ）もこの定数を使う．
/// 項目の意味は，入れ物（<see cref="DatasetDto"/> など）のコメントに書く．
/// </summary>
public static class DatasetFields
{
    /// <summary>いまの形式の版．項目を足すだけなら上げない．意味が変わるときに上げる．</summary>
    public const int CurrentFormatVersion = 1;

    /// <summary>データセットのファイル名．</summary>
    public const string FileName = "dataset.json";

    /// <summary>アイコンの PNG を置くフォルダの名前（<see cref="FileName"/> と同じ場所に作る）．</summary>
    public const string IconsFolder = "icons";

    /// <summary>このアプリのデータを置くフォルダの名前（<c>%LOCALAPPDATA%</c> の下）．</summary>
    public const string AppFolder = "FactoryPlanner";

    /// <summary>データセットを置くフォルダの名前（<see cref="AppFolder"/> の下．その下に，ゲーム名ごとのフォルダを作る）．</summary>
    public const string DatasetsFolder = "datasets";

    // 項目の名前
    public const string FormatVersion = "formatVersion";
    public const string ExportedAtUtc = "exportedAtUtc";
    public const string Game = "game";
    public const string Name = "name";
    public const string Version = "version";
    public const string Languages = "languages";
    public const string Mods = "mods";
    public const string Id = "id";
    public const string DisplayName = "displayName";
    public const string Kind = "kind";
    public const string Products = "products";
    public const string Names = "names";
    public const string Mod = "mod";
    public const string Icon = "icon";
    public const string Buildings = "buildings";
    public const string IsUnlocked = "isUnlocked";
    public const string Workers = "workers";
    public const string BuildCost = "buildCost";
    public const string Recipes = "recipes";
    public const string DurationTicks = "durationTicks";
    public const string DestroyReason = "destroyReason";
    public const string ElectricityKw = "electricityKw";
    public const string GeneratedKw = "generatedKw";
    public const string Inputs = "inputs";
    public const string Outputs = "outputs";
    public const string Product = "product";
    public const string Quantity = "quantity";
    public const string IsRate = "isRate";

    // 項目の名前: 集落（ほかと同じ名前の項目は，上の定数を使う）
    public const string Settlement = "settlement";
    public const string Needs = "needs";
    public const string FoodCategories = "foodCategories";
    public const string Foods = "foods";
    public const string Modules = "modules";
    public const string Hospitals = "hospitals";
    public const string Housing = "housing";
    public const string Unity = "unity";
    public const string ConsumptionMultiplier = "consumptionMultiplier";
    public const string UnityMultiplier = "unityMultiplier";
    public const string HasHealthBenefit = "hasHealthBenefit";
    public const string Category = "category";
    public const string PerHundredPopsPerMonth = "perHundredPopsPerMonth";
    public const string Need = "need";
    public const string Input = "input";
    public const string Output = "output";
    public const string PerPopPerMonth = "perPopPerMonth";
    public const string ElectricityKwPerPop = "electricityKwPerPop";
    public const string Supplies = "supplies";
    public const string Capacity = "capacity";
    public const string NeedsIncreases = "needsIncreases";
    public const string UnityIncreases = "unityIncreases";
    public const string Percent = "percent";
    public const string LandfillProduct = "landfillProduct";
    public const string LandfillPerPopPerMonth = "landfillPerPopPerMonth";

    // 決まった値: MOD の kind
    public const string ModKindCore = "core";
    public const string ModKindDlc = "dlc";
    public const string ModKindThirdParty = "thirdParty";

    // 決まった値: 製品の kind
    public const string ProductKindCountable = "countable";
    public const string ProductKindLoose = "loose";
    public const string ProductKindFluid = "fluid";
    public const string ProductKindMolten = "molten";
    public const string ProductKindVirtual = "virtual";

    // 決まった値: destroyReason のうち，アプリが意味を見るもの（捨てるレシピ）
    public const string DestroyReasonDumpedOnTerrain = "DumpedOnTerrain";

    // 決まった値: 集落の需要の kind
    public const string NeedKindFood = "food";
    public const string NeedKindHealthcare = "healthcare";
    public const string NeedKindOther = "other";
}
