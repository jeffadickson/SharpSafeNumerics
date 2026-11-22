// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
namespace SharpSafeNumerics;
/// <summary>Stateless IEEE decimal operations with explicit rounding and status.</summary>
public static partial class IeeeDecimal<T> where T : struct, IFloatingPointIeee754<T>
{
    internal static bool Valid(IeeeDecimalContext context) => IeeeDecimalCodec<T>.Supported && (uint)context.Rounding <= 4 && (context.Traps & ~(IeeeDecimalFlags)31) == 0;
    // All numeric and metadata result carriers use the same trap priority. Keeping
    // this policy in one implementation prevents conversion/arithmetic divergence.
    internal static IeeeDecimalResult<T> Finish(T value, IeeeDecimalFlags flags, IeeeDecimalContext context) =>
        RepresentationResult(value, flags, context);
    private static BigInteger Pow(int n) => BigInteger.Pow(10, n);
    private static int Digits(BigInteger n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
    private static IeeeDecimalResult<T> InvalidFast(IeeeDecimalContext c) => Finish(IeeeDecimalCodec<T>.EncodeFast(new(false, 0, 0, DecimalKind.QuietNaN)), IeeeDecimalFlags.Invalid, c);
    private static IeeeDecimalResult<T> SpecialFast(FastParts p, IeeeDecimalContext c, IeeeDecimalFlags flags = 0) => Finish(IeeeDecimalCodec<T>.EncodeFast(p), flags, c);
    private static bool NaNFast(FastParts p) => p.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN;
    private static IeeeDecimalResult<T> PropagateFast(IeeeDecimalContext c, FastParts a) =>
        SpecialFast(a with { Kind = DecimalKind.QuietNaN }, c, a.Kind == DecimalKind.SignalingNaN ? IeeeDecimalFlags.Invalid : 0);
    private static IeeeDecimalResult<T> PropagateFast(IeeeDecimalContext c, FastParts a, FastParts b)
    {
        if (a.Kind == DecimalKind.SignalingNaN) return SpecialFast(a with { Kind = DecimalKind.QuietNaN }, c, IeeeDecimalFlags.Invalid);
        if (b.Kind == DecimalKind.SignalingNaN) return SpecialFast(b with { Kind = DecimalKind.QuietNaN }, c, IeeeDecimalFlags.Invalid);
        var p = NaNFast(a) ? a : b;
        return SpecialFast(p with { Kind = DecimalKind.QuietNaN }, c);
    }
    private static IeeeDecimalResult<T> PropagateFast(IeeeDecimalContext c, FastParts a, FastParts b, FastParts z)
    {
        if (a.Kind == DecimalKind.SignalingNaN) return SpecialFast(a with { Kind = DecimalKind.QuietNaN }, c, IeeeDecimalFlags.Invalid);
        if (b.Kind == DecimalKind.SignalingNaN) return SpecialFast(b with { Kind = DecimalKind.QuietNaN }, c, IeeeDecimalFlags.Invalid);
        if (z.Kind == DecimalKind.SignalingNaN) return SpecialFast(z with { Kind = DecimalKind.QuietNaN }, c, IeeeDecimalFlags.Invalid);
        var p = NaNFast(a) ? a : NaNFast(b) ? b : z;
        return SpecialFast(p with { Kind = DecimalKind.QuietNaN }, c);
    }
    private static bool IncrementFast(UInt128 c, UInt128 remainder, UInt128 divisor, bool negative, IeeeDecimalRounding rounding)
    {
        if (remainder == 0) return false;
        UInt128 diff = divisor - remainder;
        return rounding switch
        {
            IeeeDecimalRounding.ToNearestEven => remainder > diff || (remainder == diff && (c & 1) != 0),
            IeeeDecimalRounding.ToNearestAway => remainder >= diff,
            IeeeDecimalRounding.TowardPositive => !negative,
            IeeeDecimalRounding.TowardNegative => negative,
            _ => false
        };
    }
    internal static IeeeDecimalResult<T> RoundFast(UInt128 n, UInt128 d, int exponent, bool negative, int preferredExponent, IeeeDecimalContext context)
    {
        int p = IeeeDecimalCodec<T>.Precision, min = IeeeDecimalCodec<T>.MinExponent, max = IeeeDecimalCodec<T>.MaxExponent;
        if (n == 0) return SpecialFast(new(negative, 0, Math.Clamp(preferredExponent, min, max)), context);
        int nDigits = DecimalUInt128Math.Digits(n), dDigits = DecimalUInt128Math.Digits(d);
        if (nDigits > 37 || dDigits > 37)
            return Round((BigInteger)n, (BigInteger)d, exponent, negative, preferredExponent, context);
        int adjusted = nDigits - dDigits;
        if (adjusted >= 0 ? n < d * DecimalUInt128Math.Pow10[adjusted] : n * DecimalUInt128Math.Pow10[-adjusted] < d) adjusted--;
        int q = Math.Max(min, exponent + adjusted - p + 1);
        int scale = exponent - q;
        UInt128 coeff;
        bool inexact;
        bool roundUp;
        if (scale >= 0)
        {
            if (nDigits + scale > 38)
                return Round((BigInteger)n, (BigInteger)d, exponent, negative, preferredExponent, context);
            UInt128 nn = n * DecimalUInt128Math.Pow10[scale];
            (coeff, UInt128 rem) = UInt128.DivRem(nn, d);
            inexact = rem != 0;
            roundUp = IncrementFast(coeff, rem, d, negative, context.Rounding);
        }
        else
        {
            int negScale = -scale;
            if (exponent + adjusted < min - 1)
            {
                coeff = 0;
                inexact = true;
                roundUp = (context.Rounding == IeeeDecimalRounding.TowardPositive && !negative) ||
                          (context.Rounding == IeeeDecimalRounding.TowardNegative && negative);
            }
            else if (dDigits + negScale > 38)
            {
                return Round((BigInteger)n, (BigInteger)d, exponent, negative, preferredExponent, context);
            }
            else
            {
                UInt128 dd = d * DecimalUInt128Math.Pow10[negScale];
                (coeff, UInt128 rem) = UInt128.DivRem(n, dd);
                inexact = rem != 0;
                roundUp = IncrementFast(coeff, rem, dd, negative, context.Rounding);
            }
        }
        if (roundUp) coeff++;
        if (coeff >= DecimalUInt128Math.Pow10[p]) { coeff /= 10; q++; }
        if (!inexact)
        {
            int maxPreferred = Math.Min(preferredExponent, max);
            while (q < maxPreferred && coeff % 10 == 0) { coeff /= 10; q++; }
        }
        if (q > max)
        {
            bool infinity = context.Rounding is IeeeDecimalRounding.ToNearestEven or IeeeDecimalRounding.ToNearestAway
                || context.Rounding == IeeeDecimalRounding.TowardPositive && !negative
                || context.Rounding == IeeeDecimalRounding.TowardNegative && negative;
            return SpecialFast(infinity ? new(negative, 0, 0, DecimalKind.Infinity) : new(negative, DecimalUInt128Math.Pow10[p] - 1, max), context, IeeeDecimalFlags.Overflow | IeeeDecimalFlags.Inexact);
        }
        var flags = inexact ? IeeeDecimalFlags.Inexact : 0;
        if (inexact && exponent + adjusted < min + p - 1) flags |= IeeeDecimalFlags.Underflow;
        return SpecialFast(new(negative, coeff, q), context, flags);
    }
    private static IeeeDecimalResult<T> AlignAndAddFast(bool aNeg, UInt128 aCoeff, int aExp, bool bNeg, UInt128 bCoeff, int bExp, IeeeDecimalContext c)
    {
        int minExp = Math.Min(aExp, bExp);
        if (aCoeff == 0 && bCoeff == 0)
        {
            bool zeroNeg = (aNeg && bNeg) || (aNeg != bNeg && c.Rounding == IeeeDecimalRounding.TowardNegative);
            return RoundFast(0, 1, minExp, zeroNeg, minExp, c);
        }
        if (aCoeff == 0 || bCoeff == 0)
        {
            bool nzNeg = aCoeff == 0 ? bNeg : aNeg;
            UInt128 nzCoeff = aCoeff == 0 ? bCoeff : aCoeff;
            int nzExp = aCoeff == 0 ? bExp : aExp;
            int shift = Math.Min(nzExp - minExp, Math.Max(0, IeeeDecimalCodec<T>.Precision - DecimalUInt128Math.Digits(nzCoeff)));
            if (shift > 0) { nzCoeff *= DecimalUInt128Math.Pow10[shift]; nzExp -= shift; }
            return RoundFast(nzCoeff, 1, nzExp, nzNeg, minExp, c);
        }
        int aDigits = DecimalUInt128Math.Digits(aCoeff);
        int bDigits = DecimalUInt128Math.Digits(bCoeff);
        int aHigh = aExp + aDigits - 1;
        int bHigh = bExp + bDigits - 1;
        if (bHigh > aHigh)
        {
            (aNeg, bNeg) = (bNeg, aNeg);
            (aCoeff, bCoeff) = (bCoeff, aCoeff);
            (aExp, bExp) = (bExp, aExp);
            (aDigits, bDigits) = (bDigits, aDigits);
            (aHigh, bHigh) = (bHigh, aHigh);
        }
        int cutoff = Math.Min(aExp, Math.Max(IeeeDecimalCodec<T>.MinExponent, aHigh - IeeeDecimalCodec<T>.Precision + 1) - 3);
        if (bHigh < cutoff)
        {
            bCoeff = 1;
            bExp = cutoff - 1;
            bDigits = 1;
        }
        int e = Math.Min(aExp, bExp);
        int aShift = aExp - e;
        int bShift = bExp - e;
        if (aDigits + aShift > 37 || bDigits + bShift > 37)
            return AlignAndAdd(aNeg, aCoeff, aExp, bNeg, bCoeff, bExp, c);
        UInt128 scaledA = aCoeff * DecimalUInt128Math.Pow10[aShift];
        UInt128 scaledB = bCoeff * DecimalUInt128Math.Pow10[bShift];
        UInt128 mag;
        bool resNeg;
        if (aNeg == bNeg)
        {
            mag = scaledA + scaledB;
            resNeg = aNeg;
        }
        else if (scaledA >= scaledB)
        {
            mag = scaledA - scaledB;
            resNeg = mag == 0 ? c.Rounding == IeeeDecimalRounding.TowardNegative : aNeg;
        }
        else
        {
            mag = scaledB - scaledA;
            resNeg = bNeg;
        }
        return RoundFast(mag, 1, e, resNeg, minExp, c);
    }
    private static bool IncrementWide(UInt256 c, UInt256 remainder, UInt256 divisor, bool negative, IeeeDecimalRounding rounding)
    {
        if (remainder.IsZero) return false;
        UInt256 diff = divisor - remainder;
        return rounding switch
        {
            IeeeDecimalRounding.ToNearestEven => remainder > diff || (remainder == diff && c.IsOdd),
            IeeeDecimalRounding.ToNearestAway => remainder >= diff,
            IeeeDecimalRounding.TowardPositive => !negative,
            IeeeDecimalRounding.TowardNegative => negative,
            _ => false
        };
    }
    internal static IeeeDecimalResult<T> RoundWide(UInt256 n, UInt256 d, int exponent, bool negative, int preferredExponent, IeeeDecimalContext context)
    {
        if (n.FitsUInt128 && d.FitsUInt128)
        {
            int nD = DecimalUInt128Math.Digits(n.Low128), dD = DecimalUInt128Math.Digits(d.Low128);
            if (nD <= 37 && dD <= 37)
            {
                int adj = nD - dD;
                if (adj >= 0 ? n.Low128 < d.Low128 * DecimalUInt128Math.Pow10[adj] : n.Low128 * DecimalUInt128Math.Pow10[-adj] < d.Low128) adj--;
                int q0 = Math.Max(IeeeDecimalCodec<T>.MinExponent, exponent + adj - IeeeDecimalCodec<T>.Precision + 1);
                int s0 = exponent - q0;
                if ((s0 >= 0 && nD + s0 <= 38) || (s0 < 0 && (exponent + adj < IeeeDecimalCodec<T>.MinExponent - 1 || dD - s0 <= 38)))
                    return RoundFast(n.Low128, d.Low128, exponent, negative, preferredExponent, context);
            }
        }
        int p = IeeeDecimalCodec<T>.Precision, min = IeeeDecimalCodec<T>.MinExponent, max = IeeeDecimalCodec<T>.MaxExponent;
        if (n.IsZero) return SpecialFast(new(negative, 0, Math.Clamp(preferredExponent, min, max)), context);
        int nDigits = UInt256.Digits(n), dDigits = UInt256.Digits(d);
        if (nDigits > 76 || dDigits > 76)
            return Round(n.ToBigInteger(), d.ToBigInteger(), exponent, negative, preferredExponent, context);
        int adjusted = nDigits - dDigits;
        if (adjusted >= 0 ? n < UInt256.Multiply(d, UInt256.Pow10[adjusted]) : UInt256.Multiply(n, UInt256.Pow10[-adjusted]) < d) adjusted--;
        int q = Math.Max(min, exponent + adjusted - p + 1);
        int scale = exponent - q;
        UInt128 coeff;
        bool inexact;
        bool roundUp;
        if (scale >= 0)
        {
            if (nDigits + scale > 76)
                return Round(n.ToBigInteger(), d.ToBigInteger(), exponent, negative, preferredExponent, context);
            UInt256 nn = UInt256.Multiply(n, UInt256.Pow10[scale]);
            (UInt256 coeffWide, UInt256 rem) = UInt256.DivRem(nn, d);
            coeff = coeffWide.Low128;
            inexact = !rem.IsZero;
            roundUp = IncrementWide(coeffWide, rem, d, negative, context.Rounding);
        }
        else
        {
            int negScale = -scale;
            if (exponent + adjusted < min - 1)
            {
                coeff = 0;
                inexact = true;
                roundUp = (context.Rounding == IeeeDecimalRounding.TowardPositive && !negative) ||
                          (context.Rounding == IeeeDecimalRounding.TowardNegative && negative);
            }
            else if (dDigits + negScale > 76)
            {
                return Round(n.ToBigInteger(), d.ToBigInteger(), exponent, negative, preferredExponent, context);
            }
            else
            {
                UInt256 dd = UInt256.Multiply(d, UInt256.Pow10[negScale]);
                (UInt256 coeffWide, UInt256 rem) = UInt256.DivRem(n, dd);
                coeff = coeffWide.Low128;
                inexact = !rem.IsZero;
                roundUp = IncrementWide(coeffWide, rem, dd, negative, context.Rounding);
            }
        }
        if (roundUp) coeff++;
        if (coeff >= DecimalUInt128Math.Pow10[p]) { coeff /= 10; q++; }
        if (!inexact)
        {
            int maxPreferred = Math.Min(preferredExponent, max);
            while (q < maxPreferred && coeff % 10 == 0) { coeff /= 10; q++; }
        }
        if (q > max)
        {
            bool infinity = context.Rounding is IeeeDecimalRounding.ToNearestEven or IeeeDecimalRounding.ToNearestAway
                || context.Rounding == IeeeDecimalRounding.TowardPositive && !negative
                || context.Rounding == IeeeDecimalRounding.TowardNegative && negative;
            return SpecialFast(infinity ? new(negative, 0, 0, DecimalKind.Infinity) : new(negative, DecimalUInt128Math.Pow10[p] - 1, max), context, IeeeDecimalFlags.Overflow | IeeeDecimalFlags.Inexact);
        }
        var flags = inexact ? IeeeDecimalFlags.Inexact : 0;
        if (inexact && exponent + adjusted < min + p - 1) flags |= IeeeDecimalFlags.Underflow;
        return SpecialFast(new(negative, coeff, q), context, flags);
    }
    private static IeeeDecimalResult<T> AlignAndAddWide(bool aNeg, UInt256 aCoeff, int aExp, bool bNeg, UInt256 bCoeff, int bExp, IeeeDecimalContext c)
    {
        int minExp = Math.Min(aExp, bExp);
        if (aCoeff.IsZero && bCoeff.IsZero)
        {
            bool zeroNeg = (aNeg && bNeg) || (aNeg != bNeg && c.Rounding == IeeeDecimalRounding.TowardNegative);
            return RoundFast(0, 1, minExp, zeroNeg, minExp, c);
        }
        if (aCoeff.IsZero || bCoeff.IsZero)
        {
            bool nzNeg = aCoeff.IsZero ? bNeg : aNeg;
            UInt256 nzCoeff = aCoeff.IsZero ? bCoeff : aCoeff;
            int nzExp = aCoeff.IsZero ? bExp : aExp;
            int shift = Math.Min(nzExp - minExp, Math.Max(0, IeeeDecimalCodec<T>.Precision - UInt256.Digits(nzCoeff)));
            if (shift > 0) { nzCoeff = UInt256.Multiply(nzCoeff, UInt256.Pow10[shift]); nzExp -= shift; }
            return RoundWide(nzCoeff, UInt256.One, nzExp, nzNeg, minExp, c);
        }
        int aDigits = UInt256.Digits(aCoeff);
        int bDigits = UInt256.Digits(bCoeff);
        int aHigh = aExp + aDigits - 1;
        int bHigh = bExp + bDigits - 1;
        if (bHigh > aHigh)
        {
            (aNeg, bNeg) = (bNeg, aNeg);
            (aCoeff, bCoeff) = (bCoeff, aCoeff);
            (aExp, bExp) = (bExp, aExp);
            (aDigits, bDigits) = (bDigits, aDigits);
            (aHigh, bHigh) = (bHigh, aHigh);
        }
        int cutoff = Math.Min(aExp, Math.Max(IeeeDecimalCodec<T>.MinExponent, aHigh - IeeeDecimalCodec<T>.Precision + 1) - 3);
        if (bHigh < cutoff)
        {
            bCoeff = UInt256.One;
            bExp = cutoff - 1;
            bDigits = 1;
        }
        int e = Math.Min(aExp, bExp);
        int aShift = aExp - e;
        int bShift = bExp - e;
        if (aDigits + aShift > 76 || bDigits + bShift > 76)
            return AlignAndAdd(aNeg, aCoeff.ToBigInteger(), aExp, bNeg, bCoeff.ToBigInteger(), bExp, c);
        UInt256 scaledA = UInt256.Multiply(aCoeff, UInt256.Pow10[aShift]);
        UInt256 scaledB = UInt256.Multiply(bCoeff, UInt256.Pow10[bShift]);
        UInt256 mag;
        bool resNeg;
        if (aNeg == bNeg)
        {
            mag = scaledA + scaledB;
            resNeg = aNeg;
        }
        else if (scaledA >= scaledB)
        {
            mag = scaledA - scaledB;
            resNeg = mag.IsZero ? c.Rounding == IeeeDecimalRounding.TowardNegative : aNeg;
        }
        else
        {
            mag = scaledB - scaledA;
            resNeg = bNeg;
        }
        return RoundWide(mag, UInt256.One, e, resNeg, minExp, c);
    }
    private static IeeeDecimalResult<T> Invalid(IeeeDecimalContext c) => Finish(IeeeDecimalCodec<T>.Encode(new(false, 0, 0, DecimalKind.QuietNaN)), IeeeDecimalFlags.Invalid, c);
    private static IeeeDecimalResult<T> Special(DecimalParts p, IeeeDecimalContext c, IeeeDecimalFlags flags = 0) => Finish(IeeeDecimalCodec<T>.Encode(p), flags, c);
    private static bool NaN(DecimalParts p) => p.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN;
    private static IeeeDecimalResult<T> Propagate(IeeeDecimalContext c, DecimalParts a) =>
        Special(a with { Kind = DecimalKind.QuietNaN }, c, a.Kind == DecimalKind.SignalingNaN ? IeeeDecimalFlags.Invalid : 0);
    private static IeeeDecimalResult<T> Propagate(IeeeDecimalContext c, DecimalParts a, DecimalParts b)
    {
        if (a.Kind == DecimalKind.SignalingNaN) return Special(a with { Kind = DecimalKind.QuietNaN }, c, IeeeDecimalFlags.Invalid);
        if (b.Kind == DecimalKind.SignalingNaN) return Special(b with { Kind = DecimalKind.QuietNaN }, c, IeeeDecimalFlags.Invalid);
        var p = NaN(a) ? a : b;
        return Special(p with { Kind = DecimalKind.QuietNaN }, c);
    }
    private static IeeeDecimalResult<T> Propagate(IeeeDecimalContext c, DecimalParts a, DecimalParts b, DecimalParts z)
    {
        if (a.Kind == DecimalKind.SignalingNaN) return Special(a with { Kind = DecimalKind.QuietNaN }, c, IeeeDecimalFlags.Invalid);
        if (b.Kind == DecimalKind.SignalingNaN) return Special(b with { Kind = DecimalKind.QuietNaN }, c, IeeeDecimalFlags.Invalid);
        if (z.Kind == DecimalKind.SignalingNaN) return Special(z with { Kind = DecimalKind.QuietNaN }, c, IeeeDecimalFlags.Invalid);
        var p = NaN(a) ? a : NaN(b) ? b : z;
        return Special(p with { Kind = DecimalKind.QuietNaN }, c);
    }
    // Bounds BigInteger alignment work for extreme exponent gaps by collapsing a
    // far-below-ULP addend into a single sticky digit below any borrow/subnormal midpoint.
    private static IeeeDecimalResult<T> AlignAndAdd(bool aNeg, BigInteger aCoeff, int aExp, bool bNeg, BigInteger bCoeff, int bExp, IeeeDecimalContext c)
    {
        int minExp = Math.Min(aExp, bExp);
        if (aCoeff.IsZero && bCoeff.IsZero)
        {
            bool zeroNeg = (aNeg && bNeg) || (aNeg != bNeg && c.Rounding == IeeeDecimalRounding.TowardNegative);
            return Round(0, 1, minExp, zeroNeg, minExp, c);
        }
        if (aCoeff.IsZero || bCoeff.IsZero)
        {
            bool nzNeg = aCoeff.IsZero ? bNeg : aNeg;
            BigInteger nzCoeff = aCoeff.IsZero ? bCoeff : aCoeff;
            int nzExp = aCoeff.IsZero ? bExp : aExp;
            int shift = Math.Min(nzExp - minExp, Math.Max(0, IeeeDecimalCodec<T>.Precision - Digits(nzCoeff)));
            if (shift > 0) { nzCoeff *= Pow(shift); nzExp -= shift; }
            return Round(nzCoeff, 1, nzExp, nzNeg, minExp, c);
        }
        int aHigh = aExp + Digits(aCoeff) - 1;
        int bHigh = bExp + Digits(bCoeff) - 1;
        if (bHigh > aHigh)
        {
            (aNeg, bNeg) = (bNeg, aNeg);
            (aCoeff, bCoeff) = (bCoeff, aCoeff);
            (aExp, bExp) = (bExp, aExp);
            (aHigh, bHigh) = (bHigh, aHigh);
        }
        int cutoff = Math.Min(aExp, Math.Max(IeeeDecimalCodec<T>.MinExponent, aHigh - IeeeDecimalCodec<T>.Precision + 1) - 3);
        if (bHigh < cutoff)
        {
            bCoeff = BigInteger.One;
            bExp = cutoff - 1;
        }
        int e = Math.Min(aExp, bExp);
        var n = (aNeg ? -aCoeff : aCoeff) * Pow(aExp - e) + (bNeg ? -bCoeff : bCoeff) * Pow(bExp - e);
        return Round(BigInteger.Abs(n), 1, e, n.Sign < 0 || n.IsZero && (aNeg && bNeg || aNeg != bNeg && c.Rounding == IeeeDecimalRounding.TowardNegative), minExp, c);
    }
    // Round the exact positive rational n/d * 10^exponent once. Preferred quantum is retained whenever precision permits.
    internal static IeeeDecimalResult<T> Round(BigInteger n, BigInteger d, int exponent, bool negative, int preferredExponent, IeeeDecimalContext context)
    {
        int p = IeeeDecimalCodec<T>.Precision, min = IeeeDecimalCodec<T>.MinExponent, max = IeeeDecimalCodec<T>.MaxExponent;
        if (n.IsZero) return Special(new(negative, 0, Math.Clamp(preferredExponent, min, max)), context);
        int adjusted = Digits(n) - Digits(d); if (adjusted >= 0 ? n < d * Pow(adjusted) : n * Pow(-adjusted) < d) adjusted--;
        int q = Math.Max(min, exponent + adjusted - p + 1);
        BigInteger nn = n, dd = d; int scale = exponent - q; if (scale >= 0) nn *= Pow(scale); else dd *= Pow(-scale);
        var coeff = BigInteger.DivRem(nn, dd, out var rem); bool inexact = !rem.IsZero;
        if (Increment(coeff, rem, dd, negative, context.Rounding)) coeff++;
        if (coeff >= Pow(p)) { coeff /= 10; q++; }
        if (!inexact) while (q < Math.Min(preferredExponent, max) && coeff % 10 == 0) { coeff /= 10; q++; }
        // Above the maximum quantum the coefficient still has p digits: initial
        // normal rounding fills precision, carry normalization preserves it, and
        // exact trailing-zero coarsening is capped at max. No exponent clamping
        // can rescue such a value without losing significant digits.
        if (q > max)
        {
            bool infinity = context.Rounding is IeeeDecimalRounding.ToNearestEven or IeeeDecimalRounding.ToNearestAway
                || context.Rounding == IeeeDecimalRounding.TowardPositive && !negative
                || context.Rounding == IeeeDecimalRounding.TowardNegative && negative;
            return Special(infinity ? new(negative, 0, 0, DecimalKind.Infinity) : new(negative, Pow(p) - 1, max), context, IeeeDecimalFlags.Overflow | IeeeDecimalFlags.Inexact);
        }
        var flags = inexact ? IeeeDecimalFlags.Inexact : 0; // IEEE 754-2019 section 7.5 requires decimal tininess before rounding;
        // default underflow status additionally requires an inexact rounded result.
        if (inexact && exponent + adjusted < min + p - 1) flags |= IeeeDecimalFlags.Underflow;
        return Special(new(negative, coeff, q), context, flags);
    }
    private static bool Increment(BigInteger c, BigInteger remainder, BigInteger divisor, bool negative, IeeeDecimalRounding rounding) => !remainder.IsZero && rounding switch { IeeeDecimalRounding.ToNearestEven => 2 * remainder > divisor || 2 * remainder == divisor && !c.IsEven, IeeeDecimalRounding.ToNearestAway => 2 * remainder >= divisor, IeeeDecimalRounding.TowardPositive => !negative, IeeeDecimalRounding.TowardNegative => negative, _ => false };
    /// <summary>Adds with one final rounding and preferred exponent.</summary>
    public static IeeeDecimalResult<T> Add(T left, T right, IeeeDecimalContext context = default) => Binary(left, right, context, 0);
    /// <summary>Subtracts with one final rounding.</summary>
    public static IeeeDecimalResult<T> Subtract(T left, T right, IeeeDecimalContext context = default) => Binary(left, right, context, 1);
    /// <summary>Multiplies with one final rounding.</summary>
    public static IeeeDecimalResult<T> Multiply(T left, T right, IeeeDecimalContext context = default) => Binary(left, right, context, 2);
    /// <summary>Divides with one final rounding.</summary>
    public static IeeeDecimalResult<T> Divide(T left, T right, IeeeDecimalContext context = default) => Binary(left, right, context, 3);
    private static IeeeDecimalResult<T> Binary(T left, T right, IeeeDecimalContext c, int op)
    {
        if (!Valid(c)) return IeeeDecimalResult<T>.Fail(ArithmeticError.OutOfRange);
        var a = IeeeDecimalCodec<T>.DecodeFast(left); var b = IeeeDecimalCodec<T>.DecodeFast(right);
        if (NaNFast(a) || NaNFast(b)) return PropagateFast(c, a, b); if (op == 1) b = b with { Negative = !b.Negative }; bool neg = a.Negative ^ b.Negative;
        if (a.Kind == DecimalKind.Infinity || b.Kind == DecimalKind.Infinity) { if (op < 2) return a.Kind == b.Kind && a.Negative != b.Negative ? InvalidFast(c) : SpecialFast(a.Kind == DecimalKind.Infinity ? a : b, c); if (op == 2) return (a.Kind == DecimalKind.Finite && a.Coefficient == 0) || (b.Kind == DecimalKind.Finite && b.Coefficient == 0) ? InvalidFast(c) : SpecialFast(new(neg, 0, 0, DecimalKind.Infinity), c); return a.Kind == b.Kind ? InvalidFast(c) : a.Kind == DecimalKind.Infinity ? SpecialFast(new(neg, 0, 0, DecimalKind.Infinity), c) : SpecialFast(new(neg, 0, IeeeDecimalCodec<T>.MinExponent), c); }
        if (typeof(T) != typeof(Decimal128))
        {
            if (op == 3) { if (b.Coefficient == 0) return a.Coefficient == 0 ? InvalidFast(c) : SpecialFast(new(neg, 0, 0, DecimalKind.Infinity), c, IeeeDecimalFlags.DivisionByZero); return RoundFast(a.Coefficient, b.Coefficient, a.Exponent - b.Exponent, neg, a.Exponent - b.Exponent, c); }
            if (op == 2) return RoundFast(a.Coefficient * b.Coefficient, 1, a.Exponent + b.Exponent, neg, a.Exponent + b.Exponent, c);
            return AlignAndAddFast(a.Negative, a.Coefficient, a.Exponent, b.Negative, b.Coefficient, b.Exponent, c);
        }
        if (op == 3) { if (b.Coefficient == 0) return a.Coefficient == 0 ? InvalidFast(c) : SpecialFast(new(neg, 0, 0, DecimalKind.Infinity), c, IeeeDecimalFlags.DivisionByZero); return RoundWide(a.Coefficient, b.Coefficient, a.Exponent - b.Exponent, neg, a.Exponent - b.Exponent, c); }
        if (op == 2) return RoundWide(UInt256.MultiplyWide(a.Coefficient, b.Coefficient), UInt256.One, a.Exponent + b.Exponent, neg, a.Exponent + b.Exponent, c);
        return AlignAndAddWide(a.Negative, a.Coefficient, a.Exponent, b.Negative, b.Coefficient, b.Exponent, c);
    }
    /// <summary>Converts a supported decimal directly with one rounding.</summary>
    public static IeeeDecimalResult<T> Convert<TSource>(TSource value, IeeeDecimalContext context = default) where TSource : struct, IFloatingPointIeee754<TSource>
    {
        if (!Valid(context) || !IeeeDecimalCodec<TSource>.Supported) return IeeeDecimalResult<T>.Fail(ArithmeticError.OutOfRange);
        var p = IeeeDecimalCodec<TSource>.DecodeFast(value); if (NaNFast(p)) return PropagateFast(context, p); return p.Kind == DecimalKind.Infinity ? SpecialFast(p, context) : RoundFast(p.Coefficient, 1, p.Exponent, p.Negative, p.Exponent, context);
    }
    /// <summary>Computes an exact product and sum followed by a single rounding.</summary>
    public static IeeeDecimalResult<T> FusedMultiplyAdd(T left, T right, T addend, IeeeDecimalContext context = default)
    {
        if (!Valid(context)) return IeeeDecimalResult<T>.Fail(ArithmeticError.OutOfRange);
        var a = IeeeDecimalCodec<T>.DecodeFast(left); var b = IeeeDecimalCodec<T>.DecodeFast(right); var z = IeeeDecimalCodec<T>.DecodeFast(addend);
        bool invalidProduct = (a.Kind == DecimalKind.Infinity && b.Kind == DecimalKind.Finite && b.Coefficient == 0) || (b.Kind == DecimalKind.Infinity && a.Kind == DecimalKind.Finite && a.Coefficient == 0);
        if (invalidProduct) return InvalidFast(context); if (NaNFast(a) || NaNFast(b) || NaNFast(z)) return PropagateFast(context, a, b, z);
        if (a.Kind == DecimalKind.Infinity || b.Kind == DecimalKind.Infinity) { bool neg = a.Negative ^ b.Negative; return z.Kind == DecimalKind.Infinity && z.Negative != neg ? InvalidFast(context) : SpecialFast(new(neg, 0, 0, DecimalKind.Infinity), context); }
        if (z.Kind == DecimalKind.Infinity) return SpecialFast(z, context);
        if (typeof(T) != typeof(Decimal128))
            return AlignAndAddFast(a.Negative ^ b.Negative, a.Coefficient * b.Coefficient, a.Exponent + b.Exponent, z.Negative, z.Coefficient, z.Exponent, context);
        return AlignAndAddWide(a.Negative ^ b.Negative, UInt256.MultiplyWide(a.Coefficient, b.Coefficient), a.Exponent + b.Exponent, z.Negative, z.Coefficient, z.Exponent, context);
    }
    /// <summary>Returns the nearest-even quotient remainder exactly, independent of rounding direction.</summary>
    public static IeeeDecimalResult<T> Remainder(T left, T right, IeeeDecimalContext context = default)
    {
        if (!Valid(context)) return IeeeDecimalResult<T>.Fail(ArithmeticError.OutOfRange);
        var a = IeeeDecimalCodec<T>.Decode(left); var b = IeeeDecimalCodec<T>.Decode(right); if (NaN(a) || NaN(b)) return Propagate(context, a, b);
        if (a.Kind == DecimalKind.Infinity || b.Kind == DecimalKind.Finite && b.Coefficient.IsZero) return Invalid(context); if (b.Kind == DecimalKind.Infinity) return Special(a, context);
        int e = Math.Min(a.Exponent, b.Exponent);
        if (a.Coefficient.IsZero) return Round(0, 1, e, a.Negative, e, context);
        BigInteger n;
        if (a.Exponent > b.Exponent)
        {
            // Since x = 2*k*y + m preserves quotient parity, reducing x mod (2*y) via ModPow
            // computes the exact IEEE remainder in O(log(a.Exponent - b.Exponent)) steps.
            BigInteger y = b.Coefficient, twoY = y << 1;
            BigInteger m = (a.Coefficient % twoY) * BigInteger.ModPow(10, a.Exponent - b.Exponent, twoY) % twoY;
            BigInteger quotient = BigInteger.DivRem(m, y, out var rem);
            if (2 * rem > y || 2 * rem == y && !quotient.IsEven) quotient++;
            n = m - quotient * y;
        }
        else if (b.Exponent - a.Exponent > IeeeDecimalCodec<T>.Precision + 2)
        {
            // |a| < 10^(a.Exponent + Precision) <= 10^(b.Exponent - 3) < 0.5 * |b|, so quotient is 0.
            return Round(a.Coefficient, 1, a.Exponent, a.Negative, a.Exponent, context);
        }
        else
        {
            var x = a.Coefficient; var y = b.Coefficient * Pow(b.Exponent - e);
            var quotient = BigInteger.DivRem(x, y, out var rem);
            if (2 * rem > y || 2 * rem == y && !quotient.IsEven) quotient++;
            n = x - quotient * y;
        }
        if (a.Negative) n = -n;
        return Round(BigInteger.Abs(n), 1, e, n.Sign < 0 || n.IsZero && a.Negative, e, context);
    }
    /// <summary>Rounds to the second operand's quantum; invalid when precision cannot hold that quantum.</summary>
    public static IeeeDecimalResult<T> Quantize(T value, T quantum, IeeeDecimalContext context = default)
    {
        if (!Valid(context)) return IeeeDecimalResult<T>.Fail(ArithmeticError.OutOfRange);
        var a = IeeeDecimalCodec<T>.DecodeFast(value); var b = IeeeDecimalCodec<T>.DecodeFast(quantum);
        if (NaNFast(a) || NaNFast(b)) return PropagateFast(context, a, b);
        if (a.Kind == DecimalKind.Infinity || b.Kind == DecimalKind.Infinity) return a.Kind == b.Kind ? SpecialFast(a, context) : InvalidFast(context);
        if (a.Coefficient == 0) return SpecialFast(new(a.Negative, 0, b.Exponent), context);
        int precision = IeeeDecimalCodec<T>.Precision;
        int shift = a.Exponent - b.Exponent;
        if (shift >= 0)
        {
            int aDigits = DecimalUInt128Math.Digits(a.Coefficient);
            if (aDigits + shift > precision) return InvalidFast(context);
            UInt128 scaled = a.Coefficient * DecimalUInt128Math.Pow10[shift];
            return SpecialFast(new(a.Negative, scaled, b.Exponent), context);
        }
        int negShift = -shift;
        UInt128 coeff;
        bool inexact;
        if (negShift > 35)
        {
            coeff = 0;
            inexact = true;
            bool up = (context.Rounding == IeeeDecimalRounding.TowardPositive && !a.Negative) ||
                      (context.Rounding == IeeeDecimalRounding.TowardNegative && a.Negative);
            if (up) coeff = 1;
        }
        else
        {
            UInt128 d = DecimalUInt128Math.Pow10[negShift];
            (coeff, UInt128 rem) = UInt128.DivRem(a.Coefficient, d);
            inexact = rem != 0;
            if (IncrementFast(coeff, rem, d, a.Negative, context.Rounding)) coeff++;
        }
        return coeff >= DecimalUInt128Math.Pow10[precision]
            ? InvalidFast(context)
            : SpecialFast(new(a.Negative, coeff, b.Exponent), context, inexact ? IeeeDecimalFlags.Inexact : 0);
    }
    /// <summary>Square root with exact integer midpoint comparisons and one final rounding.</summary>
    public static IeeeDecimalResult<T> Sqrt(T value, IeeeDecimalContext context = default)
    {
        if (!Valid(context)) return IeeeDecimalResult<T>.Fail(ArithmeticError.OutOfRange);
        var a = IeeeDecimalCodec<T>.Decode(value); if (NaN(a)) return Propagate(context, a); if (a.Negative && !a.Coefficient.IsZero || a.Negative && a.Kind == DecimalKind.Infinity) return Invalid(context); if (a.Kind == DecimalKind.Infinity) return Special(a, context);
        int preferred = (int)Math.Floor(a.Exponent / 2.0); if (a.Coefficient.IsZero) return Round(0, 1, 0, a.Negative, preferred, context);
        int adjusted = Digits(a.Coefficient) - 1 + a.Exponent;
        int rootAdjusted = (int)Math.Floor(adjusted / 2.0);
        int q = rootAdjusted - IeeeDecimalCodec<T>.Precision + 1;
        // Let k be coefficient digits and p format precision. All finite decimal sqrt
        // results are normal: floor(eminQuantum/2) exceeds eminQuantum+p-1.
        // Thus scale=e-2q equals 2p-k-1 or 2p-k, hence is at least p-1>=6.
        // The scaled integer radicand is divisible by 10. An exact midpoint would
        // require 4*n=(2*r+1)^2, impossible since the right side is odd.
        // Consequently nearest-even and nearest-away agree for these carriers.
        int scale = a.Exponent - 2 * q;
        BigInteger n = a.Coefficient * Pow(scale);
        var root = IntegerSqrt(n);
        bool exact = root * root == n;
        bool up = !exact && context.Rounding switch
        {
            IeeeDecimalRounding.TowardPositive => true,
            IeeeDecimalRounding.ToNearestAway or IeeeDecimalRounding.ToNearestEven => 4 * n > (2 * root + 1) * (2 * root + 1),
            _ => false
        };
        if (up) root++;
        if (Digits(root) > IeeeDecimalCodec<T>.Precision) { root /= 10; q++; }
        if (exact) while (q < preferred && root % 10 == 0) { root /= 10; q++; }
        return Special(new(false, root, q), context, exact ? 0 : IeeeDecimalFlags.Inexact);
    }
    private static BigInteger IntegerSqrt(BigInteger n)
    {
        if (n.IsZero) return 0; BigInteger x = BigInteger.One << ((int)n.GetBitLength() + 1) / 2;
        while (true) { var y = (x + n / x) / 2; if (y >= x) return x; x = y; }
    }
}







