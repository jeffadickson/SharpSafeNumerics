// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using Xunit;

namespace SharpSafeNumerics.DecimalTests;

public sealed class UInt256Tests
{
    private static BigInteger ToBig(UInt256 v) =>
        ((BigInteger)v.U3 << 192) | ((BigInteger)v.U2 << 128) | ((BigInteger)v.U1 << 64) | v.U0;

    private static UInt256 FromBig(BigInteger v)
    {
        BigInteger mask = (BigInteger.One << 64) - 1;
        return new UInt256(
            (ulong)(v & mask),
            (ulong)((v >> 64) & mask),
            (ulong)((v >> 128) & mask),
            (ulong)((v >> 192) & mask));
    }

    [Fact]
    public void Properties_Conversions_BitLength_GetBit_And_ToBigInteger()
    {
        Assert.True(UInt256.Zero.IsZero);
        Assert.False(UInt256.Zero.IsOdd);
        Assert.True(UInt256.Zero.FitsUInt128);
        Assert.Equal(UInt128.Zero, UInt256.Zero.Low128);
        Assert.Equal(UInt128.Zero, UInt256.Zero.High128);
        Assert.Equal(0, UInt256.Zero.BitLength);
        Assert.Equal(BigInteger.Zero, UInt256.Zero.ToBigInteger());

        Assert.False(UInt256.One.IsZero);
        Assert.True(UInt256.One.IsOdd);
        Assert.Equal(1, UInt256.One.BitLength);

        UInt256 v0 = new(2UL, 0, 0, 0);
        UInt256 v1 = new(0, 1UL, 0, 0);
        UInt256 v2 = new(0, 0, 1UL, 0);
        UInt256 v3 = new(0, 0, 0, 1UL);

        Assert.False(v0.IsZero);
        Assert.False(v0.IsOdd);
        Assert.True(v0.FitsUInt128);
        Assert.Equal(2, v0.BitLength);
        Assert.Equal(65, v1.BitLength);
        Assert.Equal(129, v2.BitLength);
        Assert.Equal(193, v3.BitLength);
        Assert.False(v2.FitsUInt128);
        Assert.False(v3.FitsUInt128);
        Assert.Equal(new UInt128(1UL, 0UL), v3.High128);
        Assert.Equal(new UInt128(0UL, 1UL), v2.High128);
        Assert.Equal(BigInteger.One << 192, v3.ToBigInteger());

        Assert.Equal(64, new UInt256(1UL << 63, 0, 0, 0).BitLength);
        Assert.Equal(128, new UInt256(0, 1UL << 63, 0, 0).BitLength);
        Assert.Equal(192, new UInt256(0, 0, 1UL << 63, 0).BitLength);
        Assert.Equal(256, new UInt256(0, 0, 0, 1UL << 63).BitLength);

        // GetBit across all 4 limbs and out-of-range
        UInt256 bits = new(1UL << 5, 1UL << 17, 1UL << 33, 1UL << 62);
        Assert.True(bits.GetBit(5));
        Assert.False(bits.GetBit(4));
        Assert.True(bits.GetBit(64 + 17));
        Assert.False(bits.GetBit(64 + 16));
        Assert.True(bits.GetBit(128 + 33));
        Assert.False(bits.GetBit(128 + 32));
        Assert.True(bits.GetBit(192 + 62));
        Assert.False(bits.GetBit(192 + 61));
        Assert.False(bits.GetBit(-1));
        Assert.False(bits.GetBit(256));

        // Implicit conversions
        UInt256 f64 = 0xCAFE_BABE_1234_5678UL;
        Assert.Equal(0xCAFE_BABE_1234_5678UL, f64.U0);
        Assert.Equal(0UL, f64.U1);
        UInt128 u128 = new(0x1111_2222_3333_4444UL, 0x5555_6666_7777_8888UL);
        UInt256 f128 = u128;
        Assert.Equal(u128, f128.Low128);
        Assert.Equal((BigInteger)u128, f128.ToBigInteger());
    }

