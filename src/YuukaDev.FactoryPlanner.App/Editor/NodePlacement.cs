using System.Windows;

namespace YuukaDev.FactoryPlanner.App.Editor;

/// <summary>箱を置く場所を決める（状態を持たない）．座標は編集面の中のもの．</summary>
internal static class NodePlacement
{
    public const double Grid = 20, NodeWidth = 226, HeaderHeight = 46, RowHeight = 26, PortsPadding = 12, HintHeight = 20;

    /// <summary>
    /// 箱の幅の上限．名前や量が長い箱は，<see cref="NodeWidth"/> からここまで広がる（それでも入らない名前は「…」）．
    /// 広がる分（54）は <see cref="GapX"/> より小さくしてある．置き場所は <see cref="NodeWidth"/> で見積もるので，
    /// 広がっても，右隣に置いた箱には重ならない．
    /// </summary>
    public const double NodeMaxWidth = 280;
    public const double GapX = 60, GapY = 20, Shift = 40;

    // 見えている範囲の大きさが分からないときの代わり．
    private const double FallbackWidth = 1000, FallbackHeight = 600;

    // 重なりを避けて動かすのは，この回数まで．超えたら，そのときの場所を返す．
    private const int MaxMoves = 200;

    /// <summary>いちばん近い刻みへ（ちょうど中間は，0 から遠いほうへ）．有限でなければ 0．</summary>
    public static double Snap(double value) =>
        double.IsFinite(value) ? Math.Round(value / Grid, MidpointRounding.AwayFromZero) * Grid : 0;

    /// <summary>横と縦を，それぞれ <see cref="Snap(double)"/> する．</summary>
    public static Point Snap(Point point) => new(Snap(point.X), Snap(point.Y));

    /// <summary>箱の大きさの見積もり．高さは，見出し・余白・口の行・ヒントの行の合計．</summary>
    /// <param name="inputs">入口の数．</param>
    /// <param name="outputs">出口の数．</param>
    /// <param name="hints">ヒントのある口の数．</param>
    public static Size EstimateSize(int inputs, int outputs, int hints) =>
        new(NodeWidth, HeaderHeight + PortsPadding + (RowHeight * (inputs + outputs)) + (HintHeight * hints));

    /// <summary>見えている範囲のまん中に置く．ほかの箱と重なる間，右下へ <see cref="Shift"/> ずつずらす．</summary>
    /// <param name="viewportLocation">見えている範囲の左上．</param>
    /// <param name="viewportSize">見えている範囲の大きさ．0 か有限でなければ 1000 × 600 とする．</param>
    /// <param name="size">置く箱の大きさ．</param>
    /// <param name="occupied">ほかの箱がある所．</param>
    public static Point Centered(Point viewportLocation, Size viewportSize, Size size, IReadOnlyCollection<Rect> occupied)
    {
        var (width, height) = IsKnown(viewportSize.Width) && IsKnown(viewportSize.Height)
            ? (viewportSize.Width, viewportSize.Height)
            : (FallbackWidth, FallbackHeight);
        var position = Snap(new Point(
            viewportLocation.X + ((width - size.Width) / 2),
            viewportLocation.Y + ((height - size.Height) / 2)));
        for (var moves = 0; moves < MaxMoves; moves++)
        {
            var area = new Rect(position, size);
            if (!occupied.Any(other => Overlaps(other, area)))
            {
                break;
            }

            position.Offset(Shift, Shift);
        }

        return position;
    }

    /// <summary>
    /// <paramref name="anchor"/> の左（間は <see cref="GapX"/>）に，上端をそろえて置く．
    /// 重なる間，重なった箱の下（間は <see cref="GapY"/>）へ下げる．
    /// </summary>
    public static Point LeftOf(Rect anchor, Size size, IReadOnlyCollection<Rect> occupied) =>
        Lower(new Point(Snap(anchor.Left - GapX - size.Width), Snap(anchor.Top)), size, occupied);

    /// <summary><see cref="LeftOf"/> の右側版．</summary>
    public static Point RightOf(Rect anchor, Size size, IReadOnlyCollection<Rect> occupied) =>
        Lower(new Point(Snap(anchor.Right + GapX), Snap(anchor.Top)), size, occupied);

    // position に置くと重なる間，重なった箱の下へ下げる．
    private static Point Lower(Point position, Size size, IReadOnlyCollection<Rect> occupied)
    {
        for (var moves = 0; moves < MaxMoves; moves++)
        {
            var area = new Rect(position, size);
            if (occupied.Where(other => Overlaps(other, area)).Max(other => (double?)other.Bottom) is not { } bottom)
            {
                break;
            }

            position.Y = Snap(bottom + GapY);
        }

        return position;
    }

    private static bool IsKnown(double length) => double.IsFinite(length) && length > 0;

    // 面積のある重なりがあるか（辺が接するだけなら false）．Rect.IntersectsWith は接しても true になるので使わない．
    private static bool Overlaps(Rect one, Rect other) =>
        one.Left < other.Right && other.Left < one.Right && one.Top < other.Bottom && other.Top < one.Bottom;
}
