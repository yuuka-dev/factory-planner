using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Datasets;
using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Settlements;

/// <summary>集落が消費する量の 1 行（製品 × 需要）．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="NeedId">どの需要の分か．食料の需要がデータに無いときの食料は，空文字．</param>
/// <param name="PerMonth">月あたりの量．</param>
public sealed record SettlementConsumption(string ProductId, string NeedId, Rational PerMonth);

/// <summary>集落から出てくる量の 1 行．</summary>
/// <param name="ProductId">製品の ID．</param>
/// <param name="NeedId">どの需要の施設から出るか．ごみは null．</param>
/// <param name="PerMonth">月あたりの量．</param>
public sealed record SettlementProduction(string ProductId, string? NeedId, Rational PerMonth);

/// <summary>集落の計算の結果．</summary>
/// <param name="Consumption">消費．需要の ID，製品の ID の順．</param>
/// <param name="Production">出てくる物．需要の ID，製品の ID の順で，ごみは最後．</param>
/// <param name="ElectricityKw">電力（kW）．</param>
/// <param name="UnknownIds">データに無いなどの理由で数えられなかった ID．重ならず，文字コード順．</param>
public sealed record SettlementResult(ImmutableArray<SettlementConsumption> Consumption,
    ImmutableArray<SettlementProduction> Production, Rational ElectricityKw, ImmutableArray<string> UnknownIds)
{
    /// <summary>何も無い結果．</summary>
    public static SettlementResult Empty { get; } = new([], [], Rational.Zero, []);
}

/// <summary>集落の入力から，月あたりの消費・出てくる物・電力を計算する．</summary>
public static class SettlementCalculator
{
    /// <summary>計算する．人口が 0 以下なら，結果は空．データに無い ID は数えず，<c>UnknownIds</c> に入れる．</summary>
    public static SettlementResult Calculate(SettlementData data, SettlementInput input)
    {
        if (input.Population <= 0)
        {
            return SettlementResult.Empty;
        }

        var tally = new Tally(data, input);
        tally.AddFoods();
        tally.AddModules();
        tally.AddHospital();
        return tally.ToResult();
    }

    // 1 回の計算の途中の合計．人口などは，桁あふれしないように，はじめから分数で持つ
    private sealed class Tally
    {
        private readonly SettlementData _data;
        private readonly SettlementInput _input;
        private readonly Rational _population;
        private readonly Dictionary<string, PopNeed> _needs = new(StringComparer.Ordinal);
        private readonly Housing? _housing;
        private readonly Dictionary<(string NeedId, string ProductId), Rational> _consumption = [];
        private readonly Dictionary<(string NeedId, string ProductId), Rational> _production = [];
        private readonly SortedSet<string> _unknown = new(StringComparer.Ordinal);
        private Rational _electricity;

        public Tally(SettlementData data, SettlementInput input)
        {
            _data = data;
            _input = input;
            _population = input.Population;
            foreach (var need in data.Needs)
            {
                _needs.TryAdd(need.Id, need);
            }

            if (input.HousingId is { } housingId)
            {
                _housing = data.Housing.FirstOrDefault(house => house.Id == housingId);
                if (_housing is null)
                {
                    _unknown.Add(housingId);
                }
            }
        }

        // 食料: 人口を，選んだ食料のある区分の数で等分し，区分の中では，選んだ食料の数で等分する
        public void AddFoods()
        {
            var selected = new List<Food>();
            foreach (var productId in _input.FoodProductIds)
            {
                if (_data.Foods.FirstOrDefault(food => food.ProductId == productId) is { } food)
                {
                    selected.Add(food);
                }
                else
                {
                    _unknown.Add(productId);
                }
            }

            var foodNeed = _data.Needs.FirstOrDefault(need => need.Kind == PopNeedKind.Food);
            var factor = foodNeed is null ? Rational.One : Factor(foodNeed);
            var categories = selected.GroupBy(food => food.CategoryId, StringComparer.Ordinal).ToList();
            foreach (var category in categories)
            {
                // 区分が 1 つも無ければ，ここには来ない（0 で割らない）
                var peoplePerFood = _population / categories.Count / category.Count();
                foreach (var food in category)
                {
                    Add(_consumption, foodNeed?.Id ?? "", food.ProductId,
                        peoplePerFood / 100 * food.PerHundredPopsPerMonth * factor);
                }
            }
        }

