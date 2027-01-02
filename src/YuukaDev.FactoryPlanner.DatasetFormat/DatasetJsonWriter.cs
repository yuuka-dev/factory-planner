using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace YuukaDev.FactoryPlanner.DatasetFormat;

/// <summary>入れ物（<see cref="DatasetDto"/>）を，<c>dataset.json</c> の文字列にする．</summary>
public static class DatasetJsonWriter
{
    /// <summary>
    /// JSON の文字列にする．字下げは 2 文字，改行は <c>\n</c>（最後の行のあとには付けない）．
    /// 項目の順は設計書の例のとおり．PC の文化には依存せず，同じ中身なら同じ文字列になる．
    /// </summary>
    public static string Write(DatasetDto dataset)
    {
        var json = new JsonText();
        json.BeginObject();
        json.Property(DatasetFields.FormatVersion, dataset.FormatVersion);
        json.Property(DatasetFields.ExportedAtUtc, dataset.ExportedAtUtc);

        json.BeginObject(DatasetFields.Game);
        json.Property(DatasetFields.Name, dataset.GameName);
        json.Property(DatasetFields.Version, dataset.GameVersion);
        json.EndObject();

        WriteArray(json, DatasetFields.Languages, dataset.Languages, static (j, language) => j.Item(language));
        WriteArray(json, DatasetFields.Mods, dataset.Mods, WriteMod);
        WriteArray(json, DatasetFields.Products, dataset.Products, WriteProduct);
        WriteArray(json, DatasetFields.Buildings, dataset.Buildings, WriteBuilding);
        if (dataset.Settlement is { } settlement)
        {
            WriteSettlement(json, settlement);
        }

        if (dataset.Farming is { } farming)
        {
            WriteFarming(json, farming);
        }

        json.EndObject();
        return json.ToString();
    }

    private static void WriteMod(JsonText json, ModDto mod)
    {
        json.BeginObject();
        json.Property(DatasetFields.Id, mod.Id);
        json.Property(DatasetFields.DisplayName, mod.DisplayName);
        json.Property(DatasetFields.Version, mod.Version);
        json.Property(DatasetFields.Kind, mod.Kind);
        json.EndObject();
    }

    private static void WriteProduct(JsonText json, ProductDto product)
    {
        json.BeginObject();
        json.Property(DatasetFields.Id, product.Id);
        WriteNames(json, product.Names);
        json.Property(DatasetFields.Kind, product.Kind);
        json.Property(DatasetFields.Mod, product.Mod);
        json.Property(DatasetFields.Icon, product.Icon);
        json.EndObject();
    }

    private static void WriteBuilding(JsonText json, BuildingDto building)
    {
        json.BeginObject();
        json.Property(DatasetFields.Id, building.Id);
        WriteNames(json, building.Names);
        json.Property(DatasetFields.Mod, building.Mod);
        json.Property(DatasetFields.Icon, building.Icon);
        json.Property(DatasetFields.IsUnlocked, building.IsUnlocked);
        WriteWorkersAndBuildCost(json, building);
        WriteArray(json, DatasetFields.Recipes, building.Recipes, WriteRecipe);
        json.EndObject();
    }

    private static void WriteWorkersAndBuildCost(JsonText json, BuildingBaseDto building)
    {
        json.Property(DatasetFields.Workers, building.Workers);
        if (building.BuildCost is { } buildCost)
        {
            WriteArray(json, DatasetFields.BuildCost, buildCost, WriteBuildCostItem);
        }
    }

    private static void WriteBuildCostItem(JsonText json, BuildCostItemDto item)
    {
        json.BeginObject();
        json.Property(DatasetFields.Product, item.Product);
        json.Property(DatasetFields.Quantity, item.Quantity);
        json.EndObject();
    }

