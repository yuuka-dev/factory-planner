using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// ゲームから読んだままの値（<see cref="RawSnapshot"/>）を，<c>dataset.json</c> の形に組み立てる．
/// 直せるものは直し，使えないものは入れずに，<see cref="AssembledDataset.Notes"/> に書く．
/// </summary>
public static partial class DatasetAssembler
{
    /// <summary>1 か月のティック数．所要時間が 0 以下でも，月あたりの量しか無いレシピは，この時間にする．</summary>
    public const int TicksPerMonth = 600;

    private const string EnglishLanguage = "en-US";
    private const string UnknownLanguage = "und";

    /// <summary>
    /// 組み立てる．<paramref name="snapshot"/> は変えない．建物と製品は ID の順に並べるので，ID が重ならなければ，
    /// 建物と製品を読み取った順が違っても同じ結果になる（MOD とレシピは，順を保つ）．
    /// </summary>
    /// <param name="snapshot">ゲームから読んだままの値．</param>
    /// <param name="exportedAtUtc">書き出した時刻．UTC でなければ，UTC に直す．</param>
    public static AssembledDataset Assemble(RawSnapshot snapshot, DateTime exportedAtUtc)
    {
        var notes = new List<string>();
        var dataset = new DatasetDto
        {
            ExportedAtUtc = exportedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            GameName = snapshot.GameName,
            GameVersion = snapshot.GameVersion,
        };

        var language = snapshot.Language.Length > 0 ? snapshot.Language : UnknownLanguage;
        dataset.Languages.Add(language);
        if (language != EnglishLanguage)
        {
            dataset.Languages.Add(EnglishLanguage);
        }

        AddMods(dataset, snapshot.Mods);

        var rawProducts = FirstById(snapshot.Products, static product => product.Id);
        var rawBuildings = FirstById(
            snapshot.Buildings,
            static building => building.Id,
            id => notes.Add($"建物 {id} が 2 回以上あるので，先のものだけを使いました．"));

        // 製品は，残った建物のレシピと建設の資材，集落と農場に出てくるものだけなので，それらを先に組み立てる
        AddBuildings(dataset, rawBuildings.Values, rawProducts, language, notes);
        var settlement = snapshot.Settlement is { } rawSettlement
            ? ToSettlement(rawSettlement, rawProducts, language, notes)
            : null;
        dataset.Settlement = settlement?.Dto;
        var farming = snapshot.Farming is { } rawFarming
            ? ToFarming(rawFarming, rawProducts, language, notes)
            : null;
        dataset.Farming = farming?.Dto;
        AddProducts(dataset, rawProducts, language, notes);
        var icons = AssignIcons(dataset, rawProducts, rawBuildings, settlement, farming);

        return new AssembledDataset(dataset, icons, notes);
    }

    // ID で引けるようにする．同じ ID が 2 回あれば，先のもの
    private static Dictionary<string, T> FirstById<T>(List<T> items, Func<T, string> idOf, Action<string>? onDuplicate = null)
    {
        var byId = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var id = idOf(item);
            if (byId.ContainsKey(id))
            {
                onDuplicate?.Invoke(id);
            }
            else
            {
                byId.Add(id, item);
            }
        }

