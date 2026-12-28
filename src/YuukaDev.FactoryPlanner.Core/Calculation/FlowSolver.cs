using YuukaDev.FactoryPlanner.Core.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Calculation;

/// <summary>流し方に渡す出口の 1 つ．</summary>
/// <param name="Id">出口の ID．出口どうしで重ならないこと．</param>
/// <param name="Quantity">出せる量（0 以上）．</param>
/// <param name="IsManual">手入力の箱の出口なら真．</param>
internal sealed record FlowOutlet(string Id, Rational Quantity, bool IsManual);

/// <summary>流し方に渡す入口の 1 つ．</summary>
/// <param name="Id">入口の ID．入口どうしで重ならないこと（出口の ID と同じでもよい）．</param>
/// <param name="Demand">必要量か，捨てる入口が受け入れられる量（0 以上）．</param>
/// <param name="IsDisposal">捨てるレシピの入口なら真．</param>
internal sealed record FlowInlet(string Id, Rational Demand, bool IsDisposal);

/// <summary>
/// 1 つの網（線でつながった，同じ製品の出口と入口のまとまり）の中で，線ごとの流量を決める（設計書「計算」の 3）．
/// </summary>
internal static class FlowSolver
{
    /// <summary>
    /// 1 つの製品について，線ごとの流量を決める．結果には，渡した線の全部が入る（流れない線は 0）．
    /// 出口・入口・線を渡す順は，結果に影響しない．
    /// </summary>
    /// <exception cref="ArgumentException">
    /// 出口どうしか入口どうしで ID が重なる，線が渡していない ID を指す，同じ線が 2 回ある，量が負，のどれか．
    /// </exception>
    public static IReadOnlyDictionary<(string Outlet, string Inlet), Rational> Solve(
        IReadOnlyCollection<FlowOutlet> outlets,
        IReadOnlyCollection<FlowInlet> inlets,
        IReadOnlyCollection<(string Outlet, string Inlet)> links)
    {
        var net = new Net(outlets, inlets, links);

        // 第 1 段: 機械の出口から，ふつうの入口へ
        net.RunStage(
            isSource: outlet => !outlet.IsManual,
            isSink: inlet => !inlet.IsDisposal,
            isUsable: (outlet, inlet) => !outlet.IsManual && !inlet.IsDisposal);

        // 第 2 段: 手入力の出口から，ふつうの入口へ（第 1 段で足りなかった分だけを足す．機械の流れは付け替えてよい）
        net.RunStage(
            isSource: outlet => outlet.IsManual,
            isSink: inlet => !inlet.IsDisposal,
            isUsable: (_, inlet) => !inlet.IsDisposal);

        // 第 3 段: 機械の出口の残りから，捨てる入口へ（手入力の出口から捨てる入口へは流さない）
        net.RunStage(
            isSource: outlet => !outlet.IsManual,
            isSink: inlet => inlet.IsDisposal,
            isUsable: (outlet, inlet) => !(outlet.IsManual && inlet.IsDisposal));

        return net.FlowsByLink();
    }

    // 1 つの網と，いま決まっている流れ．出口と入口は ID の順（Ordinal），線は (出口, 入口) の順に並べて，添字で扱う．
    // だから，添字の順に見れば ID の順になり，渡された順には左右されない
    private sealed class Net
    {
        private readonly FlowOutlet[] _outlets;
        private readonly FlowInlet[] _inlets;
        private readonly (int Outlet, int Inlet)[] _links;
        private readonly ILookup<int, int> _linksFrom;   // 出口 → そこから出る線（入口の順）
        private readonly ILookup<int, int> _linksTo;     // 入口 → そこに入る線（出口の順）
        private readonly Rational[] _flow;               // 線ごとの流量
        private readonly Rational[] _outletLeft;         // 残り(出口) = 量 − 出る流量の合計
        private readonly Rational[] _inletLeft;          // 残り(入口) = 必要量 − 入る流量の合計

