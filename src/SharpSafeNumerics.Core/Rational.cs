// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SharpSafeNumerics;

/// <summary>
/// A fail-closed, zero-allocation normalized rational number (<see cref="Numerator"/> / <see cref="Denominator"/>)
/// over a fixed-width signed built-in integer backend (<see cref="int"/>, <see cref="long"/>, or <see cref="Int128"/>).
/// <para>
/// <c>default(Rational&lt;T&gt;)</c> has denominator <c>0</c> and is invalid (<see cref="IsValid"/> is <see langword="false"/>).
/// Every valid value maintains <c>Denominator &gt; 0</c>, <c>Numerator == 0 =&gt; Denominator == 1</c>, and <c>gcd(|Numerator|, Denominator) == 1</c>.
/// </para>
/// </summary>
[DebuggerDisplay("{ToString(),nq}")]
[JsonConverter(typeof(RationalJsonConverterFactory))]
public readonly struct Rational<T> :
    IEquatable<Rational<T>>,
    IComparable<Rational<T>>,
    ISpanFormattable,
    ISpanParsable<Rational<T>>,
    IUtf8SpanFormattable,
    IUtf8SpanParsable<Rational<T>>
    where T : struct, IBinaryInteger<T>, ISignedNumber<T>, IMinMaxValue<T>
{
    private readonly T _numerator;
    private readonly T _denominator;

    private Rational(T numerator, T denominator)
    {
        _numerator = numerator;
        _denominator = denominator;
    }

    internal T RawNumerator => _numerator;
    internal T RawDenominator => _denominator;

    /// <summary>Whether <typeparamref name="T"/> is a supported signed rational backend (<see cref="int"/>, <see cref="long"/>, or <see cref="Int128"/>).</summary>
    public static bool IsSupportedBackend =>
        typeof(T) == typeof(int) || typeof(T) == typeof(long) || typeof(T) == typeof(Int128);

    /// <summary>Exact width in bytes of a binary-serialized <see cref="Rational{T}"/> (numerator followed by denominator).</summary>
    public static int SerializationWidth =>
        typeof(T) == typeof(int) ? 8 : typeof(T) == typeof(long) ? 16 : typeof(T) == typeof(Int128) ? 32 : 0;

    /// <summary>The canonical zero rational (<c>0 / 1</c>).</summary>
    public static Rational<T> Zero => IsSupportedBackend ? new(T.Zero, T.One) : default;

    /// <summary>The canonical unit rational (<c>1 / 1</c>).</summary>
    public static Rational<T> One => IsSupportedBackend ? new(T.One, T.One) : default;

    /// <summary>Whether this value was validly constructed (denominator is positive and backend is supported).</summary>
    public bool IsValid => IsSupportedBackend && _denominator > T.Zero;

    /// <summary>The reduced signed numerator. Throws <see cref="InvalidOperationException"/> when uninitialized; use <see cref="TryGetComponents"/> in strict paths.</summary>
    public T Numerator => IsValid ? _numerator : throw new InvalidOperationException("Uninitialized rational number.");

    /// <summary>The reduced strictly positive denominator. Throws <see cref="InvalidOperationException"/> when uninitialized; use <see cref="TryGetComponents"/> in strict paths.</summary>
    public T Denominator => IsValid ? _denominator : throw new InvalidOperationException("Uninitialized rational number.");

    /// <summary>Reads the reduced numerator and denominator without throwing. Clears outputs to zero on invalid default.</summary>
    public bool TryGetComponents(out T numerator, out T denominator)
    {
        if (IsValid)
        {
            numerator = _numerator;
            denominator = _denominator;
            return true;
        }
        numerator = T.Zero;
        denominator = T.Zero;
        return false;
    }

    /// <summary>Constructs an exact rational equal to <paramref name="value"/> / 1. Always valid for supported backends.</summary>
    public static Rational<T> FromInteger(T value) =>
        IsSupportedBackend ? new(value, T.One) : default;

    /// <summary>Creates a normalized rational, rejecting zero denominator or unrepresentable reduced components without throwing.</summary>
    public static ArithmeticError TryCreate(T numerator, T denominator, out Rational<T> value)
    {
        value = default;
        if (!IsSupportedBackend) return ArithmeticError.OutOfRange;
        if (denominator == T.Zero) return ArithmeticError.DivideByZero;
        if (numerator == T.Zero)
        {
            value = new(T.Zero, T.One);
            return ArithmeticError.None;
        }

        Int128 n128 = ToInt128Value(numerator);
        Int128 d128 = ToInt128Value(denominator);
        bool neg = (n128 < 0) ^ (d128 < 0);
        UInt128 nMag = AbsMag(n128);
        UInt128 dMag = AbsMag(d128);
        UInt128 g = CoreUInt256.Gcd(nMag, dMag);
        nMag /= g;
        dMag /= g;

        return TryAdmitReduced(neg, nMag, dMag, out value);
    }

    /// <summary>Creates a normalized rational returning a typed <see cref="NumericResult{T}"/>.</summary>
    public static NumericResult<Rational<T>> Create(T numerator, T denominator)
    {
        var err = TryCreate(numerator, denominator, out var value);
        return err == ArithmeticError.None ? NumericResult<Rational<T>>.Ok(value) : NumericResult<Rational<T>>.Fail(err);
    }

    /// <summary>Adds two rationals with GCD pre-reduction and overflow-free widening intermediates.</summary>
    public static NumericResult<Rational<T>> Add(Rational<T> left, Rational<T> right) => AddSubtractCore(left, right, subtract: false);

    /// <summary>Subtracts two rationals with GCD pre-reduction and overflow-free widening intermediates.</summary>
    public static NumericResult<Rational<T>> Subtract(Rational<T> left, Rational<T> right) => AddSubtractCore(left, right, subtract: true);

    /// <summary>Multiplies two rationals with cross-GCD pre-reduction and widening intermediates.</summary>
    public static NumericResult<Rational<T>> Multiply(Rational<T> left, Rational<T> right)
    {
        if (!IsSupportedBackend) return NumericResult<Rational<T>>.Fail(ArithmeticError.OutOfRange);
        if (!left.IsValid || !right.IsValid) return default;

        Int128 aN128 = ToInt128Value(left._numerator);
        Int128 bN128 = ToInt128Value(right._numerator);
        if (aN128 == 0 || bN128 == 0) return NumericResult<Rational<T>>.Ok(Zero);

        bool resNeg = (aN128 < 0) ^ (bN128 < 0);
        UInt128 aN = AbsMag(aN128);
        UInt128 bN = AbsMag(bN128);
        UInt128 aD = (UInt128)ToInt128Value(left._denominator);
        UInt128 bD = (UInt128)ToInt128Value(right._denominator);

        UInt128 g1 = CoreUInt256.Gcd(aN, bD);
        UInt128 g2 = CoreUInt256.Gcd(bN, aD);
        CoreUInt256 numWide = CoreUInt256.MultiplyWide(aN / g1, bN / g2);
        CoreUInt256 denWide = CoreUInt256.MultiplyWide(aD / g2, bD / g1);
        return AdmitWide(resNeg, numWide, denWide);
    }

    /// <summary>Divides two rationals with cross-GCD pre-reduction, returning <see cref="ArithmeticError.DivideByZero"/> when <paramref name="right"/> is zero.</summary>
    public static NumericResult<Rational<T>> Divide(Rational<T> left, Rational<T> right)
    {
        if (!IsSupportedBackend) return NumericResult<Rational<T>>.Fail(ArithmeticError.OutOfRange);
        if (!left.IsValid || !right.IsValid) return default;

        Int128 bN128 = ToInt128Value(right._numerator);
        if (bN128 == 0) return NumericResult<Rational<T>>.Fail(ArithmeticError.DivideByZero);
        Int128 aN128 = ToInt128Value(left._numerator);
        if (aN128 == 0) return NumericResult<Rational<T>>.Ok(Zero);

        bool resNeg = (aN128 < 0) ^ (bN128 < 0);
        UInt128 aN = AbsMag(aN128);
        UInt128 bN = AbsMag(bN128);
        UInt128 aD = (UInt128)ToInt128Value(left._denominator);
        UInt128 bD = (UInt128)ToInt128Value(right._denominator);

        UInt128 g1 = CoreUInt256.Gcd(aN, bN);
        UInt128 g2 = CoreUInt256.Gcd(aD, bD);
        CoreUInt256 numWide = CoreUInt256.MultiplyWide(aN / g1, bD / g2);
        CoreUInt256 denWide = CoreUInt256.MultiplyWide(aD / g2, bN / g1);
        return AdmitWide(resNeg, numWide, denWide);
    }

    /// <summary>Negates a rational, rejecting <c>T.MinValue / 1</c> negation with <see cref="ArithmeticError.Overflow"/>.</summary>
    public static NumericResult<Rational<T>> Negate(Rational<T> value)
    {
        if (!IsSupportedBackend) return NumericResult<Rational<T>>.Fail(ArithmeticError.OutOfRange);
        if (!value.IsValid) return default;
        Int128 n = ToInt128Value(value._numerator);
        if (n == 0) return NumericResult<Rational<T>>.Ok(Zero);
        return AdmitWide(n > 0, AbsMag(n), (UInt128)ToInt128Value(value._denominator));
    }

    /// <summary>Returns the absolute value of a rational, rejecting <c>T.MinValue / 1</c> with <see cref="ArithmeticError.Overflow"/>.</summary>
    public static NumericResult<Rational<T>> Abs(Rational<T> value)
    {
        if (!IsSupportedBackend) return NumericResult<Rational<T>>.Fail(ArithmeticError.OutOfRange);
        if (!value.IsValid) return default;
        return value._numerator < T.Zero ? Negate(value) : NumericResult<Rational<T>>.Ok(value);
    }

    /// <summary>Returns the multiplicative inverse (<c>Denominator / Numerator</c>), rejecting zero with <see cref="ArithmeticError.DivideByZero"/>.</summary>
    public static NumericResult<Rational<T>> Reciprocal(Rational<T> value)
    {
        if (!IsSupportedBackend) return NumericResult<Rational<T>>.Fail(ArithmeticError.OutOfRange);
        if (!value.IsValid) return default;
        Int128 n = ToInt128Value(value._numerator);
        if (n == 0) return NumericResult<Rational<T>>.Fail(ArithmeticError.DivideByZero);
        return AdmitWide(n < 0, (UInt128)ToInt128Value(value._denominator), AbsMag(n));
    }

    /// <summary>Raises a rational to a signed integer power using binary exponentiation without heap allocation.</summary>
    public static NumericResult<Rational<T>> Pow(Rational<T> value, int exponent)
    {
        if (!IsSupportedBackend) return NumericResult<Rational<T>>.Fail(ArithmeticError.OutOfRange);
        if (!value.IsValid) return default;
        if (exponent == 0) return NumericResult<Rational<T>>.Ok(One);

        Rational<T> baseVal = value;
        uint expMag;
        if (exponent < 0)
        {
            var inv = Reciprocal(value);
            if (!inv.IsSuccess) return inv;
            baseVal = inv.Value;
            expMag = unchecked((uint)(-exponent));
        }
        else
        {
            expMag = (uint)exponent;
        }

        Rational<T> acc = One;
        while (expMag != 0)
        {
            if ((expMag & 1u) != 0)
            {
                var mul = Multiply(acc, baseVal);
                if (!mul.IsSuccess) return mul;
                acc = mul.Value;
            }
            expMag >>= 1;
            if (expMag != 0)
            {
                var sq = Multiply(baseVal, baseVal);
                if (!sq.IsSuccess) return sq;
                baseVal = sq.Value;
            }
        }
        return NumericResult<Rational<T>>.Ok(acc);
    }

    /// <summary>Returns the smaller of two rationals under <see cref="CompareTo"/> ordering.</summary>
    public static Rational<T> Min(Rational<T> left, Rational<T> right) => left.CompareTo(right) <= 0 ? left : right;

    /// <summary>Returns the larger of two rationals under <see cref="CompareTo"/> ordering.</summary>
    public static Rational<T> Max(Rational<T> left, Rational<T> right) => left.CompareTo(right) >= 0 ? left : right;

    /// <summary>Clamps a valid rational to <c>[minimum, maximum]</c>, rejecting uninitialized inputs or inverted bounds.</summary>
    public static NumericResult<Rational<T>> Clamp(Rational<T> value, Rational<T> minimum, Rational<T> maximum)
    {
        if (!value.IsValid || !minimum.IsValid || !maximum.IsValid)
            return default;
        if (minimum.CompareTo(maximum) > 0)
            return NumericResult<Rational<T>>.Fail(ArithmeticError.OutOfRange);
        if (value.CompareTo(minimum) < 0) return NumericResult<Rational<T>>.Ok(minimum);
        if (value.CompareTo(maximum) > 0) return NumericResult<Rational<T>>.Ok(maximum);
        return NumericResult<Rational<T>>.Ok(value);
    }

    /// <summary>Admits a built-in <see cref="decimal"/> as an exact reduced fraction without heap allocation.</summary>
    public static NumericResult<Rational<T>> FromDecimal(decimal value)
    {
        if (!IsSupportedBackend) return NumericResult<Rational<T>>.Fail(ArithmeticError.OutOfRange);
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(value, bits);
        bool neg = (bits[3] & unchecked((int)0x8000_0000)) != 0;
        int scale = (bits[3] >> 16) & 0x7F;
        UInt128 coeff = ((UInt128)(uint)bits[2] << 64) | ((UInt128)(uint)bits[1] << 32) | (uint)bits[0];
        if (coeff == 0) return NumericResult<Rational<T>>.Ok(Zero);

        UInt128 den = RationalMath.Pow10[scale];
        UInt128 g = CoreUInt256.Gcd(coeff, den);
        return AdmitWide(neg, coeff / g, den / g);
    }

    /// <summary>Admits a Q32.32 <see cref="Fixed64"/> value as an exact reduced dyadic fraction without heap allocation.</summary>
    public static NumericResult<Rational<T>> FromFixed64(Fixed64 value)
    {
        if (!IsSupportedBackend) return NumericResult<Rational<T>>.Fail(ArithmeticError.OutOfRange);
        long raw = value.RawValue;
        if (raw == 0) return NumericResult<Rational<T>>.Ok(Zero);
        bool neg = raw < 0;
        ulong mag = neg ? unchecked((ulong)(-raw)) : (ulong)raw;
        int tz = Math.Min(32, BitOperations.TrailingZeroCount(mag));
        UInt128 nMag = mag >> tz;
        UInt128 dMag = UInt128.One << (32 - tz);
        return AdmitWide(neg, nMag, dMag);
    }

    /// <summary>Converts this rational to <see cref="Int128"/> under the chosen <see cref="FixedRounding"/> policy.</summary>
    public NumericResult<Int128> ToInt128(FixedRounding rounding = FixedRounding.Exact)
    {
        if (!IsValid) return default;
        if ((byte)rounding > (byte)FixedRounding.AwayFromZero) return NumericResult<Int128>.Fail(ArithmeticError.OutOfRange);

        Int128 n128 = ToInt128Value(_numerator);
        if (n128 == 0) return NumericResult<Int128>.Ok(0);
        bool neg = n128 < 0;
        UInt128 nMag = AbsMag(n128);
        UInt128 dMag = (UInt128)ToInt128Value(_denominator);
        (UInt128 q, UInt128 r) = UInt128.DivRem(nMag, dMag);
        if (r != 0)
        {
            if (rounding == FixedRounding.Exact) return NumericResult<Int128>.Fail(ArithmeticError.Inexact);
            if (ShouldIncrement(q, r, dMag, neg, rounding)) q++;
        }

        if (neg)
        {
            UInt128 maxNeg = UInt128.One << 127;
            if (q > maxNeg) return NumericResult<Int128>.Fail(ArithmeticError.Underflow);
            return NumericResult<Int128>.Ok(unchecked((Int128)(UInt128.Zero - q)));
        }
        if (q > (UInt128)Int128.MaxValue) return NumericResult<Int128>.Fail(ArithmeticError.Overflow);
        return NumericResult<Int128>.Ok((Int128)q);
    }

    /// <summary>Converts this rational to <see cref="long"/> under the chosen <see cref="FixedRounding"/> policy.</summary>
    public NumericResult<long> ToInt64(FixedRounding rounding = FixedRounding.Exact)
    {
        var wide = ToInt128(rounding);
        if (!wide.IsSuccess) return wide.Error == ArithmeticError.Uninitialized ? default : NumericResult<long>.Fail(wide.Error);
        if (wide.Value > long.MaxValue) return NumericResult<long>.Fail(ArithmeticError.Overflow);
        if (wide.Value < long.MinValue) return NumericResult<long>.Fail(ArithmeticError.Underflow);
        return NumericResult<long>.Ok((long)wide.Value);
    }

    /// <summary>Converts this rational to a Q32.32 <see cref="Fixed64"/> under the chosen <see cref="FixedRounding"/> policy without allocation.</summary>
    public NumericResult<Fixed64> ToFixed64(FixedRounding rounding = FixedRounding.Exact)
    {
        if (!IsValid) return default;
        if ((byte)rounding > (byte)FixedRounding.AwayFromZero) return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);

        Int128 n128 = ToInt128Value(_numerator);
        if (n128 == 0) return NumericResult<Fixed64>.Ok(Fixed64.FromRaw(0));
        bool neg = n128 < 0;
        UInt128 nMag = AbsMag(n128);
        UInt128 dMag = (UInt128)ToInt128Value(_denominator);
        (UInt128 whole, UInt128 rem) = UInt128.DivRem(nMag, dMag);

        (CoreUInt256 fracQ, CoreUInt256 fracR) = CoreUInt256.DivRem(CoreUInt256.ShiftLeft(rem, 32), dMag);
        if (!fracR.IsZero && rounding == FixedRounding.Exact)
            return NumericResult<Fixed64>.Fail(ArithmeticError.Inexact);

        if (whole > (UInt128)int.MaxValue + 1)
            return NumericResult<Fixed64>.Fail(neg ? ArithmeticError.Underflow : ArithmeticError.Overflow);

        UInt128 rawMag = (whole << 32) + fracQ.Low128;
        if (!fracR.IsZero && ShouldIncrement(rawMag, fracR.Low128, dMag, neg, rounding))
            rawMag++;

        if (neg)
        {
            const ulong maxNeg = 1UL << 63;
            if (rawMag > maxNeg) return NumericResult<Fixed64>.Fail(ArithmeticError.Underflow);
            return NumericResult<Fixed64>.Ok(Fixed64.FromRaw(unchecked((long)(0UL - (ulong)rawMag))));
        }
        if (rawMag > (ulong)long.MaxValue) return NumericResult<Fixed64>.Fail(ArithmeticError.Overflow);
        return NumericResult<Fixed64>.Ok(Fixed64.FromRaw((long)(ulong)rawMag));
    }

    /// <summary>Converts this rational to a built-in <see cref="decimal"/> under the chosen <see cref="FixedRounding"/> policy with single rounding and zero allocation.</summary>
    public NumericResult<decimal> ToDecimal(FixedRounding rounding = FixedRounding.Exact)
    {
        if (!IsValid) return default;
        if ((byte)rounding > (byte)FixedRounding.AwayFromZero) return NumericResult<decimal>.Fail(ArithmeticError.OutOfRange);

        Int128 n128 = ToInt128Value(_numerator);
        if (n128 == 0) return NumericResult<decimal>.Ok(0m);
        bool neg = n128 < 0;
        UInt128 nMag = AbsMag(n128);
        UInt128 dMag = (UInt128)ToInt128Value(_denominator);
        UInt128 max96 = (UInt128.One << 96) - 1;

        // Check whether dMag = 2^p2 * 5^p5 admits an exact terminating decimal within scale 0..28.
        int p2 = RationalMath.TrailingZeroCount(dMag);
        UInt128 dRem = dMag >> p2;
        int p5 = 0;
        while (dRem % 5 == 0) { dRem /= 5; p5++; }

        if (dRem == 1)
        {
            int exactScale = Math.Max(p2, p5);
            if (exactScale <= 28)
            {
                UInt128 factor = (UInt128.One << (exactScale - p2)) * RationalMath.Pow5[exactScale - p5];
                CoreUInt256 exactScaled = CoreUInt256.MultiplyWide(nMag, factor);
                if (exactScaled.FitsUInt128 && exactScaled.Low128 <= max96)
                {
                    UInt128 c = exactScaled.Low128;
                    return NumericResult<decimal>.Ok(new decimal(
                        (int)(uint)c, (int)(uint)(c >> 32), (int)(uint)(c >> 64),
                        neg, (byte)exactScale));
                }
            }
        }

        if (rounding == FixedRounding.Exact) return NumericResult<decimal>.Fail(ArithmeticError.Inexact);

        (UInt128 whole, UInt128 rem) = UInt128.DivRem(nMag, dMag);
        if (whole > max96)
            return NumericResult<decimal>.Fail(neg ? ArithmeticError.Underflow : ArithmeticError.Overflow);

        int wholeDigits = whole == 0 ? 0 : RationalMath.CountDigits(whole);
        int scale = Math.Min(28, whole == 0 ? 28 : 29 - wholeDigits);
        while (scale >= 0)
        {
            UInt128 p10 = RationalMath.Pow10[scale];
            CoreUInt256 wholeScaled = CoreUInt256.MultiplyWide(whole, p10);
            (CoreUInt256 fracQ, CoreUInt256 fracR) = CoreUInt256.DivRem(CoreUInt256.MultiplyWide(rem, p10), dMag);
            CoreUInt256 coeff = wholeScaled + fracQ;
            if (!fracR.IsZero && ShouldIncrementWide(coeff, fracR.Low128, dMag, neg, rounding))
                coeff += CoreUInt256.One;

            if (coeff.FitsUInt128 && coeff.Low128 <= max96)
            {
                UInt128 c = coeff.Low128;
                return NumericResult<decimal>.Ok(new decimal(
                    (int)(uint)c, (int)(uint)(c >> 32), (int)(uint)(c >> 64),
                    neg, (byte)scale));
            }
            scale--;
        }

        return NumericResult<decimal>.Fail(neg ? ArithmeticError.Underflow : ArithmeticError.Overflow);
    }

    /// <summary>Converts a valid rational to a <see cref="double"/> (throws <see cref="InvalidOperationException"/> on invalid default).</summary>
    public double ToDouble()
    {
        if (!IsValid) throw new InvalidOperationException("Uninitialized rational number.");
        return (double)ToInt128Value(_numerator) / (double)ToInt128Value(_denominator);
    }

    /// <summary>Explicitly converts a valid rational to <see cref="double"/>.</summary>
    public static explicit operator double(Rational<T> value) => value.ToDouble();

    /// <summary>Explicitly converts a valid rational to <see cref="decimal"/> using <see cref="FixedRounding.ToEven"/>.</summary>
    public static explicit operator decimal(Rational<T> value)
    {
        var r = value.ToDecimal(FixedRounding.ToEven);
        return r.IsSuccess ? r.Value : throw new OverflowException($"Cannot convert rational to decimal ({r.Error}).");
    }

    /// <summary>Explicitly truncates a valid rational toward zero to <see cref="long"/>.</summary>
    public static explicit operator long(Rational<T> value)
    {
        var r = value.ToInt64(FixedRounding.ToZero);
        return r.IsSuccess ? r.Value : throw new OverflowException($"Cannot convert rational to Int64 ({r.Error}).");
    }

    /// <summary>Formats as <c>"p/q"</c> (or <c>"p"</c> when <c>Denominator == 1</c>), or <c>"&lt;invalid&gt;"</c> when uninitialized.</summary>
    public override string ToString()
    {
        if (!IsValid) return "<invalid>";
        Span<char> buf = stackalloc char[96];
        TryFormat(buf, out int written);
        return new string(buf[..written]);
    }

    /// <summary>Formats a valid rational into a character span as <c>"p/q"</c> (or <c>"p"</c> when denominator is 1) without allocation.</summary>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        if (!IsValid)
        {
            charsWritten = 0;
            return false;
        }
        Span<char> scratch = stackalloc char[96];
        int pos = 0;
        _numerator.TryFormat(scratch, out int nChars, default, CultureInfo.InvariantCulture);
        pos += nChars;
        if (_denominator != T.One)
        {
            scratch[pos++] = '/';
            _denominator.TryFormat(scratch[pos..], out int dChars, default, CultureInfo.InvariantCulture);
            pos += dChars;
        }
        if (!scratch[..pos].TryCopyTo(destination))
        {
            charsWritten = 0;
            return false;
        }
        charsWritten = pos;
        return true;
    }

    /// <summary>Formats a valid rational into a UTF-8 byte span without allocation.</summary>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten)
    {
        Span<char> chars = stackalloc char[96];
        if (!TryFormat(chars, out int count) || utf8Destination.Length < count)
        {
            bytesWritten = 0;
            return false;
        }
        for (int i = 0; i < count; i++) utf8Destination[i] = (byte)chars[i];
        bytesWritten = count;
        return true;
    }

    /// <summary>Parses <c>"p/q"</c>, <c>"p"</c>, or exact invariant decimal syntax (<c>"0.75"</c>) without heap allocation.</summary>
    public static bool TryParse(ReadOnlySpan<char> s, out Rational<T> result)
    {
        result = default;
        if (!IsSupportedBackend || s.IsEmpty) return false;
        int slash = s.IndexOf('/');
        if (slash >= 0)
        {
            var numSpan = s[..slash];
            var denSpan = s[(slash + 1)..];
            if (numSpan.IsEmpty || denSpan.IsEmpty) return false;
            if (!TryParseExactSigned(numSpan, out T n) || !TryParseExactSigned(denSpan, out T d)) return false;
            return TryCreate(n, d, out result) == ArithmeticError.None;
        }

        int dot = s.IndexOf('.');
        if (dot >= 0)
        {
            return TryParseExactDecimal(s, out result);
        }

        if (!TryParseExactSigned(s, out T whole)) return false;
        result = new(whole, T.One);
        return true;
    }

    /// <summary>Parses UTF-8 <c>"p/q"</c>, <c>"p"</c>, or exact decimal text without heap allocation.</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, out Rational<T> result)
    {
        result = default;
        if (utf8Text.IsEmpty || utf8Text.Length > 128) return false;
        Span<char> chars = stackalloc char[utf8Text.Length];
        for (int i = 0; i < utf8Text.Length; i++)
        {
            byte b = utf8Text[i];
            if (b >= 0x80) return false;
            chars[i] = (char)b;
        }
        return TryParse(chars, out result);
    }

    /// <summary>Decodes an exact fixed-width binary representation (numerator then denominator) and verifies canonical domain invariants.</summary>
    public static bool TryRead(ReadOnlySpan<byte> source, IntegerEndianness endianness, out Rational<T> value)
    {
        value = default;
        if (!IsSupportedBackend || source.Length != SerializationWidth ||
            (endianness != IntegerEndianness.LittleEndian && endianness != IntegerEndianness.BigEndian))
        {
            return false;
        }

        bool little = endianness == IntegerEndianness.LittleEndian;
        Int128 n128, d128;
        if (typeof(T) == typeof(int))
        {
            n128 = little ? BinaryPrimitives.ReadInt32LittleEndian(source) : BinaryPrimitives.ReadInt32BigEndian(source);
            d128 = little ? BinaryPrimitives.ReadInt32LittleEndian(source[4..]) : BinaryPrimitives.ReadInt32BigEndian(source[4..]);
        }
        else if (typeof(T) == typeof(long))
        {
            n128 = little ? BinaryPrimitives.ReadInt64LittleEndian(source) : BinaryPrimitives.ReadInt64BigEndian(source);
            d128 = little ? BinaryPrimitives.ReadInt64LittleEndian(source[8..]) : BinaryPrimitives.ReadInt64BigEndian(source[8..]);
        }
        else
        {
            n128 = little ? BinaryPrimitives.ReadInt128LittleEndian(source) : BinaryPrimitives.ReadInt128BigEndian(source);
            d128 = little ? BinaryPrimitives.ReadInt128LittleEndian(source[16..]) : BinaryPrimitives.ReadInt128BigEndian(source[16..]);
        }

        if (d128 <= 0) return false;
        if (n128 == 0)
        {
            if (d128 != 1) return false;
            value = Zero;
            return true;
        }
        if (CoreUInt256.Gcd(AbsMag(n128), (UInt128)d128) != 1) return false;
        value = new(FromInt128Value(n128), FromInt128Value(d128));
        return true;
    }

    /// <summary>Writes the canonical fixed-width binary representation (numerator then denominator) using the specified endianness.</summary>
    public bool TryWrite(Span<byte> destination, IntegerEndianness endianness, out int bytesWritten)
    {
        bytesWritten = 0;
        if (!IsValid || destination.Length < SerializationWidth ||
            (endianness != IntegerEndianness.LittleEndian && endianness != IntegerEndianness.BigEndian))
        {
            return false;
        }

        bool little = endianness == IntegerEndianness.LittleEndian;
        if (typeof(T) == typeof(int))
        {
            int n = (int)ToInt128Value(_numerator);
            int d = (int)ToInt128Value(_denominator);
            if (little) { BinaryPrimitives.WriteInt32LittleEndian(destination, n); BinaryPrimitives.WriteInt32LittleEndian(destination[4..], d); }
            else { BinaryPrimitives.WriteInt32BigEndian(destination, n); BinaryPrimitives.WriteInt32BigEndian(destination[4..], d); }
            bytesWritten = 8;
            return true;
        }
        if (typeof(T) == typeof(long))
        {
            long n = (long)ToInt128Value(_numerator);
            long d = (long)ToInt128Value(_denominator);
            if (little) { BinaryPrimitives.WriteInt64LittleEndian(destination, n); BinaryPrimitives.WriteInt64LittleEndian(destination[8..], d); }
            else { BinaryPrimitives.WriteInt64BigEndian(destination, n); BinaryPrimitives.WriteInt64BigEndian(destination[8..], d); }
            bytesWritten = 16;
            return true;
        }
        Int128 n128 = ToInt128Value(_numerator);
        Int128 d128 = ToInt128Value(_denominator);
        if (little) { BinaryPrimitives.WriteInt128LittleEndian(destination, n128); BinaryPrimitives.WriteInt128LittleEndian(destination[16..], d128); }
        else { BinaryPrimitives.WriteInt128BigEndian(destination, n128); BinaryPrimitives.WriteInt128BigEndian(destination[16..], d128); }
        bytesWritten = 32;
        return true;
    }

    bool ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (IsValid) return TryFormat(destination, out charsWritten);
        ReadOnlySpan<char> invalid = "<invalid>";
        if (!invalid.TryCopyTo(destination)) { charsWritten = 0; return false; }
        charsWritten = invalid.Length;
        return true;
    }

    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => ToString();

    bool IUtf8SpanFormattable.TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (IsValid) return TryFormat(utf8Destination, out bytesWritten);
        ReadOnlySpan<byte> invalid = "<invalid>"u8;
        if (!invalid.TryCopyTo(utf8Destination)) { bytesWritten = 0; return false; }
        bytesWritten = invalid.Length;
        return true;
    }

    static Rational<T> ISpanParsable<Rational<T>>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) =>
        TryParse(s, out var r) ? r : throw new FormatException("Input is not a valid normalized rational.");

    static bool ISpanParsable<Rational<T>>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Rational<T> result) =>
        TryParse(s, out result);

    static Rational<T> IParsable<Rational<T>>.Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return TryParse(s.AsSpan(), out var r) ? r : throw new FormatException("Input is not a valid normalized rational.");
    }

    static bool IParsable<Rational<T>>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Rational<T> result)
    {
        if (s is null) { result = default; return false; }
        return TryParse(s.AsSpan(), out result);
    }

    static Rational<T> IUtf8SpanParsable<Rational<T>>.Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider) =>
        TryParse(utf8Text, out var r) ? r : throw new FormatException("Input is not a valid normalized rational.");

    static bool IUtf8SpanParsable<Rational<T>>.TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out Rational<T> result) =>
        TryParse(utf8Text, out result);

    /// <summary>Compares validity and canonical reduced representation. Two invalid values are equal.</summary>
    public bool Equals(Rational<T> other) =>
        IsValid == other.IsValid && (!IsValid || (_numerator == other._numerator && _denominator == other._denominator));

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Rational<T> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => IsValid ? HashCode.Combine(_numerator, _denominator) : 0;

    /// <summary>Exact overflow-free ordering. Invalid values sort before valid values.</summary>
    public int CompareTo(Rational<T> other)
    {
        bool aValid = IsValid, bValid = other.IsValid;
        if (aValid != bValid) return aValid ? 1 : -1;
        if (!aValid) return 0;

        Int128 aN128 = ToInt128Value(_numerator);
        Int128 bN128 = ToInt128Value(other._numerator);
        bool aNeg = aN128 < 0;
        bool bNeg = bN128 < 0;
        if (aNeg != bNeg) return aNeg ? -1 : 1;
        if (aN128 == 0 && bN128 == 0) return 0;

        UInt128 aN = AbsMag(aN128);
        UInt128 bN = AbsMag(bN128);
        UInt128 aD = (UInt128)ToInt128Value(_denominator);
        UInt128 bD = (UInt128)ToInt128Value(other._denominator);
        int magCmp = CoreUInt256.MultiplyWide(aN, bD).CompareTo(CoreUInt256.MultiplyWide(bN, aD));
        return aNeg ? -magCmp : magCmp;
    }

    /// <summary>Tests exact equality.</summary>
    public static bool operator ==(Rational<T> left, Rational<T> right) => left.Equals(right);
    /// <summary>Tests exact inequality.</summary>
    public static bool operator !=(Rational<T> left, Rational<T> right) => !left.Equals(right);
    /// <summary>Tests strict less-than ordering.</summary>
    public static bool operator <(Rational<T> left, Rational<T> right) => left.CompareTo(right) < 0;
    /// <summary>Tests strict greater-than ordering.</summary>
    public static bool operator >(Rational<T> left, Rational<T> right) => left.CompareTo(right) > 0;
    /// <summary>Tests less-than-or-equal ordering.</summary>
    public static bool operator <=(Rational<T> left, Rational<T> right) => left.CompareTo(right) <= 0;
    /// <summary>Tests greater-than-or-equal ordering.</summary>
    public static bool operator >=(Rational<T> left, Rational<T> right) => left.CompareTo(right) >= 0;

    internal static Rational<T> CreateCanonicalUnchecked(T numerator, T denominator) => new(numerator, denominator);

    private static NumericResult<Rational<T>> AddSubtractCore(Rational<T> left, Rational<T> right, bool subtract)
    {
        if (!IsSupportedBackend) return NumericResult<Rational<T>>.Fail(ArithmeticError.OutOfRange);
        if (!left.IsValid || !right.IsValid) return default;

        Int128 aN128 = ToInt128Value(left._numerator);
        Int128 bN128 = ToInt128Value(right._numerator);
        if (bN128 == 0) return NumericResult<Rational<T>>.Ok(left);
        if (aN128 == 0) return subtract ? Negate(right) : NumericResult<Rational<T>>.Ok(right);

        bool aNeg = aN128 < 0;
        bool bNeg = subtract ? bN128 > 0 : bN128 < 0;
        UInt128 aN = AbsMag(aN128);
        UInt128 bN = AbsMag(bN128);
        UInt128 aD = (UInt128)ToInt128Value(left._denominator);
        UInt128 bD = (UInt128)ToInt128Value(right._denominator);

        UInt128 g1 = CoreUInt256.Gcd(aD, bD);
        UInt128 aD1 = aD / g1;
        UInt128 bD1 = bD / g1;

        CoreUInt256 t1 = CoreUInt256.MultiplyWide(aN, bD1);
        CoreUInt256 t2 = CoreUInt256.MultiplyWide(bN, aD1);

        bool resNeg;
        CoreUInt256 numWide;
        if (aNeg == bNeg)
        {
            resNeg = aNeg;
            numWide = t1 + t2;
        }
        else
        {
            int cmp = t1.CompareTo(t2);
            if (cmp == 0) return NumericResult<Rational<T>>.Ok(Zero);
            if (cmp > 0) { resNeg = aNeg; numWide = t1 - t2; }
            else { resNeg = bNeg; numWide = t2 - t1; }
        }

        if (g1 > 1)
        {
            (_, CoreUInt256 remMod) = CoreUInt256.DivRem(numWide, g1);
            UInt128 g2 = CoreUInt256.Gcd(remMod.Low128, g1);
            if (g2 > 1)
            {
                (numWide, _) = CoreUInt256.DivRem(numWide, g2);
                bD /= g2;
            }
        }

        CoreUInt256 denWide = CoreUInt256.MultiplyWide(aD1, bD);
        return AdmitWide(resNeg, numWide, denWide);
    }

    private static NumericResult<Rational<T>> AdmitWide(bool negative, CoreUInt256 numWide, CoreUInt256 denWide)
    {
        if (numWide.IsZero) return NumericResult<Rational<T>>.Ok(Zero);
        UInt128 numLimit = negative ? MaxNegativeMagnitude() : MaxPositiveMagnitude();
        if (!numWide.FitsUInt128 || numWide.Low128 > numLimit)
            return NumericResult<Rational<T>>.Fail(negative ? ArithmeticError.Underflow : ArithmeticError.Overflow);
        if (!denWide.FitsUInt128)
            return NumericResult<Rational<T>>.Fail(ArithmeticError.Overflow);

        var err = TryAdmitReduced(negative, numWide.Low128, denWide.Low128, out var value);
        return err == ArithmeticError.None ? NumericResult<Rational<T>>.Ok(value) : NumericResult<Rational<T>>.Fail(err);
    }

    private static ArithmeticError TryAdmitReduced(bool negative, UInt128 nMag, UInt128 dMag, out Rational<T> value)
    {
        value = default;
        UInt128 maxPos = MaxPositiveMagnitude();
        UInt128 maxNeg = MaxNegativeMagnitude();

        if (!negative)
        {
            if (nMag > maxPos) return ArithmeticError.Overflow;
        }
        else
        {
            if (nMag > maxNeg) return ArithmeticError.Underflow;
        }

        if (dMag == 0 || dMag > maxPos) return ArithmeticError.Overflow;

        Int128 signedNum = negative ? unchecked((Int128)(UInt128.Zero - nMag)) : (Int128)nMag;
        value = new(FromInt128Value(signedNum), FromInt128Value((Int128)dMag));
        return ArithmeticError.None;
    }

    private static bool TryParseExactSigned(ReadOnlySpan<char> text, out T value)
    {
        value = T.Zero;
        if (text.IsEmpty) return false;
        int pos = 0;
        bool neg = false;
        if (text[0] == '-') { neg = true; pos = 1; }
        else if (text[0] == '+') { pos = 1; }
        if (pos == text.Length) return false;

        UInt128 limit = neg ? MaxNegativeMagnitude() : MaxPositiveMagnitude();
        UInt128 acc = 0;
        for (; pos < text.Length; pos++)
        {
            char c = text[pos];
            if (c < '0' || c > '9') return false;
            uint d = (uint)(c - '0');
            if (acc > (limit - d) / 10) return false;
            acc = acc * 10 + d;
        }

        Int128 signed = neg ? unchecked((Int128)(UInt128.Zero - acc)) : (Int128)acc;
        value = FromInt128Value(signed);
        return true;
    }

    private static bool TryParseExactDecimal(ReadOnlySpan<char> text, out Rational<T> result)
    {
        result = default;
        int pos = 0;
        bool neg = false;
        if (text[0] == '-') { neg = true; pos = 1; }
        else if (text[0] == '+') { pos = 1; }
        if (pos == text.Length) return false;

        UInt128 coeff = 0;
        int fracDigits = 0;
        bool seenDot = false, seenDigit = false;
        for (; pos < text.Length; pos++)
        {
            char c = text[pos];
            if (c == '.' && !seenDot) { seenDot = true; continue; }
            if (c < '0' || c > '9') return false;
            seenDigit = true;
            uint d = (uint)(c - '0');
            if (seenDot)
            {
                fracDigits++;
                if (fracDigits > 38) return false;
            }
            if (coeff > (UInt128.MaxValue - d) / 10) return false;
            coeff = coeff * 10 + d;
        }
        if (!seenDigit) return false;
        if (coeff == 0) { result = Zero; return true; }

        UInt128 den = RationalMath.Pow10[fracDigits];
        UInt128 g = CoreUInt256.Gcd(coeff, den);
        return TryAdmitReduced(neg, coeff / g, den / g, out result) == ArithmeticError.None;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ShouldIncrement(UInt128 q, UInt128 r, UInt128 d, bool negative, FixedRounding rounding)
    {
        UInt128 diff = d - r;
        return rounding switch
        {
            FixedRounding.AwayFromZero => true,
            FixedRounding.Floor => negative,
            FixedRounding.Ceiling => !negative,
            FixedRounding.ToEven => r > diff || (r == diff && (q & 1) != 0),
            _ => false
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ShouldIncrementWide(CoreUInt256 q, UInt128 r, UInt128 d, bool negative, FixedRounding rounding)
    {
        UInt128 diff = d - r;
        return rounding switch
        {
            FixedRounding.AwayFromZero => true,
            FixedRounding.Floor => negative,
            FixedRounding.Ceiling => !negative,
            FixedRounding.ToEven => r > diff || (r == diff && q.IsOdd),
            _ => false
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UInt128 AbsMag(Int128 x) => x < 0 ? unchecked(UInt128.Zero - (UInt128)x) : (UInt128)x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Int128 ToInt128Value(T value)
    {
        if (typeof(T) == typeof(int)) return Unsafe.As<T, int>(ref value);
        if (typeof(T) == typeof(long)) return Unsafe.As<T, long>(ref value);
        return Unsafe.As<T, Int128>(ref value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T FromInt128Value(Int128 value)
    {
        if (typeof(T) == typeof(int)) { int v = (int)value; return Unsafe.As<int, T>(ref v); }
        if (typeof(T) == typeof(long)) { long v = (long)value; return Unsafe.As<long, T>(ref v); }
        return Unsafe.As<Int128, T>(ref value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UInt128 MaxPositiveMagnitude() =>
        typeof(T) == typeof(int) ? (UInt128)int.MaxValue :
        typeof(T) == typeof(long) ? (UInt128)long.MaxValue :
        (UInt128)Int128.MaxValue;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UInt128 MaxNegativeMagnitude() =>
        typeof(T) == typeof(int) ? (UInt128)1 << 31 :
        typeof(T) == typeof(long) ? (UInt128)1 << 63 :
        UInt128.One << 127;
}

internal static class RationalMath
{
    public static readonly UInt128[] Pow10 = BuildPow10();
    public static readonly UInt128[] Pow5 = BuildPow5();

    private static UInt128[] BuildPow10()
    {
        var t = new UInt128[39];
        t[0] = 1;
        for (int i = 1; i < t.Length; i++) t[i] = t[i - 1] * 10;
        return t;
    }

    private static UInt128[] BuildPow5()
    {
        var t = new UInt128[29];
        t[0] = 1;
        for (int i = 1; i < t.Length; i++) t[i] = t[i - 1] * 5;
        return t;
    }

    public static int TrailingZeroCount(UInt128 value)
    {
        ulong lo = (ulong)value;
        if (lo != 0) return BitOperations.TrailingZeroCount(lo);
        ulong hi = (ulong)(value >> 64);
        return hi == 0 ? 128 : 64 + BitOperations.TrailingZeroCount(hi);
    }

    public static int CountDigits(UInt128 value)
    {
        int lo = 1, hi = 38;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (value >= Pow10[mid]) lo = mid + 1;
            else hi = mid - 1;
        }
        return lo;
    }
}

/// <summary>
/// Concrete 16-byte normalized rational over <see cref="long"/> numerator and denominator.
/// Zero-allocation, fail-closed (<c>default</c> is invalid), and interconvertible with <see cref="Rational{T}"/>.
/// </summary>
[DebuggerDisplay("{ToString(),nq}")]
[JsonConverter(typeof(Rational64JsonConverter))]
public readonly struct Rational64 :
    IEquatable<Rational64>,
    IComparable<Rational64>,
    ISpanFormattable,
    ISpanParsable<Rational64>,
    IUtf8SpanFormattable,
    IUtf8SpanParsable<Rational64>
{
    private readonly Rational<long> _inner;
    internal Rational64(Rational<long> inner) => _inner = inner;

    /// <summary>Exact binary wire width in bytes (16 bytes: 8-byte numerator + 8-byte denominator).</summary>
    public const int SerializationWidth = 16;

    /// <summary>The canonical zero rational (<c>0 / 1</c>).</summary>
    public static Rational64 Zero => new(Rational<long>.Zero);

    /// <summary>The canonical unit rational (<c>1 / 1</c>).</summary>
    public static Rational64 One => new(Rational<long>.One);

    /// <summary>Whether this value is validly initialized.</summary>
    public bool IsValid => _inner.IsValid;

    /// <summary>The reduced signed 64-bit numerator. Throws on invalid default; use <see cref="TryGetComponents"/> in strict paths.</summary>
    public long Numerator => _inner.Numerator;

    /// <summary>The reduced positive 64-bit denominator. Throws on invalid default; use <see cref="TryGetComponents"/> in strict paths.</summary>
    public long Denominator => _inner.Denominator;

    /// <summary>Reads the reduced numerator and denominator without throwing.</summary>
    public bool TryGetComponents(out long numerator, out long denominator) => _inner.TryGetComponents(out numerator, out denominator);

    /// <summary>Constructs an exact rational equal to <paramref name="value"/> / 1.</summary>
    public static Rational64 FromInt64(long value) => new(Rational<long>.FromInteger(value));

    /// <summary>Creates a normalized 64-bit rational without throwing.</summary>
    public static ArithmeticError TryCreate(long numerator, long denominator, out Rational64 value)
    {
        var err = Rational<long>.TryCreate(numerator, denominator, out var inner);
        value = new(inner);
        return err;
    }

    /// <summary>Creates a normalized 64-bit rational returning a typed result.</summary>
    public static NumericResult<Rational64> Create(long numerator, long denominator) => Wrap(Rational<long>.Create(numerator, denominator));

    /// <summary>Admits a built-in <see cref="decimal"/> as an exact reduced 64-bit rational.</summary>
    public static NumericResult<Rational64> FromDecimal(decimal value) => Wrap(Rational<long>.FromDecimal(value));

    /// <summary>Admits a <see cref="Fixed64"/> as an exact reduced 64-bit dyadic rational.</summary>
    public static NumericResult<Rational64> FromFixed64(Fixed64 value) => Wrap(Rational<long>.FromFixed64(value));

    /// <summary>Adds two 64-bit rationals with GCD pre-reduction and widening Int128 intermediates.</summary>
    public static NumericResult<Rational64> Add(Rational64 left, Rational64 right) => Wrap(Rational<long>.Add(left._inner, right._inner));

    /// <summary>Subtracts two 64-bit rationals.</summary>
    public static NumericResult<Rational64> Subtract(Rational64 left, Rational64 right) => Wrap(Rational<long>.Subtract(left._inner, right._inner));

    /// <summary>Multiplies two 64-bit rationals.</summary>
    public static NumericResult<Rational64> Multiply(Rational64 left, Rational64 right) => Wrap(Rational<long>.Multiply(left._inner, right._inner));

    /// <summary>Divides two 64-bit rationals.</summary>
    public static NumericResult<Rational64> Divide(Rational64 left, Rational64 right) => Wrap(Rational<long>.Divide(left._inner, right._inner));

    /// <summary>Negates a 64-bit rational.</summary>
    public static NumericResult<Rational64> Negate(Rational64 value) => Wrap(Rational<long>.Negate(value._inner));

    /// <summary>Returns the absolute value of a 64-bit rational.</summary>
    public static NumericResult<Rational64> Abs(Rational64 value) => Wrap(Rational<long>.Abs(value._inner));

    /// <summary>Returns the reciprocal of a 64-bit rational.</summary>
    public static NumericResult<Rational64> Reciprocal(Rational64 value) => Wrap(Rational<long>.Reciprocal(value._inner));

    /// <summary>Raises a 64-bit rational to a signed integer power.</summary>
    public static NumericResult<Rational64> Pow(Rational64 value, int exponent) => Wrap(Rational<long>.Pow(value._inner, exponent));

    /// <summary>Returns the smaller of two values.</summary>
    public static Rational64 Min(Rational64 left, Rational64 right) => left.CompareTo(right) <= 0 ? left : right;

    /// <summary>Returns the larger of two values.</summary>
    public static Rational64 Max(Rational64 left, Rational64 right) => left.CompareTo(right) >= 0 ? left : right;

    /// <summary>Clamps a valid value to <c>[minimum, maximum]</c>.</summary>
    public static NumericResult<Rational64> Clamp(Rational64 value, Rational64 minimum, Rational64 maximum) =>
        Wrap(Rational<long>.Clamp(value._inner, minimum._inner, maximum._inner));

    /// <summary>Converts to <see cref="long"/> under the chosen rounding policy.</summary>
    public NumericResult<long> ToInt64(FixedRounding rounding = FixedRounding.Exact) => _inner.ToInt64(rounding);

    /// <summary>Converts to <see cref="Fixed64"/> under the chosen rounding policy.</summary>
    public NumericResult<Fixed64> ToFixed64(FixedRounding rounding = FixedRounding.Exact) => _inner.ToFixed64(rounding);

    /// <summary>Converts to <see cref="decimal"/> under the chosen rounding policy.</summary>
    public NumericResult<decimal> ToDecimal(FixedRounding rounding = FixedRounding.Exact) => _inner.ToDecimal(rounding);

    /// <summary>Converts to <see cref="double"/>.</summary>
    public double ToDouble() => _inner.ToDouble();

    /// <summary>Implicitly views this concrete value as <see cref="Rational{T}"/> over <see cref="long"/>.</summary>
    public static implicit operator Rational<long>(Rational64 value) => value._inner;

    /// <summary>Implicitly wraps a <see cref="Rational{T}"/> over <see cref="long"/>.</summary>
    public static implicit operator Rational64(Rational<long> value) => new(value);

    /// <summary>Explicitly converts to <see cref="double"/>.</summary>
    public static explicit operator double(Rational64 value) => (double)value._inner;

    /// <summary>Explicitly converts to <see cref="decimal"/> using <see cref="FixedRounding.ToEven"/>.</summary>
    public static explicit operator decimal(Rational64 value) => (decimal)value._inner;

    /// <summary>Explicitly truncates toward zero to <see cref="long"/>.</summary>
    public static explicit operator long(Rational64 value) => (long)value._inner;

    /// <summary>Formats as <c>"p/q"</c> (or <c>"p"</c>) or <c>"&lt;invalid&gt;"</c>.</summary>
    public override string ToString() => _inner.ToString();

    /// <summary>Formats into a character span without allocation.</summary>
    public bool TryFormat(Span<char> destination, out int charsWritten) => _inner.TryFormat(destination, out charsWritten);

    /// <summary>Formats into a UTF-8 byte span without allocation.</summary>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten) => _inner.TryFormat(utf8Destination, out bytesWritten);

    /// <summary>Parses <c>"p/q"</c>, <c>"p"</c>, or exact decimal text without allocation.</summary>
    public static bool TryParse(ReadOnlySpan<char> s, out Rational64 result)
    {
        bool ok = Rational<long>.TryParse(s, out var inner);
        result = new(inner);
        return ok;
    }

    /// <summary>Parses UTF-8 <c>"p/q"</c>, <c>"p"</c>, or exact decimal text without allocation.</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, out Rational64 result)
    {
        bool ok = Rational<long>.TryParse(utf8Text, out var inner);
        result = new(inner);
        return ok;
    }

    /// <summary>Decodes an exact 16-byte binary representation.</summary>
    public static bool TryRead(ReadOnlySpan<byte> source, IntegerEndianness endianness, out Rational64 value)
    {
        bool ok = Rational<long>.TryRead(source, endianness, out var inner);
        value = new(inner);
        return ok;
    }

    /// <summary>Writes the 16-byte canonical binary representation.</summary>
    public bool TryWrite(Span<byte> destination, IntegerEndianness endianness, out int bytesWritten) =>
        _inner.TryWrite(destination, endianness, out bytesWritten);

    bool ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        ((ISpanFormattable)_inner).TryFormat(destination, out charsWritten, format, provider);

    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => ToString();

    bool IUtf8SpanFormattable.TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        ((IUtf8SpanFormattable)_inner).TryFormat(utf8Destination, out bytesWritten, format, provider);

    static Rational64 ISpanParsable<Rational64>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) =>
        TryParse(s, out var r) ? r : throw new FormatException("Input is not a valid Rational64.");

    static bool ISpanParsable<Rational64>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Rational64 result) =>
        TryParse(s, out result);

    static Rational64 IParsable<Rational64>.Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return TryParse(s.AsSpan(), out var r) ? r : throw new FormatException("Input is not a valid Rational64.");
    }

    static bool IParsable<Rational64>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Rational64 result)
    {
        if (s is null) { result = default; return false; }
        return TryParse(s.AsSpan(), out result);
    }

    static Rational64 IUtf8SpanParsable<Rational64>.Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider) =>
        TryParse(utf8Text, out var r) ? r : throw new FormatException("Input is not a valid Rational64.");

    static bool IUtf8SpanParsable<Rational64>.TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out Rational64 result) =>
        TryParse(utf8Text, out result);

    /// <summary>Compares canonical equality.</summary>
    public bool Equals(Rational64 other) => _inner.Equals(other._inner);
    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Rational64 other && Equals(other);
    /// <inheritdoc />
    public override int GetHashCode() => _inner.GetHashCode();
    /// <summary>Exact overflow-free ordering.</summary>
    public int CompareTo(Rational64 other) => _inner.CompareTo(other._inner);

    /// <summary>Tests equality.</summary>
    public static bool operator ==(Rational64 left, Rational64 right) => left.Equals(right);
    /// <summary>Tests inequality.</summary>
    public static bool operator !=(Rational64 left, Rational64 right) => !left.Equals(right);
    /// <summary>Tests less-than.</summary>
    public static bool operator <(Rational64 left, Rational64 right) => left.CompareTo(right) < 0;
    /// <summary>Tests greater-than.</summary>
    public static bool operator >(Rational64 left, Rational64 right) => left.CompareTo(right) > 0;
    /// <summary>Tests less-than-or-equal.</summary>
    public static bool operator <=(Rational64 left, Rational64 right) => left.CompareTo(right) <= 0;
    /// <summary>Tests greater-than-or-equal.</summary>
    public static bool operator >=(Rational64 left, Rational64 right) => left.CompareTo(right) >= 0;

    private static NumericResult<Rational64> Wrap(NumericResult<Rational<long>> r) =>
        r.IsSuccess ? NumericResult<Rational64>.Ok(new(r.Value)) :
        r.Error == ArithmeticError.Uninitialized ? default : NumericResult<Rational64>.Fail(r.Error);
}

/// <summary>
/// Concrete 32-byte normalized rational over <see cref="Int128"/> numerator and denominator.
/// Zero-allocation (stack-only 256-bit widening intermediates), fail-closed (<c>default</c> is invalid),
/// and interconvertible with <see cref="Rational{T}"/>.
/// </summary>
[DebuggerDisplay("{ToString(),nq}")]
[JsonConverter(typeof(Rational128JsonConverter))]
public readonly struct Rational128 :
    IEquatable<Rational128>,
    IComparable<Rational128>,
    ISpanFormattable,
    ISpanParsable<Rational128>,
    IUtf8SpanFormattable,
    IUtf8SpanParsable<Rational128>
{
    private readonly Rational<Int128> _inner;
    internal Rational128(Rational<Int128> inner) => _inner = inner;

    /// <summary>Exact binary wire width in bytes (32 bytes: 16-byte numerator + 16-byte denominator).</summary>
    public const int SerializationWidth = 32;

    /// <summary>The canonical zero rational (<c>0 / 1</c>).</summary>
    public static Rational128 Zero => new(Rational<Int128>.Zero);

    /// <summary>The canonical unit rational (<c>1 / 1</c>).</summary>
    public static Rational128 One => new(Rational<Int128>.One);

    /// <summary>Whether this value is validly initialized.</summary>
    public bool IsValid => _inner.IsValid;

    /// <summary>The reduced signed 128-bit numerator. Throws on invalid default; use <see cref="TryGetComponents"/> in strict paths.</summary>
    public Int128 Numerator => _inner.Numerator;

    /// <summary>The reduced positive 128-bit denominator. Throws on invalid default; use <see cref="TryGetComponents"/> in strict paths.</summary>
    public Int128 Denominator => _inner.Denominator;

    /// <summary>Reads the reduced numerator and denominator without throwing.</summary>
    public bool TryGetComponents(out Int128 numerator, out Int128 denominator) => _inner.TryGetComponents(out numerator, out denominator);

    /// <summary>Constructs an exact rational equal to <paramref name="value"/> / 1.</summary>
    public static Rational128 FromInt128(Int128 value) => new(Rational<Int128>.FromInteger(value));

    /// <summary>Creates a normalized 128-bit rational without throwing.</summary>
    public static ArithmeticError TryCreate(Int128 numerator, Int128 denominator, out Rational128 value)
    {
        var err = Rational<Int128>.TryCreate(numerator, denominator, out var inner);
        value = new(inner);
        return err;
    }

    /// <summary>Creates a normalized 128-bit rational returning a typed result.</summary>
    public static NumericResult<Rational128> Create(Int128 numerator, Int128 denominator) => Wrap(Rational<Int128>.Create(numerator, denominator));

    /// <summary>Admits a built-in <see cref="decimal"/> as an exact reduced 128-bit rational.</summary>
    public static NumericResult<Rational128> FromDecimal(decimal value) => Wrap(Rational<Int128>.FromDecimal(value));

    /// <summary>Admits a <see cref="Fixed64"/> as an exact reduced 128-bit dyadic rational.</summary>
    public static NumericResult<Rational128> FromFixed64(Fixed64 value) => Wrap(Rational<Int128>.FromFixed64(value));

    /// <summary>Adds two 128-bit rationals using zero-allocation 256-bit intermediates.</summary>
    public static NumericResult<Rational128> Add(Rational128 left, Rational128 right) => Wrap(Rational<Int128>.Add(left._inner, right._inner));

    /// <summary>Subtracts two 128-bit rationals.</summary>
    public static NumericResult<Rational128> Subtract(Rational128 left, Rational128 right) => Wrap(Rational<Int128>.Subtract(left._inner, right._inner));

    /// <summary>Multiplies two 128-bit rationals.</summary>
    public static NumericResult<Rational128> Multiply(Rational128 left, Rational128 right) => Wrap(Rational<Int128>.Multiply(left._inner, right._inner));

    /// <summary>Divides two 128-bit rationals.</summary>
    public static NumericResult<Rational128> Divide(Rational128 left, Rational128 right) => Wrap(Rational<Int128>.Divide(left._inner, right._inner));

    /// <summary>Negates a 128-bit rational.</summary>
    public static NumericResult<Rational128> Negate(Rational128 value) => Wrap(Rational<Int128>.Negate(value._inner));

    /// <summary>Returns the absolute value of a 128-bit rational.</summary>
    public static NumericResult<Rational128> Abs(Rational128 value) => Wrap(Rational<Int128>.Abs(value._inner));

    /// <summary>Returns the reciprocal of a 128-bit rational.</summary>
    public static NumericResult<Rational128> Reciprocal(Rational128 value) => Wrap(Rational<Int128>.Reciprocal(value._inner));

    /// <summary>Raises a 128-bit rational to a signed integer power.</summary>
    public static NumericResult<Rational128> Pow(Rational128 value, int exponent) => Wrap(Rational<Int128>.Pow(value._inner, exponent));

    /// <summary>Returns the smaller of two values.</summary>
    public static Rational128 Min(Rational128 left, Rational128 right) => left.CompareTo(right) <= 0 ? left : right;

    /// <summary>Returns the larger of two values.</summary>
    public static Rational128 Max(Rational128 left, Rational128 right) => left.CompareTo(right) >= 0 ? left : right;

    /// <summary>Clamps a valid value to <c>[minimum, maximum]</c>.</summary>
    public static NumericResult<Rational128> Clamp(Rational128 value, Rational128 minimum, Rational128 maximum) =>
        Wrap(Rational<Int128>.Clamp(value._inner, minimum._inner, maximum._inner));

    /// <summary>Converts to <see cref="Int128"/> under the chosen rounding policy.</summary>
    public NumericResult<Int128> ToInt128(FixedRounding rounding = FixedRounding.Exact) => _inner.ToInt128(rounding);

    /// <summary>Converts to <see cref="long"/> under the chosen rounding policy.</summary>
    public NumericResult<long> ToInt64(FixedRounding rounding = FixedRounding.Exact) => _inner.ToInt64(rounding);

    /// <summary>Converts to <see cref="Fixed64"/> under the chosen rounding policy.</summary>
    public NumericResult<Fixed64> ToFixed64(FixedRounding rounding = FixedRounding.Exact) => _inner.ToFixed64(rounding);

    /// <summary>Converts to <see cref="decimal"/> under the chosen rounding policy.</summary>
    public NumericResult<decimal> ToDecimal(FixedRounding rounding = FixedRounding.Exact) => _inner.ToDecimal(rounding);

    /// <summary>Converts to <see cref="double"/>.</summary>
    public double ToDouble() => _inner.ToDouble();

    /// <summary>Implicitly views this concrete value as <see cref="Rational{T}"/> over <see cref="Int128"/>.</summary>
    public static implicit operator Rational<Int128>(Rational128 value) => value._inner;

    /// <summary>Implicitly wraps a <see cref="Rational{T}"/> over <see cref="Int128"/>.</summary>
    public static implicit operator Rational128(Rational<Int128> value) => new(value);

    /// <summary>Implicitly widens a <see cref="Rational64"/> to <see cref="Rational128"/> without loss.</summary>
    public static implicit operator Rational128(Rational64 value) =>
        value.TryGetComponents(out long n, out long d) ? new(Rational<Int128>.CreateCanonicalUnchecked(n, d)) : default;

    /// <summary>Explicitly converts to <see cref="double"/>.</summary>
    public static explicit operator double(Rational128 value) => (double)value._inner;

    /// <summary>Explicitly converts to <see cref="decimal"/> using <see cref="FixedRounding.ToEven"/>.</summary>
    public static explicit operator decimal(Rational128 value) => (decimal)value._inner;

    /// <summary>Explicitly truncates toward zero to <see cref="long"/>.</summary>
    public static explicit operator long(Rational128 value) => (long)value._inner;

    /// <summary>Formats as <c>"p/q"</c> (or <c>"p"</c>) or <c>"&lt;invalid&gt;"</c>.</summary>
    public override string ToString() => _inner.ToString();

    /// <summary>Formats into a character span without allocation.</summary>
    public bool TryFormat(Span<char> destination, out int charsWritten) => _inner.TryFormat(destination, out charsWritten);

    /// <summary>Formats into a UTF-8 byte span without allocation.</summary>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten) => _inner.TryFormat(utf8Destination, out bytesWritten);

    /// <summary>Parses <c>"p/q"</c>, <c>"p"</c>, or exact decimal text without allocation.</summary>
    public static bool TryParse(ReadOnlySpan<char> s, out Rational128 result)
    {
        bool ok = Rational<Int128>.TryParse(s, out var inner);
        result = new(inner);
        return ok;
    }

    /// <summary>Parses UTF-8 <c>"p/q"</c>, <c>"p"</c>, or exact decimal text without allocation.</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, out Rational128 result)
    {
        bool ok = Rational<Int128>.TryParse(utf8Text, out var inner);
        result = new(inner);
        return ok;
    }

    /// <summary>Decodes an exact 32-byte binary representation.</summary>
    public static bool TryRead(ReadOnlySpan<byte> source, IntegerEndianness endianness, out Rational128 value)
    {
        bool ok = Rational<Int128>.TryRead(source, endianness, out var inner);
        value = new(inner);
        return ok;
    }

    /// <summary>Writes the 32-byte canonical binary representation.</summary>
    public bool TryWrite(Span<byte> destination, IntegerEndianness endianness, out int bytesWritten) =>
        _inner.TryWrite(destination, endianness, out bytesWritten);

    bool ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        ((ISpanFormattable)_inner).TryFormat(destination, out charsWritten, format, provider);

    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => ToString();

    bool IUtf8SpanFormattable.TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        ((IUtf8SpanFormattable)_inner).TryFormat(utf8Destination, out bytesWritten, format, provider);

    static Rational128 ISpanParsable<Rational128>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) =>
        TryParse(s, out var r) ? r : throw new FormatException("Input is not a valid Rational128.");

    static bool ISpanParsable<Rational128>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Rational128 result) =>
        TryParse(s, out result);

    static Rational128 IParsable<Rational128>.Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return TryParse(s.AsSpan(), out var r) ? r : throw new FormatException("Input is not a valid Rational128.");
    }

    static bool IParsable<Rational128>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Rational128 result)
    {
        if (s is null) { result = default; return false; }
        return TryParse(s.AsSpan(), out result);
    }

    static Rational128 IUtf8SpanParsable<Rational128>.Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider) =>
        TryParse(utf8Text, out var r) ? r : throw new FormatException("Input is not a valid Rational128.");

    static bool IUtf8SpanParsable<Rational128>.TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out Rational128 result) =>
        TryParse(utf8Text, out result);

    /// <summary>Compares canonical equality.</summary>
    public bool Equals(Rational128 other) => _inner.Equals(other._inner);
    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Rational128 other && Equals(other);
    /// <inheritdoc />
    public override int GetHashCode() => _inner.GetHashCode();
    /// <summary>Exact overflow-free ordering.</summary>
    public int CompareTo(Rational128 other) => _inner.CompareTo(other._inner);

    /// <summary>Tests equality.</summary>
    public static bool operator ==(Rational128 left, Rational128 right) => left.Equals(right);
    /// <summary>Tests inequality.</summary>
    public static bool operator !=(Rational128 left, Rational128 right) => !left.Equals(right);
    /// <summary>Tests less-than.</summary>
    public static bool operator <(Rational128 left, Rational128 right) => left.CompareTo(right) < 0;
    /// <summary>Tests greater-than.</summary>
    public static bool operator >(Rational128 left, Rational128 right) => left.CompareTo(right) > 0;
    /// <summary>Tests less-than-or-equal.</summary>
    public static bool operator <=(Rational128 left, Rational128 right) => left.CompareTo(right) <= 0;
    /// <summary>Tests greater-than-or-equal.</summary>
    public static bool operator >=(Rational128 left, Rational128 right) => left.CompareTo(right) >= 0;

    private static NumericResult<Rational128> Wrap(NumericResult<Rational<Int128>> r) =>
        r.IsSuccess ? NumericResult<Rational128>.Ok(new(r.Value)) :
        r.Error == ArithmeticError.Uninitialized ? default : NumericResult<Rational128>.Fail(r.Error);
}

