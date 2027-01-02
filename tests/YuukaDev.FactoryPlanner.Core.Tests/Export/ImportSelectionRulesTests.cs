namespace YuukaDev.FactoryPlanner.Core.Tests;

public class ImportSelectionRulesTests
{
    // 2 つの点は，どの向きに引いても同じ四角になる．両端のタイルは含む
    [Theory]
    [InlineData(2, 3, 5, 7)]
    [InlineData(5, 7, 2, 3)]
    [InlineData(5, 3, 2, 7)]
    public void Area_NormalizesCornersAndIncludesEnds(int x1, int y1, int x2, int y2)
    {
        var area = new SelectionArea(x1, y1, x2, y2);

        Assert.Equal((2, 3, 5, 7), (area.MinX, area.MinY, area.MaxX, area.MaxY));
        Assert.Equal((4, 5), (area.Width, area.Height));
        Assert.True(area.Contains(2, 3));
        Assert.True(area.Contains(5, 7));
        Assert.False(area.Contains(1, 3));
        Assert.False(area.Contains(6, 7));
        Assert.False(area.Contains(2, 2));
        Assert.False(area.Contains(5, 8));
    }

    // 上限までは全部．超えたら，先の一覧を優先して切り，打ち切りの印を付ける
    [Theory]
    [InlineData(5, 5, false)]
    [InlineData(4, 4, true)]
    [InlineData(2, 2, true)]
    public void TakeUpTo_PrefersFirstList(int limit, int taken, bool truncated)
    {
        var first = new List<int> { 1, 2, 3 };
        var second = new List<int> { 4, 5 };

        var result = ImportSelectionRules.TakeUpTo(first, second, limit, out var cut);

        Assert.Equal(new[] { 1, 2, 3, 4, 5 }.Take(taken), result);
        Assert.Equal(truncated, cut);
    }

    // 口の名前が合う出力の製品だけを返す（重なりなし）
    [Fact]
    public void AllowedProducts_PicksOutputsOfThePort()
    {
        var outputs = new List<RawOutputPorts>
        {
            new("Sample_A", new List<char> { 'X' }),
            new("Sample_B", new List<char> { 'Y', 'Z' }),
            new("Sample_A", new List<char> { 'X', 'Z' }),
        };
        var ports = new List<char> { 'X', 'Y', 'Z', 'W' };

        Assert.Equal(new[] { "Sample_A" }, ImportSelectionRules.AllowedProducts('X', ports, outputs));
        Assert.Equal(new[] { "Sample_B" }, ImportSelectionRules.AllowedProducts('Y', ports, outputs));
        Assert.Equal(new[] { "Sample_B", "Sample_A" }, ImportSelectionRules.AllowedProducts('Z', ports, outputs));
        // どの出力も出ない口は，空（何も通れない）
        Assert.Empty(ImportSelectionRules.AllowedProducts('W', ports, outputs)!);
    }

    // 口を持たない出力（煙など）は，ほかの出力の絞り込みに影響しない
    [Fact]
    public void AllowedProducts_IgnoresOutputsWithoutPorts()
    {
        var outputs = new List<RawOutputPorts>
        {
            new("Sample_A", new List<char> { 'X' }),
            new("Sample_Smoke", new List<char>()),
        };

        Assert.Equal(new[] { "Sample_A" }, ImportSelectionRules.AllowedProducts('X', new List<char> { 'X' }, outputs));
    }

    // 対応が当てにできないときは null（絞らない）
    [Fact]
    public void AllowedProducts_UnknownMappingIsNull()
    {
        var ports = new List<char> { 'X' };

        // 出力が無い
        Assert.Null(ImportSelectionRules.AllowedProducts('X', ports, new List<RawOutputPorts>()));
        // どの出力にも口が無い
        Assert.Null(ImportSelectionRules.AllowedProducts('X', ports,
            new List<RawOutputPorts> { new("Sample_A", new List<char>()) }));
        // 出力の口の名前が，機械の口に 1 つも無い
        Assert.Null(ImportSelectionRules.AllowedProducts('X', ports, new List<RawOutputPorts>
        {
            new("Sample_A", new List<char> { 'X' }),
            new("Sample_B", new List<char> { 'Q' }),
        }));
    }
}
