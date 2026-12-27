using YuukaDev.FactoryPlanner.App.State;

namespace YuukaDev.FactoryPlanner.App.Tests;

public sealed class AmountTextTests
{
    // 台数: 数字だけを読む．全角の数字，前後の空白，先頭の 0 も読める．
    [Theory]
    [InlineData("2", 2)]
    [InlineData(" 12 ", 12)]
    [InlineData("１２", 12)]
    [InlineData("007", 7)]
    [InlineData("999999", 999999)]
    public void Count_Valid(string text, int expected)
    {
        Assert.True(AmountText.TryParseCount(text, out var count));
        Assert.Equal(expected, count);
    }

    // 台数: 0，符号，小数点，指数，大きすぎる数，数字でないもの，空は読まない（例外も出さない）．
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("+3")]
    [InlineData("2.0")]
    [InlineData("2e3")]
    [InlineData("1000000")]
    [InlineData("１２３４５６７８９０１２３４５６７８９０")]
    [InlineData("abc")]
    [InlineData("1 2")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Count_Invalid(string? text)
    {
        Assert.False(AmountText.TryParseCount(text, out _));
    }

    // 量: 数字と小数点だけを読み，小数第 4 位に丸める．
    [Theory]
    [InlineData("60", "60")]
    [InlineData("2.5", "2.5")]
    [InlineData("２．５", "2.5")]
    [InlineData(".5", "0.5")]
    [InlineData("5.", "5")]
    [InlineData("0", "0")]
    [InlineData("999999999", "999999999")]
    [InlineData("1.23456", "1.2346")]
    public void Amount_Valid(string text, string expected)
    {
        Assert.True(AmountText.TryParseAmount(text, out var amount));
        Assert.Equal(Number(expected), amount);
    }

    // 量: 符号，桁区切り，指数，大きすぎる数，数字でないもの，空は読まない（例外も出さない）．
    [Theory]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("1,5")]
    [InlineData("1,000")]
    [InlineData("1e3")]
    [InlineData("1000000000")]
    [InlineData("79228162514264337593543950336")]
    [InlineData("abc")]
    [InlineData("1.2.3")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Amount_Invalid(string? text)
    {
        Assert.False(AmountText.TryParseAmount(text, out _));
    }

    // ちょうど半分は，0 から遠い方へ丸める（画面の量の丸め方と同じ）．
    [Fact]
    public void Amount_HalfRoundsAwayFromZero()
    {
        Assert.True(AmountText.TryParseAmount("1.00005", out var amount));
        Assert.Equal(1.0001m, amount);
    }

    // 上限は丸める前の値で見る（上限をわずかに超える小数は読まない）．
    [Fact]
    public void Amount_JustAboveMax_IsRejected()
    {
        Assert.False(AmountText.TryParseAmount("999999999.00001", out _));
    }

    // 対になっていないサロゲートや末尾の NUL が混じっても，例外を出さずに読まない．
    [Fact]
    public void Parse_UnreadableCharacters_ReturnFalseWithoutThrowing()
    {
        string[] texts = ["\uD800", "1\uD800", "12\0"];

        Assert.All(texts, text =>
        {
            Assert.False(AmountText.TryParseCount(text, out _));
            Assert.False(AmountText.TryParseAmount(text, out _));
        });
    }

    // 余分な 0 は付けない．
    [Theory]
    [InlineData("60", "60")]
    [InlineData("2.50", "2.5")]
    [InlineData("0.1234", "0.1234")]
    [InlineData("1234567.5", "1234567.5")]
    [InlineData("0", "0")]
    public void FormatAmount_NoTrailingZeros(string amount, string expected)
    {
        Assert.Equal(expected, AmountText.FormatAmount(Number(amount)));
    }

    // PC の文化が違っても，小数点は「.」．
    [Fact]
    public void FormatAmount_IgnoresCurrentCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("2.5", AmountText.FormatAmount(2.5m));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    // 属性には decimal を書けないので，文字で渡して decimal にする（末尾の 0 も保たれる）．
    private static decimal Number(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);
}
