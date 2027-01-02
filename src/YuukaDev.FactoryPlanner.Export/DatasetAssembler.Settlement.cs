using System;
using System.Collections.Generic;
using System.Linq;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Export;

// 集落のデータの組み立て．要素どうしは独立しているので，おかしい要素だけを落として，ほかは残す
public static partial class DatasetAssembler
{
    // 組み立てた集落と，アイコンを割り当てるための，絵の場所（ID ごと）
    private sealed class AssembledSettlement
    {
        public SettlementDto Dto { get; } = new();

        public Dictionary<string, string?> ModuleIconPaths { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string?> HospitalIconPaths { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string?> HousingIconPaths { get; } = new(StringComparer.Ordinal);
    }

    // どの配列も ID の順に詰める．需要と区分は，ほかの要素が参照するので，先に組み立てる．
    // 中身が全部空（全部読めなかった）なら null（項目ごと書かない）
    private static AssembledSettlement? ToSettlement(RawSettlement raw, Dictionary<string, RawProduct> rawProducts,
        string language, List<string> notes)
    {
        var result = new AssembledSettlement();
        var settlement = result.Dto;

        foreach (var need in UsableById(raw.Needs, static need => need.Id, "需要", notes))
        {
            var dto = new PopNeedDto
            {
                Id = need.Id,
                Kind = need.Kind is DatasetFields.NeedKindFood or DatasetFields.NeedKindHealthcare
                    ? need.Kind
                    : DatasetFields.NeedKindOther,
                Unity = need.Unity,
                ConsumptionMultiplier = need.ConsumptionMultiplier,
                UnityMultiplier = need.UnityMultiplier,
            };
            AddNames(dto.Names, language, need.Name, need.EnglishName);
            settlement.Needs.Add(dto);
        }

        foreach (var category in UsableById(raw.FoodCategories, static category => category.Id, "食料の区分", notes))
        {
            var dto = new FoodCategoryDto { Id = category.Id, HasHealthBenefit = category.HasHealthBenefit };
            AddNames(dto.Names, language, category.Name, category.EnglishName);
            settlement.FoodCategories.Add(dto);
        }

        var needIds = new HashSet<string>(settlement.Needs.Select(static need => need.Id), StringComparer.Ordinal);
        var categoryIds = new HashSet<string>(settlement.FoodCategories.Select(static category => category.Id), StringComparer.Ordinal);
        AddFoods(settlement, raw.Foods, categoryIds, rawProducts, notes);
        AddModules(result, raw.Modules, needIds, rawProducts, language, notes);
        AddHospitals(result, raw.Hospitals, needIds, rawProducts, language, notes);
        AddHousing(result, raw.Housing, needIds, language, notes);
        AddLandfill(settlement, raw, rawProducts, notes);
        settlement.CurrentPopulation = raw.CurrentPopulation is >= 0 ? raw.CurrentPopulation : null;
        var isEmpty = settlement.Needs.Count == 0 && settlement.Foods.Count == 0 && settlement.Modules.Count == 0
            && settlement.Hospitals.Count == 0 && settlement.Housing.Count == 0;
        return isEmpty ? null : result;
    }

    // ID の無いものと，2 回目以降の同じ ID を落として，ID の順に並べる
    private static IEnumerable<T> UsableById<T>(List<T> items, Func<T, string> idOf, string what, List<string> notes)
    {
        var byId = new SortedDictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var id = idOf(item);
            if (id.Length == 0)
            {
                notes.Add($"ID の無い{what}があるので，入れていません．");
            }
            else if (byId.ContainsKey(id))
            {
                notes.Add($"{what} {id} が 2 回以上あるので，先のものだけを使いました．");
            }
            else
            {
                byId.Add(id, item);
            }
        }

        return byId.Values;
    }

    // products に入れられる製品か（読んだ製品の一覧にあり，電力でない）
    private static bool IsListedProduct(Dictionary<string, RawProduct> rawProducts, string productId) =>
        rawProducts.TryGetValue(productId, out var product) && !product.IsElectricity;

