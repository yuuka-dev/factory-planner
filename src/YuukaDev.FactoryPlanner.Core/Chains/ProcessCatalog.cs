using System.Collections.Immutable;
using YuukaDev.FactoryPlanner.Core.Calculation;
using YuukaDev.FactoryPlanner.Core.Candidates;
using YuukaDev.FactoryPlanner.Core.Datasets;

namespace YuukaDev.FactoryPlanner.Core.Chains;

/// <summary>
/// 工程の一覧と，製品ごとの候補．入力と出力の両方にある製品は，差し引き（出力 − 入力）が正なら作る側，
/// 負なら使う側としてだけ候補に入る（0 ならどちらにも入らない）．
/// </summary>
public sealed class ProcessCatalog
{
    private readonly bool _unlockedOnly;
    private readonly ImmutableArray<ChainProcess> _processes;   // データの中の順．名前は重ならない
    private readonly Dictionary<ProcessKey, ChainProcess> _byKey = [];
    private readonly Dictionary<string, ImmutableArray<ChainProcess>> _producers;
    private readonly Dictionary<string, ImmutableArray<ChainProcess>> _consumers;

    private ProcessCatalog(IEnumerable<ChainProcess> processes, bool unlockedOnly)
    {
        _unlockedOnly = unlockedOnly;
        foreach (var process in processes)
        {
            _byKey.TryAdd(process.Key, process);    // 同じ名前は，先にある方が勝つ
        }

        _processes = [.. processes.Where(process => ReferenceEquals(_byKey[process.Key], process))];

        // 候補にする（製品，工程，差し引き）の組．データの中の順
        var candidates = _processes
            .Where(process => !RecipeCandidates.IsHidden(process.IsUnlocked, unlockedOnly))
            .SelectMany(process => process.ProductIds.Select(id => (ProductId: id, Process: process, Net: process.NetOf(id))))
            .ToList();

        // 既定の順: 解放済み（不明も含む） → 最初の出力 → 1 台あたりの量が多い → データの中の順（並べ替えは安定）
        _producers = candidates.Where(c => c.Net.Sign > 0)
            .GroupBy(c => c.ProductId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group
                .OrderBy(c => c.Process.IsUnlocked == false)
                .ThenByDescending(c => c.Process.Outputs[0].ProductId == c.ProductId)
                .ThenByDescending(c => c.Net)
                .Select(c => c.Process)
                .ToImmutableArray(), StringComparer.Ordinal);
        _consumers = candidates.Where(c => c.Net.Sign < 0)
            .GroupBy(c => c.ProductId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(c => c.Process).ToImmutableArray(), StringComparer.Ordinal);
    }

    /// <summary>
    /// データの建物とレシピ，続けて農場と畜産（<see cref="FarmProcesses"/>）から作る．量の決まっていないレシピは，工程にしない．
    /// <paramref name="unlockedOnly"/> が真のときは，未解放のものを候補から外す（<see cref="Find"/> では見つかる）．
    /// </summary>
    public static ProcessCatalog FromDataset(Dataset dataset, bool unlockedOnly) =>
        new(RecipeCandidates.All(dataset, unlockedOnly: false)
                // ID が重なるときは，箱（PortLookup.Describe）が引くのと同じものだけを使う
                .Where(pair => ReferenceEquals(dataset.FindBuilding(pair.Building.Id)!.FindRecipe(pair.Recipe.Id), pair.Recipe))
                .Select(pair => ToProcess(pair.Building, pair.Recipe))
                .OfType<ChainProcess>()
                .Concat(FarmProcesses.Build(dataset))
                .ToList(),
            unlockedOnly);

    /// <summary>工程を足した，新しい一覧を返す．同じ名前の工程は，先にある方が勝つ．</summary>
    public ProcessCatalog With(IEnumerable<ChainProcess> more) => new([.. _processes, .. more], _unlockedOnly);

    // 工程の入力と出力に出てくる製品の種類の数
    internal int ProductCount => _processes.SelectMany(process => process.ProductIds).Distinct(StringComparer.Ordinal).Count();

    /// <summary>名前が一致する工程．無ければ null．</summary>
    public ChainProcess? Find(ProcessKey key) => _byKey.GetValueOrDefault(key);

    /// <summary>その製品を作る工程．既定の順で並び，先頭が既定．</summary>
    public ImmutableArray<ChainProcess> Producers(string productId) => _producers.GetValueOrDefault(productId, []);

    /// <summary>その製品を使う（処理する）工程．データの中の順．</summary>
    public ImmutableArray<ChainProcess> Consumers(string productId) => _consumers.GetValueOrDefault(productId, []);

    // 量の決まっていないレシピは null
    private static ChainProcess? ToProcess(Building building, Recipe recipe)
    {
        var inputs = Rates(recipe, PortDirection.Input);
        var outputs = Rates(recipe, PortDirection.Output);
        if (inputs is not { } consumed || outputs is not { } produced)
        {
            return null;
        }

        if (recipe.ElectricityKw is { Sign: > 0 } used)
        {
            consumed = consumed.Add(new ChainRate(ChainProducts.Electricity, used));
        }

        if (recipe.GeneratedKw is { Sign: > 0 } generated)
        {
            produced = produced.Add(new ChainRate(ChainProducts.Electricity, generated));
        }

        // 解放: 建物かレシピが未解放なら未解放．そうでなくて，どちらかが不明なら不明
        var isUnlocked = building.IsUnlocked == false || recipe.IsUnlocked == false
            ? false
            : building.IsUnlocked & recipe.IsUnlocked;
        return new ChainProcess(new ProcessKey(building.Id, recipe.Id), consumed, produced, building.Workers,
            building.BuildCost, isUnlocked, IsMachineRecipe: true);
    }

    // 片側の 1 台あたりの量（箱の口と同じ出し方）．量の決まっていない口があれば null
    private static ImmutableArray<ChainRate>? Rates(Recipe recipe, PortDirection direction)
    {
        var ports = PortLookup.RecipePorts(recipe, direction, 1);
        return ports.Any(port => port.PerMachine is null)
            ? null
            : [.. ports.Select(port => new ChainRate(port.ProductId, port.PerMachine!.Value))];
    }
}