    private static void WriteRecipe(JsonText json, RecipeDto recipe)
    {
        json.BeginObject();
        json.Property(DatasetFields.Id, recipe.Id);
        if (recipe.Names.Count > 0)
        {
            WriteNames(json, recipe.Names);
        }

        json.Property(DatasetFields.IsUnlocked, recipe.IsUnlocked);
        json.Property(DatasetFields.DurationTicks, recipe.DurationTicks);
        json.Property(DatasetFields.DestroyReason, recipe.DestroyReason);
        json.Property(DatasetFields.ElectricityKw, recipe.ElectricityKw);
        json.Property(DatasetFields.GeneratedKw, recipe.GeneratedKw);
        WriteArray(json, DatasetFields.Inputs, recipe.Inputs, WriteRecipeItem);
        WriteArray(json, DatasetFields.Outputs, recipe.Outputs, WriteRecipeItem);
        json.EndObject();
    }

    private static void WriteRecipeItem(JsonText json, RecipeItemDto item)
    {
        json.BeginObject();
        json.Property(DatasetFields.Product, item.Product);
        json.Property(DatasetFields.Quantity, item.Quantity);
        if (item.IsRate)
        {
            json.Property(DatasetFields.IsRate, true);
        }

        json.EndObject();
    }

    private static void WriteSettlement(JsonText json, SettlementDto settlement)
    {
        json.BeginObject(DatasetFields.Settlement);
        WriteArray(json, DatasetFields.Needs, settlement.Needs, WritePopNeed);
        WriteArray(json, DatasetFields.FoodCategories, settlement.FoodCategories, WriteFoodCategory);
        WriteArray(json, DatasetFields.Foods, settlement.Foods, WriteFood);
        WriteArray(json, DatasetFields.Modules, settlement.Modules, WriteSettlementModule);
        WriteArray(json, DatasetFields.Hospitals, settlement.Hospitals, WriteHospital);
        WriteArray(json, DatasetFields.Housing, settlement.Housing, WriteHousing);
        if (settlement.LandfillProduct is { } landfillProduct)
        {
            json.Property(DatasetFields.LandfillProduct, landfillProduct);
        }

        if (settlement.LandfillPerPopPerMonth is { } landfillPerPop)
        {
            json.Property(DatasetFields.LandfillPerPopPerMonth, landfillPerPop);
        }

        if (settlement.CurrentPopulation is { } currentPopulation)
        {
            json.Property(DatasetFields.CurrentPopulation, currentPopulation);
        }

        json.EndObject();
    }

    private static void WritePopNeed(JsonText json, PopNeedDto need)
    {
        json.BeginObject();
        json.Property(DatasetFields.Id, need.Id);
        WriteNames(json, need.Names);
        json.Property(DatasetFields.Kind, need.Kind);
        json.Property(DatasetFields.Unity, need.Unity);
        json.Property(DatasetFields.ConsumptionMultiplier, need.ConsumptionMultiplier);
        json.Property(DatasetFields.UnityMultiplier, need.UnityMultiplier);
        json.EndObject();
    }

    private static void WriteFoodCategory(JsonText json, FoodCategoryDto category)
    {
        json.BeginObject();
        json.Property(DatasetFields.Id, category.Id);
        WriteNames(json, category.Names);
        json.Property(DatasetFields.HasHealthBenefit, category.HasHealthBenefit);
        json.EndObject();
    }

    private static void WriteFood(JsonText json, FoodDto food)
    {
        json.BeginObject();
        json.Property(DatasetFields.Product, food.Product);
        json.Property(DatasetFields.Category, food.Category);
        json.Property(DatasetFields.PerHundredPopsPerMonth, food.PerHundredPopsPerMonth);
        json.Property(DatasetFields.Unity, food.Unity);
        json.EndObject();
    }

    private static void WriteSettlementModule(JsonText json, SettlementModuleDto module)
    {
        json.BeginObject();
        WriteSettlementEntityHead(json, module.Id, module.Names, module.Icon, module.Mod, module.IsUnlocked);
        json.Property(DatasetFields.Need, module.Need);
        if (module.Input is { } input)
        {
            WriteFlow(json, DatasetFields.Input, input);
        }

        if (module.Output is { } output)
        {
            WriteFlow(json, DatasetFields.Output, output);
        }

        if (module.ElectricityKwPerPop != 0)
        {
            json.Property(DatasetFields.ElectricityKwPerPop, module.ElectricityKwPerPop);
        }

        json.EndObject();
    }