/// <summary>AOT-safe <see cref="System.Text.Json"/> converter for <see cref="Rational{T}"/>.</summary>
public sealed class RationalJsonConverter<T> : JsonConverter<Rational<T>>
    where T : struct, IBinaryInteger<T>, ISignedNumber<T>, IMinMaxValue<T>
{
    /// <inheritdoc />
    public override Rational<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.String or JsonTokenType.Number)
        {
            if (!reader.HasValueSequence) return ParseOrThrow(reader.ValueSpan);
            return ParseOrThrow(reader.ValueSequence.ToArray());
        }
        throw new JsonException($"Expected JSON string or number for Rational<{typeof(T).Name}>, got {reader.TokenType}.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Rational<T> value, JsonSerializerOptions options)
    {
        if (!value.IsValid) throw new JsonException($"Cannot serialize an uninitialized Rational<{typeof(T).Name}>.");
        Span<byte> utf8 = stackalloc byte[96];
        value.TryFormat(utf8, out int written);
        writer.WriteStringValue(utf8[..written]);
    }

    /// <inheritdoc />
    public override Rational<T> ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        !reader.HasValueSequence ? ParseOrThrow(reader.ValueSpan) : ParseOrThrow(reader.ValueSequence.ToArray());

    /// <inheritdoc />
    public override void WriteAsPropertyName(Utf8JsonWriter writer, Rational<T> value, JsonSerializerOptions options)
    {
        if (!value.IsValid) throw new JsonException($"Cannot serialize an uninitialized Rational<{typeof(T).Name}> property name.");
        Span<byte> utf8 = stackalloc byte[96];
        value.TryFormat(utf8, out int written);
        writer.WritePropertyName(utf8[..written]);
    }

    private static Rational<T> ParseOrThrow(ReadOnlySpan<byte> utf8) =>
        Rational<T>.TryParse(utf8, out var value)
            ? value
            : throw new JsonException($"Input is not a valid Rational<{typeof(T).Name}>.");
}

