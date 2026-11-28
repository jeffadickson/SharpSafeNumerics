// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using System.Text;
using System.Text.Json;
using SharpSafeNumerics;
using Xunit;

namespace SharpSafeNumerics.UnitTests;

public sealed class RationalTests
{
    private readonly record struct BigRat(BigInteger N, BigInteger D)
    {
        public static BigRat Create(BigInteger n, BigInteger d)
        {
            if (d == 0) throw new DivideByZeroException();
            if (n == 0) return new(0, 1);
            if (d < 0) { n = -n; d = -d; }
            var g = BigInteger.GreatestCommonDivisor(BigInteger.Abs(n), d);
            return new(n / g, d / g);
        }

        public static BigRat Add(BigRat a, BigRat b) => Create(a.N * b.D + b.N * a.D, a.D * b.D);
        public static BigRat Sub(BigRat a, BigRat b) => Create(a.N * b.D - b.N * a.D, a.D * b.D);
        public static BigRat Mul(BigRat a, BigRat b) => Create(a.N * b.N, a.D * b.D);
        public static BigRat Div(BigRat a, BigRat b) => Create(a.N * b.D, a.D * b.N);
        public static int Compare(BigRat a, BigRat b) => (a.N * b.D).CompareTo(b.N * a.D);
    }

    private static ArithmeticError ExpectedErrorForRange(BigRat r, BigInteger minN, BigInteger maxN, BigInteger maxD)
    {
        if (r.N > maxN) return ArithmeticError.Overflow;
        if (r.N < minN) return ArithmeticError.Underflow;
        if (r.D > maxD) return ArithmeticError.Overflow;
        return ArithmeticError.None;
    }