    private static void AddFoods(SettlementDto settlement, List<RawFood> foods, HashSet<string> categoryIds,
        Dictionary<string, RawProduct> rawProducts, List<string> notes)
    {
        foreach (var food in UsableById(foods, static food => food.ProductId, "食料", notes))
        {
            if (!IsListedProduct(rawProducts, food.ProductId) || !categoryIds.Contains(food.CategoryId)
                || food.PerHundredPopsPerMonth <= 0)
            {
                notes.Add($"食料 {food.ProductId} は，製品・区分（{food.CategoryId}）・量（{food.PerHundredPopsPerMonth}）のどれかが使えないので，入れていません．");
                continue;
            }

            settlement.Foods.Add(new FoodDto
            {
                Product = food.ProductId,
                Category = food.CategoryId,
                PerHundredPopsPerMonth = food.PerHundredPopsPerMonth,
                Unity = food.Unity,
            });
        }
    }

    private static void AddModules(AssembledSettlement result, List<RawSettlementModule> modules, HashSet<string> needIds,
        Dictionary<string, RawProduct> rawProducts, string language, List<string> notes)
    {
        foreach (var raw in UsableById(modules, static module => module.Id, "集落の施設", notes))
        {
            // 電力の製品は products に入れないので，入れる量は電力の欄に回す
            var isElectricity = raw.InputIsElectricity
                || (rawProducts.TryGetValue(raw.InputProductId, out var input) && input.IsElectricity);
            var outputId = raw.OutputProductId is { Length: > 0 } id ? id : null;
            if (!needIds.Contains(raw.NeedId)
                || raw.InputPerPopPerMonth <= 0
                || (!isElectricity && !IsListedProduct(rawProducts, raw.InputProductId))
                || (outputId is not null && !IsListedProduct(rawProducts, outputId)))
            {
                notes.Add($"集落の施設 {raw.Id} は，需要（{raw.NeedId}）・入れる製品（{raw.InputProductId}，量 {raw.InputPerPopPerMonth}）・出す製品（{outputId}）のどれかが使えないので，入れていません．");
                continue;
            }

            var module = new SettlementModuleDto { Id = raw.Id, Mod = raw.ModId, IsUnlocked = raw.IsUnlocked, Need = raw.NeedId };
            AddNames(module.Names, language, raw.Name, raw.EnglishName);
            if (isElectricity)
            {
                module.ElectricityKwPerPop = raw.InputPerPopPerMonth;
            }
            else
            {
                module.Input = new SettlementFlowDto { Product = raw.InputProductId, PerPopPerMonth = raw.InputPerPopPerMonth };
            }

            if (outputId is not null)
            {
                if (raw.OutputPerPopPerMonth > 0)
                {
                    module.Output = new SettlementFlowDto { Product = outputId, PerPopPerMonth = raw.OutputPerPopPerMonth };
                }
                else
                {
                    notes.Add($"集落の施設 {raw.Id} の出す製品 {outputId} は，量が 0 以下なので，入れていません．");
                }
            }

            result.Dto.Modules.Add(module);
            result.ModuleIconPaths.Add(raw.Id, raw.IconPath);
        }
    }

    private static void AddHospitals(AssembledSettlement result, List<RawHospital> hospitals, HashSet<string> needIds,
        Dictionary<string, RawProduct> rawProducts, string language, List<string> notes)
    {
        foreach (var raw in UsableById(hospitals, static hospital => hospital.Id, "病院", notes))
        {
            if (!needIds.Contains(raw.NeedId) || raw.PerHundredPopsPerMonth <= 0)
            {
                notes.Add($"病院 {raw.Id} は，需要（{raw.NeedId}）か量（{raw.PerHundredPopsPerMonth}）が使えないので，入れていません．");
                continue;
            }

            var hospital = new HospitalDto
            {
                Id = raw.Id,
                Mod = raw.ModId,
                IsUnlocked = raw.IsUnlocked,
                Need = raw.NeedId,
                PerHundredPopsPerMonth = raw.PerHundredPopsPerMonth,
            };
            foreach (var supply in raw.SupplyProductIds.Distinct(StringComparer.Ordinal).OrderBy(static id => id, StringComparer.Ordinal))
            {
                if (IsListedProduct(rawProducts, supply))
                {
                    hospital.Supplies.Add(supply);
                }
                else
                {
                    notes.Add($"病院 {raw.Id} の医療品 {supply} は，製品の一覧に無いので，外しました．");
                }
            }

            if (hospital.Supplies.Count == 0)
            {
                notes.Add($"病院 {raw.Id} は，使える医療品が無いので，入れていません．");
                continue;
            }

            AddNames(hospital.Names, language, raw.Name, raw.EnglishName);
            result.Dto.Hospitals.Add(hospital);
            result.HospitalIconPaths.Add(raw.Id, raw.IconPath);
        }
    }

