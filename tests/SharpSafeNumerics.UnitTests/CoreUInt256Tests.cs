// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using Xunit;

namespace SharpSafeNumerics.UnitTests;

public sealed class CoreUInt256Tests
{
    private static BigInteger ToBig(CoreUInt256 v) =>
        ((BigInteger)v.U3 << 192) | ((BigInteger)v.U2 << 128) | ((BigInteger)v.U1 << 64) | v.U0;

    private static CoreUInt256 FromBig(BigInteger v)
    {
        BigInteger mask = (BigInteger.One << 64) - 1;
        return new CoreUInt256(
            (ulong)(v & mask),
            (ulong)((v >> 64) & mask),
            (ulong)((v >> 128) & mask),
            (ulong)((v >> 192) & mask));
    }

    [Fact]
    public void Properties_And_Constructors_CoverAllLimbs()
    {
        Assert.True(CoreUInt256.Zero.IsZero);
        Assert.False(CoreUInt256.Zero.IsOdd);
        Assert.True(CoreUInt256.Zero.FitsUInt128);
        Assert.Equal(UInt128.Zero, CoreUInt256.Zero.Low128);
        Assert.Equal(0, CoreUInt256.Zero.BitLength);

        Assert.False(CoreUInt256.One.IsZero);
        Assert.True(CoreUInt256.One.IsOdd);
        Assert.True(CoreUInt256.One.FitsUInt128);
        Assert.Equal(UInt128.One, CoreUInt256.One.Low128);
        Assert.Equal(1, CoreUInt256.One.BitLength);

        // Each single limb non-zero
        CoreUInt256 only0 = new(2UL, 0UL, 0UL, 0UL);
        CoreUInt256 only1 = new(0UL, 1UL, 0UL, 0UL);
        CoreUInt256 only2 = new(0UL, 0UL, 1UL, 0UL);
        CoreUInt256 only3 = new(0UL, 0UL, 0UL, 1UL);

        Assert.False(only0.IsZero);
        Assert.False(only0.IsOdd);
        Assert.True(only0.FitsUInt128);
        Assert.Equal(2, only0.BitLength);

        Assert.False(only1.IsZero);
        Assert.True(only1.FitsUInt128);
        Assert.Equal(65, only1.BitLength);

        Assert.False(only2.IsZero);
        Assert.False(only2.FitsUInt128);
        Assert.Equal(129, only2.BitLength);

        Assert.False(only3.IsZero);
        Assert.False(only3.FitsUInt128);
        Assert.Equal(193, only3.BitLength);

        // Highest bit in each limb
        Assert.Equal(64, new CoreUInt256(1UL << 63, 0, 0, 0).BitLength);
        Assert.Equal(128, new CoreUInt256(0, 1UL << 63, 0, 0).BitLength);
        Assert.Equal(192, new CoreUInt256(0, 0, 1UL << 63, 0).BitLength);
        Assert.Equal(256, new CoreUInt256(0, 0, 0, 1UL << 63).BitLength);

        // UInt128 and ulong implicit conversions
        UInt128 u128 = new(0x1234_5678_9ABC_DEF0UL, 0xFEDC_BA98_7654_3210UL);
        CoreUInt256 from128 = u128;
        Assert.Equal(0xFEDC_BA98_7654_3210UL, from128.U0);
        Assert.Equal(0x1234_5678_9ABC_DEF0UL, from128.U1);
        Assert.Equal(0UL, from128.U2);
        Assert.Equal(0UL, from128.U3);
        Assert.Equal(u128, from128.Low128);

        CoreUInt256 from64 = 0xDEAD_BEEF_CAFE_BABEUL;
        Assert.Equal(0xDEAD_BEEF_CAFE_BABEUL, from64.U0);
        Assert.Equal(0UL, from64.U1);
        Assert.Equal(0UL, from64.U2);
        Assert.Equal(0UL, from64.U3);
    }