    [Fact]
    public void Default_is_invalid_and_fails_closed()
    {
        Rational<int> d32 = default;
        Rational64 d64 = default;
        Rational128 d128 = default;

        Assert.False(d32.IsValid);
        Assert.False(d64.IsValid);
        Assert.False(d128.IsValid);
        Assert.False(d32.TryGetComponents(out int n32, out int den32));
        Assert.Equal(0, n32);
        Assert.Equal(0, den32);
        Assert.False(d64.TryGetComponents(out long n64, out long den64));
        Assert.Equal(0L, n64);
        Assert.Equal(0L, den64);
        Assert.False(d128.TryGetComponents(out Int128 n128, out Int128 den128));
        Assert.Equal(Int128.Zero, n128);
        Assert.Equal(Int128.Zero, den128);

        Assert.Throws<InvalidOperationException>(() => d32.Numerator);
        Assert.Throws<InvalidOperationException>(() => d32.Denominator);
        Assert.Throws<InvalidOperationException>(() => d64.Numerator);
        Assert.Throws<InvalidOperationException>(() => d64.Denominator);
        Assert.Throws<InvalidOperationException>(() => d128.Numerator);
        Assert.Throws<InvalidOperationException>(() => d128.Denominator);

        Assert.Equal(ArithmeticError.Uninitialized, Rational64.Add(d64, Rational64.One).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational64.Subtract(Rational64.One, d64).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational64.Multiply(d64, Rational64.Zero).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational64.Divide(Rational64.One, d64).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational64.Negate(d64).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational64.Abs(d64).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational64.Reciprocal(d64).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational64.Pow(d64, 0).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational64.Clamp(d64, Rational64.Zero, Rational64.One).Error);
        Assert.Equal(ArithmeticError.Uninitialized, d64.ToDecimal().Error);
        Assert.Equal(ArithmeticError.Uninitialized, d64.ToFixed64().Error);
        Assert.Equal(ArithmeticError.Uninitialized, d64.ToInt64().Error);
        Assert.Throws<InvalidOperationException>(() => d64.ToDouble());
        Assert.Equal("<invalid>", d64.ToString());

        Span<byte> buf = stackalloc byte[32];
        Assert.False(d64.TryWrite(buf, IntegerEndianness.BigEndian, out int bw));
        Assert.Equal(0, bw);
        Assert.False(d128.TryWrite(buf, IntegerEndianness.LittleEndian, out bw));
        Assert.Equal(0, bw);
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(d64));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(d128));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(d32));
    }

    [Fact]
    public void Normalization_and_boundary_creation_match_rules()
    {
        Assert.Equal(ArithmeticError.DivideByZero, Rational64.TryCreate(5, 0, out _));
        Assert.Equal(ArithmeticError.DivideByZero, Rational128.TryCreate(0, 0, out _));

        // Zero canonicalizes to 0/1 regardless of denominator sign or magnitude
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(0, -999, out var z));
        Assert.True(z.TryGetComponents(out long zn, out long zd) && zn == 0 && zd == 1);
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(0, long.MinValue, out z));
        Assert.Equal(Rational64.Zero, z);

        // Negative denominator flips sign and reduces by GCD
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(12, -18, out var r));
        Assert.True(r.TryGetComponents(out long rn, out long rd) && rn == -2 && rd == 3);

        // MinValue edge cases
        Assert.Equal(ArithmeticError.Overflow, Rational<int>.TryCreate(int.MinValue, -1, out _));
        Assert.Equal(ArithmeticError.Overflow, Rational<int>.TryCreate(1, int.MinValue, out _));
        Assert.Equal(ArithmeticError.None, Rational<int>.TryCreate(int.MinValue, 2, out var halfMin));
        Assert.Equal(-(1 << 30), halfMin.Numerator);
        Assert.Equal(1, halfMin.Denominator);
        Assert.Equal(ArithmeticError.None, Rational<int>.TryCreate(2, int.MinValue, out var invHalfMin));
        Assert.Equal(-1, invHalfMin.Numerator);
        Assert.Equal(1 << 30, invHalfMin.Denominator);
        Assert.Equal(ArithmeticError.None, Rational<int>.TryCreate(int.MinValue, int.MinValue, out var one));
        Assert.Equal(Rational<int>.One, one);

        // Rational128 Int128.MinValue edge cases
        Assert.Equal(ArithmeticError.Overflow, Rational128.TryCreate(Int128.MinValue, -1, out _));
        Assert.Equal(ArithmeticError.Overflow, Rational128.TryCreate(1, Int128.MinValue, out _));
        Assert.Equal(ArithmeticError.None, Rational128.TryCreate(Int128.MinValue, 2, out var r128Half));
        Assert.Equal(Int128.MinValue / 2, r128Half.Numerator);
        Assert.Equal(Int128.One, r128Half.Denominator);

        // Unsupported backend (sbyte) fails closed
        Assert.False(Rational<sbyte>.IsSupportedBackend);
        Assert.Equal(0, Rational<sbyte>.SerializationWidth);
        Assert.Equal(ArithmeticError.OutOfRange, Rational<sbyte>.TryCreate(1, 2, out var unsupported));
        Assert.False(unsupported.IsValid);
    }

    [Fact]
    public void Exhaustive_small_grid_matches_BigInteger_oracle()
    {
        var values = new List<(Rational<int> r32, Rational64 r64, Rational128 r128, BigRat exact)>();
        for (int n = -5; n <= 5; n++)
        {
            for (int d = 1; d <= 5; d++)
            {
                if (BigInteger.GreatestCommonDivisor(Math.Abs(n), d) != 1) continue;
                Assert.Equal(ArithmeticError.None, Rational<int>.TryCreate(n, d, out var r32));
                Assert.Equal(ArithmeticError.None, Rational64.TryCreate(n, d, out var r64));
                Assert.Equal(ArithmeticError.None, Rational128.TryCreate(n, d, out var r128));
                values.Add((r32, r64, r128, BigRat.Create(n, d)));
            }
        }

        foreach (var a in values)
        {
            // Unary ops
            var neg = Rational64.Negate(a.r64);
            Assert.True(neg.IsSuccess);
            Assert.Equal((long)(-a.exact.N), neg.Value.Numerator);
            Assert.Equal((long)a.exact.D, neg.Value.Denominator);

            var abs = Rational64.Abs(a.r64);
            Assert.True(abs.IsSuccess);
            Assert.Equal((long)BigInteger.Abs(a.exact.N), abs.Value.Numerator);

            var rec = Rational64.Reciprocal(a.r64);
            if (a.exact.N == 0)
            {
                Assert.Equal(ArithmeticError.DivideByZero, rec.Error);
            }
            else
            {
                var expRec = BigRat.Div(BigRat.Create(1, 1), a.exact);
                Assert.True(rec.IsSuccess);
                Assert.Equal((long)expRec.N, rec.Value.Numerator);
                Assert.Equal((long)expRec.D, rec.Value.Denominator);
            }

            for (int exp = -3; exp <= 3; exp++)
            {
                var pow = Rational64.Pow(a.r64, exp);
                if (a.exact.N == 0 && exp < 0)
                {
                    Assert.Equal(ArithmeticError.DivideByZero, pow.Error);
                }
                else
                {
                    BigRat expected = BigRat.Create(1, 1);
                    BigRat step = exp < 0 ? BigRat.Div(BigRat.Create(1, 1), a.exact) : a.exact;
                    for (int k = 0; k < Math.Abs(exp); k++) expected = BigRat.Mul(expected, step);
                    Assert.True(pow.IsSuccess);
                    Assert.Equal((long)expected.N, pow.Value.Numerator);
                    Assert.Equal((long)expected.D, pow.Value.Denominator);
                }
            }

            foreach (var b in values)
            {
                int expectedCmp = BigRat.Compare(a.exact, b.exact);
                Assert.Equal(Math.Sign(expectedCmp), Math.Sign(a.r32.CompareTo(b.r32)));
                Assert.Equal(Math.Sign(expectedCmp), Math.Sign(a.r64.CompareTo(b.r64)));
                Assert.Equal(Math.Sign(expectedCmp), Math.Sign(a.r128.CompareTo(b.r128)));
                Assert.Equal(expectedCmp == 0, a.r64 == b.r64);
                Assert.Equal(expectedCmp < 0, a.r64 < b.r64);
                Assert.Equal(expectedCmp > 0, a.r64 > b.r64);

                var addExp = BigRat.Add(a.exact, b.exact);
                var add32 = Rational<int>.Add(a.r32, b.r32);
                var add64 = Rational64.Add(a.r64, b.r64);
                var add128 = Rational128.Add(a.r128, b.r128);
                Assert.True(add32.IsSuccess && add32.Value.Numerator == (int)addExp.N && add32.Value.Denominator == (int)addExp.D);
                Assert.True(add64.IsSuccess && add64.Value.Numerator == (long)addExp.N && add64.Value.Denominator == (long)addExp.D);
                Assert.True(add128.IsSuccess && add128.Value.Numerator == (Int128)addExp.N && add128.Value.Denominator == (Int128)addExp.D);

                var subExp = BigRat.Sub(a.exact, b.exact);
                var sub64 = Rational64.Subtract(a.r64, b.r64);
                var sub128 = Rational128.Subtract(a.r128, b.r128);
                Assert.True(sub64.IsSuccess && sub64.Value.Numerator == (long)subExp.N && sub64.Value.Denominator == (long)subExp.D);
                Assert.True(sub128.IsSuccess && sub128.Value.Numerator == (Int128)subExp.N && sub128.Value.Denominator == (Int128)subExp.D);

                var mulExp = BigRat.Mul(a.exact, b.exact);
                var mul64 = Rational64.Multiply(a.r64, b.r64);
                var mul128 = Rational128.Multiply(a.r128, b.r128);
                Assert.True(mul64.IsSuccess && mul64.Value.Numerator == (long)mulExp.N && mul64.Value.Denominator == (long)mulExp.D);
                Assert.True(mul128.IsSuccess && mul128.Value.Numerator == (Int128)mulExp.N && mul128.Value.Denominator == (Int128)mulExp.D);

                var div64 = Rational64.Divide(a.r64, b.r64);
                var div128 = Rational128.Divide(a.r128, b.r128);
                if (b.exact.N == 0)
                {
                    Assert.Equal(ArithmeticError.DivideByZero, div64.Error);
                    Assert.Equal(ArithmeticError.DivideByZero, div128.Error);
                }
                else
                {
                    var divExp = BigRat.Div(a.exact, b.exact);
                    Assert.True(div64.IsSuccess && div64.Value.Numerator == (long)divExp.N && div64.Value.Denominator == (long)divExp.D);
                    Assert.True(div128.IsSuccess && div128.Value.Numerator == (Int128)divExp.N && div128.Value.Denominator == (Int128)divExp.D);
                }
            }
        }
    }

    [Fact]
    public void Knuth_Boost_prereduction_avoids_spurious_intermediate_overflow()
    {
        // Denominators > 3e18 whose product overflows Int64 by >10^18, yet reduced result fits cleanly in Rational64!
        long p = (long.MaxValue / 3) - 2; // gcd(3, p) checked: make p not divisible by 3 if needed
        while (p % 3 == 0) p--;
        long d = 3 * p;
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(1, d, out var a));
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(2, d, out var b));
        var sum = Rational64.Add(a, b);
        Assert.True(sum.IsSuccess);
        Assert.Equal(1L, sum.Value.Numerator);
        Assert.Equal(p, sum.Value.Denominator);

        // Cross-GCD multiply cancellation where n1*n2 and d1*d2 both overflow Int64, but reduced result is 1/1
        long bigPrime1 = 9_223_372_036_854_775_783L; // prime < long.MaxValue
        long bigPrime2 = 9_223_372_036_854_775_643L; // distinct prime < long.MaxValue
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(bigPrime1, bigPrime2, out var f1));
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(bigPrime2, bigPrime1, out var f2));
        var prod = Rational64.Multiply(f1, f2);
        Assert.True(prod.IsSuccess);
        Assert.Equal(Rational64.One, prod.Value);

        // 256-bit overflow-free CompareTo on Rational128 near Int128.MaxValue
        Assert.Equal(ArithmeticError.None, Rational128.TryCreate(Int128.MaxValue - 1, Int128.MaxValue, out var hi1));
        Assert.Equal(ArithmeticError.None, Rational128.TryCreate(Int128.MaxValue - 2, Int128.MaxValue - 1, out var hi2));
        Assert.True(hi1 > hi2);
        Assert.True(hi2 < hi1);
        Assert.True(Rational128.Negate(hi1).Value < Rational128.Negate(hi2).Value);

        // Rational128 pre-reduction near Int128.MaxValue
        Int128 p128 = (Int128.MaxValue / 3) - 1;
        while (p128 % 3 == 0) p128--;
        Int128 d128 = 3 * p128;
        Assert.Equal(ArithmeticError.None, Rational128.TryCreate(1, d128, out var a128));
        Assert.Equal(ArithmeticError.None, Rational128.TryCreate(2, d128, out var b128));
        var sum128 = Rational128.Add(a128, b128);
        Assert.True(sum128.IsSuccess);
        Assert.Equal(Int128.One, sum128.Value.Numerator);
        Assert.Equal(p128, sum128.Value.Denominator);
    }

    [Fact]
    public void Conversions_to_and_from_decimal_Fixed64_integers_and_double()
    {
        // Decimal round-trip
        var fromDec = Rational64.FromDecimal(-123.45m);
        Assert.True(fromDec.IsSuccess);
        Assert.Equal(-2469L, fromDec.Value.Numerator);
        Assert.Equal(20L, fromDec.Value.Denominator);
        var backDec = fromDec.Value.ToDecimal(FixedRounding.Exact);
        Assert.True(backDec.IsSuccess);
        Assert.Equal(-123.45m, backDec.Value);

        // Non-terminating decimal 1/3 fails Exact, rounds under ToEven/Truncate/Ceiling/Floor
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(1, 3, out var third));
        Assert.Equal(ArithmeticError.Inexact, third.ToDecimal(FixedRounding.Exact).Error);
        Assert.Equal(0.3333333333333333333333333333m, third.ToDecimal(FixedRounding.ToEven).Value);
        Assert.Equal(0.3333333333333333333333333334m, third.ToDecimal(FixedRounding.Ceiling).Value);
        Assert.Equal(0.3333333333333333333333333333m, third.ToDecimal(FixedRounding.Floor).Value);

        // 2/3 rounds up under ToEven
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(2, 3, out var twoThirds));
        Assert.Equal(0.6666666666666666666666666667m, twoThirds.ToDecimal(FixedRounding.ToEven).Value);
        Assert.Equal(0.6666666666666666666666666666m, twoThirds.ToDecimal(FixedRounding.ToZero).Value);

        // Fixed64 exact round-trip for dyadic fractions
        var f = SafeFixed.FromRatio(-7, 8).Value;
        var rf = Rational64.FromFixed64(f);
        Assert.True(rf.IsSuccess);
        Assert.Equal(-7L, rf.Value.Numerator);
        Assert.Equal(8L, rf.Value.Denominator);
        var backF = rf.Value.ToFixed64(FixedRounding.Exact);
        Assert.True(backF.IsSuccess);
        Assert.Equal(f, backF.Value);

        // 1/3 is inexact in Q32.32 Fixed64, succeeds under ToEven
        Assert.Equal(ArithmeticError.Inexact, third.ToFixed64(FixedRounding.Exact).Error);
        var thirdF = third.ToFixed64(FixedRounding.ToEven);
        Assert.True(thirdF.IsSuccess);
        Assert.Equal((1L << 32) / 3L, thirdF.Value.RawValue);

        // Integer rounding policies on 5/2 and -5/2
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(5, 2, out var twoHalf));
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(-5, 2, out var negTwoHalf));
        Assert.Equal(ArithmeticError.Inexact, twoHalf.ToInt64(FixedRounding.Exact).Error);
        Assert.Equal(2L, twoHalf.ToInt64(FixedRounding.ToZero).Value);
        Assert.Equal(3L, twoHalf.ToInt64(FixedRounding.AwayFromZero).Value);
        Assert.Equal(2L, twoHalf.ToInt64(FixedRounding.Floor).Value);
        Assert.Equal(3L, twoHalf.ToInt64(FixedRounding.Ceiling).Value);
        Assert.Equal(2L, twoHalf.ToInt64(FixedRounding.ToEven).Value); // 2.5 -> 2 (even)
        Assert.Equal(-2L, negTwoHalf.ToInt64(FixedRounding.ToEven).Value); // -2.5 -> -2 (even)
        Assert.Equal(-3L, negTwoHalf.ToInt64(FixedRounding.Floor).Value);
        Assert.Equal(-2L, negTwoHalf.ToInt64(FixedRounding.Ceiling).Value);

        // 7/2 -> 4 under ToEven
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(7, 2, out var threeHalf));
        Assert.Equal(4L, threeHalf.ToInt64(FixedRounding.ToEven).Value);

        // Double and explicit/implicit casts
        Assert.Equal(2.5d, twoHalf.ToDouble());
        Assert.Equal(2.5d, (double)twoHalf);
        Assert.Equal(2.5m, (decimal)twoHalf);
        Assert.Equal(2L, (long)twoHalf);

        Rational<long> genView = twoHalf;
        Rational64 backConcrete = genView;
        Assert.Equal(twoHalf, backConcrete);

        // Huge decimal fits Rational128
        decimal huge = decimal.MaxValue;
        var rHuge = Rational128.FromDecimal(huge);
        Assert.True(rHuge.IsSuccess);
        Assert.Equal(huge, rHuge.Value.ToDecimal(FixedRounding.Exact).Value);
    }

    [Fact]
    public void Formatting_parsing_binary_and_json_roundtrip()
    {
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(-21, 14, out var r));
        Assert.Equal("-3/2", r.ToString());

        Span<char> cbuf = stackalloc char[32];
        Assert.True(r.TryFormat(cbuf, out int cw));
        Assert.Equal("-3/2", cbuf[..cw].ToString());
        Assert.True(Rational64.TryParse(cbuf[..cw], out var parsed));
        Assert.Equal(r, parsed);

        // Decimal text parsing
        Assert.True(Rational64.TryParse("-1.50".AsSpan(), out var decParsed));
        Assert.Equal(r, decParsed);
        Assert.True(Rational64.TryParse(Encoding.UTF8.GetBytes("-1.50"), out var utf8DecParsed));
        Assert.Equal(r, utf8DecParsed);

        // Integer text formatting omits /1
        var whole = Rational64.FromInt64(-42);
        Assert.Equal("-42", whole.ToString());
        Span<byte> ubuf = stackalloc byte[32];
        Assert.True(whole.TryFormat(ubuf, out int uw));
        Assert.Equal("-42", Encoding.UTF8.GetString(ubuf[..uw]));
        Assert.True(Rational64.TryParse(ubuf[..uw], out var utf8Whole));
        Assert.Equal(whole, utf8Whole);

        // Reject invalid inputs
        Assert.False(Rational64.TryParse("1/0".AsSpan(), out _));
        Assert.False(Rational64.TryParse("1/".AsSpan(), out _));
        Assert.False(Rational64.TryParse("/2".AsSpan(), out _));
        Assert.False(Rational64.TryParse("".AsSpan(), out _));
        Assert.False(Rational64.TryParse("abc".AsSpan(), out _));
        Assert.False(Rational64.TryParse("1/2/3".AsSpan(), out _));

        // Binary endianness round-trip + canonical wire validation
        Span<byte> wire16 = stackalloc byte[16];
        Assert.True(r.TryWrite(wire16, IntegerEndianness.BigEndian, out int bw));
        Assert.Equal(16, bw);
        Assert.True(Rational64.TryRead(wire16, IntegerEndianness.BigEndian, out var binBe));
        Assert.Equal(r, binBe);

        Assert.True(r.TryWrite(wire16, IntegerEndianness.LittleEndian, out bw));
        Assert.Equal(16, bw);
        Assert.True(Rational64.TryRead(wire16, IntegerEndianness.LittleEndian, out var binLe));
        Assert.Equal(r, binLe);

        // Non-canonical (2/4) must be rejected by TryRead
        Span<byte> badWire = stackalloc byte[16];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(badWire[..8], 2);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(badWire[8..], 4);
        Assert.False(Rational64.TryRead(badWire, IntegerEndianness.BigEndian, out _));

        // Rational128 32-byte wire round-trip
        Assert.Equal(ArithmeticError.None, Rational128.TryCreate(Int128.MaxValue - 2, Int128.MaxValue, out var r128));
        Span<byte> wire32 = stackalloc byte[32];
        Assert.True(r128.TryWrite(wire32, IntegerEndianness.BigEndian, out bw));
        Assert.Equal(32, bw);
        Assert.True(Rational128.TryRead(wire32, IntegerEndianness.BigEndian, out var r128Read));
        Assert.Equal(r128, r128Read);

        // System.Text.Json: string, raw JSON number, dictionary key, generic Rational<T>
        string json64 = JsonSerializer.Serialize(r);
        Assert.Equal("\"-3/2\"", json64);
        Assert.Equal(r, JsonSerializer.Deserialize<Rational64>(json64));
        Assert.Equal(r, JsonSerializer.Deserialize<Rational64>("-1.5"));

        var dict = new Dictionary<Rational64, string> { [r] = "neg-three-halves", [Rational64.Zero] = "zero" };
        string dictJson = JsonSerializer.Serialize(dict);
        var roundDict = JsonSerializer.Deserialize<Dictionary<Rational64, string>>(dictJson)!;
        Assert.Equal("neg-three-halves", roundDict[r]);
        Assert.Equal("zero", roundDict[Rational64.Zero]);

        Assert.Equal(ArithmeticError.None, Rational<int>.TryCreate(7, 12, out var r32));
        string json32 = JsonSerializer.Serialize(r32);
        Assert.Equal("\"7/12\"", json32);
        Assert.Equal(r32, JsonSerializer.Deserialize<Rational<int>>(json32));

        string json128 = JsonSerializer.Serialize(r128);
        Assert.Equal(r128, JsonSerializer.Deserialize<Rational128>(json128));

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Rational64>("\"1/0\""));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Rational64>("true"));
    }

    [Fact]
    public void Strict_zero_allocation_across_rational_and_simd_batch_operations()
    {
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(355, 113, out var a64));
        Assert.Equal(ArithmeticError.None, Rational64.TryCreate(-22, 7, out var b64));
        Assert.Equal(ArithmeticError.None, Rational128.TryCreate(Int128.MaxValue / 7, 113, out var a128));
        Assert.Equal(ArithmeticError.None, Rational128.TryCreate(-22, 7, out var b128));

        var left32 = new Rational<int>[16];
        var right32 = new Rational<int>[16];
        var out32 = new Rational<int>[16];
        var err32 = new ArithmeticError[16];
        for (int i = 0; i < 16; i++)
        {
            Rational<int>.TryCreate(i * 3 - 20, i + 2, out left32[i]);
            Rational<int>.TryCreate(i * 5 + 1, i + 3, out right32[i]);
        }

        Span<char> cbuf = stackalloc char[96];
        Span<byte> ubuf = stackalloc byte[96];
        Span<byte> wire = stackalloc byte[32];

        void RunOnce(Span<char> c, Span<byte> u, Span<byte> w)
        {
            _ = Rational64.TryCreate(14, -21, out var tmp);
            _ = Rational64.Add(a64, b64);
            _ = Rational64.Subtract(a64, b64);
            _ = Rational64.Multiply(a64, b64);
            _ = Rational64.Divide(a64, b64);
            _ = Rational64.Negate(a64);
            _ = Rational64.Abs(b64);
            _ = Rational64.Reciprocal(a64);
            _ = Rational64.Pow(tmp, 4);
            _ = a64.CompareTo(b64);
            _ = a64.ToDecimal(FixedRounding.ToEven);
            _ = Rational64.FromDecimal(12.345m);
            _ = a64.ToFixed64(FixedRounding.ToEven);
            _ = Rational64.FromFixed64(SafeFixed.FromRatio(3, 4).Value);
            _ = a64.ToInt64(FixedRounding.ToEven);
            _ = a64.TryFormat(c, out int cw);
            _ = Rational64.TryParse(c[..cw], out _);
            _ = a64.TryFormat(u, out int uw);
            _ = Rational64.TryParse(u[..uw], out _);
            _ = a64.TryWrite(w[..16], IntegerEndianness.BigEndian, out _);
            _ = Rational64.TryRead(w[..16], IntegerEndianness.BigEndian, out _);

            _ = Rational128.Add(a128, b128);
            _ = Rational128.Multiply(a128, b128);
            _ = a128.CompareTo(b128);
            _ = a128.TryWrite(w, IntegerEndianness.LittleEndian, out _);
            _ = Rational128.TryRead(w, IntegerEndianness.LittleEndian, out _);

            _ = SafeRational.TryAddBatch(left32, right32, out32, err32);
            _ = SafeRational.TrySubtractBatch(left32, right32, out32, err32);
            _ = SafeRational.TryMultiplyBatch(left32, right32, out32, err32);
            _ = SafeRational.TryDivideBatch(left32, right32, out32, err32);
            _ = SafeRational.TryScaleBatch(left32, 7, out32, err32);
        }

        // Warm up JIT and static readonly tables (Pow10/Pow5)
        RunOnce(cbuf, ubuf, wire);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int iter = 0; iter < 50; iter++) RunOnce(cbuf, ubuf, wire);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);

        // Regression for shrunk CsCheck counterexample: numerator underflows Int128 while denominator exceeds UInt128
        Assert.Equal(ArithmeticError.None, Rational128.TryCreate(6225, Int128.Parse("-36883375210946867137256881296373614076"), out var rA));
        Assert.Equal(ArithmeticError.None, Rational128.TryCreate(27, 246976, out var rB));
        Assert.Equal(ArithmeticError.Underflow, Rational128.Subtract(rA, rB).Error);
        Assert.Equal(ArithmeticError.Overflow, Rational128.Add(rA, rB).Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(17)]
    [InlineData(65)]
    public void Simd_rational32_batches_match_scalar_oracle_across_lengths(int count)
    {
        var rng = new Random(731922 + count);
        var left = new Rational<int>[count];
        var right = new Rational<int>[count];

        int[] interesting = { 0, 1, -1, 2, -2, 3, -3, 12, -18, int.MaxValue, int.MinValue, int.MaxValue - 1, 65537 };
        for (int i = 0; i < count; i++)
        {
            if (i % 13 == 12)
            {
                // Deliberate uninitialized default lane
                left[i] = default;
                Rational<int>.TryCreate(3, 5, out right[i]);
                continue;
            }
            int ln = interesting[rng.Next(interesting.Length)];
            int ld = Math.Max(1, Math.Abs(interesting[rng.Next(interesting.Length)] % 97) + 1);
            int rn = interesting[rng.Next(interesting.Length)];
            int rd = i % 5 == 0 ? ld : Math.Max(1, Math.Abs(interesting[rng.Next(interesting.Length)] % 97) + 1);
            Rational<int>.TryCreate(ln, ld, out left[i]);
            Rational<int>.TryCreate(rn, rd, out right[i]);
        }

        var sentinel = Rational<int>.Create(99, 101).Value;
        var vals = new Rational<int>[count + 2];
        var errs = new ArithmeticError[count + 2];

        void ResetDest()
        {
            Array.Fill(vals, sentinel);
            Array.Fill(errs, ArithmeticError.OutOfRange);
        }

        // Add
        ResetDest();
        var addRes = SafeRational.AddBatch(left, right, vals, errs);
        Assert.Equal(BatchArithmeticError.None, addRes.Error);
        if (count >= 4) Assert.Equal(SafeRational.BatchVectorWidth, addRes.VectorWidthUsed);
        for (int i = 0; i < count; i++)
        {
            var expected = Rational<int>.Add(left[i], right[i]);
            Assert.Equal(expected.Error, errs[i]);
            Assert.Equal(expected.IsSuccess ? expected.Value : default, vals[i]);
        }
        Assert.Equal(sentinel, vals[count]);
        Assert.Equal(ArithmeticError.OutOfRange, errs[count]);

        // Subtract
        ResetDest();
        var subRes = SafeRational.SubtractBatch(left, right, vals, errs);
        Assert.Equal(BatchArithmeticError.None, subRes.Error);
        for (int i = 0; i < count; i++)
        {
            var expected = Rational<int>.Subtract(left[i], right[i]);
            Assert.Equal(expected.Error, errs[i]);
            Assert.Equal(expected.IsSuccess ? expected.Value : default, vals[i]);
        }
        Assert.Equal(sentinel, vals[count]);

        // Multiply
        ResetDest();
        var mulRes = SafeRational.MultiplyBatch(left, right, vals, errs);
        Assert.Equal(BatchArithmeticError.None, mulRes.Error);
        for (int i = 0; i < count; i++)
        {
            var expected = Rational<int>.Multiply(left[i], right[i]);
            Assert.Equal(expected.Error, errs[i]);
            Assert.Equal(expected.IsSuccess ? expected.Value : default, vals[i]);
        }

        // Divide
        ResetDest();
        var divRes = SafeRational.DivideBatch(left, right, vals, errs);
        Assert.Equal(BatchArithmeticError.None, divRes.Error);
        for (int i = 0; i < count; i++)
        {
            var expected = Rational<int>.Divide(left[i], right[i]);
            Assert.Equal(expected.Error, errs[i]);
            Assert.Equal(expected.IsSuccess ? expected.Value : default, vals[i]);
        }

        // Scale
        ResetDest();
        var scaleRes = SafeRational.ScaleBatch(left, -7, vals, errs);
        Assert.Equal(BatchArithmeticError.None, scaleRes.Error);
        var factorRat = Rational<int>.FromInteger(-7);
        for (int i = 0; i < count; i++)
        {
            var expected = Rational<int>.Multiply(left[i], factorRat);
            Assert.Equal(expected.Error, errs[i]);
            Assert.Equal(expected.IsSuccess ? expected.Value : default, vals[i]);
        }
    }

    [Fact]
    public void Same_denominator_simd_batches_handle_widening_before_reduction_and_negative_zero_den()
    {
        // (int.MaxValue - 1 + 2) / 2 == 2^30 / 1 fits cleanly even though raw 32-bit sum overflows!
        int[] ln = { int.MaxValue - 1, int.MinValue, 3, -5, 0, int.MaxValue };
        int[] rn = { 2, -2, 5, 5, 0, int.MaxValue };
        var v32 = new Rational<int>[ln.Length];
        var e32 = new ArithmeticError[ln.Length];

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddSameDenominatorBatch(ln, rn, 2, v32, e32));
        Assert.Equal(ArithmeticError.None, e32[0]);
        Assert.Equal(1 << 30, v32[0].Numerator);
        Assert.Equal(1, v32[0].Denominator);
        Assert.Equal(ArithmeticError.None, e32[1]);
        Assert.Equal(-(1 << 30) - 1, v32[1].Numerator);
        Assert.Equal(1, v32[1].Denominator);
        Assert.Equal(Rational<int>.FromInteger(4), v32[2]);
        Assert.Equal(Rational<int>.Zero, v32[3]);
        Assert.Equal(Rational<int>.Zero, v32[4]);
        // (2^31-1 + 2^31-1)/2 = 2^31 - 1 fits!
        Assert.Equal(Rational<int>.FromInteger(int.MaxValue), v32[5]);

        // Zero denominator -> DivideByZero across every lane
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddSameDenominatorBatch(ln, rn, 0, v32, e32));
        Assert.All(e32, err => Assert.Equal(ArithmeticError.DivideByZero, err));

        // 64-bit same-denominator batch with raw Int64 overflow rescued by GCD reduction
        long[] l64 = { long.MaxValue - 1, long.MinValue, 10, -4 };
        long[] r64 = { 2, -2, -4, 4 };
        var v64 = new Rational64[l64.Length];
        var e64 = new ArithmeticError[l64.Length];
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddSameDenominatorBatch(l64, r64, 2L, v64, e64));
        Assert.Equal(ArithmeticError.None, e64[0]);
        Assert.Equal(1L << 62, v64[0].Numerator);
        Assert.Equal(1L, v64[0].Denominator);
        Assert.Equal(ArithmeticError.None, e64[1]);
        Assert.Equal(-(1L << 62) - 1, v64[1].Numerator);
        Assert.Equal(Rational64.FromInt64(3), v64[2]);
        Assert.Equal(Rational64.Zero, v64[3]);

        // Negative denominator flips sign cleanly
        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractSameDenominatorBatch(l64, r64, -2L, v64, e64));
        // (10 - (-4)) / (-2) = -7
        Assert.Equal(Rational64.FromInt64(-7), v64[2]);
    }

    [Fact]
    public void Batch_contract_failures_leave_destinations_untouched()
    {
        var a = new[] { Rational64.One, Rational64.Zero, Rational64.FromInt64(5) };
        var b = new[] { Rational64.One, Rational64.One };
        var dst = new[] { Rational64.FromInt64(99), Rational64.FromInt64(99), Rational64.FromInt64(99) };
        var err = new[] { ArithmeticError.Inexact, ArithmeticError.Inexact, ArithmeticError.Inexact };

        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeRational.TryAddBatch(a, b, dst, err));
        Assert.All(dst, x => Assert.Equal(Rational64.FromInt64(99), x));
        Assert.All(err, x => Assert.Equal(ArithmeticError.Inexact, x));

        Assert.Equal(BatchArithmeticError.DestinationTooSmall, SafeRational.TryAddBatch(a, a, dst.AsSpan(0, 2), err));
        Assert.Equal(BatchArithmeticError.DestinationTooSmall, SafeRational.TryAddBatch(a, a, dst, err.AsSpan(0, 2)));
        Assert.Equal(BatchArithmeticError.OverlappingBuffers, SafeRational.TryAddBatch(a, a, a, err));
        Assert.Equal(BatchArithmeticError.OverlappingBuffers, SafeRational.TryScaleBatch(a, 2, a, err));
        Assert.All(dst, x => Assert.Equal(Rational64.FromInt64(99), x));

        // Rational128 batch smoke
        var a128 = new[] { Rational128.Create(1, 3).Value, Rational128.Create(2, 5).Value };
        var b128 = new[] { Rational128.Create(1, 6).Value, Rational128.Zero };
        var v128 = new Rational128[2];
        var e128 = new ArithmeticError[2];
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddBatch(a128, b128, v128, e128));
        Assert.Equal(Rational128.Create(1, 2).Value, v128[0]);
        Assert.Equal(Rational128.Create(2, 5).Value, v128[1]);
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryDivideBatch(a128, b128, v128, e128));
        Assert.Equal(Rational128.FromInt128(2), v128[0]);
        Assert.Equal(ArithmeticError.DivideByZero, e128[1]);
    }
}
