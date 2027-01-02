using System.Collections.Immutable;
using System.Text.Json;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Core.Datasets;

// 集落の項目（settlement）の読み方．要素どうしは独立しているので，おかしい要素だけを読み飛ばし，1 件につき 1 つ警告する
public static partial class DatasetReader
{
    // 項目が無ければ null（集落の情報なし）．オブジェクトでなければ，null にして警告する
    private static SettlementData? ReadSettlement(JsonElement root, HashSet<string> productIds, List<string> warnings)
    {
        if (!TryGet(root, DatasetFields.Settlement, out var settlement))
        {
            return null;
        }

        if (settlement.ValueKind != JsonValueKind.Object)
        {
            warnings.Add("集落の情報は中身がおかしいので，読み飛ばしました．");
            return null;
        }

        // 需要と区分は，ほかの要素が参照するので，先に読む
        var needs = ReadPopNeeds(settlement, warnings);
        var needIds = needs.Select(need => need.Id).ToHashSet(StringComparer.Ordinal);
        var categories = ReadFoodCategories(settlement, warnings);
        var categoryIds = categories.Select(category => category.Id).ToHashSet(StringComparer.Ordinal);

        return new SettlementData(
            needs,
            categories,
            ReadFoods(settlement, productIds, categoryIds, warnings),
            ReadModules(settlement, productIds, needIds, warnings),
            ReadHospitals(settlement, productIds, needIds, warnings),
            ReadHousing(settlement, needIds, warnings),
            ReadLandfillProduct(settlement, productIds, warnings),
            ReadLandfillAmount(settlement, warnings),
            ReadCurrentPopulation(settlement, warnings));
    }

    private static ImmutableArray<PopNeed> ReadPopNeeds(JsonElement settlement, List<string> warnings)
    {
        var needs = ImmutableArray.CreateBuilder<PopNeed>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var need in ReadArray(settlement, DatasetFields.Needs))
        {
            if (ReadNewId(need, DatasetFields.Id, "集落の需要", ids, warnings) is not { } id)
            {
                continue;
            }

            ids.Add(id);
            var kind = ReadString(need, DatasetFields.Kind) switch
            {
                DatasetFields.NeedKindFood => PopNeedKind.Food,
                DatasetFields.NeedKindHealthcare => PopNeedKind.Healthcare,
                _ => PopNeedKind.Other,
            };
            var label = $"集落の需要 {id}";
            needs.Add(new PopNeed(
                id,
                ReadNames(need),
                kind,
                ReadRational(need, DatasetFields.Unity) ?? Rational.Zero,
                ReadMultiplier(need, DatasetFields.ConsumptionMultiplier, label, warnings),
                ReadMultiplier(need, DatasetFields.UnityMultiplier, label, warnings)));
        }