        public Net(
            IReadOnlyCollection<FlowOutlet> outlets,
            IReadOnlyCollection<FlowInlet> inlets,
            IReadOnlyCollection<(string Outlet, string Inlet)> links)
        {
            _outlets = [.. outlets.OrderBy(outlet => outlet.Id, StringComparer.Ordinal)];
            _inlets = [.. inlets.OrderBy(inlet => inlet.Id, StringComparer.Ordinal)];
            var outletIndex = IndexById(_outlets.Select(outlet => (outlet.Id, outlet.Quantity)), "出口", nameof(outlets));
            var inletIndex = IndexById(_inlets.Select(inlet => (inlet.Id, inlet.Demand)), "入口", nameof(inlets));

            var pairs = new HashSet<(int Outlet, int Inlet)>();
            foreach (var (outletId, inletId) in links)
            {
                if (!outletIndex.TryGetValue(outletId, out var outlet) || !inletIndex.TryGetValue(inletId, out var inlet))
                {
                    throw new ArgumentException($"線が，渡していない出口か入口を指している: {outletId} → {inletId}", nameof(links));
                }

                if (!pairs.Add((outlet, inlet)))
                {
                    throw new ArgumentException($"同じ線が 2 回ある: {outletId} → {inletId}", nameof(links));
                }
            }

            _links = [.. pairs.Order()];
            _linksFrom = Enumerable.Range(0, _links.Length).ToLookup(link => _links[link].Outlet);
            _linksTo = Enumerable.Range(0, _links.Length).ToLookup(link => _links[link].Inlet);
            _flow = new Rational[_links.Length];   // 全部 0 から始める
            _outletLeft = [.. _outlets.Select(outlet => outlet.Quantity)];
            _inletLeft = [.. _inlets.Select(inlet => inlet.Demand)];
        }

        // 1 つの段: 比例で配ってから，流し足す．
        // isSource はこの段で流し始めてよい出口，isSink は流し込んでよい入口，isUsable は前向き（出口 → 入口）に使ってよい線
        public void RunStage(
            Func<FlowOutlet, bool> isSource,
            Func<FlowInlet, bool> isSink,
            Func<FlowOutlet, FlowInlet, bool> isUsable)
        {
            var sources = _outlets.Select(isSource).ToArray();
            var sinks = _inlets.Select(isSink).ToArray();
            var usable = _links.Select(link => isUsable(_outlets[link.Outlet], _inlets[link.Inlet])).ToArray();

            Distribute(sources, sinks, usable);
            while (TryAugment(sources, sinks, usable))
            {
                // 増やせる道が無くなるまで繰り返す
            }
        }

        public Dictionary<(string Outlet, string Inlet), Rational> FlowsByLink() =>
            Enumerable.Range(0, _links.Length).ToDictionary(
                link => (_outlets[_links[link].Outlet].Id, _inlets[_links[link].Inlet].Id),
                link => _flow[link]);

        // ID → 並べたあとの添字．ID の重なりと，負の量は受け付けない
        private static Dictionary<string, int> IndexById(IEnumerable<(string Id, Rational Amount)> ports, string side, string paramName)
        {
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (id, amount) in ports)
            {
                if (amount.Sign < 0)
                {
                    throw new ArgumentException($"{side}の量が負: {id} = {amount}", paramName);
                }

                if (!index.TryAdd(id, index.Count))
                {
                    throw new ArgumentException($"{side}の ID が重なっている: {id}", paramName);
                }
            }

            return index;
        }

        // 比例で配る．残りは段の開始時点の値を使うので，配る量（仮）を全部決めてから，まとめて流れに足す
        private void Distribute(bool[] isSource, bool[] isSink, bool[] isUsable)
        {
            var planned = new Rational[_links.Length];

            // 出口ごとに，残りの全部を，つながっている入口の残りに比例して分ける
            for (var outlet = 0; outlet < _outlets.Length; outlet++)
            {
                if (!isSource[outlet] || _outletLeft[outlet].Sign <= 0)
                {
                    continue;
                }

                var targets = _linksFrom[outlet]
                    .Where(link => isUsable[link] && isSink[_links[link].Inlet] && _inletLeft[_links[link].Inlet].Sign > 0)
                    .ToArray();
                var demand = targets.Aggregate(Rational.Zero, (total, link) => total + _inletLeft[_links[link].Inlet]);
                foreach (var link in targets)   // 入口が 1 つでもあれば，demand は 0 より大きい
                {
                    planned[link] = _outletLeft[outlet] * _inletLeft[_links[link].Inlet] / demand;
                }
            }

            // 配られた合計が残りを超える入口は，どの出口からの分も同じ割合で減らして，ちょうどにする
            for (var inlet = 0; inlet < _inlets.Length; inlet++)
            {
                if (!isSink[inlet])
                {
                    continue;
                }

                var offered = _linksTo[inlet].Aggregate(Rational.Zero, (total, link) => total + planned[link]);
                if (offered > _inletLeft[inlet])
                {
                    var ratio = _inletLeft[inlet] / offered;
                    foreach (var link in _linksTo[inlet])
                    {
                        planned[link] *= ratio;
                    }
                }
            }

            for (var link = 0; link < _links.Length; link++)
            {
                AddFlow(link, planned[link]);
            }
        }

