using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Core.Datasets;

/// <summary>MOD の区別．知らない値や，値が無いときは <see cref="Unknown"/>．</summary>
public enum ModKind { Unknown, Core, Dlc, ThirdParty }

/// <summary>製品の種類．知らない値や，値が無いときは <see cref="Unknown"/>．</summary>
public enum ProductKind { Unknown, Countable, Loose, Fluid, Molten, Virtual }

/// <summary>そのゲームで有効な MOD の 1 つ．</summary>
public sealed record ModInfo(string Id, string? DisplayName, string? Version, ModKind Kind);

/// <summary>製品の 1 つ．<c>Icon</c> はアイコンのファイル名（場所は <see cref="Dataset.ResolveIconPath"/> で引く）．</summary>
public sealed record Product(string Id, LocalizedNames Names, ProductKind Kind, string? ModId, string? Icon);

/// <summary>レシピの入力か出力の 1 つ．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="Quantity">1 回あたりの量．決まっていなければ null．</param>
/// <param name="IsRate">真なら，量を所要時間で割らずに使う．</param>
public sealed record RecipeItem(string ProductId, Rational? Quantity, bool IsRate);

/// <summary>レシピの 1 つ．null の項目は「不明」．<c>DurationTicks</c> は 1 回にかかる時間で，1 以上．</summary>
public sealed record Recipe(string Id, LocalizedNames Names, bool? IsUnlocked, int DurationTicks, string? DestroyReason,
    Rational? ElectricityKw, Rational? GeneratedKw, ImmutableArray<RecipeItem> Inputs, ImmutableArray<RecipeItem> Outputs)
{
    /// <summary>捨てるレシピかどうか．</summary>
    public bool IsDisposal => DestroyReason == DatasetFields.DestroyReasonDumpedOnTerrain;
}

/// <summary>建設の資材の 1 つ．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="Quantity">1 台あたりの個数（1 以上）．</param>
public sealed record BuildCostItem(string ProductId, long Quantity);

/// <summary>
/// 建物の 1 つ．null の項目は「不明」．<c>BuildCost</c> は 1 台を建てるのに要る資材で，空なら，ただで建つ（不明とは別）．
/// </summary>
public sealed record Building(string Id, LocalizedNames Names, string? ModId, string? Icon, bool? IsUnlocked, int? Workers,
    ImmutableArray<BuildCostItem>? BuildCost, ImmutableArray<Recipe> Recipes)
{
    /// <summary>ID が一致するレシピ．無ければ null．</summary>
    public Recipe? FindRecipe(string id) => Recipes.FirstOrDefault(recipe => recipe.Id == id);
}

/// <summary>読み込んだデータセット（MOD が書き出した，建物・レシピ・製品・MOD の一覧）．</summary>
public sealed class Dataset
{
    private readonly Dictionary<string, Product> _products = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Building> _buildings = new(StringComparer.Ordinal);

    /// <summary>読んだ中身から作る．ID が重なるときは，引けるのは最初の 1 件．</summary>
    public Dataset(string? folderPath, int formatVersion, DateTimeOffset? exportedAtUtc, string gameName, string? gameVersion,
        ImmutableArray<string> languages, ImmutableArray<ModInfo> mods, ImmutableArray<Product> products,
        ImmutableArray<Building> buildings, ImmutableArray<string> warnings)
    {
        FolderPath = folderPath;
        FormatVersion = formatVersion;
        ExportedAtUtc = exportedAtUtc;
        GameName = gameName;
        GameVersion = gameVersion;
        Languages = languages;
        Mods = mods;
        Products = products;
        Buildings = buildings;
        Warnings = warnings;
        ThirdPartyModCount = mods.Count(mod => mod.Kind == ModKind.ThirdParty);

        foreach (var product in products)
        {
            _products.TryAdd(product.Id, product);
        }

        foreach (var building in buildings)
        {
            _buildings.TryAdd(building.Id, building);
        }
    }

    /// <summary>データセットのフォルダ．文字列だけから読んだときは null．</summary>
    public string? FolderPath { get; }

    /// <summary>形式の版．</summary>
    public int FormatVersion { get; }

    /// <summary>MOD が書き出した時刻．分からなければ null．</summary>
    public DateTimeOffset? ExportedAtUtc { get; }

    /// <summary>ゲームの名前．</summary>
    public string GameName { get; }

    /// <summary>ゲームの版．分からなければ null．</summary>
    public string? GameVersion { get; }

    /// <summary>名前が入っている言語．</summary>
    public ImmutableArray<string> Languages { get; }

    /// <summary>そのゲームで有効な MOD．</summary>
    public ImmutableArray<ModInfo> Mods { get; }

    /// <summary>製品の一覧．</summary>
    public ImmutableArray<Product> Products { get; }

    /// <summary>建物の一覧．</summary>
    public ImmutableArray<Building> Buildings { get; }

    /// <summary>集落の情報．データに無ければ null．</summary>
    public SettlementData? Settlement { get; init; }

    /// <summary>農場・作物・肥料・畜産の情報．データに無ければ null．</summary>
    public FarmingData? Farming { get; init; }

    /// <summary>読み飛ばしたものの説明（ログ用）．</summary>
    public ImmutableArray<string> Warnings { get; }

    /// <summary>本体と DLC のほかの MOD の数．</summary>
    public int ThirdPartyModCount { get; }

    /// <summary>ID が一致する製品．無ければ null．</summary>
    public Product? FindProduct(string id) => _products.GetValueOrDefault(id);

    /// <summary>ID が一致する建物．無ければ null．</summary>
    public Building? FindBuilding(string id) => _buildings.GetValueOrDefault(id);

    /// <summary>
    /// アイコンのファイルの場所（データセットのフォルダの <c>icons</c> の中）．ファイルがあるときだけ返す．
    /// 区切りや「:」を含む名前と，「.」「..」は，<c>icons</c> の外を指しうるので，アイコン無しとして扱う．
    /// </summary>
    public string? ResolveIconPath(string? icon)
    {
        if (FolderPath is null || string.IsNullOrEmpty(icon) || icon is "." or ".." || icon.AsSpan().ContainsAny('/', '\\', ':'))
        {
            return null;
        }

        var path = Path.Combine(FolderPath, DatasetFields.IconsFolder, icon);
        return File.Exists(path) ? path : null;
    }
}