    [Fact]
    public void CompareTo_Equals_HashCode_And_Operators()
    {
        UInt256 a = new(10, 20, 30, 40);
        UInt256 same = new(10, 20, 30, 40);
        UInt256 d0 = new(11, 20, 30, 40);
        UInt256 d1 = new(10, 21, 30, 40);
        UInt256 d2 = new(10, 20, 31, 40);
        UInt256 d3 = new(10, 20, 30, 41);

        Assert.Equal(0, a.CompareTo(same));
        Assert.True(a.Equals(same));
        Assert.True(a.Equals((object)same));
        Assert.False(a.Equals("x"));
        Assert.False(a.Equals(null));
        Assert.Equal(a.GetHashCode(), same.GetHashCode());
        Assert.True(a == same);
        Assert.False(a != same);
        Assert.False(a < same);
        Assert.False(a > same);
        Assert.True(a <= same);
        Assert.True(a >= same);

        foreach (var b in new[] { d0, d1, d2, d3 })
        {
            Assert.Equal(-1, a.CompareTo(b));
            Assert.Equal(1, b.CompareTo(a));
            Assert.False(a.Equals(b));
            Assert.False(a == b);
            Assert.True(a != b);
            Assert.True(a < b);
            Assert.False(b < a);
            Assert.True(b > a);
            Assert.False(a > b);
            Assert.True(a <= b);
            Assert.False(b <= a);
            Assert.True(b >= a);
            Assert.False(a >= b);
            Assert.NotEqual(a.GetHashCode(), b.GetHashCode());
        }
    }