        // 流し足す: 残りのある出口から，残りのある入口への道（増加道）を幅優先で 1 本探して，流せるだけ流す．道が無ければ false．
        // 道は，前向きの線（出口 → 入口）と，流れのある線を逆にたどる（入口 → 出口）のを，交互に使う
        private bool TryAugment(bool[] isSource, bool[] isSink, bool[] isUsable)
        {
            var reachedBy = new int[_inlets.Length];    // その入口へ前向きに進んできた線（まだ訪れていなければ -1）
            var returnedBy = new int[_outlets.Length];  // その出口へ逆にたどって戻ってきた線（出発点と，まだ訪れていない出口は -1）
            Array.Fill(reachedBy, -1);
            Array.Fill(returnedBy, -1);
            var visited = new bool[_outlets.Length];    // 訪れた出口
            var queue = new Queue<int>();               // これから先を調べる出口

            for (var outlet = 0; outlet < _outlets.Length; outlet++)
            {
                if (isSource[outlet] && _outletLeft[outlet].Sign > 0)
                {
                    visited[outlet] = true;
                    queue.Enqueue(outlet);
                }
            }

            // キューには出口だけを並べ，入口に着いたら，その場で戻り先の出口を並べる．
            // 入口も同じキューに並べる書き方と，見つかる道は同じになる
            while (queue.TryDequeue(out var outlet))
            {
                foreach (var forward in _linksFrom[outlet])
                {
                    var inlet = _links[forward].Inlet;
                    if (!isUsable[forward] || reachedBy[inlet] >= 0)
                    {
                        continue;
                    }

                    reachedBy[inlet] = forward;
                    if (isSink[inlet] && _inletLeft[inlet].Sign > 0)
                    {
                        PushAlongPath(inlet, reachedBy, returnedBy);
                        return true;
                    }

                    foreach (var backward in _linksTo[inlet])
                    {
                        var other = _links[backward].Outlet;
                        if (_flow[backward].Sign > 0 && !visited[other])
                        {
                            visited[other] = true;
                            returnedBy[other] = backward;
                            queue.Enqueue(other);
                        }
                    }
                }
            }

            return false;
        }

        // 終点の入口から出発点の出口まで道を戻り，道の上の最小値を流す（前向きの線には足し，逆にたどった線からは引く）
        private void PushAlongPath(int sink, int[] reachedBy, int[] returnedBy)
        {
            var forwards = new List<int> { reachedBy[sink] };
            var backwards = new List<int>();
            var outlet = _links[reachedBy[sink]].Outlet;
            while (returnedBy[outlet] >= 0)   // 戻ってきた線が無い出口が，出発点
            {
                var inlet = _links[returnedBy[outlet]].Inlet;
                backwards.Add(returnedBy[outlet]);
                forwards.Add(reachedBy[inlet]);
                outlet = _links[reachedBy[inlet]].Outlet;
            }

            var amount = backwards.Aggregate(
                Rational.Min(_outletLeft[outlet], _inletLeft[sink]),
                (smallest, link) => Rational.Min(smallest, _flow[link]));
            foreach (var link in forwards)
            {
                AddFlow(link, amount);
            }

            foreach (var link in backwards)
            {
                AddFlow(link, -amount);
            }
        }

        // 線の流量を変えて，両端の残りも合わせる
        private void AddFlow(int link, Rational amount)
        {
            var (outlet, inlet) = _links[link];
            _flow[link] += amount;
            _outletLeft[outlet] -= amount;
            _inletLeft[inlet] -= amount;
        }
    }
}