    private static void WriteFlow(JsonText json, string name, SettlementFlowDto flow)
    {
        json.BeginObject(name);
        json.Property(DatasetFields.Product, flow.Product);
        json.Property(DatasetFields.PerPopPerMonth, flow.PerPopPerMonth);
        json.EndObject();
    }

    private static void WriteHospital(JsonText json, HospitalDto hospital)
    {
        json.BeginObject();
        WriteSettlementEntityHead(json, hospital.Id, hospital.Names, hospital.Icon, hospital.Mod, hospital.IsUnlocked);
        json.Property(DatasetFields.Need, hospital.Need);
        WriteArray(json, DatasetFields.Supplies, hospital.Supplies, static (j, product) => j.Item(product));
        json.Property(DatasetFields.PerHundredPopsPerMonth, hospital.PerHundredPopsPerMonth);
        json.EndObject();
    }

    private static void WriteHousing(JsonText json, HousingDto housing)
    {
        json.BeginObject();
        WriteSettlementEntityHead(json, housing.Id, housing.Names, housing.Icon, housing.Mod, housing.IsUnlocked);
        json.Property(DatasetFields.Capacity, housing.Capacity);
        WriteArray(json, DatasetFields.NeedsIncreases, housing.NeedsIncreases, WriteNeedIncrease);
        WriteArray(json, DatasetFields.UnityIncreases, housing.UnityIncreases, WriteUnityIncrease);
        json.EndObject();
    }

    // 施設・病院・住宅・作物に共通の，先頭の項目．建物と違い，アイコンが無ければ icon を書かない
    private static void WriteSettlementEntityHead(JsonText json, string id, SortedDictionary<string, string> names,
        string? icon, string mod, bool isUnlocked)
    {
        json.Property(DatasetFields.Id, id);
        WriteNames(json, names);
        if (icon is not null)
        {
            json.Property(DatasetFields.Icon, icon);
        }

        json.Property(DatasetFields.Mod, mod);
        json.Property(DatasetFields.IsUnlocked, isUnlocked);
    }

    private static void WriteNeedIncrease(JsonText json, NeedIncreaseDto increase)
    {
        json.BeginObject();
        json.Property(DatasetFields.Need, increase.Need);
        json.Property(DatasetFields.Percent, increase.Percent);
        json.EndObject();
    }

    private static void WriteUnityIncrease(JsonText json, UnityIncreaseDto increase)
    {
        json.BeginObject();
        WriteArray(json, DatasetFields.Needs, increase.Needs, static (j, need) => j.Item(need));
        json.Property(DatasetFields.Percent, increase.Percent);
        json.EndObject();
    }

    private static void WriteFarming(JsonText json, FarmingDto farming)
    {
        json.BeginObject(DatasetFields.Farming);
        WriteArray(json, DatasetFields.Crops, farming.Crops, WriteCrop);
        WriteArray(json, DatasetFields.Farms, farming.Farms, WriteFarm);
        WriteArray(json, DatasetFields.Fertilizers, farming.Fertilizers, WriteFertilizer);
        WriteArray(json, DatasetFields.AnimalFarms, farming.AnimalFarms, WriteAnimalFarm);
        if (farming.SameCropFertilityPenaltyPercent is { } penalty)
        {
            json.Property(DatasetFields.SameCropFertilityPenaltyPercent, penalty);
        }

        if (farming.ReplenishAbove100Percent is { } replenish)
        {
            json.Property(DatasetFields.ReplenishAbove100Percent, replenish);
        }

        if (farming.CropDemandAbove100Percent is { } cropDemand)
        {
            json.Property(DatasetFields.CropDemandAbove100Percent, cropDemand);
        }

        if (farming.CropSlots is { } cropSlots)
        {
            json.Property(DatasetFields.CropSlots, cropSlots);
        }

        json.Property(DatasetFields.YieldMultiplierPercent, farming.YieldMultiplierPercent);
        json.Property(DatasetFields.WaterMultiplierPercent, farming.WaterMultiplierPercent);
        json.EndObject();
    }