        return needs.ToImmutable();
    }

    // 倍率．項目が無ければ 1．負や数でないものは，1 にして警告する（需要を捨てると，その施設まで消えるため）
    private static Rational ReadMultiplier(JsonElement need, string name, string label, List<string> warnings)
    {
        if (!TryGet(need, name, out _))
        {
            return Rational.One;
        }

        if (ReadAmount(need, name) is { } multiplier)
        {
            return multiplier;
        }

        warnings.Add($"{label} の倍率（{name}）がおかしいので，1 にします．");
        return Rational.One;
    }

    private static ImmutableArray<FoodCategory> ReadFoodCategories(JsonElement settlement, List<string> warnings)
    {
        var categories = ImmutableArray.CreateBuilder<FoodCategory>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var category in ReadArray(settlement, DatasetFields.FoodCategories))
        {
            if (ReadNewId(category, DatasetFields.Id, "食料の区分", ids, warnings) is not { } id)
            {
                continue;
            }

            ids.Add(id);
            categories.Add(new FoodCategory(id, ReadNames(category),
                ReadBool(category, DatasetFields.HasHealthBenefit) ?? false));
        }

        return categories.ToImmutable();
    }

    private static ImmutableArray<Food> ReadFoods(JsonElement settlement, HashSet<string> productIds, HashSet<string> categoryIds,
        List<string> warnings)
    {
        var foods = ImmutableArray.CreateBuilder<Food>();
        var ids = new HashSet<string>(StringComparer.Ordinal);   // 食料は，製品の ID で区別する
        foreach (var food in ReadArray(settlement, DatasetFields.Foods))
        {
            if (ReadNewId(food, DatasetFields.Product, "食料", ids, warnings) is not { } productId)
            {
                continue;
            }

            if (!productIds.Contains(productId)
                || ReadId(food, DatasetFields.Category) is not { } category || !categoryIds.Contains(category)
                || ReadAmount(food, DatasetFields.PerHundredPopsPerMonth) is not { } amount)
            {
                warnings.Add($"食料 {productId} は，製品か区分が見つからないか，量がおかしいので，読み飛ばしました．");
                continue;
            }

            ids.Add(productId);
            foods.Add(new Food(productId, category, amount, ReadRational(food, DatasetFields.Unity) ?? Rational.Zero));
        }

        return foods.ToImmutable();
    }

    private static ImmutableArray<SettlementModule> ReadModules(JsonElement settlement, HashSet<string> productIds,
        HashSet<string> needIds, List<string> warnings)
    {
        var modules = ImmutableArray.CreateBuilder<SettlementModule>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in ReadArray(settlement, DatasetFields.Modules))
        {
            if (ReadNewId(module, DatasetFields.Id, "集落の施設", ids, warnings) is not { } id)
            {
                continue;
            }

            var label = $"集落の施設 {id}";
            if (ReadId(module, DatasetFields.Need) is not { } need || !needIds.Contains(need))
            {
                warnings.Add($"{label} は，需要が見つからないので，読み飛ばしました．");
                continue;
            }

            // 入れる量か電力がおかしい施設は，少なく見えないように，丸ごと読み飛ばす
            SettlementFlow? input = null;
            var electricity = Rational.Zero;
            var isBroken = false;
            if (HasValue(module, DatasetFields.Input, out var inputElement))
            {
                input = ReadFlow(inputElement, productIds);
                isBroken = input is null;
            }

            if (HasValue(module, DatasetFields.ElectricityKwPerPop, out _))
            {
                if (ReadAmount(module, DatasetFields.ElectricityKwPerPop) is { } kw)
                {
                    electricity = kw;
                }
                else
                {
                    isBroken = true;
                }
            }

            if (input is { PerPopPerMonth.IsZero: true })
            {
                input = null;
            }

            if (isBroken || (input is null && electricity.IsZero))
            {
                warnings.Add($"{label} は，入れる製品も電力も無いか，おかしいので，読み飛ばしました．");
                continue;
            }

            // 出す製品だけがおかしいときは，出す製品なしで残す
            SettlementFlow? output = null;
            if (HasValue(module, DatasetFields.Output, out var outputElement))
            {
                output = ReadFlow(outputElement, productIds);
                if (output is null)
                {
                    warnings.Add($"{label} の出す製品がおかしいので，出す製品なしにします．");
                }
                else if (output.PerPopPerMonth.IsZero)
                {
                    output = null;
                }
            }

            ids.Add(id);
            modules.Add(new SettlementModule(
                id,
                ReadNames(module),
                ReadString(module, DatasetFields.Mod),
                ReadString(module, DatasetFields.Icon),
                ReadBool(module, DatasetFields.IsUnlocked),
                need,
                input,
                output,
                electricity));
        }

        return modules.ToImmutable();
    }

    // 入れる製品か出す製品．製品が一覧に無いか，量がおかしければ null
    private static SettlementFlow? ReadFlow(JsonElement flow, HashSet<string> productIds) =>
        ReadId(flow, DatasetFields.Product) is { } productId && productIds.Contains(productId)
        && ReadAmount(flow, DatasetFields.PerPopPerMonth) is { } amount
            ? new SettlementFlow(productId, amount)
            : null;

    private static ImmutableArray<Hospital> ReadHospitals(JsonElement settlement, HashSet<string> productIds,
        HashSet<string> needIds, List<string> warnings)
    {
        var hospitals = ImmutableArray.CreateBuilder<Hospital>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var hospital in ReadArray(settlement, DatasetFields.Hospitals))
        {
            if (ReadNewId(hospital, DatasetFields.Id, "病院", ids, warnings) is not { } id)
            {
                continue;
            }

            var label = $"病院 {id}";
            var listed = ReadArray(hospital, DatasetFields.Supplies).Select(AsString).ToList();
            var supplies = listed.OfType<string>().Where(productIds.Contains).Distinct(StringComparer.Ordinal).ToImmutableArray();
            if (ReadId(hospital, DatasetFields.Need) is not { } need || !needIds.Contains(need) || supplies.IsEmpty
                || ReadAmount(hospital, DatasetFields.PerHundredPopsPerMonth) is not { } amount)
            {
                warnings.Add($"{label} は，需要か医療品が見つからないか，量がおかしいので，読み飛ばしました．");
                continue;
            }

            if (listed.Any(supply => supply is null || !productIds.Contains(supply)))
            {
                warnings.Add($"{label} の医療品のうち，製品の一覧に無いものを外しました．");
            }

            ids.Add(id);
            hospitals.Add(new Hospital(
                id,
                ReadNames(hospital),
                ReadString(hospital, DatasetFields.Mod),
                ReadString(hospital, DatasetFields.Icon),
                ReadBool(hospital, DatasetFields.IsUnlocked),
                need,
                supplies,
                amount));
        }

        return hospitals.ToImmutable();
    }

    private static ImmutableArray<Housing> ReadHousing(JsonElement settlement, HashSet<string> needIds, List<string> warnings)
    {
        var housing = ImmutableArray.CreateBuilder<Housing>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var house in ReadArray(settlement, DatasetFields.Housing))
        {
            if (ReadNewId(house, DatasetFields.Id, "住宅", ids, warnings) is not { } id)
            {
                continue;
            }

            var isDropped = false;   // 外した行があるか（警告は，住宅につき 1 件）

            var needsIncreases = ImmutableArray.CreateBuilder<NeedIncrease>();
            foreach (var row in ReadArray(house, DatasetFields.NeedsIncreases))
            {
                if (ReadId(row, DatasetFields.Need) is { } need && needIds.Contains(need)
                    && ReadAmount(row, DatasetFields.Percent) is { } percent)
                {
                    needsIncreases.Add(new NeedIncrease(need, percent));
                }
                else
                {
                    isDropped = true;
                }
            }

            var unityIncreases = ImmutableArray.CreateBuilder<UnityIncrease>();
            foreach (var row in ReadArray(house, DatasetFields.UnityIncreases))
            {
                // 挙げた需要の 1 つでも使えなければ，行ごと外す（需要だけを外すと，条件がゆるくなる．書く側と同じ）
                var listed = ReadArray(row, DatasetFields.Needs).Select(AsString).ToList();
                var needs = listed.OfType<string>().Where(needIds.Contains).ToImmutableArray();
                if (!needs.IsEmpty && needs.Length == listed.Count && ReadAmount(row, DatasetFields.Percent) is { } percent)
                {
                    unityIncreases.Add(new UnityIncrease(needs, percent));
                }
                else
                {
                    isDropped = true;
                }
            }

            if (isDropped)
            {
                warnings.Add($"住宅 {id} の増加率のうち，需要が見つからないか，おかしいものを外しました．");
            }

            ids.Add(id);
            housing.Add(new Housing(
                id,
                ReadNames(house),
                ReadString(house, DatasetFields.Mod),
                ReadString(house, DatasetFields.Icon),
                ReadBool(house, DatasetFields.IsUnlocked),
                ReadInt(house, DatasetFields.Capacity) is { } capacity && capacity > 0 ? capacity : 0,
                needsIncreases.ToImmutable(),
                unityIncreases.ToImmutable()));
        }

        return housing.ToImmutable();
    }

    private static string? ReadLandfillProduct(JsonElement settlement, HashSet<string> productIds, List<string> warnings)
    {
        if (!HasValue(settlement, DatasetFields.LandfillProduct, out _))
        {
            return null;
        }

        if (ReadId(settlement, DatasetFields.LandfillProduct) is { } id && productIds.Contains(id))
        {
            return id;
        }

        warnings.Add("ごみの製品が製品の一覧に無いので，使いません．");
        return null;
    }

    private static Rational? ReadLandfillAmount(JsonElement settlement, List<string> warnings)
    {
        if (!HasValue(settlement, DatasetFields.LandfillPerPopPerMonth, out _))
        {
            return null;
        }

        var amount = ReadAmount(settlement, DatasetFields.LandfillPerPopPerMonth);
        if (amount is null)
        {
            warnings.Add("ごみの量がおかしいので，使いません．");
        }

        return amount;
    }

    // 書き出したときの人口．0 以上の整数だけを受け，上限を超えたら上限にする．ほかは，null にして警告する
    private static long? ReadCurrentPopulation(JsonElement settlement, List<string> warnings)
    {
        if (!HasValue(settlement, DatasetFields.CurrentPopulation, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)
            && number >= 0 && decimal.Truncate(number) == number)
        {
            return (long)Math.Min(number, SettlementData.MaxPopulation);
        }

        warnings.Add("書き出したときの人口がおかしいので，使いません．");
        return null;
    }

    // 要素の ID（key の項目）を読む．無いか，すでに使った ID なら，警告して null．
    // ids に足すのは呼ぶ側（使える要素だけを足すので，読み飛ばした要素と同じ ID の，あとの要素は使える）
    private static string? ReadNewId(JsonElement element, string key, string what, HashSet<string> ids, List<string> warnings)
    {
        if (ReadId(element, key) is not { } id)
        {
            warnings.Add($"ID の無い{what}を読み飛ばしました．");
            return null;
        }

        if (ids.Contains(id))
        {
            warnings.Add($"ID が重なる{what} {id} は，最初の 1 件だけを使います．");
            return null;
        }

        return id;
    }

    // 項目があって，null でないときだけ true
    private static bool HasValue(JsonElement owner, string name, out JsonElement value) =>
        TryGet(owner, name, out value) && value.ValueKind != JsonValueKind.Null;

    // 0 以上の数．無いとき，数でないとき，負のときは null
    private static Rational? ReadAmount(JsonElement owner, string name) =>
        ReadRational(owner, name) is { Sign: >= 0 } amount ? amount : null;
}
