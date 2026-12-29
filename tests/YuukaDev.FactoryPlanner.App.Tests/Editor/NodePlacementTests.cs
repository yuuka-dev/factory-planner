using YuukaDev.FactoryPlanner.App.Editor;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class NodePlacementTests
{
    private static readonly Size Box = new(226, 188);
    private static readonly Size Canvas = new(1000, 600);

    // いちばん近い刻みへ丸める（ちょうど中間は 0 から遠いほう．有限でなければ 0）．
    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(9.0, 0.0)]
    [InlineData(10.0, 20.0)]
    [InlineData(11.0, 20.0)]
    [InlineData(-9.0, 0.0)]
    [InlineData(-10.0, -20.0)]
    [InlineData(114.0, 120.0)]
    [InlineData(286.0, 280.0)]
    [InlineData(double.NaN, 0.0)]
    [InlineData(double.PositiveInfinity, 0.0)]
    public void Snap_RoundsToNearestGrid(double value, double expected) =>
        Assert.Equal(expected, NodePlacement.Snap(value));

    // 点は，横と縦を別々に丸める．
    [Fact]
    public void Snap_Point_SnapsBothAxes() =>
        Assert.Equal(new Point(120, -20), NodePlacement.Snap(new Point(114, -10)));

    // 高さは，見出しと余白に，口の行とヒントの行を足したもの．
    [Theory]
    [InlineData(2, 3, 0, 188.0)]
    [InlineData(1, 1, 1, 130.0)]
    [InlineData(0, 0, 0, 58.0)]
    public void EstimateSize_CountsRowsAndHints(int inputs, int outputs, int hints, double height) =>
        Assert.Equal(new Size(NodePlacement.NodeMaxWidth, height), NodePlacement.EstimateSize(inputs, outputs, hints));

    // 箱が無ければ，見えている範囲のまん中に置く．
    [Fact]
    public void Centered_EmptyCanvas() =>
        Assert.Equal(new Point(380, 200), NodePlacement.Centered(new Point(0, 0), Canvas, Box, []));

    // まん中が塞がっていれば，重ならなくなるまで右下へずらす．
    [Fact]
    public void Centered_ShiftsWhileOverlapping() =>
        Assert.Equal(new Point(580, 400),
            NodePlacement.Centered(new Point(0, 0), Canvas, Box, [new Rect(380, 200, 226, 188)]));

    // 見えている範囲の大きさが分からなければ，1000 × 600 として置く．
    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(double.NaN, double.NaN)]
    public void Centered_ZeroViewport_UsesFallback(double width, double height) =>
        Assert.Equal(new Point(380, 200),
            NodePlacement.Centered(new Point(0, 0), new Size(width, height), Box, []));

    // 見えている範囲が移動していれば，そのまん中に置く．
    [Fact]
    public void Centered_FollowsViewportLocation() =>
        Assert.Equal(new Point(1380, -200), NodePlacement.Centered(new Point(1000, -400), Canvas, Box, []));

    // どこまで行っても重なるときは，200 回ずらしたところでやめる．
    [Fact]
    public void Centered_StopsAfterTwoHundredShifts() =>
        Assert.Equal(new Point(380 + (200 * 40), 200 + (200 * 40)),
            NodePlacement.Centered(new Point(0, 0), Canvas, Box, [new Rect(-100000, -100000, 200000, 200000)]));

    // 左隣へ，間を空けて，上端をそろえて置く．
    [Fact]
    public void LeftOf_PlacesWithGap() =>
        Assert.Equal(new Point(120, 200), NodePlacement.LeftOf(new Rect(400, 200, 226, 188), Box, []));

    // 左隣が塞がっていれば，塞いでいる箱の下へ下げる．
    [Fact]
    public void LeftOf_MovesBelowOccupied() =>
        Assert.Equal(new Point(120, 400),
            NodePlacement.LeftOf(new Rect(400, 200, 226, 188), Box, [new Rect(120, 200, 226, 188)]));

    // 右隣へ，間を空けて置く．
    [Fact]
    public void RightOf_PlacesWithGap() =>
        Assert.Equal(new Point(280, 0), NodePlacement.RightOf(new Rect(0, 0, 226, 188), Box, []));

    // 右隣が塞がっていれば，塞いでいる箱の下へ下げる．
    [Fact]
    public void RightOf_MovesBelowOccupied() =>
        Assert.Equal(new Point(280, 80),
            NodePlacement.RightOf(new Rect(0, 0, 226, 188), Box, [new Rect(280, 0, 226, 58)]));

    // 辺が接するだけの箱は，重なりに数えない．
    [Fact]
    public void TouchingEdges_AreNotOverlap() =>
        Assert.Equal(new Point(280, 0),
            NodePlacement.RightOf(new Rect(0, 0, 226, 188), Box, [new Rect(280, 188, 226, 188)]));

    // 上・左・右の辺が接するだけでも，重なりに数えない（置く場所は (280, 0)，大きさは 226 × 188）．
    [Theory]
    [InlineData(280.0, -188.0)]
    [InlineData(54.0, 0.0)]
    [InlineData(506.0, 0.0)]
    public void TouchingOtherEdges_AreNotOverlap(double x, double y) =>
        Assert.Equal(new Point(280, 0),
            NodePlacement.RightOf(new Rect(0, 0, 226, 188), Box, [new Rect(x, y, 226, 188)]));
}
