using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using YuukaDev.FactoryPlanner.DatasetFormat;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>
/// 囲った範囲の建物（<see cref="RawSelection"/>）を，取り込みのファイルの形にまとめる．
/// 箱は，四角の中のレシピを割り当てた機械を（建物，レシピ）ごとに 1 つ．線は，機械の出口からつながりをたどって作る．
/// </summary>
public static class FactoryImportAssembler
{
    /// <summary>まとめる．<paramref name="selection"/> は変えない．同じ入力なら，同じ結果になる．</summary>
    /// <param name="selection">ゲームから読んだままの建物と口．</param>
    /// <param name="utcNow">書き出した時刻．UTC でなければ，UTC に直す．</param>
    public static FactoryImportDto Assemble(RawSelection selection, DateTime utcNow)
    {
        var import = new FactoryImportDto
        {
            CreatedAtUtc = utcNow.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        };
        import.Report.Truncated = selection.Truncated;

        // 同じ番号の建物が 2 つあれば，先のもの
        var entities = new Dictionary<int, RawSelectionEntity>();
        var ordered = new List<RawSelectionEntity>();
        foreach (var entity in selection.Entities)
        {
            if (!entities.ContainsKey(entity.Id))
            {
                entities.Add(entity.Id, entity);
                ordered.Add(entity);
            }
        }

        // 箱のもとの機械の番号 → 割り当てたレシピ（重なりなし）
        var sources = new Dictionary<int, List<string>>();
        var counts = new Dictionary<(string BuildingId, string RecipeId), MachineCount>();
        var others = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var entity in ordered.Where(static entity => entity.InArea))
        {
            if (entity.Kind == RawEntityKind.Other)
            {
                others.TryGetValue(entity.ProtoId, out var number);
                others[entity.ProtoId] = number + 1;
            }
            else if (entity.Kind == RawEntityKind.Machine)
            {
                var recipeIds = entity.RecipeIds.Distinct(StringComparer.Ordinal).ToList();
                if (recipeIds.Count == 0)
                {
                    import.Report.MachinesWithoutRecipe++;
                    continue;
                }

                if (recipeIds.Count > 1)
                {
                    import.Report.MachinesWithSeveralRecipes++;
                }

                sources.Add(entity.Id, recipeIds);
                foreach (var recipeId in recipeIds)
                {
                    var key = (entity.ProtoId, recipeId);
                    if (!counts.TryGetValue(key, out var count))
                    {
                        counts.Add(key, count = new MachineCount());
                    }

                    count.AddShare(recipeIds.Count);
                }
            }
        }

        foreach (var pair in others)
        {
            import.Report.OtherBuildings.Add(new FactoryImportOtherBuildingDto { Id = pair.Key, Count = pair.Value });
        }

        var boxIndexes = new Dictionary<(string BuildingId, string RecipeId), int>();
        foreach (var key in counts.Keys
            .OrderBy(static key => key.BuildingId, StringComparer.Ordinal)
            .ThenBy(static key => key.RecipeId, StringComparer.Ordinal))
        {
            boxIndexes.Add(key, import.Boxes.Count);
            import.Boxes.Add(new FactoryImportBoxDto
            {
                BuildingId = key.BuildingId,
                RecipeId = key.RecipeId,
                Count = counts[key].RoundedUp,
            });
        }

