namespace YuukaDev.FactoryPlanner.Core.Plans;

/// <summary>
/// 計画の箱を，線の向きに沿って並べる位置を決める（状態を持たず，画面を知らない）．出す側の箱を左の列，使う側の箱を右の列に置く．
/// 線でつながらないかたまりは上下に分け，線の無い箱はいちばん下に横へ並べる．同じ計画なら，いつも同じ結果になる．
/// </summary>
public static class PlanLayout
{
    /// <summary>位置の刻み（App の NodePlacement.Grid は，この値を使う）．</summary>
    public const double Grid = 20;

    /// <summary>列の間（「計画に入れる」と同じ．箱の幅 280 で，列は 340 おき）．</summary>
    public const double ColumnGap = 60;

    /// <summary>列の中の，上下の間．</summary>
    public const double RowGap = 40;

    /// <summary>かたまりの間に，<see cref="RowGap"/> に足す分．</summary>
    public const double GroupGap = 40;

    /// <summary>線の無い箱の列の，折り返す幅の下限（幅 280 の箱で 4 つ分）．</summary>
    public const double LooseRowWidth = 1300;

    // 箱の 1 つ．位置と大きさは，扱えない値を 0 にしたもの
    private readonly record struct Box(string Id, double X, double Y, double Width, double Height)
    {
        // 列の中で，次の箱の上の端までの幅
        public double Advance => Ceil(Height + RowGap);
    }

    /// <summary>箱の ID → 並べたあとの位置．<paramref name="plan"/> の箱の全部が入る．<paramref name="plan"/> は変えない．</summary>
    /// <param name="plan">並べる計画．</param>
    /// <param name="sizeOf">箱の大きさ．0・負・有限でない値は，0 とする．</param>
    public static IReadOnlyDictionary<string, (double X, double Y)> Arrange(
        Plan plan, Func<PlanNode, (double Width, double Height)> sizeOf)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(sizeOf);

        // 箱は，計画の中の順の番号で扱う
        var boxes = plan.Nodes.DistinctBy(node => node.Id).Select(node => ToBox(node, sizeOf(node))).ToArray();
        var positions = new Dictionary<string, (double X, double Y)>(boxes.Length, StringComparer.Ordinal);
        if (boxes.Length == 0)
        {
            return positions;
        }

        var lines = Lines(plan, boxes);
        var currentOrder = Enumerable.Range(0, boxes.Length)
            .OrderBy(box => boxes[box].Y).ThenBy(box => boxes[box].X).ThenBy(box => box)
            .ToList();
        var (groups, loose) = Split(currentOrder, lines);

        var left = Snap(boxes.Min(box => box.X));
        var top = Snap(boxes.Min(box => box.Y));
        var widest = 0.0;
        var centers = new double[boxes.Length];     // 列の順を決める間の，箱のまん中の高さ
        foreach (var members in groups)
        {
            var inGroup = members.ToHashSet();
            var groupLines = lines.Where(line => inGroup.Contains(line.From)).ToList();
            var columns = Columns(members, groupLines, boxes.Length);
            var height = columns.Max(column => HeightOf(column, boxes));
            var offsets = columns.Select(column => FloorToGrid((height - HeightOf(column, boxes)) / 2)).ToArray();
            Untangle(columns, offsets, groupLines, boxes, centers);

            var x = left;
            for (var i = 0; i < columns.Length; i++)
            {
                var y = top + offsets[i];
                foreach (var box in columns[i])
                {
                    positions[boxes[box].Id] = (x, y);
                    y += boxes[box].Advance;
                }

                var columnWidth = columns[i].Max(box => boxes[box].Width);
                widest = Math.Max(widest, x + columnWidth - left);
                x += Ceil(columnWidth) + ColumnGap;
            }

            top += height + GroupGap;
        }