        return byId;
    }

    // 順はそのまま．ID の無いものと，2 回目以降の同じ ID は落とす
    private static void AddMods(DatasetDto dataset, List<RawMod> mods)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mod in mods)
        {
            if (mod.Id.Length > 0 && ids.Add(mod.Id))
            {
                dataset.Mods.Add(new ModDto { Id = mod.Id, DisplayName = mod.DisplayName, Version = mod.Version, Kind = mod.Kind });
            }
        }
    }

    // 建物を ID の順に詰める．レシピが 1 つも残らない建物は入れない
    private static void AddBuildings(DatasetDto dataset, IEnumerable<RawBuilding> rawBuildings,
        Dictionary<string, RawProduct> rawProducts, string language, List<string> notes)
    {
        var omitted = new List<string>();
        foreach (var raw in rawBuildings.OrderBy(static building => building.Id, StringComparer.Ordinal))
        {
            var building = ToBuilding(raw, rawProducts, language, notes);
            if (building.Recipes.Count > 0)
            {
                dataset.Buildings.Add(building);
            }
            else
            {
                omitted.Add(building.Id);
            }
        }

        if (omitted.Count > 0)
        {
            notes.Add($"入れられるレシピの無い建物 {omitted.Count} 件は，入れていません: {string.Join("，", omitted)}");
        }
    }

    // レシピの順はそのまま．レシピの ID は，この建物の中で重ならないようにする
    private static BuildingDto ToBuilding(RawBuilding raw, Dictionary<string, RawProduct> rawProducts, string language, List<string> notes)
    {
        var building = new BuildingDto();
        FillBuildingHead(building, raw, language);

        var usedIds = new HashSet<string>(StringComparer.Ordinal);   // 入れなかったレシピの ID は，含めない
        foreach (var rawRecipe in raw.Recipes)
        {
            if (ToRecipe(rawRecipe, raw.Id, rawProducts, language, notes) is not { } recipe)
            {
                continue;
            }

            var id = recipe.Id;
            for (var number = 2; !usedIds.Add(recipe.Id); number++)
            {
                recipe.Id = $"{id}~{number}";
            }

            if (recipe.Id != id)
            {
                notes.Add($"建物 {raw.Id} のレシピ {id} は ID が重なるので，{recipe.Id} にしました．");
            }

            building.Recipes.Add(recipe);
        }

        // レシピの無い建物は入れないので，資材も見ない
        if (building.Recipes.Count > 0)
        {
            building.BuildCost = ToBuildCost(raw, rawProducts, notes);
        }

        return building;
    }

    // 建物・農場・畜産の建物に共通の項目を詰める（アイコンと建設コストは，別に決める）
    private static void FillBuildingHead(BuildingBaseDto building, RawBuilding raw, string language)
    {
        building.Id = raw.Id;
        building.Mod = raw.ModId;
        building.IsUnlocked = raw.IsUnlocked;
        building.Workers = raw.Workers;
        AddNames(building.Names, language, raw.Name, raw.EnglishName);
    }

    // 建設の資材を，製品の ID の順に並べる（同じ製品は足す）．1 つでもおかしければ，丸ごと不明（null）にする．
    // 一部だけを出すと，少なく見えてしまうため
    private static List<BuildCostItemDto>? ToBuildCost(RawBuilding raw, Dictionary<string, RawProduct> rawProducts, List<string> notes)
    {
        if (raw.BuildCost is null)
        {
            return null;
        }

        var quantities = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var item in raw.BuildCost)
        {
            // 電力の製品は products に入れないので，資材にもできない
            if (item.Quantity <= 0 || !rawProducts.TryGetValue(item.ProductId, out var product) || product.IsElectricity)
            {
                notes.Add($"建物 {raw.Id} の建設コストは，資材 {item.ProductId}（個数 {item.Quantity}）が使えないので，不明にしました．");
                return null;
            }

            quantities.TryGetValue(item.ProductId, out var total);
            quantities[item.ProductId] = total + item.Quantity;
        }

        return quantities.Select(static pair => new BuildCostItemDto { Product = pair.Key, Quantity = pair.Value }).ToList();
    }

    // 入れないレシピは null を返し，理由を notes に書く．ID の重なりは，呼ぶ側が直す
    private static RecipeDto? ToRecipe(RawRecipe raw, string buildingId, Dictionary<string, RawProduct> rawProducts,
        string language, List<string> notes)
    {
        var recipe = new RecipeDto
        {
            Id = raw.Id.Length > 0 ? raw.Id : buildingId,
            DestroyReason = raw.DestroyReason,
            IsUnlocked = raw.IsUnlocked,
            DurationTicks = raw.DurationTicks,
        };
        AddNames(recipe.Names, language, raw.Name, raw.EnglishName);
        recipe.ElectricityKw = raw.ElectricityKw + AddItems(recipe.Inputs, raw.Inputs, rawProducts, isOutput: false);
        recipe.GeneratedKw = AddItems(recipe.Outputs, raw.Outputs, rawProducts, isOutput: true);

        if (recipe.DurationTicks <= 0)
        {
            // 1 回ごとの量は所要時間で割って使うので，所要時間が無いと意味が決まらない
            if (!recipe.Inputs.Concat(recipe.Outputs).All(static item => item.IsRate))
            {
                notes.Add($"建物 {buildingId} のレシピ {recipe.Id} は，所要時間が 0 以下で 1 回ごとの量があるので，入れていません．");
                return null;
            }

            recipe.DurationTicks = TicksPerMonth;
        }

        if (recipe.Inputs.Count == 0 && recipe.Outputs.Count == 0 && recipe.GeneratedKw == 0)
        {
            notes.Add($"建物 {buildingId} のレシピ {recipe.Id} は，入出力も発電も無いので，入れていません．");
            return null;
        }

        return recipe;
    }

    // 入出力の片側を items に詰めて，外した電力の製品の量の合計（kW）を返す．同じ製品は，最初の位置の 1 つにまとめる
    private static decimal AddItems(List<RecipeItemDto> items, List<RawItem> rawItems,
        Dictionary<string, RawProduct> rawProducts, bool isOutput)
    {
        decimal electricityKw = 0;
        var byProduct = new Dictionary<string, RecipeItemDto>(StringComparer.Ordinal);
        foreach (var raw in rawItems)
        {
            if (rawProducts.TryGetValue(raw.ProductId, out var product) && product.IsElectricity)
            {
                electricityKw += raw.Quantity;
                continue;
            }

            // 出力の 0 は「実行するときに決まる」の意味なので，不明にする
            decimal? quantity = isOutput && raw.Quantity == 0 ? null : raw.Quantity;
            if (byProduct.TryGetValue(raw.ProductId, out var merged))
            {
                merged.Quantity += quantity;   // どちらかが不明なら，不明
                continue;
            }

            var item = new RecipeItemDto { Product = raw.ProductId, Quantity = quantity, IsRate = raw.IsRate };
            byProduct.Add(raw.ProductId, item);
            items.Add(item);
        }

        return electricityKw;
    }

    // 残った建物の，レシピの入出力と建設の資材，それに集落と農場に出てくる製品を，ID の順に詰める
    private static void AddProducts(DatasetDto dataset, Dictionary<string, RawProduct> rawProducts, string language, List<string> notes)
    {
        var inRecipes = dataset.Buildings
            .SelectMany(static building => building.Recipes)
            .SelectMany(static recipe => recipe.Inputs.Concat(recipe.Outputs))
            .Select(static item => item.Product);
        var inBuildCosts = dataset.Buildings
            .Concat<BuildingBaseDto>(FarmingBuildings(dataset.Farming))
            .SelectMany(static building => building.BuildCost ?? Enumerable.Empty<BuildCostItemDto>())
            .Select(static item => item.Product);
        var ids = inRecipes.Concat(inBuildCosts)
            .Concat(SettlementProductIds(dataset.Settlement))
            .Concat(FarmingProductIds(dataset.Farming))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static id => id, StringComparer.Ordinal);
        foreach (var id in ids)
        {
            var product = new ProductDto { Id = id };
            if (rawProducts.TryGetValue(id, out var raw))
            {
                product.Kind = raw.Kind;
                product.Mod = raw.ModId;
                AddNames(product.Names, language, raw.Name, raw.EnglishName);
            }
            else
            {
                notes.Add($"製品 {id} の情報が読み取れていないので，ID だけで入れました．");
            }

            dataset.Products.Add(product);
        }
    }

    // アイコンの名前を，製品，建物，集落の施設・病院・住宅，作物・農場・畜産（それぞれ ID の順）の順に割り当てる．
    // 絵の無いものには割り当てない
    private static List<IconRequest> AssignIcons(DatasetDto dataset, Dictionary<string, RawProduct> rawProducts,
        Dictionary<string, RawBuilding> rawBuildings, AssembledSettlement? settlement, AssembledFarming? farming)
    {
        var icons = new List<IconRequest>();
        var names = new IconNameAllocator();

        string? Request(string id, string? sourcePath)
        {
            if (sourcePath is not { Length: > 0 })
            {
                return null;
            }

            var fileName = names.Allocate(id);
            icons.Add(new IconRequest(sourcePath, fileName));
            return fileName;
        }

        foreach (var product in dataset.Products)
        {
            product.Icon = rawProducts.TryGetValue(product.Id, out var raw) ? Request(product.Id, raw.IconPath) : null;
        }

        foreach (var building in dataset.Buildings)
        {
            building.Icon = Request(building.Id, rawBuildings[building.Id].IconPath);
        }

        if (settlement is not null)
        {
            AssignSettlementIcons(settlement, Request);
        }

        if (farming is not null)
        {
            AssignFarmingIcons(farming, Request);
        }

        return icons;
    }

    // いまの言語の名前と，英語の名前を入れる．いまの言語が英語なら 1 つだけで，英語の名前は，いまの言語の名前が無いときの代わり
    private static void AddNames(SortedDictionary<string, string> names, string language, string name, string? englishName)
    {
        if (name.Length > 0)
        {
            names[language] = name;
        }

        if (englishName is { Length: > 0 } && (language != EnglishLanguage || name.Length == 0))
        {
            names[EnglishLanguage] = englishName;
        }
    }
}