/// <summary>AOT-safe <see cref="JsonConverterFactory"/> for <see cref="Rational{T}"/> over <see cref="int"/>, <see cref="long"/>, and <see cref="Int128"/>.</summary>
public sealed class RationalJsonConverterFactory : JsonConverterFactory
{
    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert == typeof(Rational<int>) || typeToConvert == typeof(Rational<long>) || typeToConvert == typeof(Rational<Int128>);

    /// <inheritdoc />
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        if (typeToConvert == typeof(Rational<int>)) return new RationalJsonConverter<int>();
        if (typeToConvert == typeof(Rational<long>)) return new RationalJsonConverter<long>();
        if (typeToConvert == typeof(Rational<Int128>)) return new RationalJsonConverter<Int128>();
        throw new NotSupportedException($"Unsupported Rational backend type: {typeToConvert.FullName}.");
    }
}

/// <summary>AOT-safe <see cref="System.Text.Json"/> converter for <see cref="Rational64"/>.</summary>
public sealed class Rational64JsonConverter : JsonConverter<Rational64>
{
    /// <inheritdoc />
    public override Rational64 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.String or JsonTokenType.Number)
        {
            var span = !reader.HasValueSequence ? reader.ValueSpan : reader.ValueSequence.ToArray();
            if (Rational64.TryParse(span, out var value)) return value;
        }
        throw new JsonException("Input is not a valid Rational64.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Rational64 value, JsonSerializerOptions options)
    {
        if (!value.IsValid) throw new JsonException("Cannot serialize an uninitialized Rational64.");
        Span<byte> utf8 = stackalloc byte[64];
        value.TryFormat(utf8, out int written);
        writer.WriteStringValue(utf8[..written]);
    }

    /// <inheritdoc />
    public override Rational64 ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var span = !reader.HasValueSequence ? reader.ValueSpan : reader.ValueSequence.ToArray();
        return Rational64.TryParse(span, out var value) ? value : throw new JsonException("Input is not a valid Rational64 property name.");
    }

    /// <inheritdoc />
    public override void WriteAsPropertyName(Utf8JsonWriter writer, Rational64 value, JsonSerializerOptions options)
    {
        if (!value.IsValid) throw new JsonException("Cannot serialize an uninitialized Rational64 property name.");
        Span<byte> utf8 = stackalloc byte[64];
        value.TryFormat(utf8, out int written);
        writer.WritePropertyName(utf8[..written]);
    }
}