    [Fact]
    public void Add_Subtract_Multiply_MultiplyWide_MultiplyUInt64()
    {
        BigInteger mod = BigInteger.One << 256;
        (UInt256 A, UInt256 B)[] addSubCases =
        [
            (new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0UL), new(1UL, 0, 0, 0)),
            (new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 5UL), new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 7UL)),
            (new(0, ulong.MaxValue, ulong.MaxValue, 0), new(0, 1UL, 0, 0)),
            (new(0, 0, ulong.MaxValue, 10UL), new(0, 0, 1UL, 20UL)),
            (new(0, 0, 0, 1UL), new(1UL, 0, 0, 0)),
            (new(0, 5UL, 10UL, 20UL), new(1UL, 5UL, 10UL, 5UL)),
            (new(3UL, 4UL, 5UL, 100UL), new(10UL, 20UL, 30UL, 40UL)),
            (new(123, 456, 789, 1011), new(123, 456, 789, 1011)),
        ];

        foreach (var (a, b) in addSubCases)
        {
            Assert.Equal(FromBig((ToBig(a) + ToBig(b)) % mod), a + b);
            BigInteger d = (ToBig(a) - ToBig(b)) % mod;
            if (d < 0) d += mod;
            Assert.Equal(FromBig(d), a - b);
        }

        // MultiplyWide & Multiply (both FitsUInt128 and wide 4-limb operands)
        UInt256[] mulVals =
        [
            UInt256.Zero,
            UInt256.One,
            new(ulong.MaxValue, ulong.MaxValue, 0, 0),
            new(0x1234_5678_9ABC_DEF1UL, 0xFEDC_BA98_7654_3219UL, 0x0011_2233_4455_6677UL, 0x0001_0002_0003_0004UL),
            new(0xFFFF_FFFF_FFFF_FFFEUL, 0x8000_0000_0000_0001UL, 0x7FFF_FFFF_FFFF_FFFFUL, 0x0000_0000_0000_0005UL),
        ];

        foreach (var a in mulVals)
        {
            foreach (var b in mulVals)
            {
                BigInteger expected = (ToBig(a) * ToBig(b)) % mod;
                Assert.Equal(FromBig(expected), UInt256.Multiply(a, b));
            }

            foreach (ulong k in new[] { 0UL, 1UL, 10UL, ulong.MaxValue, 0x9E37_79B9_7F4A_7C15UL })
            {
                BigInteger expected = (ToBig(a) * k) % mod;
                Assert.Equal(FromBig(expected), UInt256.MultiplyUInt64(a, k));
            }
        }
    }

    [Fact]
    public void ShiftLeft_ShiftRight_DivRem_And_Digits()
    {
        UInt256 v = new(0xFEDC_BA98_7654_3211UL, 0x1122_3344_5566_7788UL, 0x99AA_BBCC_DDEE_FF00UL, 0x0123_4567_89AB_CDEFUL);
        BigInteger vBig = ToBig(v);
        BigInteger mod = BigInteger.One << 256;

        Assert.Equal(v, UInt256.ShiftLeft(v, -1));
        Assert.Equal(v, UInt256.ShiftLeft(v, 0));
        Assert.Equal(UInt256.Zero, UInt256.ShiftLeft(v, 256));
        Assert.Equal(UInt256.Zero, UInt256.ShiftLeft(v, 300));

        Assert.Equal(v, UInt256.ShiftRight(v, -1));
        Assert.Equal(v, UInt256.ShiftRight(v, 0));
        Assert.Equal(UInt256.Zero, UInt256.ShiftRight(v, 256));
        Assert.Equal(UInt256.Zero, UInt256.ShiftRight(v, 300));

        int[] shifts = [1, 2, 7, 31, 63, 64, 65, 95, 127, 128, 129, 160, 191, 192, 193, 224, 255];
        foreach (int s in shifts)
        {
            Assert.Equal(FromBig((vBig << s) % mod), UInt256.ShiftLeft(v, s));
            Assert.Equal(FromBig(vBig >> s), UInt256.ShiftRight(v, s));
        }

        // DivRemUInt64 & DivRem across all paths (64-bit, 128-bit, cmp < 0, cmp == 0, multi-limb)
        (UInt256 Dvd, UInt256 Dvr)[] divCases =
        [
            (new(100, 0, 0, 0), new(7, 0, 0, 0)),
            (new(0x1111_2222_3333_4444UL, 0x5555_6666_7777_8888UL, 0x9999_AAAA_BBBB_CCCCUL, 0xDDDD_EEEE_FFFF_0001UL), new(0x1234_5678_9ABC_DEF1UL, 0, 0, 0)),
            (new(ulong.MaxValue, 0x1234_5678_9ABC_DEF0UL, 0, 0), new(3, 1, 0, 0)),
            (new(1, 2, 3, 0), new(1, 2, 4, 0)),
            (new(0xAAAA, 0xBBBB, 0xCCCC, 0xDDDD), new(0xAAAA, 0xBBBB, 0xCCCC, 0xDDDD)),
            (new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue), new(1, 1, 0, 0)),
            (new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue), new(5, 0, 1, 0)),
            (new(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue), new(5, 0, 0, 1)),
            (new(0xFEDC_BA98_7654_3210UL, 0x1122_3344_5566_7788UL, 0x99AA_BBCC_DDEE_FF11UL, 0x0123_4567_89AB_CDEFUL),
             new(0x0001_0002_0003_0004UL, 0x0005_0006_0007_0008UL, 0x0009_000A_000B_000CUL, 0x0000_0000_0000_0010UL)),
        ];

        foreach (var (dvd, dvr) in divCases)
        {
            var (q, r) = UInt256.DivRem(dvd, dvr);
            BigInteger eq = BigInteger.DivRem(ToBig(dvd), ToBig(dvr), out BigInteger er);
            Assert.Equal(eq, ToBig(q));
            Assert.Equal(er, ToBig(r));
        }

        // Digits binary search across 1..78
        Assert.Equal(1, UInt256.Digits(UInt256.Zero));
        Assert.Equal(1, UInt256.Digits(UInt256.One));
        Assert.Equal(39, UInt256.Digits(new UInt256(UInt128.MaxValue)));
        for (int p = 39; p <= 77; p++)
        {
            UInt256 pow = UInt256.Pow10[p];
            Assert.Equal(p + 1, UInt256.Digits(pow));
            Assert.Equal(p, UInt256.Digits(pow - UInt256.One));
        }
        Assert.Equal(78, UInt256.Digits(new UInt256(ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue)));
    }
}
