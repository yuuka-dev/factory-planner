using System;
using System.Collections.Generic;
using System.Linq;

namespace YuukaDev.FactoryPlanner.Export;

/// <summary>ゲームの中で囲った四角（タイルの座標．両端を含む）．</summary>
public readonly struct SelectionArea
{
    /// <summary>向かい合う 2 つの角のタイルから作る．どちらの角を先に渡してもよい．</summary>
    public SelectionArea(int x1, int y1, int x2, int y2)
    {
        MinX = Math.Min(x1, x2);
        MinY = Math.Min(y1, y2);
        MaxX = Math.Max(x1, x2);
        MaxY = Math.Max(y1, y2);
    }

    /// <summary>X の小さい端．</summary>
    public int MinX { get; }

    /// <summary>Y の小さい端．</summary>
    public int MinY { get; }

    /// <summary>X の大きい端（含む）．</summary>
    public int MaxX { get; }

    /// <summary>Y の大きい端（含む）．</summary>
    public int MaxY { get; }

    /// <summary>X の向きのタイルの数．</summary>
    public int Width => MaxX - MinX + 1;

    /// <summary>Y の向きのタイルの数．</summary>
    public int Height => MaxY - MinY + 1;

    /// <summary>タイルが四角に入っているか．</summary>
    public bool Contains(int x, int y) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
}

/// <summary>レシピの出力の 1 つと，それが出る口の名前．</summary>
public sealed class RawOutputPorts
{
    /// <summary>出力を作る．</summary>
    public RawOutputPorts(string productId, List<char> portNames)
    {
        ProductId = productId;
        PortNames = portNames;
    }

    /// <summary>製品の ID．</summary>
    public string ProductId { get; }

    /// <summary>この製品が出る口の名前．口を持たない製品は空．</summary>
    public List<char> PortNames { get; }
}

/// <summary>囲った範囲を読むときの決まりのうち，ゲームの型に触らないもの．</summary>
public static class ImportSelectionRules
{
    /// <summary>
    /// 2 つの一覧を，先の一覧から順に，合わせて <paramref name="limit"/> 個まで取る．
    /// </summary>
    /// <param name="first">先に取る一覧．</param>
    /// <param name="second">余りで取る一覧．</param>
    /// <param name="limit">上限．</param>
    /// <param name="truncated">取りきれなかったものがあるか．</param>
    public static List<T> TakeUpTo<T>(List<T> first, List<T> second, int limit, out bool truncated)
    {
        truncated = (long)first.Count + second.Count > limit;
        return first.Concat(second).Take(limit).ToList();
    }

    /// <summary>
    /// 機械の出口の 1 つから出られる製品の ID．レシピの出力と口の名前の対応から決める．
    /// 対応が当てにできないとき（出力の口が 1 つも分からない，出力の口の名前が機械の口に無い）は null（絞らない）．
    /// </summary>
    /// <param name="portName">調べる口の名前．</param>
    /// <param name="machinePortNames">その機械の，すべての口の名前．</param>
    /// <param name="outputs">割り当てたレシピの出力の全部．</param>
    public static List<string>? AllowedProducts(char portName, List<char> machinePortNames, List<RawOutputPorts> outputs)
    {
        var withPorts = outputs.Where(static output => output.PortNames.Count > 0).ToList();
        if (withPorts.Count == 0 || !withPorts.All(output => output.PortNames.Any(machinePortNames.Contains)))
        {
            return null;
        }

        return withPorts
            .Where(output => output.PortNames.Contains(portName))
            .Select(static output => output.ProductId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
