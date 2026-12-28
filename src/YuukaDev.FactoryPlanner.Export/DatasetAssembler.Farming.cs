using System;
using System.Collections.Generic;
using System.Linq;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Export;

// 農場・作物・肥料・畜産の組み立て．集落と同じく，おかしい要素だけを落として，ほかは残す
public static partial class DatasetAssembler
{
    // 組み立てた農場の情報と，アイコンを割り当てるための，絵の場所（ID ごと）
    private sealed class AssembledFarming
    {
        public FarmingDto Dto { get; } = new();

        public Dictionary<string, string?> CropIconPaths { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string?> FarmIconPaths { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string?> AnimalFarmIconPaths { get; } = new(StringComparer.Ordinal);
    }

    // どの配列も ID の順に詰める．作物は，農場が参照するので，先に組み立てる．
    // 中身が全部空（全部読めなかった）なら null（項目ごと書かない）
    private static AssembledFarming? ToFarming(RawFarming raw, Dictionary<string, RawProduct> rawProducts,
        string language, List<string> notes)
    {
        var result = new AssembledFarming();
        var farming = result.Dto;
        farming.SameCropFertilityPenaltyPercent = raw.SameCropFertilityPenaltyPercent;
        farming.ReplenishAbove100Percent = raw.ReplenishAbove100Percent;
        farming.CropDemandAbove100Percent = raw.CropDemandAbove100Percent;
        farming.CropSlots = raw.CropSlots;
        farming.YieldMultiplierPercent = raw.YieldMultiplierPercent;
        farming.WaterMultiplierPercent = raw.WaterMultiplierPercent;

        AddCrops(result, raw.Crops, rawProducts, language, notes);
        AddFarms(result, raw.Farms, rawProducts, language, notes);
        AddFertilizers(farming, raw.Fertilizers, rawProducts, notes);
        AddAnimalFarms(result, raw.AnimalFarms, rawProducts, language, notes);
        var isEmpty = farming.Crops.Count == 0 && farming.Farms.Count == 0 && farming.Fertilizers.Count == 0
            && farming.AnimalFarms.Count == 0;
        return isEmpty ? null : result;
    }

    private static void AddCrops(AssembledFarming result, List<RawCrop> crops, Dictionary<string, RawProduct> rawProducts,
        string language, List<string> notes)
    {
        foreach (var raw in UsableById(crops, static crop => crop.Id, "作物", notes))
        {
            // 製品が null の作物は，何もとれない作物（休ませる枠）なので，そのまま残す
            if ((raw.ProductId is { } productId && !IsListedProduct(rawProducts, productId)) || raw.DaysToGrow <= 0)
            {
                notes.Add($"作物 {raw.Id} は，製品（{raw.ProductId}）か育つ日数（{raw.DaysToGrow}）が使えないので，入れていません．");
                continue;
            }

            var crop = new CropDto
            {
                Id = raw.Id,
                Mod = raw.ModId,
                IsUnlocked = raw.IsUnlocked,
                Product = raw.ProductId,
                DaysToGrow = raw.DaysToGrow,
                MinFertilityPercent = raw.MinFertilityPercent,
                RequiresGreenhouse = raw.RequiresGreenhouse,
            };
            AddNames(crop.Names, language, raw.Name, raw.EnglishName);
            result.Dto.Crops.Add(crop);
            result.CropIconPaths.Add(raw.Id, raw.IconPath);
        }
    }

    private static void AddFarms(AssembledFarming result, List<RawFarm> farms, Dictionary<string, RawProduct> rawProducts,
        string language, List<string> notes)
    {
        var cropIds = new HashSet<string>(result.Dto.Crops.Select(static crop => crop.Id), StringComparer.Ordinal);
        foreach (var raw in UsableById(farms, static farm => farm.Building.Id, "農場", notes))
        {
            var farm = new FarmDto
            {
                IsGreenhouse = raw.IsGreenhouse,
                HasIrrigationAndFertilizer = raw.HasIrrigationAndFertilizer,
                FertilityReplenishPercentPerDay = raw.FertilityReplenishPercentPerDay,
                YieldMultiplierPercent = raw.YieldMultiplierPercent,
                DemandsMultiplierPercent = raw.DemandsMultiplierPercent,
                RainWaterPerDay = raw.RainWaterPerDay,
                EvaporationPerDay = raw.EvaporationPerDay,
            };
            FillBuildingHead(farm, raw.Building, language);
            farm.BuildCost = ToBuildCost(raw.Building, rawProducts, notes);

            if (raw.WaterProductId is { Length: > 0 } water)
            {
                if (IsListedProduct(rawProducts, water))
                {
                    farm.WaterProduct = water;
                }
                else
                {
                    notes.Add($"農場 {farm.Id} の水の製品 {water} は，製品の一覧に無いので，入れていません．");
                }
            }

            foreach (var row in UsableById(raw.Crops, static row => row.CropId, $"農場 {farm.Id} の作物の行", notes))
            {
                // 肥沃度の消費は，負でもよい（肥沃度を戻す作物）
                if (!cropIds.Contains(row.CropId) || row.Yield < 0 || row.WaterPerDay < 0)
                {
                    notes.Add($"農場 {farm.Id} の作物 {row.CropId} の行は，作物が無いか，収量か水が負なので，外しました．");
                    continue;
                }

                farm.Crops.Add(new FarmCropDto
                {
                    Crop = row.CropId,
                    Yield = row.Yield,
                    WaterPerDay = row.WaterPerDay,
                    FertilityPercentPerDay = row.FertilityPercentPerDay,
                });
            }

            result.Dto.Farms.Add(farm);
            result.FarmIconPaths.Add(farm.Id, raw.Building.IconPath);
        }
    }

    private static void AddFertilizers(FarmingDto farming, List<RawFertilizer> fertilizers,
        Dictionary<string, RawProduct> rawProducts, List<string> notes)
    {
        foreach (var raw in UsableById(fertilizers, static fertilizer => fertilizer.ProductId, "肥料", notes))
        {
            if (!IsListedProduct(rawProducts, raw.ProductId) || raw.FertilityPercentPerQuantity <= 0)
            {
                notes.Add($"肥料 {raw.ProductId} は，製品か上がる肥沃度（{raw.FertilityPercentPerQuantity}）が使えないので，入れていません．");
                continue;
            }

            farming.Fertilizers.Add(new FertilizerDto
            {
                Product = raw.ProductId,
                FertilityPercentPerQuantity = raw.FertilityPercentPerQuantity,
                MaxFertilityPercent = raw.MaxFertilityPercent,
            });
        }
    }

    private static void AddAnimalFarms(AssembledFarming result, List<RawAnimalFarm> farms,
        Dictionary<string, RawProduct> rawProducts, string language, List<string> notes)
    {
        foreach (var raw in UsableById(farms, static farm => farm.Building.Id, "畜産の建物", notes))
        {
            var id = raw.Building.Id;
            if (raw.Capacity <= 0
                || !IsListedProduct(rawProducts, raw.FoodProductId)
                || !IsListedProduct(rawProducts, raw.WaterProductId)
                || !IsListedProduct(rawProducts, raw.CarcassProductId)
                || raw.FoodPerAnimalPerMonth < 0
                || raw.WaterPerAnimalPerMonth < 0
                || raw.CarcassPerAnimal < 0
                || raw.BornPer100PerMonth < 0)
            {
                notes.Add($"畜産の建物 {id} は，飼える数（{raw.Capacity}），えさ（{raw.FoodProductId}，{raw.FoodPerAnimalPerMonth}），水（{raw.WaterProductId}，{raw.WaterPerAnimalPerMonth}），と畜（{raw.CarcassProductId}，{raw.CarcassPerAnimal}），生まれる数（{raw.BornPer100PerMonth}）のどれかが使えないので，入れていません．");
                continue;
            }

            var farm = new AnimalFarmDto
            {
                Capacity = raw.Capacity,
                Food = new AnimalFlowDto { Product = raw.FoodProductId, PerAnimalPerMonth = raw.FoodPerAnimalPerMonth },
                Water = new AnimalFlowDto { Product = raw.WaterProductId, PerAnimalPerMonth = raw.WaterPerAnimalPerMonth },
                Carcass = new CarcassDto { Product = raw.CarcassProductId, PerAnimal = raw.CarcassPerAnimal },
                BornPer100PerMonth = raw.BornPer100PerMonth,
            };
            FillBuildingHead(farm, raw.Building, language);
            farm.BuildCost = ToBuildCost(raw.Building, rawProducts, notes);

            if (raw.ProducedProductId is { Length: > 0 } produced)
            {
                if (IsListedProduct(rawProducts, produced) && raw.ProducedPerAnimalPerMonth > 0)
                {
                    farm.Produced = new AnimalFlowDto { Product = produced, PerAnimalPerMonth = raw.ProducedPerAnimalPerMonth };
                }
                else
                {
                    notes.Add($"畜産の建物 {id} のとれる製品 {produced}（量 {raw.ProducedPerAnimalPerMonth}）は使えないので，入れていません．");
                }
            }

            result.Dto.AnimalFarms.Add(farm);
            result.AnimalFarmIconPaths.Add(id, raw.Building.IconPath);
        }
    }

    // 建設コストを持つ，農場と畜産の建物
    private static IEnumerable<BuildingBaseDto> FarmingBuildings(FarmingDto? farming) =>
        farming is null
            ? Enumerable.Empty<BuildingBaseDto>()
            : farming.Farms.Concat<BuildingBaseDto>(farming.AnimalFarms);

    // 農場の情報で使う製品（建設の資材は含まない．重なりは，呼ぶ側で除く）
    private static IEnumerable<string> FarmingProductIds(FarmingDto? farming)
    {
        if (farming is null)
        {
            yield break;
        }

        foreach (var crop in farming.Crops)
        {
            if (crop.Product is { } product)
            {
                yield return product;
            }
        }

        foreach (var farm in farming.Farms)
        {
            if (farm.WaterProduct is { } water)
            {
                yield return water;
            }
        }

        foreach (var fertilizer in farming.Fertilizers)
        {
            yield return fertilizer.Product;
        }

        foreach (var farm in farming.AnimalFarms)
        {
            yield return farm.Food.Product;
            yield return farm.Water.Product;
            yield return farm.Carcass.Product;
            if (farm.Produced is { } produced)
            {
                yield return produced.Product;
            }
        }
    }

    private static void AssignFarmingIcons(AssembledFarming farming, Func<string, string?, string?> request)
    {
        foreach (var crop in farming.Dto.Crops)
        {
            crop.Icon = request(crop.Id, farming.CropIconPaths[crop.Id]);
        }

        foreach (var farm in farming.Dto.Farms)
        {
            farm.Icon = request(farm.Id, farming.FarmIconPaths[farm.Id]);
        }

        foreach (var farm in farming.Dto.AnimalFarms)
        {
            farm.Icon = request(farm.Id, farming.AnimalFarmIconPaths[farm.Id]);
        }
    }
}
