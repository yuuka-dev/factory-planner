namespace YuukaDev.FactoryPlanner.Core.Chains;

/// <summary>工程の選択を，まとめて決める．</summary>
public static class ChainAuto
{
    /// <summary>
    /// 「全部作る」: 外から要る物を量の大きい順に 1 つずつ見て，作る工程の先頭（既定）を選択に足す．
    /// 足すと計算できなくなる製品は，外からのままにする．足せるものが無くなるまで繰り返す．
    /// 外から要るのに，もう選択がある製品（使えない選択，処理する工程）は，作る工程に入れ替える．
    /// 足すものが無いときと，もとの入力が計算できないときは，<paramref name="input"/> そのものを返す．
    /// </summary>
    public static ChainInput MakeAll(ProcessCatalog catalog, ChainInput input, IReadOnlyList<ChainFlow>? supplies = null)
    {
        var result = ChainSolver.Solve(catalog, input, supplies);
        var rejected = new HashSet<string>(StringComparer.Ordinal);
        var limit = catalog.ProductCount + 10;

        // もとが解けないときは External が空なので，何も足さずに終わる
        for (var round = 0; round < limit; round++)
        {
            var next = result.External.FirstOrDefault(flow =>
                !rejected.Contains(flow.ProductId) && !catalog.Producers(flow.ProductId).IsEmpty);
            if (next is null)
            {
                break;
            }

            var process = catalog.Producers(next.ProductId)[0];
            var candidate = input with { Choices = input.Choices.SetItem(next.ProductId, process.Key) };
            var solved = ChainSolver.Solve(catalog, candidate, supplies);
            if (solved.IsSolved)
            {
                (input, result) = (candidate, solved);
            }
            else
            {
                rejected.Add(next.ProductId);
            }
        }

        return input;
    }
}
