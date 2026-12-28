using System.Globalization;
using System.Numerics;

namespace YuukaDev.FactoryPlanner.Core.Numerics;

/// <summary>
/// 誤差のない分数．割り切れない量でも誤差が出ないように，量の計算に使う．
/// いつも約分して，分母を正にして持つ．<c>default</c> は 0．
/// </summary>
public readonly struct Rational : IEquatable<Rational>, IComparable<Rational>
{
    // decimal は「符号・仮数（96 ビットの整数）・10 の何乗で割るか（0〜28）」でできている
    private const int MaxDecimalScale = 28;
    private static readonly BigInteger MaxDecimalMantissa = (BigInteger)decimal.MaxValue;

    private readonly BigInteger _numerator;
    private readonly BigInteger _denominator;   // default(Rational) では 0 のままなので，Denominator で 1 と読む

    /// <summary>分数を作る（約分し，分母を正にする）．</summary>
    /// <exception cref="DivideByZeroException">分母が 0．</exception>
    public Rational(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero)
        {
            throw new DivideByZeroException();
        }

        var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        if (denominator.Sign < 0)
        {
            divisor = -divisor;   // 負の数で割ると，分母が正になる
        }

        _numerator = numerator / divisor;
        _denominator = denominator / divisor;
    }

    /// <summary>分子（符号はこちらが持つ）．</summary>
    public BigInteger Numerator => _numerator;

    /// <summary>分母（1 以上）．</summary>
    public BigInteger Denominator => _denominator.IsZero ? BigInteger.One : _denominator;

    /// <summary>0．</summary>
    public static Rational Zero => default;

    /// <summary>1．</summary>
    public static Rational One => new(1, 1);

    /// <summary>0 かどうか．</summary>
    public bool IsZero => _numerator.IsZero;

    /// <summary>整数かどうか．</summary>
    public bool IsInteger => Denominator.IsOne;

    /// <summary>符号（-1 / 0 / 1）．</summary>
    public int Sign => _numerator.Sign;

    public static implicit operator Rational(int value) => new(value, 1);

    public static implicit operator Rational(long value) => new(value, 1);

    /// <summary>小数を，誤差なく分数にする．</summary>
    public static Rational FromDecimal(decimal value)
    {
        var bits = decimal.GetBits(value);
        var mantissa = ((BigInteger)(uint)bits[2] << 64) | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
        return new Rational(value < 0 ? -mantissa : mantissa, BigInteger.Pow(10, value.Scale));
    }

    /// <summary>
    /// 小数で正確に書けるときだけ true．
    /// 書けないとき（割り切れない，または decimal に入らない）の <paramref name="value"/> は 0．
    /// </summary>
    public bool TryToExactDecimal(out decimal value)
    {
        value = 0m;

        // 小数で書き切れるのは，分母の素因数が 2 と 5 だけのとき．小数の桁数は，2 の個数と 5 の個数の多い方になる
        var rest = Denominator;
        var twos = 0;
        while (rest.IsEven)
        {
            rest /= 2;
            twos++;
        }

        var fives = 0;
        while ((rest % 5).IsZero)
        {
            rest /= 5;
            fives++;
        }

        var scale = Math.Max(twos, fives);
        if (!rest.IsOne || scale > MaxDecimalScale)
        {
            return false;
        }

        var mantissa = Numerator * BigInteger.Pow(10, scale) / Denominator;
        if (BigInteger.Abs(mantissa) > MaxDecimalMantissa)
        {
            return false;
        }

        value = MakeDecimal(mantissa, scale);
        return true;
    }

    /// <summary>小数第 <paramref name="decimals"/> 位までに四捨五入する（ちょうど半分は，0 から遠い方へ）．</summary>
    /// <exception cref="OverflowException">結果が decimal に入らない．</exception>
    public decimal ToDecimalRounded(int decimals)
    {
        var scaled = BigInteger.Abs(Numerator) * BigInteger.Pow(10, decimals);
        var quotient = BigInteger.DivRem(scaled, Denominator, out var remainder);
        if (remainder * 2 >= Denominator)
        {
            quotient++;
        }

        return MakeDecimal(Sign < 0 ? -quotient : quotient, decimals);
    }

    /// <summary>小数第 <paramref name="decimals"/> 位に切り上げる（その桁までで書ける，この数以上の最小の数）．</summary>
    public Rational CeilingToDecimals(int decimals)
    {
        var scale = BigInteger.Pow(10, decimals);
        return new Rational(new Rational(Numerator * scale, Denominator).Ceiling(), scale);
    }

    /// <summary>この数以上の，最小の整数．</summary>
    public BigInteger Ceiling()
    {
        // DivRem の商は 0 の方へ切り捨てられるので，正の端数が残ったときだけ 1 を足す
        var quotient = BigInteger.DivRem(Numerator, Denominator, out var remainder);
        return remainder.Sign > 0 ? quotient + 1 : quotient;
    }

    /// <summary>小さい方．</summary>
    public static Rational Min(Rational a, Rational b) => a <= b ? a : b;

    /// <summary>大きい方．</summary>
    public static Rational Max(Rational a, Rational b) => a >= b ? a : b;

    public static Rational operator +(Rational a, Rational b) =>
        new(a.Numerator * b.Denominator + b.Numerator * a.Denominator, a.Denominator * b.Denominator);

    public static Rational operator -(Rational a, Rational b) => a + -b;

    public static Rational operator -(Rational value) => new(-value.Numerator, value.Denominator);

    public static Rational operator *(Rational a, Rational b) =>
        new(a.Numerator * b.Numerator, a.Denominator * b.Denominator);

    // b が 0 なら分母が 0 になり，コンストラクタが DivideByZeroException を投げる
    public static Rational operator /(Rational a, Rational b) =>
        new(a.Numerator * b.Denominator, a.Denominator * b.Numerator);

    public static bool operator ==(Rational a, Rational b) => a.Equals(b);

    public static bool operator !=(Rational a, Rational b) => !a.Equals(b);

    public static bool operator <(Rational a, Rational b) => a.CompareTo(b) < 0;

    public static bool operator >(Rational a, Rational b) => a.CompareTo(b) > 0;

    public static bool operator <=(Rational a, Rational b) => a.CompareTo(b) <= 0;

    public static bool operator >=(Rational a, Rational b) => a.CompareTo(b) >= 0;

    /// <inheritdoc />
    public bool Equals(Rational other) => Numerator == other.Numerator && Denominator == other.Denominator;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Rational other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Numerator, Denominator);

    // 分母はどちらも正なので，たすき掛けで比べられる
    /// <inheritdoc />
    public int CompareTo(Rational other) => (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);

    /// <summary>「3/7」の形（整数なら「3」）．デバッグ用で，画面に出す量は <see cref="QuantityFormat"/> を使う．</summary>
    public override string ToString() => IsInteger
        ? Numerator.ToString(CultureInfo.InvariantCulture)
        : string.Create(CultureInfo.InvariantCulture, $"{Numerator}/{Denominator}");

    // mantissa ÷ 10^scale を decimal にする．入りきらないときは例外になる（黙って桁を落とさない）
    private static decimal MakeDecimal(BigInteger mantissa, int scale)
    {
        var bits = decimal.GetBits((decimal)BigInteger.Abs(mantissa));
        return new decimal(bits[0], bits[1], bits[2], mantissa.Sign < 0, checked((byte)scale));
    }
}
