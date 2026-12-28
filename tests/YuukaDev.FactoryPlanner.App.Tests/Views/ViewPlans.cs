namespace YuukaDev.FactoryPlanner.App.Tests;

/// <summary>画面のテストで使う計画 P と，その箱の ID．</summary>
internal sealed record ViewPlan(Plan Plan, string Manual, string Smelter, string Caster, string Vent);

/// <summary>
/// 画面のテストで使う計画．中身は <c>Panels/BalanceTests</c> の計画 P と同じ
/// （手入力（出口 鉱石 30）→ 炉 × 2，炉の溶湯 → 鋳型 × 4，炉の煙 → 排気口 × 1）で，箱を指示書の位置に置く．
/// </summary>
internal static class ViewPlans
{
    public static ViewPlan P()
    {
        var (plan, manual) = Plans.Manual(Plan.Empty, "鉱山", outputs: "Sample_Ore:30", x: 20, y: 80);
        var (withSmelter, smelter) = Plans.Machine(plan, "SampleSmelter", "SampleSmeltOre", count: 2, x: 260, y: 40);
        var (withCaster, caster) = Plans.Machine(withSmelter, "SampleCaster", "SampleCastPlate", count: 4, x: 540, y: 40);
        var (withVent, vent) = Plans.Machine(withCaster, "SampleVent", "SampleVentFume", x: 540, y: 340);

        var linked = Plans.Link(withVent, manual, smelter, "Sample_Ore");
        linked = Plans.Link(linked, smelter, caster, "Sample_Melt");
        linked = Plans.Link(linked, smelter, vent, "Sample_Fume");
        return new ViewPlan(linked, manual, smelter, caster, vent);
    }
}