/// <summary>組み立てた結果．</summary>
public sealed class AssembledDataset
{
    /// <summary>組み立てた結果をまとめる．</summary>
    /// <param name="dataset"><c>dataset.json</c> に書く中身．</param>
    /// <param name="icons">書くべきアイコン．</param>
    /// <param name="notes">飛ばしたものなどの説明．</param>
    public AssembledDataset(DatasetDto dataset, IReadOnlyList<IconRequest> icons, IReadOnlyList<string> notes)
    {
        Dataset = dataset;
        Icons = icons;
        Notes = notes;
    }

    /// <summary><c>dataset.json</c> に書く中身．</summary>
    public DatasetDto Dataset { get; }

    /// <summary>書くべきアイコン．製品，建物，集落の施設・病院・住宅，作物・農場・畜産（それぞれ ID の順）の順．</summary>
    public IReadOnlyList<IconRequest> Icons { get; }

    /// <summary>飛ばしたもの，付け替えた ID など（報告に書く）．<see cref="RawSnapshot.Notes"/> は含まない．</summary>
    public IReadOnlyList<string> Notes { get; }
}

/// <summary>書き出すアイコンの 1 つ．</summary>
public sealed class IconRequest
{
    /// <summary>ゲームの中の絵の場所と，書くファイルの名前の組を作る．</summary>
    /// <param name="sourcePath">ゲームの中の絵の場所．</param>
    /// <param name="fileName"><c>icons</c> フォルダの中のファイル名．</param>
    public IconRequest(string sourcePath, string fileName)
    {
        SourcePath = sourcePath;
        FileName = fileName;
    }

    /// <summary>ゲームの中の絵の場所．</summary>
    public string SourcePath { get; }

    /// <summary><c>icons</c> フォルダの中のファイル名．</summary>
    public string FileName { get; }
}