    private static void WriteCrop(JsonText json, CropDto crop)
    {
        json.BeginObject();
        WriteSettlementEntityHead(json, crop.Id, crop.Names, crop.Icon, crop.Mod, crop.IsUnlocked);
        if (crop.Product is { } product)
        {
            json.Property(DatasetFields.Product, product);
        }

        json.Property(DatasetFields.DaysToGrow, crop.DaysToGrow);
        json.Property(DatasetFields.MinFertilityPercent, crop.MinFertilityPercent);
        json.Property(DatasetFields.RequiresGreenhouse, crop.RequiresGreenhouse);
        json.EndObject();
    }

    // 農場と畜産の建物の，先頭の項目．建物と同じく，アイコンが無ければ null を書く（並びは設計書の farming の例のとおり）
    private static void WriteFarmBuildingHead(JsonText json, BuildingBaseDto building)
    {
        json.Property(DatasetFields.Id, building.Id);
        WriteNames(json, building.Names);
        json.Property(DatasetFields.Icon, building.Icon);
        json.Property(DatasetFields.Mod, building.Mod);
        json.Property(DatasetFields.IsUnlocked, building.IsUnlocked);
        WriteWorkersAndBuildCost(json, building);
    }

    private static void WriteFarm(JsonText json, FarmDto farm)
    {
        json.BeginObject();
        WriteFarmBuildingHead(json, farm);
        json.Property(DatasetFields.IsGreenhouse, farm.IsGreenhouse);
        json.Property(DatasetFields.HasIrrigationAndFertilizer, farm.HasIrrigationAndFertilizer);
        json.Property(DatasetFields.FertilityReplenishPercentPerDay, farm.FertilityReplenishPercentPerDay);
        json.Property(DatasetFields.YieldMultiplierPercent, farm.YieldMultiplierPercent);
        json.Property(DatasetFields.DemandsMultiplierPercent, farm.DemandsMultiplierPercent);
        if (farm.WaterProduct is { } waterProduct)
        {
            json.Property(DatasetFields.WaterProduct, waterProduct);
        }

        json.Property(DatasetFields.RainWaterPerDay, farm.RainWaterPerDay);
        json.Property(DatasetFields.EvaporationPerDay, farm.EvaporationPerDay);
        WriteArray(json, DatasetFields.Crops, farm.Crops, WriteFarmCrop);
        json.EndObject();
    }

    private static void WriteFarmCrop(JsonText json, FarmCropDto row)
    {
        json.BeginObject();
        json.Property(DatasetFields.Crop, row.Crop);
        json.Property(DatasetFields.Yield, row.Yield);
        json.Property(DatasetFields.WaterPerDay, row.WaterPerDay);
        json.Property(DatasetFields.FertilityPercentPerDay, row.FertilityPercentPerDay);
        json.EndObject();
    }

    private static void WriteFertilizer(JsonText json, FertilizerDto fertilizer)
    {
        json.BeginObject();
        json.Property(DatasetFields.Product, fertilizer.Product);
        json.Property(DatasetFields.FertilityPercentPerQuantity, fertilizer.FertilityPercentPerQuantity);
        json.Property(DatasetFields.MaxFertilityPercent, fertilizer.MaxFertilityPercent);
        json.EndObject();
    }

    private static void WriteAnimalFarm(JsonText json, AnimalFarmDto farm)
    {
        json.BeginObject();
        WriteFarmBuildingHead(json, farm);
        json.Property(DatasetFields.Capacity, farm.Capacity);
        WriteAnimalFlow(json, DatasetFields.Food, farm.Food);
        WriteAnimalFlow(json, DatasetFields.Water, farm.Water);
        if (farm.Produced is { } produced)
        {
            WriteAnimalFlow(json, DatasetFields.Produced, produced);
        }

        json.BeginObject(DatasetFields.Carcass);
        json.Property(DatasetFields.Product, farm.Carcass.Product);
        json.Property(DatasetFields.PerAnimal, farm.Carcass.PerAnimal);
        json.EndObject();
        json.Property(DatasetFields.BornPer100PerMonth, farm.BornPer100PerMonth);
        json.EndObject();
    }