        // 施設: 需要ごとに選んだ 1 つ．入れる量・出す量・電力は，人口に比例する
        public void AddModules()
        {
            foreach (var (needId, moduleId) in _input.ModuleByNeed)
            {
                var need = _needs.GetValueOrDefault(needId);
                if (need is null)
                {
                    _unknown.Add(needId);
                }

                var module = _data.Modules.FirstOrDefault(candidate => candidate.Id == moduleId);
                if (module is null || module.NeedId != needId)
                {
                    _unknown.Add(moduleId);
                    continue;
                }

                if (need is null)
                {
                    continue;
                }

                var factor = Factor(need);
                if (module.Input is { } input)
                {
                    Add(_consumption, needId, input.ProductId, _population * input.PerPopPerMonth * factor);
                }

                if (module.Output is { } output)
                {
                    Add(_production, needId, output.ProductId, _population * output.PerPopPerMonth * factor);
                }

                _electricity += _population * module.ElectricityKwPerPop * factor;
            }
        }

        // 病院: 病院と，その病院で使える医療品の両方を選んだときだけ数える
        public void AddHospital()
        {
            if (_input.HospitalId is not { } hospitalId)
            {
                return;
            }

            if (_data.Hospitals.FirstOrDefault(candidate => candidate.Id == hospitalId) is not { } hospital)
            {
                _unknown.Add(hospitalId);
                return;
            }

            if (_input.MedicalProductId is not { } productId)
            {
                return;
            }

            if (!hospital.SupplyProductIds.Contains(productId))
            {
                _unknown.Add(productId);
                return;
            }

            if (_needs.GetValueOrDefault(hospital.NeedId) is not { } need)
            {
                _unknown.Add(hospital.NeedId);
                return;
            }

            Add(_consumption, need.Id, productId, _population / 100 * hospital.PerHundredPopsPerMonth * Factor(need));
        }

        public SettlementResult ToResult()
        {
            var production = Sorted(_production)
                .Select(row => new SettlementProduction(row.Key.ProductId, row.Key.NeedId, row.Value))
                .ToList();

            // ごみは，需要に関係なく，人口だけで決まる（倍率は掛けない）
            if (_data.LandfillProductId is { } landfill && _data.LandfillPerPopPerMonth is { } perPop)
            {
                production.Add(new SettlementProduction(landfill, null, _population * perPop));
            }

            return new SettlementResult(
                [.. Sorted(_consumption).Select(row => new SettlementConsumption(row.Key.ProductId, row.Key.NeedId, row.Value))],
                [.. production],
                _electricity,
                [.. _unknown]);
        }

        // 需要の係数 = 消費の倍率 ×（1 + 住宅の増加率）
        private Rational Factor(PopNeed need)
        {
            var percent = Rational.Zero;
            foreach (var increase in _housing?.NeedsIncreases ?? [])
            {
                if (increase.NeedId == need.Id)
                {
                    percent += increase.Percent;
                }
            }

            return need.ConsumptionMultiplier * (Rational.One + percent / 100);
        }

        private static void Add(Dictionary<(string NeedId, string ProductId), Rational> rows, string needId, string productId,
            Rational amount) =>
            rows[(needId, productId)] = rows.GetValueOrDefault((needId, productId)) + amount;

        // 需要の ID，製品の ID の順（どちらも文字コード順）
        private static IEnumerable<KeyValuePair<(string NeedId, string ProductId), Rational>> Sorted(
            Dictionary<(string NeedId, string ProductId), Rational> rows) =>
            rows.OrderBy(row => row.Key.NeedId, StringComparer.Ordinal)
                .ThenBy(row => row.Key.ProductId, StringComparer.Ordinal);
    }
}
