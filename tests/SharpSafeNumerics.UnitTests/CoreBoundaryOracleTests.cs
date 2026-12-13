// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using System.Runtime.Intrinsics;
using Xunit;

namespace SharpSafeNumerics.UnitTests;

/// <summary>Independent boundary checks for the RC1 arithmetic and encoding contracts.</summary>
public sealed class CoreBoundaryOracleTests
{
    [Fact]
    public void WideScaleAndZeroCancellationProduceCanonicalFractions()
    {
        var errors = new ArithmeticError[2];
        var wide = new Rational128[2];
        var narrow = new Rational64[2];
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryScaleBatch(
            new[] { Rational64.Create(-1, 3).Value, Rational64.One }, -3, narrow, errors));
        Assert.Equal(Rational64.One, narrow[0]);
        Assert.Equal(Rational64.FromInt64(-3), narrow[1]);
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryScaleBatch(
            new[] { Rational128.Create(-1, 3).Value, Rational128.One }, -3, wide, errors));
        Assert.Equal(Rational128.One, wide[0]);
        Assert.Equal(Rational128.FromInt128(-3), wide[1]);
        var small = new Rational<int>[2];
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddSameDenominatorBatch(
            new[] { -1, 3 }, new[] { 1, -3 }, 19, small, errors));
        Assert.All(small, x => Assert.Equal(Rational<int>.Zero, x));
        Assert.Equal(ArithmeticError.None, SafeInteger.TryClamp(7, 4, 4, out int clamped));
        Assert.Equal(4, clamped);
        Assert.Equal(Rational64.One, Rational64.Clamp(Rational64.Zero, Rational64.One, Rational64.One).Value);
    }

    [Fact]
    public void LargeFixedFractionsUseTheFinestRepresentableDecimalScale()
    {
        // For ten integral digits beginning with 1 or 2, exactly 19 fractional digits fit.
        foreach (long whole in new long[] { 1000000000, 2147483647, -1000000000 })
        foreach (long fraction in new long[] { 1, 3, 7, 4096, 12288 })
        {
            long raw = (whole << 32) + Math.Sign(whole) * fraction;
            decimal expected = whole + Math.Sign(whole) * decimal.Round(fraction / 4294967296m, 19, MidpointRounding.ToEven);
            Assert.Equal(expected, SafeFixed.ToDecimal(Fixed64.FromRaw(raw), FixedRounding.ToEven).Value);
        }
    }


    [Fact]
    public void RationalRoundingAtDecimalMaximumDistinguishesCarryFromTruncation()
    {
        Int128 limit = (Int128.One << 96) - 1;
        foreach (int sign in new[] { -1, 1 })
        {
            var r = Rational<Int128>.Create(sign * (limit * 3 + 1), 3).Value;
            Assert.Equal(sign * decimal.MaxValue, r.ToDecimal(FixedRounding.ToEven).Value);
            Assert.Equal(sign < 0 ? ArithmeticError.Underflow : ArithmeticError.Overflow,
                r.ToDecimal(FixedRounding.AwayFromZero).Error);
            var tie = Rational<Int128>.Create(sign * (limit * 2 - 1), 2).Value;
            Assert.Equal(sign * (decimal.MaxValue - 1), tie.ToDecimal(FixedRounding.ToEven).Value);
        }
        Assert.Equal(default, Rational<short>.Zero);
        Assert.Equal(default, Rational<short>.One);
        Assert.Equal(default, Rational<short>.FromInteger(5));
        Assert.False(Rational<short>.TryParse("1".AsSpan(), out _));
        Assert.Equal(Rational64.Create(-3, 2).Value, Rational64.FromFixed64(Fixed64.FromRaw(-3L << 31)).Value);
        Assert.Equal(Rational64.Create(3, 2).Value, Rational64.FromFixed64(Fixed64.FromRaw(3L << 31)).Value);
    }

    [Fact]
    public void TextConversionKeepsStickyDigitsAndRejectsInvalidInputs()
    {
        const string halfTick = "0.000000000116415321826934814453125";
        Assert.Equal(0, SafeFixed.Parse(halfTick, FixedRounding.ToEven).Value.RawValue);
        Assert.Equal(1, SafeFixed.Parse(halfTick + "0001", FixedRounding.ToEven).Value.RawValue);
        Assert.False(SafeFixed.Parse("10000000000").IsSuccess);
        Assert.False(SafeFixed.Parse("4294967296").IsSuccess);
        Assert.False(SafeFixed.Parse("1.").IsSuccess);
        Assert.True(Fixed64.FromRaw(1L << 32).TryFormat(new char[1], out int length));
        Assert.Equal(1, length);
        CheckParser<Fixed64>();
        CheckParser<Rational<int>>();
        CheckParser<Rational64>();
        CheckParser<Rational128>();

        static void CheckParser<T>() where T : IParsable<T>
        {
            Assert.False(T.TryParse(null, null, out _));
            Assert.True(T.TryParse("1", null, out _));
        }
    }

    [Fact]
    public void JsonErrorsIdentifyTheAffectedDomain()
    {
        CheckDomain<Rational<int>>("Rational<Int32>");
        CheckDomain<Rational64>("Rational64");
        CheckDomain<Rational128>("Rational128");
        Assert.Contains("Fixed64", Assert.Throws<System.Text.Json.JsonException>(
            () => System.Text.Json.JsonSerializer.Deserialize<Fixed64>("true")).Message);
        Assert.Contains("Fixed64", Assert.Throws<System.Text.Json.JsonException>(
            () => System.Text.Json.JsonSerializer.Deserialize<Fixed64>("0.1")).Message);

        static void CheckDomain<T>(string name) where T : struct
        {
            foreach (string json in new[] { "true", "\"1/0\"" })
                Assert.Contains(name, Assert.Throws<System.Text.Json.JsonException>(
                    () => System.Text.Json.JsonSerializer.Deserialize<T>(json)).Message);
            Assert.Contains(name, Assert.Throws<System.Text.Json.JsonException>(
                () => System.Text.Json.JsonSerializer.Serialize(default(T))).Message);
            Assert.Contains(name, Assert.Throws<System.Text.Json.JsonException>(
                () => System.Text.Json.JsonSerializer.Deserialize<Dictionary<T, int>>("{\"1/0\":1}")).Message);
            Assert.Contains(name, Assert.Throws<System.Text.Json.JsonException>(
                () => System.Text.Json.JsonSerializer.Serialize(new Dictionary<T, int> { [default] = 1 })).Message);
        }
    }

    [Fact]
    public void UnsignedBatchesReportExactWidthAtFullVectorBoundaries()
    {
        foreach (int size in new[] { 1, 2, 4, 6, 8 })
        {
            int width = size >= 4 && Vector256.IsHardwareAccelerated ? 256 :
                size >= 2 && Vector128.IsHardwareAccelerated ? 128 : 0;
            var left = Enumerable.Repeat(5UL, size).ToArray();
            var right = Enumerable.Repeat(7UL, size).ToArray();
            var values = new ulong[size];
            var errors = new ArithmeticError[size];
            Assert.Equal(width, SafeInteger.AddBatch(left, right, values, errors).VectorWidthUsed);
            Assert.All(values, v => Assert.Equal(12UL, v));
            Assert.Equal(width, SafeInteger.SubtractBatch(left, right, values, errors).VectorWidthUsed);
            Assert.All(values, v => Assert.Equal(0UL, v));
            Assert.All(errors, e => Assert.Equal(ArithmeticError.Underflow, e));
        }
    }


    [Fact]
    public void RationalBatchesReportWidestLoopAndClearInvalidLanes()
    {
        Assert.Equal(Vector256.IsHardwareAccelerated ? 256 : Vector128.IsHardwareAccelerated ? 128 : 0,
            SafeRational.BatchVectorWidth);
        foreach (int size in new[] { 1, 2, 3, 4, 6, 7 })
        {
            int width = size >= 4 && Vector256.IsHardwareAccelerated ? 256 :
                size >= 2 && Vector128.IsHardwareAccelerated ? 128 : 0;
            var left = Enumerable.Repeat(Rational<int>.Create(2, 3).Value, size).ToArray();
            var right = Enumerable.Repeat(Rational<int>.Create(-4, 5).Value, size).ToArray();
            var values = new Rational<int>[size];
            var errors = new ArithmeticError[size];
            Assert.Equal(width, SafeRational.AddBatch(left, right, values, errors).VectorWidthUsed);
            Assert.All(values, x => Assert.Equal(Rational<int>.Create(-2, 15).Value, x));
            Assert.Equal(width, SafeRational.DivideBatch(left, right, values, errors).VectorWidthUsed);
            Assert.All(values, x => Assert.Equal(Rational<int>.Create(-5, 6).Value, x));
            int[] nums = Enumerable.Repeat(-3, size).ToArray();
            Assert.Equal(BatchArithmeticError.None,
                SafeRational.TrySameDenominatorBatchInt32Core(nums, nums, -9, values, errors, false, out int used));
            Assert.Equal(width, used);
            Assert.All(values, x => Assert.Equal(left[0], x));

            Array.Clear(left);
            // A fresh sentinel per operation exposes skipped writes even in the 128-bit tail.
            for (int op = 0; op < 3; op++)
            {
                Array.Fill(values, Rational<int>.One);
                Array.Clear(errors);
                var result = op switch
                {
                    0 => SafeRational.MultiplyBatch(left, right, values, errors),
                    1 => SafeRational.DivideBatch(left, right, values, errors),
                    _ => SafeRational.ScaleBatch(left, -3, values, errors)
                };
                Assert.Equal(width, result.VectorWidthUsed);
                Assert.All(values, x => Assert.Equal(default, x));
                Assert.All(errors, x => Assert.NotEqual(ArithmeticError.None, x));
            }
        }
    }

    [Fact]
    public void RationalDecimalPrecisionFallsBackOnlyWhenCoefficientDoesNotFit()
    {
        foreach (int sign in new[] { -1, 1 })
        {
            // 29 significant digits beginning with 9 exceed the 96-bit coefficient limit.
            var r = Rational<Int128>.Create(29 * sign, 3).Value;
            Assert.Equal(sign * 9.666666666666666666666666667m, r.ToDecimal(FixedRounding.ToEven).Value);
            Assert.Equal(sign * 9.666666666666666666666666666m, r.ToDecimal(FixedRounding.ToZero).Value);
            Assert.Equal(sign * 9.666666666666666666666666667m, r.ToDecimal(FixedRounding.AwayFromZero).Value);
            var large = Rational<Int128>.Create(((Int128)1 << 95) * sign + sign, 1).Value;
            Assert.Equal(sign * 39614081257132168796771975169m, large.ToDecimal().Value);
            var tiny = Rational<Int128>.Create(sign, (Int128)1 << 80).Value;
            Assert.Equal(sign * 0.0000000000000000000000008272m, tiny.ToDecimal(FixedRounding.ToEven).Value);
        }
    }


    [Fact]
    public void FixedDomainRetainsAsymmetricBoundsAndDefaults()
    {
        var domain = new BoundedFixedAttribute(13, -91, 107);
        Assert.Equal(13, domain.FractionalBits);
        Assert.Equal(-91, domain.MinimumRaw);
        Assert.Equal(107, domain.MaximumRaw);
        Assert.Equal(ArithmeticPolicy.Reject, domain.OverflowPolicy);
        Assert.Equal(DefaultValuePolicy.Invalid, domain.DefaultPolicy);
        Assert.Equal(IntegerEndianness.LittleEndian, domain.Endianness);
        Assert.False(domain.WrapWithinDomain);
        Assert.False(domain.GenerateJsonConverter);
        Assert.Null(domain.Unit);
    }

    [Fact]
    public void DecimalConversionRoundsBothSidesOfHalfAndBothTieParities()
    {
        // A binary tick cannot be represented exactly at decimal scale 28.
        // Round the unbounded integer ratio once before comparing coefficients.
        BigInteger scale = BigInteger.Pow(10, 28);
        for (int raw = -64; raw <= 64; raw++)
        {
            var result = SafeFixed.ToDecimal(Fixed64.FromRaw(raw), FixedRounding.ToEven);
            Assert.True(result.IsSuccess);
            Assert.Equal((decimal)Nearest(raw * scale, BigInteger.One << 32) / (decimal)scale, result.Value);
            decimal input = raw / 10000000000m;
            Assert.Equal((long)Nearest((BigInteger)raw << 32, 10000000000),
                SafeFixed.FromDecimal(input, FixedRounding.ToEven).Value.RawValue);
        }

        static BigInteger Nearest(BigInteger numerator, BigInteger denominator)
        {
            var q = BigInteger.DivRem(BigInteger.Abs(numerator), denominator, out var rem);
            int side = (rem << 1).CompareTo(denominator);
            return numerator.Sign * (side > 0 || side == 0 && !q.IsEven ? q + 1 : q);
        }
    }

    [Fact]
    public void WideLimbBoundariesPreserveOrderCarryBorrowAndDivision()
    {
        BigInteger mask = (BigInteger.One << 256) - 1;
        BigInteger[] cases = [0, 1, 2, 3, ulong.MaxValue, BigInteger.One << 64,
            (BigInteger.One << 128) - 1, BigInteger.One << 128, BigInteger.One << 192,
            (BigInteger.One << 255) + 17, mask - 1, mask];
        foreach (var x in cases)
        {
            var a = Pack(x);
            Assert.Equal(x.GetBitLength(), a.BitLength);
            Assert.Equal(!x.IsEven, a.IsOdd);
            Assert.Equal(x.IsZero, a.IsZero);
            Assert.Equal(x < (BigInteger.One << 128), a.FitsUInt128);
            foreach (int shift in new[] { 0, 1, 63, 64, 65, 127, 128, 129, 191, 192, 193, 255 })
                Assert.Equal(Pack((x << shift) & mask), CoreUInt256.ShiftLeft(a, shift));
            foreach (var y in cases)
            {
                var b = Pack(y);
                Assert.Equal(x == y, a.Equals((object)b));
                Assert.Equal(x != y, a != b);
                Assert.Equal(x < y, a < b);
                Assert.Equal(x > y, a > b);
                Assert.Equal(x >= y, a >= b);
                Assert.Equal(x <= y, a <= b);
                Assert.Equal(Pack((x + y) & mask), a + b);
                Assert.Equal(Pack((x - y) & mask), a - b);
                if (y.IsZero) continue;
                var (q, r) = CoreUInt256.DivRem(a, b);
                Assert.Equal(Pack(x / y), q);
                Assert.Equal(Pack(x % y), r);
            }
        }

        static CoreUInt256 Pack(BigInteger n) => new((ulong)(n & ulong.MaxValue),
            (ulong)((n >> 64) & ulong.MaxValue), (ulong)((n >> 128) & ulong.MaxValue), (ulong)(n >> 192));
    }

    [Fact]
    public void RationalWireAndTextBoundariesPreserveNormalizedValues()
    {
        var value = Rational<Int128>.Create(-17, 23).Value;
        foreach (var order in new[] { IntegerEndianness.LittleEndian, IntegerEndianness.BigEndian })
        {
            byte[] bytes = new byte[32];
            Assert.True(value.TryWrite(bytes, order, out int written));
            Assert.Equal(32, written);
            Assert.True(Rational<Int128>.TryRead(bytes, order, out var decoded));
            Assert.Equal(value, decoded);
            Array.Clear(bytes, 16, 16);
            Assert.False(Rational<Int128>.TryRead(bytes, order, out _));
        }
        Assert.False(value.TryFormat(new char[5], out int count));
        Assert.Equal(0, count);
        foreach (string bad in new[] { "", "-", "+", "/", "1/", "/1", "1/+", "1/-", "340282366920938463463374607431768211456" })
            Assert.False(Rational<Int128>.TryParse(bad.AsSpan(), out _));
        Assert.False(Rational<Int128>.TryParse(new byte[] { 128 }, out _));
        Assert.False(Rational<Int128>.TryParse(new byte[129], out _));
    }

    [Fact]
    public void CommonDenominatorReductionPrecedesRangeChecksAcrossChunks()
    {
        // Include a full chunk and a tail with cancellation, signed overflow and exact reduction.
        long[] inputs = [long.MinValue, long.MaxValue, -9, 0, 9, 1, -1, 4];
        long[] left = Enumerable.Range(0, 521).Select(i => inputs[i % 8]).ToArray();
        long[] right = Enumerable.Range(0, 521).Select(i => inputs[i / 8 % 8]).ToArray();
        foreach (long denominator in new long[] { 1, -1, 2, -6, long.MinValue, long.MaxValue })
        foreach (bool subtract in new[] { false, true })
        {
            var values = Enumerable.Repeat(Rational64.One, left.Length).ToArray();
            var errors = new ArithmeticError[left.Length];
            var status = subtract
                ? SafeRational.TrySubtractSameDenominatorBatch(left, right, denominator, values, errors)
                : SafeRational.TryAddSameDenominatorBatch(left, right, denominator, values, errors);
            Assert.Equal(BatchArithmeticError.None, status);
            for (int i = 0; i < left.Length; i++)
            {
                BigInteger n = (BigInteger)left[i] + (subtract ? -(BigInteger)right[i] : right[i]);
                BigInteger d = denominator;
                var gcd = BigInteger.GreatestCommonDivisor(n, d) * d.Sign;
                n /= gcd;
                d /= gcd;
                if (d > long.MaxValue || n > long.MaxValue || n < long.MinValue)
                {
                    Assert.NotEqual(ArithmeticError.None, errors[i]);
                    Assert.Equal(default, values[i]);
                    continue;
                }
                Assert.Equal(ArithmeticError.None, errors[i]);
                Assert.Equal((long)n, values[i].Numerator);
                Assert.Equal((long)d, values[i].Denominator);
            }
        }
    }
}