    [Fact]
    public void CompareTo_Equals_Operators_And_HashCode_CoverEveryLimb()
    {
        CoreUInt256 a = new(10, 20, 30, 40);
        CoreUInt256 same = new(10, 20, 30, 40);
        CoreUInt256 diff0 = new(11, 20, 30, 40);
        CoreUInt256 diff1 = new(10, 21, 30, 40);
        CoreUInt256 diff2 = new(10, 20, 31, 40);
        CoreUInt256 diff3 = new(10, 20, 30, 41);

        Assert.Equal(0, a.CompareTo(same));
        Assert.True(a.Equals(same));
        Assert.True(a.Equals((object)same));
        Assert.False(a.Equals("not a uint256"));
        Assert.False(a.Equals(null));
        Assert.Equal(a.GetHashCode(), same.GetHashCode());
        Assert.True(a == same);
        Assert.False(a != same);
        Assert.False(a < same);
        Assert.False(a > same);
        Assert.True(a <= same);
        Assert.True(a >= same);

        foreach (CoreUInt256 bigger in new[] { diff0, diff1, diff2, diff3 })
        {
            Assert.Equal(-1, a.CompareTo(bigger));
            Assert.Equal(1, bigger.CompareTo(a));
            Assert.False(a.Equals(bigger));
            Assert.False(a.Equals((object)bigger));
            Assert.False(a == bigger);
            Assert.True(a != bigger);
            Assert.True(a < bigger);
            Assert.False(bigger < a);
            Assert.True(bigger > a);
            Assert.False(a > bigger);
            Assert.True(a <= bigger);
            Assert.False(bigger <= a);
            Assert.True(bigger >= a);
            Assert.False(a >= bigger);
        }

        // HashCode should vary when any limb varies
        Assert.NotEqual(a.GetHashCode(), diff0.GetHashCode());
        Assert.NotEqual(a.GetHashCode(), diff1.GetHashCode());
        Assert.NotEqual(a.GetHashCode(), diff2.GetHashCode());
        Assert.NotEqual(a.GetHashCode(), diff3.GetHashCode());
    }