    private static void WriteAnimalFlow(JsonText json, string name, AnimalFlowDto flow)
    {
        json.BeginObject(name);
        json.Property(DatasetFields.Product, flow.Product);
        json.Property(DatasetFields.PerAnimalPerMonth, flow.PerAnimalPerMonth);
        json.EndObject();
    }

    private static void WriteNames(JsonText json, SortedDictionary<string, string> names)
    {
        json.BeginObject(DatasetFields.Names);

        // net48 と netstandard2.0 では KeyValuePair を分解できないので，pair のまま扱う
        foreach (var pair in names)
        {
            json.Property(pair.Key, pair.Value);
        }

        json.EndObject();
    }

    internal static void WriteArray<T>(JsonText json, string name, List<T> items, Action<JsonText, T> writeItem)
    {
        json.BeginArray(name);
        foreach (var item in items)
        {
            writeItem(json, item);
        }

        json.EndArray();
    }

    /// <summary>
    /// 書き手（これと <see cref="FactoryImportJsonWriter"/>）だけが使う，小さな JSON の組み立て役．字下げと区切りのカンマを受け持つ．
    /// （書き出し MOD は <c>net48</c> なので，<c>System.Text.Json</c> は使えない．）
    /// </summary>
    internal sealed class JsonText
    {
        // 指数を使わず，末尾の余分な 0 を付けない書き方（decimal の小数は，多くても 28 桁）
        private const string DecimalFormat = "0.############################";

        private readonly StringBuilder _text = new();
        private int _depth;
        private bool _isFirst = true;   // いまの { } や [ ] の中に，まだ何も書いていない

        public void BeginObject(string? name = null) => Begin(name, '{');

        public void EndObject() => End('}');

        public void BeginArray(string? name = null) => Begin(name, '[');

        public void EndArray() => End(']');

        public void Property(string name, string? value)
        {
            StartValue(name);
            if (value is null)
            {
                _text.Append("null");
            }
            else
            {
                AppendString(value);
            }
        }

        public void Property(string name, bool value)
        {
            StartValue(name);
            _text.Append(value ? "true" : "false");
        }

        public void Property(string name, int value)
        {
            StartValue(name);
            _text.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        public void Property(string name, decimal? value)
        {
            StartValue(name);
            _text.Append(value?.ToString(DecimalFormat, CultureInfo.InvariantCulture) ?? "null");
        }

        /// <summary>配列の中の文字列を 1 つ書く．</summary>
        public void Item(string value)
        {
            StartValue(null);
            AppendString(value);
        }

        public override string ToString() => _text.ToString();

        private void Begin(string? name, char open)
        {
            StartValue(name);
            _text.Append(open);
            _depth++;
            _isFirst = true;
        }

        private void End(char close)
        {
            _depth--;
            if (!_isFirst)
            {
                NewLine();   // 中身が空なら，改行せずに閉じる（[] や {}）
            }

            _text.Append(close);
            _isFirst = false;
        }

        // 値の前に書くもの: 前の値との区切り，改行と字下げ，項目の名前
        private void StartValue(string? name)
        {
            if (_depth > 0)
            {
                if (!_isFirst)
                {
                    _text.Append(',');
                }

                NewLine();
            }

            _isFirst = false;
            if (name is not null)
            {
                AppendString(name);
                _text.Append(": ");
            }
        }

        private void NewLine() => _text.Append('\n').Append(' ', _depth * 2);

        // 逃がすのは「"」「\」と U+0020 より前の制御文字だけ．日本語などは，そのまま書く
        private void AppendString(string value)
        {
            _text.Append('"');
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"':
                        _text.Append("\\\"");
                        break;
                    case '\\':
                        _text.Append("\\\\");
                        break;
                    case '\b':
                        _text.Append("\\b");
                        break;
                    case '\f':
                        _text.Append("\\f");
                        break;
                    case '\n':
                        _text.Append("\\n");
                        break;
                    case '\r':
                        _text.Append("\\r");
                        break;
                    case '\t':
                        _text.Append("\\t");
                        break;
                    case < ' ':
                        _text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        break;
                    default:
                        _text.Append(c);
                        break;
                }
            }

            _text.Append('"');
        }
    }
}
