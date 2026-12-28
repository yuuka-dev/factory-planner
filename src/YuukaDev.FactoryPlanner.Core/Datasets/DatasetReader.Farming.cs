using System.Collections.Immutable;
using System.Text.Json;
using YuukaDev.FactoryPlanner.Core.Numerics;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Core.Datasets;

// 農場・作物・肥料・畜産の項目（farming）の読み方．集落と同じく，おかしい要素だけを読み飛ばし，1 件につき 1 つ警告する
public static partial class DatasetReader
{
    // 項目が無ければ null（農場の情報なし）．オブジェクトでなければ，null にして警告する
    private static FarmingData? ReadFarming(JsonElement root, HashSet<string> productIds, List<string> warnings)
    {
        if (!TryGet(root, DatasetFields.Farming, out var farming))
        {
            return null;
        }

        if (farming.ValueKind != JsonValueKind.Object)
        {
            warnings.Add("農場の情報は中身がおかしいので，読み飛ばしました．");
            return null;
        }

        // 作物は，農場が参照するので，先に読む
        var crops = ReadCrops(farming, productIds, warnings);
        var cropIds = crops.Select(crop => crop.Id).ToHashSet(StringComparer.Ordinal);

        return new FarmingData(
            crops,
            ReadFarms(farming, productIds, cropIds, warnings),
            ReadFertilizers(farming, productIds, warnings),
            ReadAnimalFarms(farming, productIds, warnings),
            ReadConstant(farming, DatasetFields.SameCropFertilityPenaltyPercent, warnings),
            ReadConstant(farming, DatasetFields.ReplenishAbove100Percent, warnings),
            ReadCropSlots(farming, warnings),
            ReadFarmingMultiplier(farming, DatasetFields.YieldMultiplierPercent, warnings),
            ReadFarmingMultiplier(farming, DatasetFields.WaterMultiplierPercent, warnings))
        {
            CropDemandAbove100Percent = ReadConstant(farming, DatasetFields.CropDemandAbove100Percent, warnings),
        };
    }

    private static ImmutableArray<Crop> ReadCrops(JsonElement farming, HashSet<string> productIds, List<string> warnings)
    {
        var crops = ImmutableArray.CreateBuilder<Crop>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var crop in ReadArray(farming, DatasetFields.Crops))
        {
            if (ReadNewId(crop, DatasetFields.Id, "作物", ids, warnings) is not { } id)
            {
                continue;
            }

            // 製品の項目が無いのは，何もとれない作物（休ませる枠）．あるのに使えないものは，おかしい
            string? product = null;
            if (HasValue(crop, DatasetFields.Product, out _))
            {
                product = ReadId(crop, DatasetFields.Product);
                if (product is null || !productIds.Contains(product))
                {
                    warnings.Add($"作物 {id} は，製品が見つからないので，読み飛ばしました．");
                    continue;
                }
            }

            if (ReadInt(crop, DatasetFields.DaysToGrow) is not { } days || days <= 0
                || ReadAmount(crop, DatasetFields.MinFertilityPercent) is not { } minFertility)
            {
                warnings.Add($"作物 {id} は，育つ日数か肥沃度がおかしいので，読み飛ばしました．");
                continue;
            }

            ids.Add(id);
            crops.Add(new Crop(
                id,
                ReadNames(crop),
                ReadString(crop, DatasetFields.Mod),
                ReadString(crop, DatasetFields.Icon),
                ReadBool(crop, DatasetFields.IsUnlocked),
                product,
                days,
                minFertility,
                ReadBool(crop, DatasetFields.RequiresGreenhouse) ?? false));
        }