    [Fact]
    public void Addition_And_Subtraction_ExerciseEveryCarryAndBorrowChain()
    {
        BigInteger mod = BigInteger.One << 256;
        (CoreUInt256 A, CoreUInt256 B)[] cases =
        [
            // Carry from u0 -> u1 -> u2 -> u3 (t1 == max, +c0 overflows)
            (new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0UL), new(1UL, 0UL, 0UL, 0UL)),
            // Direct overflow at u1 and u2 (a.U1 + b.U1 overflows, plus c0 = 1)
            (new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 5UL), new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 7UL)),
            // Boundary where a.U0 + b.U0 == ulong.MaxValue (no carry)
            (new(10UL, 20UL, 30UL, 40UL), new(ulong.MaxValue - 10UL, ulong.MaxValue - 20UL, ulong.MaxValue - 30UL, 1UL)),
            // Carry only at u1 -> u2 (t2 == max, +c1 overflows)
            (new(0UL, ulong.MaxValue, ulong.MaxValue, 0UL), new(0UL, 1UL, 0UL, 0UL)),
            // Carry only at u2 -> u3
            (new(0UL, 0UL, ulong.MaxValue, 10UL), new(0UL, 0UL, 1UL, 20UL)),
            // Borrow chain from u3 -> u2 -> u1 -> u0
            (new(0UL, 0UL, 0UL, 1UL), new(1UL, 0UL, 0UL, 0UL)),
            // Borrow at u1 with t1 == 0 and borrow0 == 1
            (new(0UL, 5UL, 10UL, 20UL), new(1UL, 5UL, 10UL, 5UL)),
            // Direct borrow at u0, u1, u2
            (new(3UL, 4UL, 5UL, 100UL), new(10UL, 20UL, 30UL, 40UL)),
            // Equal subtraction -> 0
            (new(123UL, 456UL, 789UL, 1011UL), new(123UL, 456UL, 789UL, 1011UL)),
        ];

        foreach (var (a, b) in cases)
        {
            CoreUInt256 sum = a + b;
            BigInteger expectedSum = (ToBig(a) + ToBig(b)) % mod;
            Assert.Equal(FromBig(expectedSum), sum);

            CoreUInt256 diff = a - b;
            BigInteger expectedDiff = (ToBig(a) - ToBig(b)) % mod;
            if (expectedDiff < 0) expectedDiff += mod;
            Assert.Equal(FromBig(expectedDiff), diff);
        }
    }

    [Fact]
    public void MultiplyWide_MatchesBigIntegerOracleAcrossBoundaries()
    {
        UInt128[] values =
        [
            UInt128.Zero,
            UInt128.One,
            new(0UL, ulong.MaxValue),
            new(1UL, 0UL),
            new(1UL, ulong.MaxValue),
            new(ulong.MaxValue, 0UL),
            new(ulong.MaxValue, ulong.MaxValue),
            new(0x8000_0000_0000_0001UL, 0xFFFF_FFFF_FFFF_FFFEUL),
            new(0x1234_5678_9ABC_DEF1UL, 0xFEDC_BA98_7654_3219UL),
        ];

        foreach (UInt128 a in values)
        {
            foreach (UInt128 b in values)
            {
                CoreUInt256 prod = CoreUInt256.MultiplyWide(a, b);
                BigInteger expected = (BigInteger)a * (BigInteger)b;
                Assert.Equal(expected, ToBig(prod));
            }
        }
    }

    [Fact]
    public void ShiftLeft_CoversNegativeZeroAllLimbsAllBitShiftsAndOverflow()
    {
        CoreUInt256 v = new(0xFEDC_BA98_7654_3211UL, 0x1122_3344_5566_7788UL, 0x99AA_BBCC_DDEE_FF00UL, 0x0123_4567_89AB_CDEFUL);
        BigInteger vBig = ToBig(v);
        BigInteger mod = BigInteger.One << 256;

        Assert.Equal(v, CoreUInt256.ShiftLeft(v, -1));
        Assert.Equal(v, CoreUInt256.ShiftLeft(v, 0));
        Assert.Equal(CoreUInt256.Zero, CoreUInt256.ShiftLeft(v, 256));
        Assert.Equal(CoreUInt256.Zero, CoreUInt256.ShiftLeft(v, 300));

        int[] shifts = [1, 2, 7, 31, 63, 64, 65, 95, 127, 128, 129, 160, 191, 192, 193, 224, 255];
        foreach (int s in shifts)
        {
            CoreUInt256 actual = CoreUInt256.ShiftLeft(v, s);
            BigInteger expected = (vBig << s) % mod;
            Assert.Equal(FromBig(expected), actual);
        }
    }

    [Fact]
    public void DivRemUInt64_And_DivRem_CoverAllPathsAndAllQuotientLimbs()
    {
        // DivRemUInt64 fast path (FitsUInt128) and wide 256-bit path
        (CoreUInt256 Dividend, ulong Divisor)[] div64Cases =
        [
            (new(100UL, 0UL, 0UL, 0UL), 7UL),
            (new(ulong.MaxValue, ulong.MaxValue, 0UL, 0UL), 10UL),
            (new(0x1111_2222_3333_4444UL, 0x5555_6666_7777_8888UL, 0x9999_AAAA_BBBB_CCCCUL, 0xDDDD_EEEE_FFFF_0001UL), 0x1234_5678_9ABC_DEF1UL),
            (new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue), 3UL),
            (new(0UL, 0UL, 1UL, 0UL), ulong.MaxValue),
        ];

        foreach (var (dividend, divisor) in div64Cases)
        {
            var (q, r) = CoreUInt256.DivRemUInt64(dividend, divisor);
            BigInteger expectedQ = BigInteger.DivRem(ToBig(dividend), divisor, out BigInteger expectedR);
            Assert.Equal(expectedQ, ToBig(q));
            Assert.Equal((ulong)expectedR, r);

            // Also via DivRem with 64-bit divisor
            var (q2, r2) = CoreUInt256.DivRem(dividend, (CoreUInt256)divisor);
            Assert.Equal(q, q2);
            Assert.Equal((CoreUInt256)r, r2);
        }

        // DivRem covering: FitsUInt128 fast path, cmp < 0, cmp == 0, and long division setting q0, q1, q2, q3
        (CoreUInt256 Dividend, CoreUInt256 Divisor)[] div256Cases =
        [
            // FitsUInt128 both
            (new(0xFFFF_FFFF_FFFF_FFFFUL, 0x1234_5678_9ABC_DEF0UL, 0UL, 0UL), new(3UL, 1UL, 0UL, 0UL)),
            // dividend < divisor (wide)
            (new(1UL, 2UL, 3UL, 0UL), new(1UL, 2UL, 4UL, 0UL)),
            // dividend == divisor (wide)
            (new(0xAAAAUL, 0xBBBBUL, 0xCCCCUL, 0xDDDDUL), new(0xAAAAUL, 0xBBBBUL, 0xCCCCUL, 0xDDDDUL)),
            // Wide division with quotient in q0 only (shift < 64)
            (new(0xFEDC_BA98_7654_3210UL, 0x1122_3344_5566_7788UL, 0x99AA_BBCC_DDEE_FF11UL, 0x0123_4567_89AB_CDEFUL),
             new(0x0001_0002_0003_0004UL, 0x0005_0006_0007_0008UL, 0x0009_000A_000B_000CUL, 0x0000_0000_0000_0010UL)),
            // Wide division with quotient in q1 (64 <= shift < 128)
            (new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue),
             new(0x1234_5678_9ABC_DEF1UL, 0x0000_0000_0000_0003UL, 0x0000_0000_0000_0001UL, 0UL)),
            // Wide division with quotient in q2 (128 <= shift < 192)
            (new(0xFFFF_FFFF_FFFF_FFFFUL, 0xEEEE_EEEE_EEEE_EEEEUL, 0xDDDD_DDDD_DDDD_DDDDUL, 0xCCCC_CCCC_CCCC_CCCCUL),
             new(0x1234_5678_9ABC_DEF1UL, 0x0000_0000_0000_0001UL, 0UL, 0UL)),
            // Wide division with quotient in q3 (bit == 192, e.g. U3 = 1 << 63 divided by U1 = 1 -> shift = 191, or 256-bit / (2^64+1) -> bit 191;
            // To hit q3 (bit >= 192), divisor must have BitLength <= 64? Wait: divisor.U1 != 0 => BitLength >= 65 => max shift = 256 - 65 = 191.
            // Still test max shift = 191 (all 3 lower quotient limbs populated: q0, q1, q2)!
            (new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue),
             new(1UL, 1UL, 0UL, 0UL)),
            // Exact multiple with remainder 0
            (CoreUInt256.MultiplyWide(new UInt128(0x1234_5678UL, 0x9ABC_DEF1UL), new UInt128(0x0001_0002UL, 0x0003_0004UL)),
             new CoreUInt256(new UInt128(0x1234_5678UL, 0x9ABC_DEF1UL))),
            // Divisor with U1 == 0, U2 != 0, U3 == 0 (kills divisor.U2 != 0UL)
            (new(5UL, 6UL, 7UL, 8UL), new(3UL, 0UL, 2UL, 0UL)),
            // Divisor with U1 == 0, U2 == 0, U3 != 0 (kills divisor.U3 != 0UL)
            (new(5UL, 6UL, 7UL, 8UL), new(3UL, 0UL, 0UL, 2UL)),
        ];

        foreach (var (dividend, divisor) in div256Cases)
        {
            var (q, r) = CoreUInt256.DivRem(dividend, divisor);
            BigInteger expectedQ = BigInteger.DivRem(ToBig(dividend), ToBig(divisor), out BigInteger expectedR);
            Assert.Equal(expectedQ, ToBig(q));
            Assert.Equal(expectedR, ToBig(r));
        }
    }

    [Fact]
    public void Gcd_And_Gcd64_CoverZeroSmallLargeAndTrailingZeros()
    {
        Assert.Equal(42UL, CoreUInt256.Gcd64(0UL, 42UL));
        Assert.Equal(42UL, CoreUInt256.Gcd64(42UL, 0UL));
        Assert.Equal(0UL, CoreUInt256.Gcd64(0UL, 0UL));
        Assert.Equal(16UL, CoreUInt256.Gcd64(48UL, 64UL));
        Assert.Equal(16UL, CoreUInt256.Gcd64(64UL, 48UL));
        Assert.Equal(1UL, CoreUInt256.Gcd64(ulong.MaxValue, ulong.MaxValue - 1));
        Assert.Equal(7UL, CoreUInt256.Gcd64(7UL * 13UL, 7UL * 17UL));

        Assert.Equal((UInt128)99, CoreUInt256.Gcd(0, 99));
        Assert.Equal((UInt128)99, CoreUInt256.Gcd(99, 0));
        Assert.Equal((UInt128)12, CoreUInt256.Gcd(36, 48));

        // Large UInt128 values (> ulong.MaxValue) exercising the Euclidean loop and handoff to Gcd64
        UInt128 g = new(0UL, 1_000_000_007UL);
        UInt128 bigA = g * new UInt128(5UL, 17UL);
        UInt128 bigB = g * new UInt128(3UL, 11UL);
        Assert.Equal(BigInteger.GreatestCommonDivisor(bigA, bigB), (BigInteger)CoreUInt256.Gcd(bigA, bigB));

        // Very large GCD itself > ulong.MaxValue (so while loop exits with b == 0 without handing off to Gcd64)
        UInt128 hugeG = new(1UL, 5UL);
        Assert.Equal(hugeG, CoreUInt256.Gcd(hugeG * 3, hugeG * 5));
    }
}
