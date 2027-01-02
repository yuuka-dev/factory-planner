using System.Globalization;
using System.Text;
using YuukaDev.FactoryPlanner.Core.Datasets;

namespace YuukaDev.FactoryPlanner.App.State;

/// <summary>
/// 打ち込まれた数字を読む．どちらも，NFKC に直して（全角の数字と小数点を半角にする）前後の空白を除いてから読む．例外は出さない．
/// </summary>
internal static class AmountText
{
    /// <summary>台数の上限．</summary>
    public const int MaxCount = 999999;

    /// <summary>量の上限．</summary>
    public const decimal MaxAmount = 999999999m;

    /// <summary>人口の上限．</summary>
    public const long MaxPopulation = SettlementData.MaxPopulation;

    /// <summary>人口を読む．数字だけ（符号・小数点・指数は不可）で，0〜<see cref="MaxPopulation"/>．</summary>
    /// <returns>読めたら true．読めなければ false（<paramref name="population"/> は 0）．</returns>
    public static bool TryParsePopulation(string? text, out long population)
    {
        population = 0;
        var digits = Clean(text);

        // long.TryParse は末尾の NUL 文字を読み飛ばすので，先に「数字だけ」を確かめる．
        if (!digits.All(char.IsAsciiDigit)
            || !long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value > MaxPopulation)
        {
            return false;
        }

        population = value;
        return true;
    }

    /// <summary>台数を読む．数字だけ（符号・小数点・指数は不可）で，1〜<see cref="MaxCount"/>．</summary>
    /// <returns>読めたら true．読めなければ false（<paramref name="count"/> は 0）．</returns>
    public static bool TryParseCount(string? text, out int count)
    {
        count = 0;
        var digits = Clean(text);

        // int.TryParse は末尾の NUL 文字を読み飛ばすので，先に「数字だけ」を確かめる．
        if (!digits.All(char.IsAsciiDigit)
            || !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value is < 1 or > MaxCount)
        {
            return false;
        }

        count = value;
        return true;
    }

    /// <summary>
    /// 量を読む．数字と小数点だけ（符号・桁区切り・指数は不可）で，0〜<see cref="MaxAmount"/>．
    /// 小数第 4 位に丸める（ちょうど半分は 0 から遠い方へ）．
    /// </summary>
    /// <returns>読めたら true．読めなければ false（<paramref name="amount"/> は 0）．</returns>
    public static bool TryParseAmount(string? text, out decimal amount)
    {
        amount = 0m;
        var number = Clean(text);
        if (!number.All(character => char.IsAsciiDigit(character) || character == '.')
            || !decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value > MaxAmount)
        {
            return false;
        }

        amount = Math.Round(value, 4, MidpointRounding.AwayFromZero);
        return true;
    }

    /// <summary>量を，打ち直せる形の文字にする（余分な 0 を付けない．小数点は「.」）．</summary>
    public static string FormatAmount(decimal amount) => amount.ToString("0.####", CultureInfo.InvariantCulture);

    // NFKC に直して，前後の空白を除く．対になっていないサロゲートがあると正規化は例外になるので，そのときは空にする
    // （どのみち数字として読めない）．
    private static string Clean(string? text)
    {
        try
        {
            return text?.Normalize(NormalizationForm.FormKC).Trim() ?? "";
        }
        catch (ArgumentException)
        {
            return "";
        }
    }
}
