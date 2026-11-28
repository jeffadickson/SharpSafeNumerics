// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using System.Runtime.CompilerServices;

namespace SharpSafeNumerics;

/// <summary>
/// Internal stack-only unsigned 256-bit integer (4 x UInt64 limbs, little-endian) used by
/// <see cref="Rational{T}"/> for overflow-free widening arithmetic, exact comparison, and rounding without heap allocation.
/// </summary>
internal readonly struct CoreUInt256 : IEquatable<CoreUInt256>, IComparable<CoreUInt256>
{
    public readonly ulong U0;
    public readonly ulong U1;
    public readonly ulong U2;
    public readonly ulong U3;

    public static CoreUInt256 Zero => default;
    public static CoreUInt256 One => new(1UL, 0UL, 0UL, 0UL);

    public CoreUInt256(ulong u0, ulong u1, ulong u2, ulong u3)
    {
        U0 = u0;
        U1 = u1;
        U2 = u2;
        U3 = u3;
    }

    public CoreUInt256(UInt128 value)
    {
        U0 = (ulong)value;
        U1 = (ulong)(value >> 64);
        U2 = 0UL;
        U3 = 0UL;
    }

    public bool IsZero => (U0 | U1 | U2 | U3) == 0UL;
    public bool IsOdd => (U0 & 1UL) != 0UL;
    public bool FitsUInt128 => (U2 | U3) == 0UL;
    public UInt128 Low128 => new(U1, U0);

    public int BitLength
    {
        get
        {
            if (U3 != 0UL) return 256 - BitOperations.LeadingZeroCount(U3);
            if (U2 != 0UL) return 192 - BitOperations.LeadingZeroCount(U2);
            if (U1 != 0UL) return 128 - BitOperations.LeadingZeroCount(U1);
            if (U0 != 0UL) return 64 - BitOperations.LeadingZeroCount(U0);
            return 0;
        }
    }

    public int CompareTo(CoreUInt256 other)
    {
        if (U3 != other.U3) return U3 < other.U3 ? -1 : 1;
        if (U2 != other.U2) return U2 < other.U2 ? -1 : 1;
        if (U1 != other.U1) return U1 < other.U1 ? -1 : 1;
        if (U0 != other.U0) return U0 < other.U0 ? -1 : 1;
        return 0;
    }

    public bool Equals(CoreUInt256 other) => U0 == other.U0 && U1 == other.U1 && U2 == other.U2 && U3 == other.U3;
    public override bool Equals(object? obj) => obj is CoreUInt256 other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(U0, U1, U2, U3);

    public static bool operator ==(CoreUInt256 left, CoreUInt256 right) => left.Equals(right);
    public static bool operator !=(CoreUInt256 left, CoreUInt256 right) => !left.Equals(right);
    public static bool operator <(CoreUInt256 left, CoreUInt256 right) => left.CompareTo(right) < 0;
    public static bool operator >(CoreUInt256 left, CoreUInt256 right) => left.CompareTo(right) > 0;
    public static bool operator <=(CoreUInt256 left, CoreUInt256 right) => left.CompareTo(right) <= 0;
    public static bool operator >=(CoreUInt256 left, CoreUInt256 right) => left.CompareTo(right) >= 0;

    public static implicit operator CoreUInt256(UInt128 value) => new(value);
    public static implicit operator CoreUInt256(ulong value) => new(value, 0UL, 0UL, 0UL);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CoreUInt256 operator +(CoreUInt256 a, CoreUInt256 b)
    {
        ulong u0 = a.U0 + b.U0;
        ulong c0 = u0 < a.U0 ? 1UL : 0UL;

        ulong t1 = a.U1 + b.U1;
        ulong c1 = t1 < a.U1 ? 1UL : 0UL;
        ulong u1 = t1 + c0;
        c1 += u1 < t1 ? 1UL : 0UL;

        ulong t2 = a.U2 + b.U2;
        ulong c2 = t2 < a.U2 ? 1UL : 0UL;
        ulong u2 = t2 + c1;
        c2 += u2 < t2 ? 1UL : 0UL;

        ulong u3 = a.U3 + b.U3 + c2;
        return new(u0, u1, u2, u3);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CoreUInt256 operator -(CoreUInt256 a, CoreUInt256 b)
    {
        ulong u0 = a.U0 - b.U0;
        ulong borrow0 = a.U0 < b.U0 ? 1UL : 0UL;

        ulong t1 = a.U1 - b.U1;
        ulong borrow1 = a.U1 < b.U1 ? 1UL : 0UL;
        ulong u1 = t1 - borrow0;
        borrow1 += t1 < borrow0 ? 1UL : 0UL;

        ulong t2 = a.U2 - b.U2;
        ulong borrow2 = a.U2 < b.U2 ? 1UL : 0UL;
        ulong u2 = t2 - borrow1;
        borrow2 += t2 < borrow1 ? 1UL : 0UL;

        ulong u3 = a.U3 - b.U3 - borrow2;
        return new(u0, u1, u2, u3);
    }

    /// <summary>Exact widening 128x128 -> 256-bit product.</summary>
    public static CoreUInt256 MultiplyWide(UInt128 a, UInt128 b)
    {
        ulong a0 = (ulong)a, a1 = (ulong)(a >> 64);
        ulong b0 = (ulong)b, b1 = (ulong)(b >> 64);

        ulong p00Hi = Math.BigMul(a0, b0, out ulong p00Lo);
        ulong p01Hi = Math.BigMul(a0, b1, out ulong p01Lo);
        ulong p10Hi = Math.BigMul(a1, b0, out ulong p10Lo);
        ulong p11Hi = Math.BigMul(a1, b1, out ulong p11Lo);

        ulong r0 = p00Lo;
        UInt128 sum1 = (UInt128)p00Hi + p01Lo + p10Lo;
        ulong r1 = (ulong)sum1;
        UInt128 carry1 = sum1 >> 64;

        UInt128 sum2 = carry1 + p01Hi + p10Hi + p11Lo;
        ulong r2 = (ulong)sum2;
        ulong carry2 = (ulong)(sum2 >> 64);

        ulong r3 = carry2 + p11Hi;
        return new(r0, r1, r2, r3);
    }

    public static CoreUInt256 ShiftLeft(CoreUInt256 v, int shift)
    {
        if (shift <= 0) return v;
        if (shift >= 256) return Zero;
        int limbShift = shift >> 6;
        int bitShift = shift & 63;

        ulong a0 = v.U0, a1 = v.U1, a2 = v.U2, a3 = v.U3;
        ulong s0, s1, s2, s3;
        switch (limbShift)
        {
            case 0: s0 = a0; s1 = a1; s2 = a2; s3 = a3; break;
            case 1: s0 = 0; s1 = a0; s2 = a1; s3 = a2; break;
            case 2: s0 = 0; s1 = 0; s2 = a0; s3 = a1; break;
            default: s0 = 0; s1 = 0; s2 = 0; s3 = a0; break;
        }

        if (bitShift == 0) return new(s0, s1, s2, s3);
        int inv = 64 - bitShift;
        return new(
            s0 << bitShift,
            (s1 << bitShift) | (s0 >> inv),
            (s2 << bitShift) | (s1 >> inv),
            (s3 << bitShift) | (s2 >> inv));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static CoreUInt256 ShiftRightOne(CoreUInt256 v) =>
        new(
            (v.U0 >> 1) | (v.U1 << 63),
            (v.U1 >> 1) | (v.U2 << 63),
            (v.U2 >> 1) | (v.U3 << 63),
            v.U3 >> 1);

    public static (CoreUInt256 Quotient, ulong Remainder) DivRemUInt64(CoreUInt256 dividend, ulong divisor)
    {
        if (dividend.FitsUInt128)
        {
            (UInt128 q128, UInt128 r128) = UInt128.DivRem(dividend.Low128, divisor);
            return (new CoreUInt256(q128), (ulong)r128);
        }

        (ulong q3, ulong r) = Math.DivRem(dividend.U3, divisor);
        UInt128 cur = new(r, dividend.U2);
        (UInt128 q2, UInt128 rem2) = UInt128.DivRem(cur, divisor);
        cur = new((ulong)rem2, dividend.U1);
        (UInt128 q1, UInt128 rem1) = UInt128.DivRem(cur, divisor);
        cur = new((ulong)rem1, dividend.U0);
        (UInt128 q0, UInt128 rem0) = UInt128.DivRem(cur, divisor);
        return (new CoreUInt256((ulong)q0, (ulong)q1, (ulong)q2, q3), (ulong)rem0);
    }

    /// <summary>Exact unsigned 256-bit division with remainder, zero heap allocation.</summary>
    public static (CoreUInt256 Quotient, CoreUInt256 Remainder) DivRem(CoreUInt256 dividend, CoreUInt256 divisor)
    {
        if (divisor.U1 == 0UL && divisor.U2 == 0UL && divisor.U3 == 0UL)
        {
            var (q, r) = DivRemUInt64(dividend, divisor.U0);
            return (q, r);
        }

        if (dividend.FitsUInt128 && divisor.FitsUInt128)
        {
            (UInt128 q, UInt128 r) = UInt128.DivRem(dividend.Low128, divisor.Low128);
            return (new CoreUInt256(q), new CoreUInt256(r));
        }

        int cmp = dividend.CompareTo(divisor);
        if (cmp < 0) return (Zero, dividend);
        if (cmp == 0) return (One, Zero);

        int shift = dividend.BitLength - divisor.BitLength;
        CoreUInt256 rem = dividend;
        CoreUInt256 shiftedDivisor = ShiftLeft(divisor, shift);
        ulong q0 = 0, q1 = 0, q2 = 0, q3 = 0;

        for (int bit = shift; bit >= 0; bit--)
        {
            if (rem >= shiftedDivisor)
            {
                rem -= shiftedDivisor;
                switch (bit >> 6)
                {
                    case 0: q0 |= 1UL << (bit & 63); break;
                    case 1: q1 |= 1UL << (bit & 63); break;
                    case 2: q2 |= 1UL << (bit & 63); break;
                    default: q3 |= 1UL << (bit & 63); break;
                }
            }

            shiftedDivisor = ShiftRightOne(shiftedDivisor);
        }

        return (new CoreUInt256(q0, q1, q2, q3), rem);
    }

    public static UInt128 Gcd(UInt128 a, UInt128 b)
    {
        if (a == 0) return b;
        if (b == 0) return a;
        if (a <= ulong.MaxValue && b <= ulong.MaxValue)
            return Gcd64((ulong)a, (ulong)b);

        while (b != 0)
        {
            UInt128 r = a % b;
            a = b;
            b = r;
            if (a <= ulong.MaxValue)
                return Gcd64((ulong)a, (ulong)b);
        }

        return a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Gcd64(ulong a, ulong b)
    {
        if (a == 0) return b;
        if (b == 0) return a;
        int shift = BitOperations.TrailingZeroCount(a | b);
        a >>= BitOperations.TrailingZeroCount(a);
        do
        {
            b >>= BitOperations.TrailingZeroCount(b);
            if (a > b) (a, b) = (b, a);
            b -= a;
        }
        while (b != 0);
        return a << shift;
    }
}
