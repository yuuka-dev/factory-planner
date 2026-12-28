using System.Collections.Immutable;
using System.Text.Json;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Core.Datasets;

/// <summary>
/// <c>dataset.json</c> を読んで <see cref="Dataset"/> にする．多少おかしなデータでも落ちずに読む．
/// 知らない項目は無視し，無い項目は「不明」とする（型の違う値や，表せない数も「無い」と同じ）．
/// 使えない 1 件（ID が無い，所要時間が 0 以下，など）は，それだけを読み飛ばして <see cref="Dataset.Warnings"/> に残す．
/// </summary>
public static partial class DatasetReader
{
    /// <summary>読める形式の版．</summary>
    public const int SupportedFormatVersion = DatasetFields.CurrentFormatVersion;

    /// <summary>JSON の文字列を読む．<paramref name="folderPath"/> はデータセットのフォルダ（アイコンの場所と，ゲームの名前の代わりに使う）．</summary>
    /// <exception cref="DatasetException">JSON として読めないか，形式の版が違う．</exception>
    public static Dataset Parse(string json, string? folderPath = null)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return ReadRoot(document.RootElement, folderPath);
        }
        // 片方だけのサロゲートの \u 書きは，解析は通り，文字にするところで InvalidOperationException になる
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            throw new DatasetException(DatasetError.Broken, $"{DatasetFields.FileName} が JSON として読めません．", e);
        }
    }

    /// <summary><paramref name="folderPath"/> の中の <c>dataset.json</c> を読む．</summary>
    /// <exception cref="DatasetException">ファイルが無いか，読めない．</exception>
    public static Dataset Read(string folderPath)
    {
        var folder = Path.GetFullPath(folderPath);
        var file = Path.Combine(folder, DatasetFields.FileName);
        string json;
        try
        {
            // 読んでいる間も，書き出す側がファイルを置き換えられる（File.Replace）ように，削除の共有も許して開く
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var reader = new StreamReader(stream);   // 読み方は File.ReadAllText と同じ（UTF-8．BOM は読み飛ばす）
            json = reader.ReadToEnd();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new DatasetException(DatasetError.NotFound, $"{file} がありません．", e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new DatasetException(DatasetError.Broken, $"{file} が開けません．", e);
        }

        return Parse(json, folder);
    }

    private static Dataset ReadRoot(JsonElement root, string? folderPath)
    {
        // 根がオブジェクトでないときも，項目は「無い」になる
        if (ReadInt(root, DatasetFields.FormatVersion) is not { } version)
        {
            throw new DatasetException(DatasetError.Broken, $"{DatasetFields.FileName} に形式の版がありません．");
        }

        if (version != SupportedFormatVersion)
        {
            throw new DatasetException(
                version < SupportedFormatVersion ? DatasetError.TooOld : DatasetError.TooNew,
                $"形式の版 {version} のデータは読めません（読めるのは版 {SupportedFormatVersion}）．");
        }

        // game が無ければ，中の項目も「無い」になる
        TryGet(root, DatasetFields.Game, out var game);
        var warnings = new List<string>();
        var mods = ReadMods(root, warnings);
        var products = ReadProducts(root, warnings);
        var productIds = products.Select(product => product.Id).ToHashSet(StringComparer.Ordinal);
        var buildings = ReadBuildings(root, productIds, warnings);
        var settlement = ReadSettlement(root, productIds, warnings);
        var farming = ReadFarming(root, productIds, warnings);
        var gameName = ReadString(game, DatasetFields.Name);
        return new Dataset(
            folderPath,
            version,
            ReadTime(root, DatasetFields.ExportedAtUtc),
            string.IsNullOrWhiteSpace(gameName) ? FolderName(folderPath) : gameName,   // 空や空白だけの名前も「無い」
            ReadString(game, DatasetFields.Version),
            [.. ReadArray(root, DatasetFields.Languages).Select(AsString).OfType<string>()],
            mods,
            products,
            buildings,
            [.. warnings])
        {
            Settlement = settlement,
            Farming = farming,
        };
    }

    private static string FolderName(string? folderPath) =>
        folderPath is null ? "" : Path.GetFileName(Path.TrimEndingDirectorySeparator(folderPath));

    private static ImmutableArray<ModInfo> ReadMods(JsonElement root, List<string> warnings)
    {
        var mods = ImmutableArray.CreateBuilder<ModInfo>();
        foreach (var mod in ReadArray(root, DatasetFields.Mods))
        {
            if (ReadId(mod, DatasetFields.Id) is not { } id)
            {
                warnings.Add("ID の無い MOD を読み飛ばしました．");
                continue;
            }

            var kind = ReadString(mod, DatasetFields.Kind) switch
            {
                DatasetFields.ModKindCore => ModKind.Core,
                DatasetFields.ModKindDlc => ModKind.Dlc,
                DatasetFields.ModKindThirdParty => ModKind.ThirdParty,
                _ => ModKind.Unknown,
            };
            mods.Add(new ModInfo(id, ReadString(mod, DatasetFields.DisplayName), ReadString(mod, DatasetFields.Version), kind));
        }

        return mods.ToImmutable();
    }

    private static ImmutableArray<Product> ReadProducts(JsonElement root, List<string> warnings)
    {
        var products = ImmutableArray.CreateBuilder<Product>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var product in ReadArray(root, DatasetFields.Products))
        {
            if (ReadId(product, DatasetFields.Id) is not { } id)
            {
                warnings.Add("ID の無い製品を読み飛ばしました．");
                continue;
            }

            if (!ids.Add(id))
            {
                warnings.Add($"ID が重なる製品 {id} は，最初の 1 件だけを使います．");
                continue;
            }

            var kind = ReadString(product, DatasetFields.Kind) switch
            {
                DatasetFields.ProductKindCountable => ProductKind.Countable,
                DatasetFields.ProductKindLoose => ProductKind.Loose,
                DatasetFields.ProductKindFluid => ProductKind.Fluid,
                DatasetFields.ProductKindMolten => ProductKind.Molten,
                DatasetFields.ProductKindVirtual => ProductKind.Virtual,
                _ => ProductKind.Unknown,
            };
            products.Add(new Product(id, ReadNames(product), kind, ReadString(product, DatasetFields.Mod), ReadString(product, DatasetFields.Icon)));
        }

        return products.ToImmutable();
    }

    private static ImmutableArray<Building> ReadBuildings(JsonElement root, HashSet<string> productIds, List<string> warnings)
    {
        var buildings = ImmutableArray.CreateBuilder<Building>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var building in ReadArray(root, DatasetFields.Buildings))
        {
            if (ReadId(building, DatasetFields.Id) is not { } id)
            {
                warnings.Add("ID の無い建物を読み飛ばしました．");
                continue;
            }

            if (!ids.Add(id))
            {
                warnings.Add($"ID が重なる建物 {id} は，最初の 1 件だけを使います．");
                continue;
            }

            buildings.Add(new Building(
                id,
                ReadNames(building),
                ReadString(building, DatasetFields.Mod),
                ReadString(building, DatasetFields.Icon),
                ReadBool(building, DatasetFields.IsUnlocked),
                ReadInt(building, DatasetFields.Workers),
                ReadBuildCost(building, id, productIds, warnings),
                ReadRecipes(building, id, warnings)));
        }

        return buildings.ToImmutable();
    }

    // 建設の資材を読む．項目が無ければ null（不明）．配列でないか，1 件でもおかしければ，丸ごと null にして警告する
    // （一部だけを出すと，少なく見えてしまう）
    private static ImmutableArray<BuildCostItem>? ReadBuildCost(JsonElement building, string buildingId, HashSet<string> productIds,
        List<string> warnings)
    {
        if (!TryGet(building, DatasetFields.BuildCost, out var cost))
        {
            return null;
        }

        if (cost.ValueKind == JsonValueKind.Array && ReadBuildCostItems(cost, productIds) is { } items)
        {
            return items;
        }

        warnings.Add($"建物 {buildingId} の建設コストは中身がおかしいので，不明にします．");
        return null;
    }

    // 配列の中身を読む．どれも「製品の一覧にある ID」と「1 以上の整数の個数」で，製品が重ならなければ並びを，そうでなければ null を返す
    private static ImmutableArray<BuildCostItem>? ReadBuildCostItems(JsonElement cost, HashSet<string> productIds)
    {
        var items = ImmutableArray.CreateBuilder<BuildCostItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in cost.EnumerateArray())
        {
            if (ReadId(item, DatasetFields.Product) is not { } productId || !productIds.Contains(productId) || !seen.Add(productId)
                || ReadLong(item, DatasetFields.Quantity) is not { } quantity || quantity < 1)
            {
                return null;
            }

            items.Add(new BuildCostItem(productId, quantity));
        }

        return items.ToImmutable();
    }

    private static ImmutableArray<Recipe> ReadRecipes(JsonElement building, string buildingId, List<string> warnings)
    {
        var recipes = ImmutableArray.CreateBuilder<Recipe>();
        var ids = new HashSet<string>(StringComparer.Ordinal);   // 読み飛ばしたレシピの ID は入れない
        foreach (var recipe in ReadArray(building, DatasetFields.Recipes))
        {
            if (ReadId(recipe, DatasetFields.Id) is not { } id)
            {
                warnings.Add($"建物 {buildingId} の，ID の無いレシピを読み飛ばしました．");
                continue;
            }

            var label = $"建物 {buildingId} のレシピ {id}";
            if (ids.Contains(id))
            {
                warnings.Add($"{label} は ID が重なるので，最初の 1 件だけを使います．");
                continue;
            }

            // 所要時間は量を割る数なので，0 以下のレシピは使えない
            if (ReadInt(recipe, DatasetFields.DurationTicks) is not { } ticks || ticks <= 0)
            {
                warnings.Add($"{label} は所要時間が無いか 0 以下なので，読み飛ばしました．");
                continue;
            }

            var inputs = ReadItems(recipe, DatasetFields.Inputs, label, warnings);
            var outputs = ReadItems(recipe, DatasetFields.Outputs, label, warnings);
            if (inputs.Concat(outputs).Any(item => item.Quantity?.Sign < 0))
            {
                warnings.Add($"{label} は量が負なので，読み飛ばしました．");
                continue;
            }

            ids.Add(id);
            recipes.Add(new Recipe(
                id,
                ReadNames(recipe),
                ReadBool(recipe, DatasetFields.IsUnlocked),
                ticks,
                ReadString(recipe, DatasetFields.DestroyReason),
                ReadRational(recipe, DatasetFields.ElectricityKw),
                ReadRational(recipe, DatasetFields.GeneratedKw),
                inputs,
                outputs));
        }

        return recipes.ToImmutable();
    }

    // レシピの入力か出力（side）を読む
    private static ImmutableArray<RecipeItem> ReadItems(JsonElement recipe, string side, string recipeLabel, List<string> warnings)
    {
        var items = ImmutableArray.CreateBuilder<RecipeItem>();
        foreach (var item in ReadArray(recipe, side))
        {
            if (ReadId(item, DatasetFields.Product) is not { } productId)
            {
                warnings.Add($"{recipeLabel} の，製品の ID の無い入出力を読み飛ばしました．");
                continue;
            }

            items.Add(new RecipeItem(productId, ReadRational(item, DatasetFields.Quantity), ReadBool(item, DatasetFields.IsRate) ?? false));
        }

        return items.ToImmutable();
    }

    private static LocalizedNames ReadNames(JsonElement owner)
    {
        if (!TryGet(owner, DatasetFields.Names, out var names) || names.ValueKind != JsonValueKind.Object)
        {
            return LocalizedNames.Empty;
        }

        return new LocalizedNames(
            from property in names.EnumerateObject()
            where property.Value.ValueKind == JsonValueKind.String
            select KeyValuePair.Create(property.Name, property.Value.GetString()!));
    }

    // owner がオブジェクトで，name の項目があるときだけ true
    private static bool TryGet(JsonElement owner, string name, out JsonElement value)
    {
        value = default;
        return owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out value);
    }

    // ここから下の読み方は，項目が無いときも，型が違うときも null（配列は空）
    private static string? AsString(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? ReadString(JsonElement owner, string name) => TryGet(owner, name, out var value) ? AsString(value) : null;

    // ID は，空文字も「無い」
    private static string? ReadId(JsonElement owner, string name) => ReadString(owner, name) is { Length: > 0 } id ? id : null;

    private static bool? ReadBool(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    private static int? ReadInt(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static long? ReadLong(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;

    private static Rational? ReadRational(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)
            ? Rational.FromDecimal(number)
            : null;

    private static DateTimeOffset? ReadTime(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var time)
            ? time
            : null;

    private static IEnumerable<JsonElement> ReadArray(JsonElement owner, string name) =>
        TryGet(owner, name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [];
}