    private static void AddHousing(AssembledSettlement result, List<RawHousing> housings, HashSet<string> needIds,
        string language, List<string> notes)
    {
        foreach (var raw in UsableById(housings, static housing => housing.Id, "住宅", notes))
        {
            var housing = new HousingDto { Id = raw.Id, Mod = raw.ModId, IsUnlocked = raw.IsUnlocked, Capacity = raw.Capacity };
            AddNames(housing.Names, language, raw.Name, raw.EnglishName);

            foreach (var increase in raw.NeedsIncreases.OrderBy(static increase => increase.NeedId, StringComparer.Ordinal))
            {
                if (needIds.Contains(increase.NeedId))
                {
                    housing.NeedsIncreases.Add(new NeedIncreaseDto { Need = increase.NeedId, Percent = increase.Percent });
                }
                else
                {
                    notes.Add($"住宅 {raw.Id} の消費の増加は，需要 {increase.NeedId} が無いので，外しました．");
                }
            }

            AddUnityIncreases(housing, raw.UnityIncreases, needIds, notes);
            result.Dto.Housing.Add(housing);
            result.HousingIconPaths.Add(raw.Id, raw.IconPath);
        }
    }

    // 挙げた需要の 1 つでも無ければ，行ごと外す（需要だけを外すと，条件がゆるくなるため）．
    // 行には ID が無いので，需要の ID の並び（同じなら増加率）の順にする
    private static void AddUnityIncreases(HousingDto housing, List<RawUnityIncrease> increases, HashSet<string> needIds, List<string> notes)
    {
        var usable = new List<UnityIncreaseDto>();
        foreach (var raw in increases)
        {
            var missing = raw.NeedIds.Where(id => !needIds.Contains(id)).ToList();
            if (missing.Count > 0)
            {
                missing.Sort(StringComparer.Ordinal);
                notes.Add($"住宅 {housing.Id} の Unity の増加は，需要 {string.Join("，", missing)} が無いので，外しました．");
                continue;
            }

            var increase = new UnityIncreaseDto { Percent = raw.Percent };
            increase.Needs.AddRange(raw.NeedIds.Distinct(StringComparer.Ordinal).OrderBy(static id => id, StringComparer.Ordinal));
            usable.Add(increase);
        }

        // 区切りに ID より前の文字（\0）を使うと，文字列の順が，並びの順と同じになる
        housing.UnityIncreases.AddRange(usable
            .OrderBy(static increase => string.Join("\0", increase.Needs), StringComparer.Ordinal)
            .ThenBy(static increase => increase.Percent));
    }

    private static void AddLandfill(SettlementDto settlement, RawSettlement raw, Dictionary<string, RawProduct> rawProducts,
        List<string> notes)
    {
        if (raw.LandfillProductId is { Length: > 0 } productId)
        {
            if (IsListedProduct(rawProducts, productId))
            {
                settlement.LandfillProduct = productId;
            }
            else
            {
                notes.Add($"ごみの製品 {productId} は，製品の一覧に無いので，入れていません．");
            }
        }

        if (raw.LandfillPerPopPerMonth is > 0)
        {
            settlement.LandfillPerPopPerMonth = raw.LandfillPerPopPerMonth;
        }
    }

    // 集落で使う製品（重なりは，呼ぶ側で除く）
    private static IEnumerable<string> SettlementProductIds(SettlementDto? settlement)
    {
        if (settlement is null)
        {
            yield break;
        }

        foreach (var food in settlement.Foods)
        {
            yield return food.Product;
        }

        foreach (var module in settlement.Modules)
        {
            if (module.Input is { } input)
            {
                yield return input.Product;
            }

            if (module.Output is { } output)
            {
                yield return output.Product;
            }
        }

        foreach (var supply in settlement.Hospitals.SelectMany(static hospital => hospital.Supplies))
        {
            yield return supply;
        }

        if (settlement.LandfillProduct is { } landfill)
        {
            yield return landfill;
        }
    }

    private static void AssignSettlementIcons(AssembledSettlement settlement, Func<string, string?, string?> request)
    {
        foreach (var module in settlement.Dto.Modules)
        {
            module.Icon = request(module.Id, settlement.ModuleIconPaths[module.Id]);
        }

        foreach (var hospital in settlement.Dto.Hospitals)
        {
            hospital.Icon = request(hospital.Id, settlement.HospitalIconPaths[hospital.Id]);
        }

        foreach (var housing in settlement.Dto.Housing)
        {
            housing.Icon = request(housing.Id, settlement.HousingIconPaths[housing.Id]);
        }
    }
}
