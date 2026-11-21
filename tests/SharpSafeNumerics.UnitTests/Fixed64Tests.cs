// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using Xunit;
namespace SharpSafeNumerics.UnitTests;

public sealed class Fixed64Tests
{
    [Fact]
    public void HalfTiesAndInvalidModes()
    {
        foreach (long sign in new long[] { -1, 1 })
        {
            Assert.Equal(0, SafeFixed.FromRatio(sign, 1L << 33, FixedRounding.ToEven).Value.RawValue);
            Assert.Equal(sign, SafeFixed.FromRatio(sign, 1L << 33, FixedRounding.AwayFromZero).Value.RawValue);
            Assert.Equal(ArithmeticError.Inexact, SafeFixed.FromRatio(sign, 1L << 33).Error);
        }
        for (int mode = 6; mode <= 255; mode++)
        {
            Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Divide(default, default, (FixedRounding)mode).Error);
            Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Multiply(default, default, (FixedRounding)mode).Error);
            Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.FromRatio(0, 0, (FixedRounding)mode).Error);
        }
    }

    [Fact]
    public void EndpointsAndClearedFailures()
    {
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.FromInt64(1L << 31).Error);
        Assert.Equal(long.MinValue, SafeFixed.FromInt64(-(1L << 31)).Value.RawValue);
        var max = Fixed64.FromRaw(long.MaxValue);
        var min = Fixed64.FromRaw(long.MinValue);
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.Add(max, Fixed64.FromRaw(1)).Error);
        Assert.Equal(ArithmeticError.Underflow, SafeFixed.Subtract(min, Fixed64.FromRaw(1)).Error);
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.Negate(min).Error);
        var failure = SafeFixed.Divide(max, default);
        Assert.Equal(ArithmeticError.DivideByZero, failure.Error);
        Assert.False(failure.TryGetValue(out var cleared));
        Assert.Equal(0, cleared.RawValue);
        Assert.Equal(default, SafeFixed.Add(default, default).Value);
    }

    [Fact]
    public void IndependentlyExpectedSignedRoundingTables()
    {
        // Entries follow Exact, ToEven, ToZero, Floor, Ceiling, AwayFromZero.
        long?[][] expected = [[null, 0, 0, 0, 1, 1], [null, 0, 0, -1, 0, -1],
            [null, 1, 1, 1, 2, 2], [null, -1, -1, -2, -1, -2],
            [null, 2, 1, 1, 2, 2], [null, -2, -1, -2, -1, -2]];
        long[] numerator = [1, -1, 5, -5, 3, -3];
        long[] denominator = [2L << 32, 2L << 32, 4L << 32, 4L << 32, 2L << 32, 2L << 32];
        for (int row = 0; row < numerator.Length; row++)
        for (int column = 0; column < 6; column++)
        foreach (long denominatorSign in new long[] { -1, 1 })
        {
            var result = SafeFixed.FromRatio(numerator[row] * denominatorSign, denominator[row] * denominatorSign, (FixedRounding)column);
            if (expected[row][column] is long raw) Assert.Equal(raw, result.Value.RawValue);
            else { Assert.Equal(ArithmeticError.Inexact, result.Error); AssertCleared(result); }
        }
        var maximum = Fixed64.FromRaw(long.MaxValue);
        Assert.Equal(ArithmeticError.Inexact, SafeFixed.Multiply(maximum, maximum).Error);
        // (2^63-1)*2^32/(2^32-1) lies above max; directed rounding cannot hide the carry.
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.Divide(maximum, Fixed64.FromRaw((1L << 32) - 1), FixedRounding.ToZero).Error);
        // Independent algebra: (max - (2^31-1))*(2^32+1)/2^32 = max + 1/2.
        var factor = Fixed64.FromRaw((1L << 32) + 1);
        var positive = Fixed64.FromRaw(long.MaxValue - ((1L << 31) - 1));
        Assert.Equal(long.MaxValue, SafeFixed.Multiply(positive, factor, FixedRounding.ToZero).Value.RawValue);
        Assert.Equal(long.MaxValue, SafeFixed.Multiply(positive, factor, FixedRounding.Floor).Value.RawValue);
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.Multiply(positive, factor, FixedRounding.ToEven).Error);
        // The negative product is min - 1/2 - 2^-32; truncation admits min, floor carries out.
        var negative = Fixed64.FromRaw(long.MinValue + ((1L << 31) - 1));
        Assert.Equal(long.MinValue, SafeFixed.Multiply(negative, factor, FixedRounding.ToZero).Value.RawValue);
        Assert.Equal(long.MinValue, SafeFixed.Multiply(negative, factor, FixedRounding.Ceiling).Value.RawValue);
        Assert.Equal(ArithmeticError.Underflow, SafeFixed.Multiply(negative, factor, FixedRounding.Floor).Error);
    }

    [Fact]
    public void BoundaryMatrixAndRoundingCarries()
    {
        long[] raw = [long.MinValue, long.MinValue + 1, -(1L << 32), -3, -1, 0, 1, 3, 1L << 32, long.MaxValue - 1, long.MaxValue];
        foreach (long a in raw)
        foreach (long b in raw)
        {
            var left = Fixed64.FromRaw(a);
            var right = Fixed64.FromRaw(b);
            Check(SafeFixed.Add(left, right), (BigInteger)a + b, 1, FixedRounding.Exact);
            Check(SafeFixed.Subtract(left, right), (BigInteger)a - b, 1, FixedRounding.Exact);
            Check(SafeFixed.Negate(left), -(BigInteger)a, 1, FixedRounding.Exact);
            foreach (FixedRounding mode in Enum.GetValues<FixedRounding>())
            {
                Check(SafeFixed.Multiply(left, right, mode), (BigInteger)a * b, BigInteger.One << 32, mode);
                Check(SafeFixed.Divide(left, right, mode), (BigInteger)a << 32, b, mode);
                Check(SafeFixed.FromRatio(a, b, mode), (BigInteger)a << 32, b, mode);
            }
        }
        foreach (long sign in new long[] { -1, 1 })
        {
            Assert.Equal(sign * 2, SafeFixed.FromRatio(sign * 3, 1L << 33, FixedRounding.ToEven).Value.RawValue);
            Assert.Equal(sign * 2, SafeFixed.FromRatio(sign * 5, 1L << 33, FixedRounding.ToEven).Value.RawValue);
        }
        Assert.True(Fixed64.FromRaw(1).Equals((object)Fixed64.FromRaw(1)));
        Assert.False(Fixed64.FromRaw(1).Equals(null));
        Assert.False(Fixed64.FromRaw(1).Equals((object)Fixed64.FromRaw(2)));
        Assert.Equal(1L.GetHashCode(), Fixed64.FromRaw(1).GetHashCode());
        var lo = Fixed64.FromRaw(long.MinValue);
        var zero = default(Fixed64);
        var hi = Fixed64.FromRaw(long.MaxValue);
        Assert.True(lo < zero && zero < hi && lo <= Fixed64.FromRaw(long.MinValue) && hi >= Fixed64.FromRaw(long.MaxValue));
        Assert.True(lo <= zero && hi >= zero);
        Assert.True(hi > zero && zero > lo && lo != hi && zero == Fixed64.FromRaw(0));
        Assert.False(hi < lo || lo > hi || lo == hi || zero != default);
        Assert.True(lo.CompareTo(zero) < 0 && hi.CompareTo(zero) > 0 && zero.CompareTo(default) == 0);
    }

    [Fact]
    public void RationalOracleSeed731927()
    {
        var random = new Random(731927);
        for (int i = 0; i < 6000; i++)
        {
            long a = random.NextInt64(long.MinValue, long.MaxValue);
            long b = random.NextInt64(long.MinValue, long.MaxValue);
            foreach (FixedRounding mode in Enum.GetValues<FixedRounding>())
            {
                Check(SafeFixed.Multiply(Fixed64.FromRaw(a), Fixed64.FromRaw(b), mode), (BigInteger)a * b, BigInteger.One << 32, mode);
                if (b != 0) Check(SafeFixed.Divide(Fixed64.FromRaw(a), Fixed64.FromRaw(b), mode), (BigInteger)a << 32, b, mode);
                Check(SafeFixed.FromRatio(a, b, mode), (BigInteger)a << 32, b, mode);
            }
        }
    }

    [Fact]
    public void WarmArithmeticDoesNotAllocate()
    {
        var a = Fixed64.FromRaw(1234567);
        var b = Fixed64.FromRaw(9876543);
        long total = 0;
        for (int i = 0; i < 10000; i++) total ^= SafeFixed.Multiply(a, b, FixedRounding.ToEven).Value.RawValue;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++)
        {
            total ^= SafeFixed.Multiply(a, b, FixedRounding.ToEven).Value.RawValue;
            total ^= SafeFixed.Divide(a, b, FixedRounding.ToEven).Value.RawValue;
            total ^= SafeFixed.Add(a, b).Value.RawValue;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(total);
        Assert.Equal(0, allocated);
    }

    private static void AssertCleared(NumericResult<Fixed64> result)
    {
        Assert.False(result.TryGetValue(out var clear));
        Assert.Equal(0, clear.RawValue);
    }

    private static void Check(NumericResult<Fixed64> actual, BigInteger numerator, BigInteger denominator, FixedRounding mode)
    {
        if (denominator.IsZero) { Assert.Equal(ArithmeticError.DivideByZero, actual.Error); AssertCleared(actual); return; }
        if (denominator.Sign < 0) { numerator = -numerator; denominator = -denominator; }
        BigInteger q = BigInteger.DivRem(numerator, denominator, out var rem);
        if (!rem.IsZero)
        {
            if (mode == FixedRounding.Exact) { Assert.Equal(ArithmeticError.Inexact, actual.Error); AssertCleared(actual); return; }
            bool increment = mode switch
            {
                FixedRounding.AwayFromZero => true,
                FixedRounding.Floor => numerator.Sign < 0,
                FixedRounding.Ceiling => numerator.Sign > 0,
                FixedRounding.ToEven => BigInteger.Abs(rem) * 2 > denominator || (BigInteger.Abs(rem) * 2 == denominator && !q.IsEven),
                _ => false
            };
            if (increment) q += numerator.Sign;
        }
        if (q > long.MaxValue) Assert.Equal(ArithmeticError.Overflow, actual.Error);
        else if (q < long.MinValue) Assert.Equal(ArithmeticError.Underflow, actual.Error);
        else { Assert.True(actual.IsSuccess); Assert.Equal((long)q, actual.Value.RawValue); }
        if (!actual.IsSuccess) AssertCleared(actual);
    }

    [Fact]
    public void Formatting_and_parsing_round_trip_exact_values_and_handle_rounding()
    {
        Assert.Equal("0", Fixed64.FromRaw(0).ToString());
        Assert.Equal("1", SafeFixed.FromInt64(1).Value.ToString());
        Assert.Equal("-2147483648", Fixed64.FromRaw(long.MinValue).ToString());
        Assert.Equal("0.5", Fixed64.FromRaw(1L << 31).ToString());
        Assert.Equal("-0.0625", Fixed64.FromRaw(-(1L << 28)).ToString());
        Assert.Equal("0.00000000023283064365386962890625", Fixed64.FromRaw(1).ToString());
        Assert.Equal("-0.00000000023283064365386962890625", Fixed64.FromRaw(-1).ToString());

        long[] vectors = [long.MinValue, long.MinValue + 1, -(1L << 32) - 1, -1, 0, 1, 1L << 31, (1L << 32) + 3, long.MaxValue - 1, long.MaxValue];
        Span<char> buf = stackalloc char[45];
        foreach (long raw in vectors)
        {
            var value = Fixed64.FromRaw(raw);
            Assert.True(value.TryFormat(buf, out int written));
            Assert.Equal(value.ToString(), new string(buf[..written]));
            Assert.True(Fixed64.TryParse(buf[..written], out var roundTripped));
            Assert.Equal(value, roundTripped);
            Assert.Equal(value, ParseGeneric<Fixed64>(buf[..written]));
        }

        // Exact rejects non-dyadic decimal 0.1; rounding modes admit nearest Q32.32 neighbors.
        Assert.Equal(ArithmeticError.Inexact, SafeFixed.Parse("0.1", FixedRounding.Exact).Error);
        Assert.False(Fixed64.TryParse("0.1", out _));
        var tenthFloor = SafeFixed.Parse("0.1", FixedRounding.Floor).Value;
        var tenthCeil = SafeFixed.Parse("0.1", FixedRounding.Ceiling).Value;
        Assert.Equal(tenthFloor.RawValue + 1, tenthCeil.RawValue);
        Assert.Equal(SafeFixed.FromRatio(1, 10, FixedRounding.ToEven).Value, SafeFixed.Parse("0.1", FixedRounding.ToEven).Value);

        // Endpoint rounding with >33 digits (sticky bit).
        Assert.Equal(long.MinValue, SafeFixed.Parse("-2147483648.0000000000000000000000000000000001", FixedRounding.ToZero).Value.RawValue);
        Assert.Equal(ArithmeticError.Underflow, SafeFixed.Parse("-2147483648.0000000000000000000000000000000001", FixedRounding.Floor).Error);
        Assert.Equal(ArithmeticError.Inexact, SafeFixed.Parse("99999999999999999.1", FixedRounding.Exact).Error);
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.Parse("99999999999999999.1", FixedRounding.ToZero).Error);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Parse("", FixedRounding.Exact).Error);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Parse("1.", FixedRounding.Exact).Error);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Parse(".5", FixedRounding.Exact).Error);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Parse(" 1", FixedRounding.Exact).Error);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Parse("1", (FixedRounding)99).Error);

        // Short format buffer fails cleanly.
        Assert.False(Fixed64.FromRaw(1).TryFormat(buf[..5], out int shortWritten));
        Assert.Equal(0, shortWritten);
    }

    [Fact]
    public void Binary_codec_round_trips_both_endiannesses_and_rejects_invalid_inputs()
    {
        var value = Fixed64.FromRaw(0x0123456789ABCDEF);
        Span<byte> le = stackalloc byte[8], be = stackalloc byte[8];
        Assert.True(value.TryWrite(le, IntegerEndianness.LittleEndian, out int leLen) && leLen == 8);
        Assert.True(value.TryWrite(be, IntegerEndianness.BigEndian, out int beLen) && beLen == 8);
        Assert.Equal(0xEF, le[0]);
        Assert.Equal(0x01, be[0]);
        Assert.True(Fixed64.TryRead(le, IntegerEndianness.LittleEndian, out var fromLe) && fromLe == value);
        Assert.True(Fixed64.TryRead(be, IntegerEndianness.BigEndian, out var fromBe) && fromBe == value);
        Assert.False(Fixed64.TryRead(le[..7], IntegerEndianness.LittleEndian, out _));
        Assert.False(Fixed64.TryRead(le, (IntegerEndianness)9, out _));
        Assert.False(value.TryWrite(le[..7], IntegerEndianness.LittleEndian, out _));
        Assert.False(value.TryWrite(le, (IntegerEndianness)9, out _));
    }

    [Fact]
    public void ToInt64_Abs_Sqrt_Min_Max_Clamp_and_Batch_match_oracles()
    {
        Assert.Equal(0L, SafeFixed.ToInt64(Fixed64.FromRaw(1L << 31), FixedRounding.ToEven).Value);
        Assert.Equal(2L, SafeFixed.ToInt64(Fixed64.FromRaw(3L << 31), FixedRounding.ToEven).Value);
        Assert.Equal(-2L, SafeFixed.ToInt64(Fixed64.FromRaw(-(3L << 31)), FixedRounding.ToEven).Value);
        Assert.Equal(ArithmeticError.Inexact, SafeFixed.ToInt64(Fixed64.FromRaw(1), FixedRounding.Exact).Error);
        Assert.Equal(-(1L << 31), SafeFixed.ToInt64(Fixed64.FromRaw(long.MinValue), FixedRounding.Exact).Value);

        Assert.Equal(ArithmeticError.Overflow, SafeFixed.Abs(Fixed64.FromRaw(long.MinValue)).Error);
        Assert.Equal(42L << 32, SafeFixed.Abs(SafeFixed.FromInt64(-42).Value).Value.RawValue);

        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Sqrt(Fixed64.FromRaw(-1)).Error);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Sqrt(default, (FixedRounding)9).Error);
        Assert.Equal(0L, SafeFixed.Sqrt(default).Value.RawValue);
        Assert.Equal(2L << 32, SafeFixed.Sqrt(SafeFixed.FromInt64(4).Value).Value.RawValue);
        Assert.Equal(1L << 31, SafeFixed.Sqrt(Fixed64.FromRaw(1L << 30)).Value.RawValue); // sqrt(0.25) = 0.5
        Assert.Equal(ArithmeticError.Inexact, SafeFixed.Sqrt(SafeFixed.FromInt64(2).Value, FixedRounding.Exact).Error);

        // BigInteger Sqrt oracle across all rounding modes.
        long[] sqrtInputs = [1, 2, 3, 4, 15, 16, 17, 1L << 32, 2L << 32, 3L << 32, long.MaxValue - 1, long.MaxValue];
        foreach (long raw in sqrtInputs)
        {
            BigInteger n = (BigInteger)raw << 32;
            BigInteger floorRoot = BigSqrt(n);
            bool exact = floorRoot * floorRoot == n;
            foreach (FixedRounding mode in Enum.GetValues<FixedRounding>())
            {
                var actual = SafeFixed.Sqrt(Fixed64.FromRaw(raw), mode);
                if (!exact && mode == FixedRounding.Exact)
                {
                    Assert.Equal(ArithmeticError.Inexact, actual.Error);
                }
                else
                {
                    BigInteger expected = floorRoot;
                    if (!exact && (mode is FixedRounding.Ceiling or FixedRounding.AwayFromZero ||
                                   (mode == FixedRounding.ToEven && n - floorRoot * floorRoot > floorRoot)))
                        expected += 1;
                    Assert.True(actual.IsSuccess);
                    Assert.Equal((long)expected, actual.Value.RawValue);
                }
            }
        }

        var lo = SafeFixed.FromInt64(-5).Value;
        var mid = SafeFixed.FromInt64(3).Value;
        var hi = SafeFixed.FromInt64(10).Value;
        Assert.Equal(lo, SafeFixed.Min(lo, hi));
        Assert.Equal(hi, SafeFixed.Max(lo, hi));
        Assert.Equal(lo, SafeFixed.Clamp(SafeFixed.FromInt64(-20).Value, lo, hi).Value);
        Assert.Equal(mid, SafeFixed.Clamp(mid, lo, hi).Value);
        Assert.Equal(hi, SafeFixed.Clamp(SafeFixed.FromInt64(20).Value, lo, hi).Value);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Clamp(mid, hi, lo).Error);

        Fixed64[] a = [Fixed64.FromRaw(long.MaxValue), lo, mid, hi];
        Fixed64[] b = [Fixed64.FromRaw(1), hi, lo, mid];
        Fixed64[] outVals = new Fixed64[4];
        ArithmeticError[] errs = new ArithmeticError[4];
        Assert.Equal(BatchArithmeticError.None, SafeFixed.TryAddBatch(a, b, outVals, errs));
        Assert.Equal(ArithmeticError.Overflow, errs[0]);
        Assert.Equal(ArithmeticError.None, errs[1]);
        Assert.Equal(SafeFixed.FromInt64(5).Value, outVals[1]);
        Assert.Equal(BatchArithmeticError.None, SafeFixed.TrySubtractBatch(a, b, outVals, errs));
        Assert.Equal(ArithmeticError.None, errs[0]);
        Assert.Equal(long.MaxValue - 1, outVals[0].RawValue);

        // Verify zero allocation for warmed TryFormat, Parse, and Sqrt.
        Span<char> fbuf = stackalloc char[45];
        for (int i = 0; i < 200; i++)
        {
            mid.TryFormat(fbuf, out _);
            _ = SafeFixed.Parse("12.345", FixedRounding.ToEven);
            _ = SafeFixed.Sqrt(hi, FixedRounding.ToEven);
        }
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            mid.TryFormat(fbuf, out _);
            _ = SafeFixed.Parse("12.345", FixedRounding.ToEven);
            _ = SafeFixed.Sqrt(hi, FixedRounding.ToEven);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - allocBefore);
    }

    private static T ParseGeneric<T>(ReadOnlySpan<char> s) where T : ISpanParsable<T> => T.Parse(s, null);

    private static BigInteger BigSqrt(BigInteger n)
    {
        if (n == 0) return 0;
        BigInteger x = BigInteger.One << ((int)(n.GetBitLength() + 1) / 2);
        while (true)
        {
            BigInteger y = (x + n / x) >> 1;
            if (y >= x) return x;
            x = y;
        }
    }
}