        return crops.ToImmutable();
    }

    private static ImmutableArray<Farm> ReadFarms(JsonElement farming, HashSet<string> productIds, HashSet<string> cropIds,
        List<string> warnings)
    {
        var farms = ImmutableArray.CreateBuilder<Farm>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var farm in ReadArray(farming, DatasetFields.Farms))
        {
            if (ReadNewId(farm, DatasetFields.Id, "農場", ids, warnings) is not { } id)
            {
                continue;
            }

            if (ReadAmount(farm, DatasetFields.FertilityReplenishPercentPerDay) is not { } replenish
                || ReadAmount(farm, DatasetFields.YieldMultiplierPercent) is not { } yieldMultiplier
                || ReadAmount(farm, DatasetFields.DemandsMultiplierPercent) is not { } demandsMultiplier
                || ReadAmount(farm, DatasetFields.RainWaterPerDay) is not { } rain
                || ReadAmount(farm, DatasetFields.EvaporationPerDay) is not { } evaporation)
            {
                warnings.Add($"農場 {id} は，値がおかしいので，読み飛ばしました．");
                continue;
            }

            string? water = null;
            if (HasValue(farm, DatasetFields.WaterProduct, out _))
            {
                water = ReadId(farm, DatasetFields.WaterProduct);
                if (water is null || !productIds.Contains(water))
                {
                    warnings.Add($"農場 {id} の水の製品が製品の一覧に無いので，使いません．");
                    water = null;
                }
            }

            ids.Add(id);
            farms.Add(new Farm(
                id,
                ReadNames(farm),
                ReadString(farm, DatasetFields.Mod),
                ReadString(farm, DatasetFields.Icon),
                ReadBool(farm, DatasetFields.IsUnlocked),
                ReadInt(farm, DatasetFields.Workers),
                ReadBuildCost(farm, id, productIds, warnings),
                ReadBool(farm, DatasetFields.IsGreenhouse) ?? false,
                ReadBool(farm, DatasetFields.HasIrrigationAndFertilizer) ?? false,
                replenish,
                yieldMultiplier,
                demandsMultiplier,
                water,
                rain,
                evaporation,
                ReadFarmCrops(farm, id, cropIds, warnings)));
        }

        return farms.ToImmutable();
    }

    // 農場の中の作物の行．おかしい行だけを外す（警告は，農場につき 1 件）．肥沃度の消費は，負でもよい（肥沃度を戻す作物）
    private static ImmutableArray<FarmCrop> ReadFarmCrops(JsonElement farm, string farmId, HashSet<string> cropIds,
        List<string> warnings)
    {
        var rows = ImmutableArray.CreateBuilder<FarmCrop>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var isDropped = false;
        foreach (var row in ReadArray(farm, DatasetFields.Crops))
        {
            if (ReadId(row, DatasetFields.Crop) is { } crop && cropIds.Contains(crop) && !seen.Contains(crop)
                && ReadAmount(row, DatasetFields.Yield) is { } yield
                && ReadAmount(row, DatasetFields.WaterPerDay) is { } water
                && ReadRational(row, DatasetFields.FertilityPercentPerDay) is { } fertility)
            {
                seen.Add(crop);
                rows.Add(new FarmCrop(crop, yield, water, fertility));
            }
            else
            {
                isDropped = true;
            }
        }

        if (isDropped)
        {
            warnings.Add($"農場 {farmId} の作物の行のうち，作物が無いか，重なるか，値がおかしいものを外しました．");
        }

        return rows.ToImmutable();
    }

    private static ImmutableArray<Fertilizer> ReadFertilizers(JsonElement farming, HashSet<string> productIds,
        List<string> warnings)
    {
        var fertilizers = ImmutableArray.CreateBuilder<Fertilizer>();
        var ids = new HashSet<string>(StringComparer.Ordinal);   // 肥料は，製品の ID で区別する
        foreach (var fertilizer in ReadArray(farming, DatasetFields.Fertilizers))
        {
            if (ReadNewId(fertilizer, DatasetFields.Product, "肥料", ids, warnings) is not { } productId)
            {
                continue;
            }

            // 1 個で上がる肥沃度は，要る個数を求めるときの割る数なので，0 も使えない
            if (!productIds.Contains(productId)
                || ReadAmount(fertilizer, DatasetFields.FertilityPercentPerQuantity) is not { IsZero: false } perQuantity
                || ReadAmount(fertilizer, DatasetFields.MaxFertilityPercent) is not { } max)
            {
                warnings.Add($"肥料 {productId} は，製品が見つからないか，量がおかしいので，読み飛ばしました．");
                continue;
            }

            ids.Add(productId);
            fertilizers.Add(new Fertilizer(productId, perQuantity, max));
        }

        return fertilizers.ToImmutable();
    }

    private static ImmutableArray<AnimalFarm> ReadAnimalFarms(JsonElement farming, HashSet<string> productIds,
        List<string> warnings)
    {
        var farms = ImmutableArray.CreateBuilder<AnimalFarm>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var farm in ReadArray(farming, DatasetFields.AnimalFarms))
        {
            if (ReadNewId(farm, DatasetFields.Id, "畜産の建物", ids, warnings) is not { } id)
            {
                continue;
            }

            if (ReadInt(farm, DatasetFields.Capacity) is not { } capacity || capacity <= 0
                || ReadAnimalFlow(farm, DatasetFields.Food, DatasetFields.PerAnimalPerMonth, productIds) is not { } food
                || ReadAnimalFlow(farm, DatasetFields.Water, DatasetFields.PerAnimalPerMonth, productIds) is not { } water
                || ReadAnimalFlow(farm, DatasetFields.Carcass, DatasetFields.PerAnimal, productIds) is not { } carcass
                || ReadAmount(farm, DatasetFields.BornPer100PerMonth) is not { } born)
            {
                warnings.Add($"畜産の建物 {id} は，製品が見つからないか，数がおかしいので，読み飛ばしました．");
                continue;
            }

            // とれる製品だけがおかしいときは，とれる製品なしで残す
            AnimalFlow? produced = null;
            if (HasValue(farm, DatasetFields.Produced, out _))
            {
                produced = ReadAnimalFlow(farm, DatasetFields.Produced, DatasetFields.PerAnimalPerMonth, productIds);
                if (produced is null)
                {
                    warnings.Add($"畜産の建物 {id} のとれる製品がおかしいので，とれる製品なしにします．");
                }
            }

            ids.Add(id);
            farms.Add(new AnimalFarm(
                id,
                ReadNames(farm),
                ReadString(farm, DatasetFields.Mod),
                ReadString(farm, DatasetFields.Icon),
                ReadBool(farm, DatasetFields.IsUnlocked),
                ReadInt(farm, DatasetFields.Workers),
                ReadBuildCost(farm, id, productIds, warnings),
                capacity,
                food,
                water,
                produced,
                carcass,
                born));
        }

        return farms.ToImmutable();
    }

    // owner の中の name の項目（製品と量）．項目が無いか，製品が一覧に無いか，量がおかしければ null
    private static AnimalFlow? ReadAnimalFlow(JsonElement owner, string name, string amountName, HashSet<string> productIds)
    {
        TryGet(owner, name, out var flow);   // 無ければ，中の項目も「無い」になる
        return ReadId(flow, DatasetFields.Product) is { } productId && productIds.Contains(productId)
            && ReadAmount(flow, amountName) is { } amount
                ? new AnimalFlow(productId, amount)
                : null;
    }

    // 定数．無ければ null．おかしければ，null にして警告する
    private static Rational? ReadConstant(JsonElement farming, string name, List<string> warnings)
    {
        if (!HasValue(farming, name, out _))
        {
            return null;
        }

        var value = ReadAmount(farming, name);
        if (value is null)
        {
            warnings.Add($"農場の定数（{name}）がおかしいので，不明にします．");
        }

        return value;
    }

    // 作付けの枠の数．無ければ null．1 以上の整数でなければ，null にして警告する
    private static int? ReadCropSlots(JsonElement farming, List<string> warnings)
    {
        if (!HasValue(farming, DatasetFields.CropSlots, out _))
        {
            return null;
        }

        if (ReadInt(farming, DatasetFields.CropSlots) is { } slots && slots > 0)
        {
            return slots;
        }

        warnings.Add($"農場の定数（{DatasetFields.CropSlots}）がおかしいので，不明にします．");
        return null;
    }

    // 倍率（百分率）．無ければ 100．おかしければ，100 にして警告する
    private static Rational ReadFarmingMultiplier(JsonElement farming, string name, List<string> warnings)
    {
        if (!HasValue(farming, name, out _))
        {
            return 100;
        }

        if (ReadAmount(farming, name) is { } multiplier)
        {
            return multiplier;
        }

        warnings.Add($"農場の倍率（{name}）がおかしいので，100 にします．");
        return 100;
    }
}