        AddLinks(import, selection, ordered, entities, sources, boxIndexes);
        return import;
    }

    private static void AddLinks(FactoryImportDto import, RawSelection selection, List<RawSelectionEntity> ordered,
        Dictionary<int, RawSelectionEntity> entities, Dictionary<int, List<string>> sources,
        Dictionary<(string BuildingId, string RecipeId), int> boxIndexes)
    {
        var links = new HashSet<(int From, int To, string ProductId)>();
        foreach (var group in GroupStartPorts(ordered, sources))
        {
            foreach (var target in Reach(group.Starts, entities, sources))
            {
                foreach (var recipeId in group.RecipeIds)
                {
                    if (!selection.Recipes.TryGetValue(recipeId, out var recipe))
                    {
                        continue;
                    }

                    var from = boxIndexes[(group.BuildingId, recipeId)];
                    foreach (var targetRecipeId in sources[target.Id])
                    {
                        var to = boxIndexes[(target.ProtoId, targetRecipeId)];
                        if (from == to || !selection.Recipes.TryGetValue(targetRecipeId, out var targetRecipe))
                        {
                            continue;
                        }

                        foreach (var productId in recipe.OutputProductIds)
                        {
                            if (targetRecipe.InputProductIds.Contains(productId)
                                && (group.AllowedProductIds?.Contains(productId) ?? true))
                            {
                                links.Add((from, to, productId));
                            }
                        }
                    }
                }
            }
        }

        foreach (var link in links
            .OrderBy(static link => link.From)
            .ThenBy(static link => link.To)
            .ThenBy(static link => link.ProductId, StringComparer.Ordinal))
        {
            import.Links.Add(new FactoryImportLinkDto { From = link.From, To = link.To, ProductId = link.ProductId });
        }
    }

    // 出発の口を，線の作り方が同じになるもの（出す側の箱の組と，通れる製品が同じ）ごとにまとめる．
    // 口ごとにたどると，手間が「口の数 × 通すだけの建物の数」になり，共用の長い道でゲームを待たせる
    private static IEnumerable<StartGroup> GroupStartPorts(List<RawSelectionEntity> ordered,
        Dictionary<int, List<string>> sources)
    {
        var groups = new Dictionary<(string BuildingId, string Recipes, string? Allowed), StartGroup>();
        foreach (var source in ordered)
        {
            if (!sources.TryGetValue(source.Id, out var recipeIds))
            {
                continue;
            }

            var recipesKey = SetKey(recipeIds);
            foreach (var port in source.Ports)
            {
                if (!IsConnectedOutput(port))
                {
                    continue;
                }

                var allowed = port.AllowedProductIds;
                var key = (source.ProtoId, recipesKey, allowed is null ? null : SetKey(allowed));
                if (!groups.TryGetValue(key, out var group))
                {
                    groups.Add(key, group = new StartGroup(source.ProtoId, recipeIds, allowed));
                }

                group.Starts.Add((port.ConnectedEntityId, source.Id));
            }
        }

        return groups.Values;
    }

    // ID の集まりを，順と重なりによらない 1 つの文字列にする．長さを前に付けるので，違う集まりが同じ文字列にならない
    private static string SetKey(List<string> ids) =>
        string.Concat(ids
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static id => id, StringComparer.Ordinal)
            .Select(static id => id.Length.ToString(CultureInfo.InvariantCulture) + ":" + id));

    private static bool IsConnectedOutput(RawSelectionPort port) =>
        port.Role == RawPortRole.Output && port.ConnectedEntityId >= 0;

    // 出発の口の先（starts）から，まとめて幅優先でたどって，入口に着いた箱の機械を返す（重なりなし）．
    // 通すだけの建物は，出口の先へ進む．1 回通ったものは通らないので，輪があっても終わる．
    // 建物の数だけ回るので，中では LINQ を使わない（建物ごとに列挙子を作らない）
    private static List<RawSelectionEntity> Reach(List<(int Id, int PreviousId)> starts,
        Dictionary<int, RawSelectionEntity> entities, Dictionary<int, List<string>> sources)
    {
        var found = new List<RawSelectionEntity>();
        var foundIds = new HashSet<int>();
        var passed = new HashSet<int>();
        var pending = new Queue<(int Id, int PreviousId)>(starts);
        while (pending.Count > 0)
        {
            var (id, previousId) = pending.Dequeue();
            if (!entities.TryGetValue(id, out var entity))
            {
                continue;
            }

            if (entity.Kind == RawEntityKind.Connector)
            {
                if (passed.Add(id))
                {
                    foreach (var port in entity.Ports)
                    {
                        if (IsConnectedOutput(port))
                        {
                            pending.Enqueue((port.ConnectedEntityId, id));
                        }
                    }
                }
            }
            // 入口は，つながり 1 本ごとに確かめる（合わないつながりで先に着いても，あとで合えば入れる）
            else if (sources.ContainsKey(id) && HasInputFrom(entity, previousId) && foundIds.Add(id))
            {
                found.Add(entity);
            }
        }

        return found;
    }

    private static bool HasInputFrom(RawSelectionEntity entity, int previousId)
    {
        foreach (var port in entity.Ports)
        {
            if (port.Role == RawPortRole.Input && port.ConnectedEntityId == previousId)
            {
                return true;
            }
        }

        return false;
    }

    // 線の作り方が同じになる出発の口の集まり
    private sealed class StartGroup
    {
        public StartGroup(string buildingId, List<string> recipeIds, List<string>? allowedProductIds)
        {
            BuildingId = buildingId;
            RecipeIds = recipeIds;
            AllowedProductIds = allowedProductIds;
        }

        // 出す側の建物の種類と，割り当てたレシピ（出す側の箱の組）
        public string BuildingId { get; }

        public List<string> RecipeIds { get; }

        // 口を通れる製品．null ならどれも通れる
        public List<string>? AllowedProductIds { get; }

        // 口の先の建物の番号と，口を持つ建物の番号
        public List<(int Id, int PreviousId)> Starts { get; } = new();
    }

    // 箱の台数の合計を，誤差のない分数（整数の分 + 1 未満の分数）で持つ．小数で足すと，6 分の 1 を 6 回で 1 を超えることがある．
    // 分母は，割る数（1 台のレシピの数）の最小公倍数を超えないので，long で足りる（超えれば checked で例外になる）．
    private sealed class MachineCount
    {
        private long _whole;
        private long _numerator;
        private long _denominator = 1;

        // 切り上げた台数
        public int RoundedUp => checked((int)(_whole + (_numerator > 0 ? 1 : 0)));

        // 1 / recipeCount 台を足す
        public void AddShare(int recipeCount)
        {
            var denominator = checked(_denominator / Gcd(_denominator, recipeCount) * recipeCount);
            var numerator = checked((_numerator * (denominator / _denominator)) + (denominator / recipeCount));
            _whole += numerator / denominator;
            numerator %= denominator;

            var divisor = Gcd(denominator, numerator);
            _numerator = numerator / divisor;
            _denominator = denominator / divisor;
        }

        private static long Gcd(long a, long b)
        {
            while (b != 0)
            {
                (a, b) = (b, a % b);
            }

            return a;
        }
    }
}
