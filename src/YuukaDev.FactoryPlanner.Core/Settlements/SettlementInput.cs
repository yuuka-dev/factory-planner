using System.Collections.Immutable;

namespace YuukaDev.FactoryPlanner.Core.Settlements;

/// <summary>
/// 集落の入力．値で比べられる（中身が同じなら等しい）．変えるときは <c>with</c> で新しいものを作る．
/// 製品と需要の ID は，いつも文字コード順に並ぶ．データに無い ID も，そのまま持つ．
/// </summary>
/// <param name="Population">人口．0 以上（負は 0 になる）．</param>
/// <param name="HousingId">住宅の段階の ID．選んでいなければ null．</param>
/// <param name="FoodProductIds">供給する食料の，製品の ID．</param>
/// <param name="ModuleByNeed">供給する需要の ID → 使う施設の ID．</param>
/// <param name="HospitalId">病院の ID．選んでいなければ null．</param>
/// <param name="MedicalProductId">使う医療品の，製品の ID．選んでいなければ null．</param>
public sealed record SettlementInput(long Population, string? HousingId, ImmutableSortedSet<string> FoodProductIds,
    ImmutableSortedDictionary<string, string> ModuleByNeed, string? HospitalId, string? MedicalProductId)
{
    private readonly long _population = Math.Max(0, Population);

    // 呼ぶ側がどの比べ方で作っても，文字コード順にそろえる
    private readonly ImmutableSortedSet<string> _foodProductIds = FoodProductIds.WithComparer(StringComparer.Ordinal);
    private readonly ImmutableSortedDictionary<string, string> _moduleByNeed = ModuleByNeed.WithComparers(StringComparer.Ordinal);

    /// <summary>人口 0 で，何も選んでいない入力．</summary>
    public static SettlementInput Empty { get; } = new(0, null,
        ImmutableSortedSet.Create<string>(StringComparer.Ordinal),
        ImmutableSortedDictionary.Create<string, string>(StringComparer.Ordinal), null, null);

    /// <summary>人口．0 以上（負は 0 になる）．</summary>
    public long Population
    {
        get => _population;
        init => _population = Math.Max(0, value);
    }

    /// <summary>供給する食料の，製品の ID．</summary>
    public ImmutableSortedSet<string> FoodProductIds
    {
        get => _foodProductIds;
        init => _foodProductIds = value.WithComparer(StringComparer.Ordinal);
    }

    /// <summary>供給する需要の ID → 使う施設の ID．</summary>
    public ImmutableSortedDictionary<string, string> ModuleByNeed
    {
        get => _moduleByNeed;
        init => _moduleByNeed = value.WithComparers(StringComparer.Ordinal);
    }

    /// <summary>何も入れていないか（<see cref="Empty"/> と同じ中身か）．</summary>
    public bool IsEmpty => Equals(Empty);

    /// <summary>中身が同じか．</summary>
    public bool Equals(SettlementInput? other) =>
        other is not null
        && Population == other.Population
        && HousingId == other.HousingId
        && HospitalId == other.HospitalId
        && MedicalProductId == other.MedicalProductId
        && FoodProductIds.SequenceEqual(other.FoodProductIds)
        && ModuleByNeed.SequenceEqual(other.ModuleByNeed);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Population);
        hash.Add(HousingId);
        hash.Add(HospitalId);
        hash.Add(MedicalProductId);
        foreach (var food in FoodProductIds)
        {
            hash.Add(food);
        }

        foreach (var (need, module) in ModuleByNeed)
        {
            hash.Add(need);
            hash.Add(module);
        }

        return hash.ToHashCode();
    }
}