        PlaceLoose(loose, boxes, left, top, left + Math.Max(widest, LooseRowWidth), positions);
        return positions;
    }

    private static Box ToBox(PlanNode node, (double Width, double Height) size) => new(node.Id,
        double.IsFinite(node.X) ? node.X : 0, double.IsFinite(node.Y) ? node.Y : 0,
        ToLength(size.Width), ToLength(size.Height));

    private static double ToLength(double value) => double.IsFinite(value) && value > 0 ? value : 0;

    // いちばん近い刻みへ（中間は，0 から遠いほうへ）．有限でなければ 0
    private static double Snap(double value) =>
        double.IsFinite(value) ? Math.Round(value / Grid, MidpointRounding.AwayFromZero) * Grid : 0;

    private static double Ceil(double value) => Math.Ceiling(value / Grid) * Grid;

    private static double FloorToGrid(double value) => Math.Floor(value / Grid) * Grid;

    // 使う線: 両端の箱があり，両端が別の箱のもの．同じ向きの同じ 2 つの箱の線は，1 本にまとめる．順は，計画の線の順
    private static List<(int From, int To)> Lines(Plan plan, Box[] boxes)
    {
        var indexes = Enumerable.Range(0, boxes.Length).ToDictionary(box => boxes[box].Id, StringComparer.Ordinal);
        var lines = new List<(int From, int To)>();
        var seen = new HashSet<(int From, int To)>();
        foreach (var link in plan.Links)
        {
            if (indexes.TryGetValue(link.From.NodeId, out var from) && indexes.TryGetValue(link.To.NodeId, out var to)
                && from != to && seen.Add((from, to)))
            {
                lines.Add((from, to));
            }
        }

        return lines;
    }

    // 線でつながる箱（向きは見ない）のかたまりと，線の無い箱に分ける．
    // かたまりの順，かたまりの中の箱の順，線の無い箱の順は，どれも「いまの順」
    private static (List<List<int>> Groups, List<int> Loose) Split(List<int> currentOrder, List<(int From, int To)> lines)
    {
        var neighbors = Neighbors(currentOrder.Count, lines);
        var groupOf = new int[currentOrder.Count];      // 0: まだ
        var groups = new List<List<int>>();
        var loose = new List<int>();
        var pending = new Stack<int>();
        foreach (var start in currentOrder)
        {
            if (neighbors[start].Count == 0)
            {
                loose.Add(start);
                continue;
            }

            if (groupOf[start] != 0)
            {
                continue;
            }

            var number = groups.Count + 1;
            groupOf[start] = number;
            pending.Push(start);
            while (pending.TryPop(out var box))
            {
                foreach (var other in neighbors[box].Where(other => groupOf[other] == 0))
                {
                    groupOf[other] = number;
                    pending.Push(other);
                }
            }

            groups.Add([.. currentOrder.Where(box => groupOf[box] == number)]);
        }

        return (groups, loose);
    }

    // 箱 → 線でつながる相手（向きは見ない．線 1 本につき 1 つ）
    private static List<int>[] Neighbors(int count, List<(int From, int To)> lines)
    {
        var neighbors = new List<int>[count];
        for (var box = 0; box < count; box++)
        {
            neighbors[box] = [];
        }

        foreach (var (from, to) in lines)
        {
            neighbors[from].Add(to);
            neighbors[to].Add(from);
        }

        return neighbors;
    }

    // 1 つのかたまりの箱を，列に分ける（左の列から．列の中は，members の順）．
    // 輪は，使う側から出す側へ深さ優先でたどり，たどっている途中の箱へ戻る線を外して切る
    private static List<int>[] Columns(List<int> members, List<(int From, int To)> lines, int count)
    {
        var makers = new List<int>[count];      // 箱 → その箱へ線を引く箱（線の順）
        var forward = new List<int>[count];     // そのうち，戻る線でないもの
        foreach (var box in members)
        {
            makers[box] = [];
            forward[box] = [];
        }

        var uses = new bool[count];             // 出ていく線があるか
        foreach (var (from, to) in lines)
        {
            makers[to].Add(from);
            uses[from] = true;
        }

        var state = new int[count];             // 0: まだ，1: たどっている途中，2: 終わった
        var order = new List<int>();            // 出す側が必ず先になる並び
        var inPlanOrder = members.Order().ToList();
        foreach (var box in inPlanOrder.Where(box => !uses[box]).Concat(inPlanOrder.Where(box => uses[box])))
        {
            Walk(box);
        }

        // 列は，左の端からの，残した線をたどったいちばん長い道のり
        var column = new int[count];
        foreach (var box in order)
        {
            column[box] = forward[box].Select(maker => column[maker] + 1).DefaultIfEmpty(0).Max();
        }

        // 入る線の無い箱は，その箱を使う箱のすぐ左の列まで寄せる
        var nearestUser = new int?[count];
        foreach (var user in members)
        {
            foreach (var maker in forward[user])
            {
                nearestUser[maker] = Math.Min(nearestUser[maker] ?? column[user], column[user]);
            }
        }

        foreach (var box in members)
        {
            if (forward[box].Count == 0 && nearestUser[box] is { } nearest)
            {
                column[box] = nearest - 1;
            }
        }

        var columns = new List<int>[members.Max(box => column[box]) + 1];
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = [];
        }

        foreach (var box in members)
        {
            columns[column[box]].Add(box);
        }

        return columns;

        // 再帰は使わない: たどる深さは箱の数まで伸びるので，一列に長くつながる計画でスタックを使い切る
        void Walk(int start)
        {
            if (state[start] != 0)
            {
                return;
            }

            state[start] = 1;
            var path = new Stack<(int Box, int Next)>();    // たどっている途中の箱と，次に見る出す側の番号
            path.Push((start, 0));
            while (path.TryPop(out var step))
            {
                var (box, next) = step;
                var descended = false;
                while (next < makers[box].Count)
                {
                    var maker = makers[box][next++];
                    if (state[maker] == 1)
                    {
                        continue;   // 戻る線
                    }

                    forward[box].Add(maker);
                    if (state[maker] == 0)
                    {
                        // 出す側を先に終わらせてから，この箱の続きへ戻る
                        state[maker] = 1;
                        path.Push((box, next));
                        path.Push((maker, 0));
                        descended = true;
                        break;
                    }
                }

                if (!descended)
                {
                    state[box] = 2;
                    order.Add(box);
                }
            }
        }
    }

    // 列の丈
    private static double HeightOf(List<int> column, Box[] boxes) => column.Sum(box => boxes[box].Advance);

    // 列の中の順を，線の両端の高さの差が小さくなるように入れ替える．
    // 合計が小さくなるときだけ替えるので必ず終わり，並べたあとにもう 1 回並べても変わらない
    private static void Untangle(List<int>[] columns, double[] offsets, List<(int From, int To)> lines, Box[] boxes,
        double[] centers)
    {
        var neighbors = Neighbors(boxes.Length, lines);
        for (var i = 0; i < columns.Length; i++)
        {
            Stack(columns[i], offsets[i], boxes, centers);
        }

        var total = TotalGap(lines, centers);
        var sweep = Enumerable.Range(0, columns.Length)
            .Concat(Enumerable.Range(0, columns.Length).Reverse())
            .ToArray();
        bool changed;
        do
        {
            changed = false;
            foreach (var i in sweep)
            {
                // OrderBy は，同じ値なら，いまの順を保つ
                var candidate = columns[i].OrderBy(box => neighbors[box].Average(other => centers[other])).ToList();
                if (candidate.SequenceEqual(columns[i]))
                {
                    continue;
                }

                Stack(candidate, offsets[i], boxes, centers);
                var next = TotalGap(lines, centers);
                if (next < total)
                {
                    columns[i] = candidate;
                    total = next;
                    changed = true;
                }
                else
                {
                    Stack(columns[i], offsets[i], boxes, centers);
                }
            }
        }
        while (changed);
    }

    // 列を上から積んで，箱のまん中の高さ（かたまりの上の端から）を書く．
    // 列の中の順を替えても列の丈は変わらないので，置き直すのはその列だけでよい
    private static void Stack(List<int> column, double offset, Box[] boxes, double[] centers)
    {
        var y = offset;
        foreach (var box in column)
        {
            centers[box] = y + (boxes[box].Height / 2);
            y += boxes[box].Advance;
        }
    }

    // 全部の線の，両端のまん中の高さの差の合計
    private static double TotalGap(List<(int From, int To)> lines, double[] centers) =>
        lines.Sum(line => Math.Abs(centers[line.From] - centers[line.To]));

    // 線の無い箱を左から右へ置き，右の端が limit を超えるなら次の段へ折り返す（1 段に 1 つは置く）
    private static void PlaceLoose(List<int> loose, Box[] boxes, double left, double top, double limit,
        Dictionary<string, (double X, double Y)> positions)
    {
        var x = left;
        var rowHeight = 0.0;
        foreach (var box in loose)
        {
            if (x > left && x + boxes[box].Width > limit)
            {
                top += Ceil(rowHeight + RowGap);
                x = left;
                rowHeight = 0;
            }

            positions[boxes[box].Id] = (x, top);
            rowHeight = Math.Max(rowHeight, boxes[box].Height);
            x += Ceil(boxes[box].Width) + ColumnGap;
        }
    }
}