/// <summary>AOT-safe <see cref="System.Text.Json"/> converter for <see cref="Rational128"/>.</summary>
public sealed class Rational128JsonConverter : JsonConverter<Rational128>
{
    /// <inheritdoc />
    public override Rational128 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.String or JsonTokenType.Number)
        {
            var span = !reader.HasValueSequence ? reader.ValueSpan : reader.ValueSequence.ToArray();
            if (Rational128.TryParse(span, out var value)) return value;
        }
        throw new JsonException("Input is not a valid Rational128.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Rational128 value, JsonSerializerOptions options)
    {
        if (!value.IsValid) throw new JsonException("Cannot serialize an uninitialized Rational128.");
        Span<byte> utf8 = stackalloc byte[96];
        value.TryFormat(utf8, out int written);
        writer.WriteStringValue(utf8[..written]);
    }

    /// <inheritdoc />
    public override Rational128 ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var span = !reader.HasValueSequence ? reader.ValueSpan : reader.ValueSequence.ToArray();
        return Rational128.TryParse(span, out var value) ? value : throw new JsonException("Input is not a valid Rational128 property name.");
    }

    /// <inheritdoc />
    public override void WriteAsPropertyName(Utf8JsonWriter writer, Rational128 value, JsonSerializerOptions options)
    {
        if (!value.IsValid) throw new JsonException("Cannot serialize an uninitialized Rational128 property name.");
        Span<byte> utf8 = stackalloc byte[96];
        value.TryFormat(utf8, out int written);
        writer.WritePropertyName(utf8[..written]);
    }
}
