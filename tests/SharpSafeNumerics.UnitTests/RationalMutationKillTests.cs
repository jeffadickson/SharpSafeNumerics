// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SharpSafeNumerics.UnitTests;

public sealed class RationalMutationKillTests
{
    private static Rational<int> R32(int n, int d) => Rational<int>.Create(n, d).Value;
    private static Rational64 R64(long n, long d) => Rational64.Create(n, d).Value;
    private static Rational128 R128(Int128 n, Int128 d) => Rational128.Create(n, d).Value;

    [Fact]
    public void Min_Max_Clamp_AllRationalTypes()
    {
        var a = R32(-3, 2);
        var b = R32(1, 2);
        var c = R32(5, 2);
        Assert.Equal(a, Rational<int>.Min(a, b));
        Assert.Equal(a, Rational<int>.Min(b, a));
        Assert.Equal(a, Rational<int>.Min(a, a));
        Assert.Equal(b, Rational<int>.Max(a, b));
        Assert.Equal(b, Rational<int>.Max(b, a));
        Assert.Equal(b, Rational<int>.Max(b, b));

        Assert.Equal(a, Rational<int>.Clamp(R32(-10, 1), a, c).Value);
        Assert.Equal(c, Rational<int>.Clamp(R32(10, 1), a, c).Value);
        Assert.Equal(b, Rational<int>.Clamp(b, a, c).Value);
        Assert.Equal(ArithmeticError.OutOfRange, Rational<int>.Clamp(b, c, a).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational<int>.Clamp(default, a, c).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational<int>.Clamp(b, default, c).Error);
        Assert.Equal(ArithmeticError.Uninitialized, Rational<int>.Clamp(b, a, default).Error);

        var a64 = R64(-3, 2);
        var b64 = R64(1, 2);
        var c64 = R64(5, 2);
        Assert.Equal(a64, Rational64.Min(a64, b64));
        Assert.Equal(a64, Rational64.Min(b64, a64));
        Assert.Equal(b64, Rational64.Max(a64, b64));
        Assert.Equal(b64, Rational64.Max(b64, a64));
        Assert.Equal(b64, Rational64.Clamp(b64, a64, c64).Value);
        Assert.Equal(a64, Rational64.Clamp(R64(-9, 1), a64, c64).Value);
        Assert.Equal(c64, Rational64.Clamp(R64(9, 1), a64, c64).Value);
        Assert.Equal(ArithmeticError.OutOfRange, Rational64.Clamp(b64, c64, a64).Error);

        var a128 = R128(-3, 2);
        var b128 = R128(1, 2);
        var c128 = R128(5, 2);
        Assert.Equal(a128, Rational128.Min(a128, b128));
        Assert.Equal(a128, Rational128.Min(b128, a128));
        Assert.Equal(b128, Rational128.Max(a128, b128));
        Assert.Equal(b128, Rational128.Max(b128, a128));
        Assert.Equal(b128, Rational128.Clamp(b128, a128, c128).Value);
        Assert.Equal(a128, Rational128.Clamp(R128(-9, 1), a128, c128).Value);
        Assert.Equal(c128, Rational128.Clamp(R128(9, 1), a128, c128).Value);
        Assert.Equal(ArithmeticError.OutOfRange, Rational128.Clamp(b128, c128, a128).Error);
    }

    [Fact]
    public void EndianCodecs_AllTypes_ValidAndFailurePaths()
    {
        Span<byte> buf = stackalloc byte[64];
        Span<byte> tiny = stackalloc byte[2];

        foreach (var endian in new[] { IntegerEndianness.LittleEndian, IntegerEndianness.BigEndian })
        {
            var r32 = R32(-123456, 789);
            Assert.True(r32.TryWrite(buf, endian, out int w32));
            Assert.Equal(8, w32);
            Assert.True(Rational<int>.TryRead(buf[..w32], endian, out var back32));
            Assert.Equal(r32, back32);
            Assert.False(r32.TryWrite(tiny, endian, out _));
            Assert.False(default(Rational<int>).TryWrite(buf, endian, out _));
            Assert.False(Rational<int>.TryRead(tiny, endian, out _));

            var r64 = R64(-9876543210L, 1234567L);
            Assert.True(r64.TryWrite(buf, endian, out int w64));
            Assert.Equal(16, w64);
            Assert.True(Rational64.TryRead(buf[..w64], endian, out var back64));
            Assert.Equal(r64, back64);
            Assert.False(r64.TryWrite(tiny, endian, out _));
            Assert.False(default(Rational64).TryWrite(buf, endian, out _));
            Assert.False(Rational64.TryRead(tiny, endian, out _));

            var r128 = R128(-new Int128(1, 2), new Int128(0, 7));
            Assert.True(r128.TryWrite(buf, endian, out int w128));
            Assert.Equal(32, w128);
            Assert.True(Rational128.TryRead(buf[..w128], endian, out var back128));
            Assert.Equal(r128, back128);
            Assert.False(r128.TryWrite(tiny, endian, out _));
            Assert.False(default(Rational128).TryWrite(buf, endian, out _));
            Assert.False(Rational128.TryRead(tiny, endian, out _));
        }

        // Invalid endianness & zero/negative denominator bytes
        Assert.False(R32(1, 2).TryWrite(buf, (IntegerEndianness)99, out _));
        Assert.False(Rational<int>.TryRead(buf, (IntegerEndianness)99, out _));
        buf.Clear();
        Assert.False(Rational<int>.TryRead(buf[..8], IntegerEndianness.LittleEndian, out _));
    }

    [Fact]
    public void ToFixed64_And_ToDecimal_AllRoundingModesAndOverflows()
    {
        // Invalid rounding enum
        Assert.Equal(ArithmeticError.OutOfRange, R32(1, 2).ToFixed64((FixedRounding)99).Error);
        Assert.Equal(ArithmeticError.OutOfRange, R32(1, 2).ToDecimal((FixedRounding)99).Error);
        Assert.Equal(ArithmeticError.Uninitialized, default(Rational<int>).ToFixed64().Error);
        Assert.Equal(ArithmeticError.Uninitialized, default(Rational<int>).ToDecimal().Error);

        // ToFixed64 overflow & underflow
        var hugePos = R64((long)int.MaxValue + 10, 1);
        var hugeNeg = R64((long)int.MinValue - 10, 1);
        Assert.Equal(ArithmeticError.Overflow, hugePos.ToFixed64().Error);
        Assert.Equal(ArithmeticError.Underflow, hugeNeg.ToFixed64().Error);

        // ToFixed64 rounding increment (1/3 is not representable in Q32.32)
        var oneThird = R32(1, 3);
        var negOneThird = R32(-1, 3);
        Assert.Equal(ArithmeticError.Inexact, oneThird.ToFixed64(FixedRounding.Exact).Error);
        var fFloor = oneThird.ToFixed64(FixedRounding.Floor);
        var fCeil = oneThird.ToFixed64(FixedRounding.Ceiling);
        Assert.True(fFloor.IsSuccess && fCeil.IsSuccess);
        Assert.Equal(fFloor.Value.RawValue + 1, fCeil.Value.RawValue);

        var nfFloor = negOneThird.ToFixed64(FixedRounding.Floor);
        var nfCeil = negOneThird.ToFixed64(FixedRounding.Ceiling);
        Assert.True(nfFloor.IsSuccess && nfCeil.IsSuccess);
        Assert.Equal(nfFloor.Value.RawValue + 1, nfCeil.Value.RawValue);

        // ToDecimal: exact dyadic/5-adic, inexact rounding, whole > max96 overflow & underflow, scale reduction loop
        Assert.Equal(0.125m, R32(1, 8).ToDecimal().Value);
        Assert.Equal(-0.04m, R32(-1, 25).ToDecimal().Value);
        Assert.Equal(0.3333333333333333333333333333m, oneThird.ToDecimal(FixedRounding.ToZero).Value);
        Assert.Equal(0.3333333333333333333333333334m, oneThird.ToDecimal(FixedRounding.Ceiling).Value);
        Assert.Equal(-0.3333333333333333333333333334m, negOneThird.ToDecimal(FixedRounding.Floor).Value);

        // Whole > max96 (79228162514264337593543950335)
        Int128 overMax96 = ((Int128)1 << 96) + 5;
        Assert.Equal(ArithmeticError.Overflow, R128(overMax96, 1).ToDecimal(FixedRounding.ToEven).Error);
        Assert.Equal(ArithmeticError.Underflow, R128(-overMax96, 1).ToDecimal(FixedRounding.ToEven).Error);

        // Boundary near decimal.MaxValue where rounding up triggers scale--
        Int128 almostMax96 = ((Int128)1 << 96) - 1;
        var nearMax = R128(almostMax96 * 3 - 1, 3);
        var decNear = nearMax.ToDecimal(FixedRounding.ToEven);
        Assert.True(decNear.IsSuccess);
        Assert.Equal(decimal.MaxValue, decNear.Value);

        // explicit operator decimal throws OverflowException on out-of-range
        Assert.Throws<OverflowException>(() => (decimal)Rational<Int128>.Create(overMax96, 1).Value);
    }

    [Fact]
    public void Parsing_Formatting_And_RationalMath_Helpers()
    {
        // Decimal & signed text parsing + invalid inputs
        Assert.True(Rational<int>.TryParse("1.25".AsSpan(), out var p1));
        Assert.Equal(R32(5, 4), p1);
        Assert.True(Rational<int>.TryParse("-0.5".AsSpan(), out var p2));
        Assert.Equal(R32(-1, 2), p2);
        Assert.True(Rational<int>.TryParse("+2.5".AsSpan(), out var p3));
        Assert.Equal(R32(5, 2), p3);
        Assert.True(Rational<int>.TryParse("0.000".AsSpan(), out var p0));
        Assert.Equal(Rational<int>.Zero, p0);

        Assert.False(Rational<int>.TryParse("".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse("1/0".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse("1/2/3".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse("1..2".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse(".".AsSpan(), out _));
        Assert.True(Rational<int>.TryParse("1.".AsSpan(), out var oneDot));
        Assert.Equal(R32(1, 1), oneDot);
        Assert.True(Rational<int>.TryParse(".5".AsSpan(), out var half));
        Assert.Equal(R32(1, 2), half);
        Assert.False(Rational<int>.TryParse("99999999999999999999999".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse("1.0000000000000000000000000000000001".AsSpan(), out _));

        // UTF-8 format & parse + small buffers
        Span<byte> u8 = stackalloc byte[64];
        Span<byte> tiny8 = stackalloc byte[1];
        Assert.True(R32(-7, 3).TryFormat(u8, out int bw));
        Assert.Equal("-7/3", Encoding.UTF8.GetString(u8[..bw]));
        Assert.True(Rational<int>.TryParse(u8[..bw], out var u8Parsed));
        Assert.Equal(R32(-7, 3), u8Parsed);
        Assert.False(R32(-7, 3).TryFormat(tiny8, out _));
        Assert.False(default(Rational<int>).TryFormat(u8, out _));
        Assert.False(Rational<int>.TryParse("not-valid"u8, out _));

        // Explicit IParsable / ISpanParsable / IUtf8SpanParsable on Rational64 and Rational128
        Assert.Equal(R64(3, 4), ParseViaInterface<Rational64>("3/4"));
        Assert.Equal(R128(3, 4), ParseViaInterface<Rational128>("3/4"));
        Assert.Throws<FormatException>(() => ParseViaInterface<Rational64>("bad"));
        Assert.Throws<FormatException>(() => ParseViaInterface<Rational128>("bad"));
        Assert.False(TryParseNullViaInterface<Rational64>());
        Assert.False(TryParseNullViaInterface<Rational128>());

        // RationalMath helpers
        Assert.Equal(128, RationalMath.TrailingZeroCount(UInt128.Zero));
        Assert.Equal(0, RationalMath.TrailingZeroCount(UInt128.One));
        Assert.Equal(3, RationalMath.TrailingZeroCount(8));
        Assert.Equal(64, RationalMath.TrailingZeroCount(new UInt128(1UL, 0UL)));
        Assert.Equal(67, RationalMath.TrailingZeroCount(new UInt128(8UL, 0UL)));

        Assert.Equal(1, RationalMath.CountDigits(UInt128.Zero));
        Assert.Equal(1, RationalMath.CountDigits(9));
        Assert.Equal(2, RationalMath.CountDigits(10));
        Assert.Equal(20, RationalMath.CountDigits(ulong.MaxValue));
        Assert.Equal(39, RationalMath.CountDigits(UInt128.MaxValue));
    }

    private static T ParseViaInterface<T>(string text)
        where T : IParsable<T>, ISpanParsable<T>, IUtf8SpanParsable<T>
    {
        T a = T.Parse(text, null);
        T b = T.Parse(text.AsSpan(), null);
        T c = T.Parse(Encoding.UTF8.GetBytes(text), null);
        Assert.Equal(a, b);
        Assert.Equal(a, c);
        Assert.True(T.TryParse(text, null, out var d));
        Assert.True(T.TryParse(text.AsSpan(), null, out var e));
        Assert.True(T.TryParse(Encoding.UTF8.GetBytes(text), null, out var f));
        Assert.Equal(a, d);
        Assert.Equal(a, e);
        Assert.Equal(a, f);
        return a;
    }

    private static bool TryParseNullViaInterface<T>() where T : IParsable<T> =>
        T.TryParse(null, null, out _);

    [Fact]
    public void JsonConverters_AllRationalTypes_ValuesPropertyNamesAndErrors()
    {
        var opts = new JsonSerializerOptions();
        opts.Converters.Add(new RationalJsonConverterFactory());
        opts.Converters.Add(new Rational64JsonConverter());
        opts.Converters.Add(new Rational128JsonConverter());

        var factory = new RationalJsonConverterFactory();
        Assert.True(factory.CanConvert(typeof(Rational<int>)));
        Assert.True(factory.CanConvert(typeof(Rational<long>)));
        Assert.True(factory.CanConvert(typeof(Rational<Int128>)));
        Assert.False(factory.CanConvert(typeof(int)));
        Assert.Throws<NotSupportedException>(() => factory.CreateConverter(typeof(int), opts));

        // Round-trip values + dictionary keys (ReadAsPropertyName / WriteAsPropertyName) + JSON number token
        var dict32 = new Dictionary<Rational<int>, Rational<int>> { [R32(1, 3)] = R32(-5, 7) };
        string j32 = JsonSerializer.Serialize(dict32, opts);
        var back32 = JsonSerializer.Deserialize<Dictionary<Rational<int>, Rational<int>>>(j32, opts)!;
        Assert.Equal(R32(-5, 7), back32[R32(1, 3)]);
        Assert.Equal(R32(5, 4), JsonSerializer.Deserialize<Rational<int>>("1.25", opts));

        var dict64 = new Dictionary<Rational64, Rational64> { [R64(2, 5)] = R64(-9, 11) };
        string j64 = JsonSerializer.Serialize(dict64, opts);
        var back64 = JsonSerializer.Deserialize<Dictionary<Rational64, Rational64>>(j64, opts)!;
        Assert.Equal(R64(-9, 11), back64[R64(2, 5)]);
        Assert.Equal(R64(5, 4), JsonSerializer.Deserialize<Rational64>("1.25", opts));

        var dict128 = new Dictionary<Rational128, Rational128> { [R128(3, 7)] = R128(-13, 17) };
        string j128 = JsonSerializer.Serialize(dict128, opts);
        var back128 = JsonSerializer.Deserialize<Dictionary<Rational128, Rational128>>(j128, opts)!;
        Assert.Equal(R128(-13, 17), back128[R128(3, 7)]);
        Assert.Equal(R128(5, 4), JsonSerializer.Deserialize<Rational128>("1.25", opts));

        // Error paths: uninitialized write, uninitialized property name, bad token, bad string
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(default(Rational<int>), opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(default(Rational64), opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(default(Rational128), opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(new Dictionary<Rational<int>, int> { [default] = 1 }, opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(new Dictionary<Rational64, int> { [default] = 1 }, opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(new Dictionary<Rational128, int> { [default] = 1 }, opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Rational<int>>("true", opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Rational64>("true", opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Rational128>("true", opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Rational<int>>("\"1/0\"", opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Rational64>("\"1/0\"", opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Rational128>("\"1/0\"", opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Rational64, int>>("{\"bad\":1}", opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<Rational128, int>>("{\"bad\":1}", opts));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    public void SafeRational_Int32Batches_Hit256_128_AndScalar_WithSameDenomInvalidDivZeroNegAndOverflow(int count)
    {
        var left = new Rational<int>[count];
        var right = new Rational<int>[count];
        var vals = new Rational<int>[count];
        var errs = new ArithmeticError[count];
        Array.Fill(vals, R32(99, 1));

        // Carefully craft lanes so 256-bit (0..3), 128-bit (4..5), and scalar (6) all see:
        // same denominators, different denominators, negative divisor, zero divisor, uninitialized, overflow!
        Rational<int>[] patL = [R32(1, 6), R32(5, 6), default, R32(int.MaxValue, 1), R32(3, 4), default, R32(int.MaxValue, 1)];
        Rational<int>[] patR = [R32(1, 6), R32(-2, 3), R32(1, 2), R32(int.MaxValue, 1), R32(1, 4), R32(0, 1), R32(-1, 2)];

        for (int i = 0; i < count; i++)
        {
            left[i] = patL[i % patL.Length];
            right[i] = patR[i % patR.Length];
        }

        // Add
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddBatch(left, right, vals, errs));
        for (int i = 0; i < count; i++)
        {
            var r = Rational<int>.Add(left[i], right[i]);
            Assert.Equal(r.Error, errs[i]);
            Assert.Equal(r.IsSuccess ? r.Value : default, vals[i]);
        }

        // Subtract
        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractBatch(left, right, vals, errs));
        for (int i = 0; i < count; i++)
        {
            var r = Rational<int>.Subtract(left[i], right[i]);
            Assert.Equal(r.Error, errs[i]);
            Assert.Equal(r.IsSuccess ? r.Value : default, vals[i]);
        }

        // Multiply
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryMultiplyBatch(left, right, vals, errs));
        for (int i = 0; i < count; i++)
        {
            var r = Rational<int>.Multiply(left[i], right[i]);
            Assert.Equal(r.Error, errs[i]);
            Assert.Equal(r.IsSuccess ? r.Value : default, vals[i]);
        }

        // Divide (include 0 and negative divisors in every SIMD block)
        Rational<int>[] divR = [R32(-2, 3), R32(0, 1), R32(1, 2), R32(-1, 7), R32(0, 1), R32(-3, 5), R32(0, 1)];
        for (int i = 0; i < count; i++) right[i] = divR[i % divR.Length];

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryDivideBatch(left, right, vals, errs));
        for (int i = 0; i < count; i++)
        {
            var r = Rational<int>.Divide(left[i], right[i]);
            Assert.Equal(r.Error, errs[i]);
            Assert.Equal(r.IsSuccess ? r.Value : default, vals[i]);
        }

        // Scale (integer factor)
        int factor = -3;
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryScaleBatch(left, factor, vals, errs));
        for (int i = 0; i < count; i++)
        {
            var r = Rational<int>.Multiply(left[i], Rational<int>.FromInteger(factor));
            Assert.Equal(r.Error, errs[i]);
            Assert.Equal(r.IsSuccess ? r.Value : default, vals[i]);
        }

        // Also assert VectorWidthUsed via BatchArithmeticResult wrappers
        int expectedW = count >= 4 ? (System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated ? 256 : 128)
            : count >= 2 ? (System.Runtime.Intrinsics.Vector128.IsHardwareAccelerated ? 128 : 0) : 0;
        Assert.Equal(expectedW, SafeRational.AddBatch(left, right, vals, errs).VectorWidthUsed);
        Assert.Equal(expectedW, SafeRational.SubtractBatch(left, right, vals, errs).VectorWidthUsed);
        Assert.Equal(expectedW, SafeRational.MultiplyBatch(left, right, vals, errs).VectorWidthUsed);
        Assert.Equal(expectedW, SafeRational.DivideBatch(left, right, vals, errs).VectorWidthUsed);
        Assert.Equal(expectedW, SafeRational.ScaleBatch(left, factor, vals, errs).VectorWidthUsed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(13)]
    public void SafeRational_SameDenominatorBatches_Int32AndInt64(int count)
    {
        int[] l32 = new int[count], r32 = new int[count];
        var v32 = new Rational<int>[count];
        var e32 = new ArithmeticError[count];
        int[] s32 = [0, 3, -6, int.MaxValue, int.MinValue, 9, -9];
        int[] t32 = [0, 3, -6, 1, -1, 6, 3];
        for (int i = 0; i < count; i++) { l32[i] = s32[i % s32.Length]; r32[i] = t32[i % t32.Length]; }

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddSameDenominatorBatch(l32, r32, 6, v32, e32));
        for (int i = 0; i < count; i++)
        {
            var exp = Rational<int>.Add(R32(l32[i], 6), R32(r32[i], 6));
            Assert.Equal(exp.Error, e32[i]);
            Assert.Equal(exp.IsSuccess ? exp.Value : default, v32[i]);
        }

        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractSameDenominatorBatch(l32, r32, 6, v32, e32));
        for (int i = 0; i < count; i++)
        {
            var exp = Rational<int>.Subtract(R32(l32[i], 6), R32(r32[i], 6));
            Assert.Equal(exp.Error, e32[i]);
            Assert.Equal(exp.IsSuccess ? exp.Value : default, v32[i]);
        }

        // Invalid denominator <= 0
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddSameDenominatorBatch(l32, r32, 0, v32, e32));
        for (int i = 0; i < count; i++) Assert.Equal(ArithmeticError.DivideByZero, e32[i]);

        // Int64 same denominator
        long[] l64 = new long[count], r64 = new long[count];
        var v64 = new Rational64[count];
        var e64 = new ArithmeticError[count];
        long[] s64 = [0, 3, -6, long.MaxValue, long.MinValue, 9, -9];
        long[] t64 = [0, 3, -6, 1, -1, 6, 3];
        for (int i = 0; i < count; i++) { l64[i] = s64[i % s64.Length]; r64[i] = t64[i % t64.Length]; }

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddSameDenominatorBatch(l64, r64, 6L, v64, e64));
        for (int i = 0; i < count; i++)
        {
            var exp = Rational64.Add(R64(l64[i], 6L), R64(r64[i], 6L));
            Assert.Equal(exp.Error, e64[i]);
            Assert.Equal(exp.IsSuccess ? exp.Value : default, v64[i]);
        }

        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractSameDenominatorBatch(l64, r64, 6L, v64, e64));
        for (int i = 0; i < count; i++)
        {
            var exp = Rational64.Subtract(R64(l64[i], 6L), R64(r64[i], 6L));
            Assert.Equal(exp.Error, e64[i]);
            Assert.Equal(exp.IsSuccess ? exp.Value : default, v64[i]);
        }

        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractSameDenominatorBatch(l64, r64, 0L, v64, e64));
        for (int i = 0; i < count; i++) Assert.Equal(ArithmeticError.DivideByZero, e64[i]);
        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractSameDenominatorBatch(l64, r64, -2L, v64, e64));
        for (int i = 0; i < count; i++)
        {
            var exp = Rational64.Subtract(R64(l64[i], -2L), R64(r64[i], -2L));
            Assert.Equal(exp.Error, e64[i]);
        }
    }

    [Fact]
    public void SafeRational_Rational64_And_Rational128_AllBatchOperationsAndErrors()
    {
        Rational64[] l64 = [R64(1, 2), default, R64(long.MaxValue, 1), R64(-3, 4)];
        Rational64[] r64 = [R64(1, 3), R64(1, 2), R64(long.MaxValue, 1), R64(0, 1)];
        var v64 = new Rational64[4];
        var e64 = new ArithmeticError[4];

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddBatch(l64, r64, v64, e64));
        Assert.Equal(R64(5, 6), v64[0]);
        Assert.Equal(ArithmeticError.Uninitialized, e64[1]);
        Assert.Equal(ArithmeticError.Overflow, e64[2]);

        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractBatch(l64, r64, v64, e64));
        Assert.Equal(R64(1, 6), v64[0]);
        Assert.Equal(ArithmeticError.Uninitialized, e64[1]);

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryMultiplyBatch(l64, r64, v64, e64));
        Assert.Equal(R64(1, 6), v64[0]);
        Assert.Equal(ArithmeticError.Overflow, e64[2]);

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryDivideBatch(l64, r64, v64, e64));
        Assert.Equal(R64(3, 2), v64[0]);
        Assert.Equal(ArithmeticError.DivideByZero, e64[3]);

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryScaleBatch(l64, 3L, v64, e64));
        Assert.Equal(R64(3, 2), v64[0]);
        Assert.Equal(ArithmeticError.Uninitialized, e64[1]);

        // Buffer errors for Rational64
        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeRational.TryAddBatch(l64, r64.AsSpan(0, 2), v64, e64));
        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeRational.TrySubtractBatch(l64, r64.AsSpan(0, 2), v64, e64));
        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeRational.TryMultiplyBatch(l64, r64.AsSpan(0, 2), v64, e64));
        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeRational.TryDivideBatch(l64, r64.AsSpan(0, 2), v64, e64));
        Assert.Equal(BatchArithmeticError.DestinationTooSmall, SafeRational.TryScaleBatch(l64, 2L, v64.AsSpan(0, 2), e64));
        Assert.Equal(BatchArithmeticError.OverlappingBuffers, SafeRational.TryAddBatch(l64, r64, l64, e64));

        // Rational128
        Rational128[] l128 = [R128(1, 2), default, R128(Int128.MaxValue, 1), R128(-3, 4)];
        Rational128[] r128 = [R128(1, 3), R128(1, 2), R128(Int128.MaxValue, 1), R128(0, 1)];
        var v128 = new Rational128[4];
        var e128 = new ArithmeticError[4];

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddBatch(l128, r128, v128, e128));
        Assert.Equal(R128(5, 6), v128[0]);
        Assert.Equal(ArithmeticError.Uninitialized, e128[1]);
        Assert.Equal(ArithmeticError.Overflow, e128[2]);

        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractBatch(l128, r128, v128, e128));
        Assert.Equal(R128(1, 6), v128[0]);

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryMultiplyBatch(l128, r128, v128, e128));
        Assert.Equal(R128(1, 6), v128[0]);
        Assert.Equal(ArithmeticError.Overflow, e128[2]);

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryDivideBatch(l128, r128, v128, e128));
        Assert.Equal(R128(3, 2), v128[0]);
        Assert.Equal(ArithmeticError.DivideByZero, e128[3]);

        Assert.Equal(BatchArithmeticError.None, SafeRational.TryScaleBatch(l128, (Int128)3, v128, e128));
        Assert.Equal(R128(3, 2), v128[0]);
        Assert.Equal(ArithmeticError.Uninitialized, e128[1]);

        // Buffer errors for Rational128
        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeRational.TryAddBatch(l128, r128.AsSpan(0, 2), v128, e128));
        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeRational.TrySubtractBatch(l128, r128.AsSpan(0, 2), v128, e128));
        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeRational.TryMultiplyBatch(l128, r128.AsSpan(0, 2), v128, e128));
        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeRational.TryDivideBatch(l128, r128.AsSpan(0, 2), v128, e128));
        Assert.Equal(BatchArithmeticError.DestinationTooSmall, SafeRational.TryScaleBatch(l128, (Int128)2, v128.AsSpan(0, 2), e128));
        Assert.Equal(BatchArithmeticError.OverlappingBuffers, SafeRational.TryScaleBatch(l128, (Int128)2, l128, e128));
    }

    [Fact]
    public void Rational_Operators_Interfaces_EdgeParses_And_SafeRational_FastPaths()
    {
        // Comparison & inequality operators on Rational<int>, Rational64, Rational128
        var a32 = R32(1, 3); var a32Same = R32(1, 3); var b32 = R32(1, 2);
        Assert.True(a32 != b32); Assert.False(a32 != a32Same);
        Assert.True(a32 < b32); Assert.False(a32 < a32Same);
        Assert.True(b32 > a32); Assert.False(a32 > a32Same);
        Assert.True(a32 <= b32); Assert.True(a32 <= a32Same); Assert.False(b32 <= a32);
        Assert.True(b32 >= a32); Assert.True(a32 >= a32Same); Assert.False(a32 >= b32);
        Assert.Equal(1, a32.CompareTo(default));
        Assert.Equal(-1, default(Rational<int>).CompareTo(a32));
        Assert.Equal(0, default(Rational<int>).CompareTo(default));

        var a64 = R64(1, 3); var a64Same = R64(1, 3); var b64 = R64(1, 2);
        Assert.True(a64 != b64); Assert.False(a64 != a64Same);
        Assert.True(a64 <= b64); Assert.True(a64 <= a64Same); Assert.False(b64 <= a64);
        Assert.True(b64 >= a64); Assert.True(a64 >= a64Same); Assert.False(a64 >= b64);

        var a128 = R128(1, 3); var a128Same = R128(1, 3); var b128 = R128(1, 2);
        Assert.True(a128 != b128); Assert.False(a128 != a128Same);
        Assert.True(a128 <= b128); Assert.True(a128 <= a128Same); Assert.False(b128 <= a128);
        Assert.True(b128 >= a128); Assert.True(a128 >= a128Same); Assert.False(a128 >= b128);

        // Explicit ISpanFormattable / IUtf8SpanFormattable on invalid Rational<int>
        Rational<int> inv = default;
        Span<char> cbuf = stackalloc char[16];
        Span<char> ctiny = stackalloc char[3];
        Assert.True(((ISpanFormattable)inv).TryFormat(cbuf, out int cw, default, null));
        Assert.Equal("<invalid>", cbuf[..cw].ToString());
        Assert.False(((ISpanFormattable)inv).TryFormat(ctiny, out int cw0, default, null));
        Assert.Equal(0, cw0);
        Assert.True(((ISpanFormattable)a32).TryFormat(cbuf, out cw, default, null));
        Assert.Equal("1/3", cbuf[..cw].ToString());

        Span<byte> bbuf = stackalloc byte[16];
        Span<byte> btiny = stackalloc byte[3];
        Assert.True(((IUtf8SpanFormattable)inv).TryFormat(bbuf, out int bw, default, null));
        Assert.Equal("<invalid>", Encoding.UTF8.GetString(bbuf[..bw]));
        Assert.False(((IUtf8SpanFormattable)inv).TryFormat(btiny, out int bw0, default, null));
        Assert.Equal(0, bw0);
        Assert.True(((IUtf8SpanFormattable)a32).TryFormat(bbuf, out bw, default, null));
        Assert.Equal("1/3", Encoding.UTF8.GetString(bbuf[..bw]));

        // Explicit IParsable / ISpanParsable / IUtf8SpanParsable on Rational<int>, Rational64, Rational128
        Assert.Equal(R32(1, 3), ParseViaInterface<Rational<int>>("1/3"));
        Assert.Throws<FormatException>(() => ParseViaInterface<Rational<int>>("bad"));
        Assert.False(TryParseNullViaInterface<Rational<int>>());
        Assert.Throws<ArgumentNullException>(() => ParseStringNull<Rational<int>>());
        Assert.Throws<ArgumentNullException>(() => ParseStringNull<Rational64>());
        Assert.Throws<ArgumentNullException>(() => ParseStringNull<Rational128>());
        Assert.Throws<FormatException>(() => ParseUtf8Fail<Rational<int>>("bad"u8));
        Assert.Throws<FormatException>(() => ParseUtf8Fail<Rational64>("bad"u8));
        Assert.Throws<FormatException>(() => ParseUtf8Fail<Rational128>("bad"u8));

        // Edge parses: empty, +, -, +., >38 frac digits, >128 utf8 bytes, non-ASCII utf8, non-canonical zero bytes
        Assert.True(Rational<int>.TryParse("+5/2".AsSpan(), out var plus52));
        Assert.Equal(R32(5, 2), plus52);
        Assert.False(Rational<int>.TryParse("+".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse("-".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse("+.".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse(("0." + new string('1', 40)).AsSpan(), out _));
        Assert.False(Rational<int>.TryParse(new string('9', 45).AsSpan(), out _));
        Assert.False(Rational<int>.TryParse(ReadOnlySpan<byte>.Empty, out _));
        Assert.False(Rational<int>.TryParse(new byte[129], out _));
        Assert.False(Rational<int>.TryParse(new byte[] { (byte)'1', 0x80 }, out _));
        // TryRead with numerator == 0 and denominator == 2 (non-canonical zero -> false)
        Span<byte> nonCanon = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(nonCanon[..4], 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(nonCanon[4..], 2);
        Assert.False(Rational<int>.TryRead(nonCanon, IntegerEndianness.LittleEndian, out _));

        // explicit operator long overflow & AwayFromZero rounding
        Assert.Throws<OverflowException>(() => (long)Rational<Int128>.Create((Int128)long.MaxValue + 1, 1).Value);
        Assert.True(R32(1, 3).ToFixed64(FixedRounding.AwayFromZero).IsSuccess);
        Assert.True(R32(1, 3).ToDecimal(FixedRounding.AwayFromZero).IsSuccess);

        // SafeRational: ALL lanes sharing same denominator in Vector256 (0..3) AND Vector128 (4..5)
        Rational<int>[] sdL = [R32(1, 7), R32(2, 7), R32(3, 7), R32(-1, 7), R32(4, 7), R32(5, 7), R32(6, 7)];
        Rational<int>[] sdR = [R32(2, 7), R32(3, 7), R32(-1, 7), R32(5, 7), R32(1, 7), R32(-2, 7), R32(1, 7)];
        var sdV = new Rational<int>[7];
        var sdE = new ArithmeticError[7];
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddBatch(sdL, sdR, sdV, sdE));
        for (int i = 0; i < 7; i++) Assert.Equal(Rational<int>.Add(sdL[i], sdR[i]).Value, sdV[i]);
        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractBatch(sdL, sdR, sdV, sdE));
        for (int i = 0; i < 7; i++) Assert.Equal(Rational<int>.Subtract(sdL[i], sdR[i]).Value, sdV[i]);

        // SafeRational: negative Int32 denominator in SameDenominatorBatch (hits 256 + 128 + scalar)
        int[] n32L = [1, 2, 3, 4, 5, 6, 7];
        int[] n32R = [2, 3, 4, 5, 6, 7, 8];
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddSameDenominatorBatch(n32L, n32R, -6, sdV, sdE));
        for (int i = 0; i < 7; i++) Assert.Equal(Rational<int>.Add(R32(n32L[i], -6), R32(n32R[i], -6)).Value, sdV[i]);
        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractSameDenominatorBatch(n32L, n32R, -6, sdV, sdE));
        for (int i = 0; i < 7; i++) Assert.Equal(Rational<int>.Subtract(R32(n32L[i], -6), R32(n32R[i], -6)).Value, sdV[i]);

        // SafeRational: Int64 SameDenominatorBatch with overflow, underflow, and long.MinValue denominator
        long[] o64L = [long.MaxValue, long.MinValue, long.MaxValue, long.MinValue, 1, 2, 3];
        long[] o64R = [long.MaxValue, long.MinValue, 1, -1, 2, 3, 4];
        var o64V = new Rational64[7];
        var o64E = new ArithmeticError[7];
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddSameDenominatorBatch(o64L, o64R, 1L, o64V, o64E));
        Assert.Equal(ArithmeticError.Overflow, o64E[0]);
        Assert.Equal(ArithmeticError.Underflow, o64E[1]);
        Assert.Equal(ArithmeticError.Overflow, o64E[2]);
        Assert.Equal(ArithmeticError.Underflow, o64E[3]);
        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractSameDenominatorBatch(o64L, o64R, long.MinValue, o64V, o64E));
        Assert.Equal(ArithmeticError.Overflow, o64E[4]);

        // Unsupported backend (short) returns default/invalid for Zero, One, FromInteger
        Assert.False(Rational<short>.Zero.IsValid);
        Assert.False(Rational<short>.One.IsValid);
        Assert.False(Rational<short>.FromInteger((short)5).IsValid);
        var exNum = Assert.Throws<InvalidOperationException>(() => _ = default(Rational<int>).Numerator);
        Assert.False(string.IsNullOrWhiteSpace(exNum.Message));
        var exDen = Assert.Throws<InvalidOperationException>(() => _ = default(Rational<int>).Denominator);
        Assert.False(string.IsNullOrWhiteSpace(exDen.Message));

        // Exact Int128.MinValue and Int128.MaxValue in ToInt128
        Assert.Equal(Int128.MinValue, R128(Int128.MinValue, 1).ToInt128().Value);
        Assert.Equal(Int128.MaxValue, R128(Int128.MaxValue, 1).ToInt128().Value);
        // Right operand uninitialized in scalar tail (count == 1)
        var oneL = new[] { R32(1, 2) };
        var oneR = new Rational<int>[] { default };
        var oneV = new[] { R32(99, 1) };
        var oneE = new ArithmeticError[1];
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryAddBatch(oneL, oneR, oneV, oneE));
        Assert.Equal(ArithmeticError.Uninitialized, oneE[0]);
        Assert.Equal(default, oneV[0]);
        Array.Fill(oneV, R32(99, 1));
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryMultiplyBatch(oneL, oneR, oneV, oneE));
        Assert.Equal(ArithmeticError.Uninitialized, oneE[0]);
        Assert.Equal(default, oneV[0]);
        Array.Fill(oneV, R32(99, 1));
        Assert.Equal(BatchArithmeticError.None, SafeRational.TryDivideBatch(oneL, oneR, oneV, oneE));
        Assert.Equal(ArithmeticError.Uninitialized, oneE[0]);
        Assert.Equal(default, oneV[0]);

        // Rational.cs ToInt64 / ToFixed64 / ToDecimal exact boundary kills
        Assert.Equal(long.MaxValue, R128(long.MaxValue, 1).ToInt64().Value);
        Assert.Equal(long.MinValue, R128(long.MinValue, 1).ToInt64().Value);
        Assert.Equal(Fixed64.FromRaw(long.MinValue), R64(int.MinValue, 1).ToFixed64().Value);
        Assert.Equal(Fixed64.FromRaw((long)int.MaxValue << 32), R64(int.MaxValue, 1).ToFixed64().Value);
        Assert.Equal(Fixed64.FromRaw(long.MaxValue), R64(long.MaxValue, 1L << 32).ToFixed64().Value);
        Assert.True(R128(1, (Int128)1 << 28).ToDecimal(FixedRounding.Exact).IsSuccess);
        Assert.Equal(decimal.MaxValue, R128(((Int128)1 << 96) - 1, 1).ToDecimal(FixedRounding.Exact).Value);
        Assert.Equal(333333333.33333333333333333333m, R128(1_000_000_000, 3).ToDecimal(FixedRounding.ToZero).Value);

        // SafeRational SameDenominator vectorWidthUsed and Clear() on invalid denominator
        foreach (int cnt in new[] { 0, 1, 2, 3, 4, 6, 7 })
        {
            int[] a32s = new int[cnt]; int[] b32s = new int[cnt];
            var v32s = new Rational<int>[cnt]; var e32s = new ArithmeticError[cnt];
            Array.Fill(a32s, 1); Array.Fill(b32s, 2); Array.Fill(v32s, R32(9, 1));
            int expW32 = cnt >= 4 ? (System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated ? 256 : 128)
                : cnt >= 2 ? (System.Runtime.Intrinsics.Vector128.IsHardwareAccelerated ? 128 : 0) : 0;
            Assert.Equal(BatchArithmeticError.None, SafeRational.TrySameDenominatorBatchInt32Core(a32s, b32s, 5, v32s, e32s, false, out int w32));
            Assert.Equal(expW32, w32);
            Array.Fill(v32s, R32(9, 1));
            Assert.Equal(BatchArithmeticError.None, SafeRational.TrySameDenominatorBatchInt32Core(a32s, b32s, 0, v32s, e32s, false, out _));
            for (int k = 0; k < cnt; k++) Assert.Equal(default, v32s[k]);

            long[] a64s = new long[cnt]; long[] b64s = new long[cnt];
            var v64s = new Rational64[cnt]; var e64s = new ArithmeticError[cnt];
            Array.Fill(a64s, 1L); Array.Fill(b64s, 2L); Array.Fill(v64s, R64(9, 1));
            Assert.Equal(BatchArithmeticError.None, SafeRational.TrySameDenominatorBatchInt64Core(a64s, b64s, 5L, v64s, e64s, false));
            Array.Fill(v64s, R64(9, 1));
            Assert.Equal(BatchArithmeticError.None, SafeRational.TrySameDenominatorBatchInt64Core(a64s, b64s, 0L, v64s, e64s, false));
            for (int k = 0; k < cnt; k++) Assert.Equal(default, v64s[k]);
        }

        // Core Pass 6 Rational.cs kills
        Span<byte> exact3 = stackalloc byte[3];
        Assert.True(R32(1, 3).TryFormat(exact3, out int bw3) && bw3 == 3);
        Assert.False(Rational<short>.TryParse("1/2".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse("/2".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse("1/".AsSpan(), out _));
        byte[] u128 = new byte[128]; Array.Fill(u128, (byte)'0');
        Assert.True(Rational<int>.TryParse(u128, out var z128) && z128 == Rational<int>.Zero);
        Assert.False(Rational<int>.TryParse(new byte[] { 0x80 }, out _));
        Assert.Equal(0, default(Rational<int>).GetHashCode());
        Assert.NotEqual(0, R32(3, 5).GetHashCode());
        Assert.True(Rational<int>.TryParse("-2147483648".AsSpan(), out var rMin) && rMin == R32(int.MinValue, 1));
        Assert.True(Rational<int>.TryParse("2147483647".AsSpan(), out var rMax) && rMax == R32(int.MaxValue, 1));
        Assert.False(Rational<int>.TryParse("2147483648".AsSpan(), out _));
        Assert.True(Rational<int>.TryParse("0.9".AsSpan(), out var r09) && r09 == R32(9, 10));
        Assert.False(Rational<int>.TryParse("0.a".AsSpan(), out _));
        Assert.False(Rational<int>.TryParse("0.!".AsSpan(), out _));
        Assert.True(Rational<Int128>.TryParse(("0." + new string('0', 37) + "5").AsSpan(), out _));
        var feS = Assert.Throws<FormatException>(() => ParseViaInterface<Rational<int>>("bad"));
        Assert.False(string.IsNullOrWhiteSpace(feS.Message));
        var feU = Assert.Throws<FormatException>(() => ParseUtf8Fail<Rational<int>>("bad"u8));
        Assert.False(string.IsNullOrWhiteSpace(feU.Message));
    }

    [Fact]
    public void Rational_Pass7_MutationKills()
    {
        // Exception message assertions across Rational<T>, Rational64, Rational128 (Parse, Json, Overflow, InvalidOp, NotSupported)
        var opts = new JsonSerializerOptions();
        opts.Converters.Add(new RationalJsonConverterFactory());
        opts.Converters.Add(new Rational64JsonConverter());
        opts.Converters.Add(new Rational128JsonConverter());

        static void AssertJsonMsg(Action act)
        {
            var ex = Assert.Throws<JsonException>(act);
            Assert.False(string.IsNullOrWhiteSpace(ex.Message));
        }
        AssertJsonMsg(() => JsonSerializer.Serialize(default(Rational<int>), opts));
        AssertJsonMsg(() => JsonSerializer.Serialize(default(Rational64), opts));
        AssertJsonMsg(() => JsonSerializer.Serialize(default(Rational128), opts));
        AssertJsonMsg(() => JsonSerializer.Serialize(new Dictionary<Rational<int>, int> { [default] = 1 }, opts));
        AssertJsonMsg(() => JsonSerializer.Serialize(new Dictionary<Rational64, int> { [default] = 1 }, opts));
        AssertJsonMsg(() => JsonSerializer.Serialize(new Dictionary<Rational128, int> { [default] = 1 }, opts));
        AssertJsonMsg(() => JsonSerializer.Deserialize<Rational<int>>("true", opts));
        AssertJsonMsg(() => JsonSerializer.Deserialize<Rational64>("true", opts));
        AssertJsonMsg(() => JsonSerializer.Deserialize<Rational128>("true", opts));
        AssertJsonMsg(() => JsonSerializer.Deserialize<Rational<int>>("\"1/0\"", opts));
        AssertJsonMsg(() => JsonSerializer.Deserialize<Rational64>("\"1/0\"", opts));
        AssertJsonMsg(() => JsonSerializer.Deserialize<Rational128>("\"1/0\"", opts));
        AssertJsonMsg(() => JsonSerializer.Deserialize<Dictionary<Rational<int>, int>>("{\"bad\":1}", opts));
        AssertJsonMsg(() => JsonSerializer.Deserialize<Dictionary<Rational64, int>>("{\"bad\":1}", opts));
        AssertJsonMsg(() => JsonSerializer.Deserialize<Dictionary<Rational128, int>>("{\"bad\":1}", opts));

        var nse = Assert.Throws<NotSupportedException>(() => new RationalJsonConverterFactory().CreateConverter(typeof(Rational<short>), opts));
        Assert.False(string.IsNullOrWhiteSpace(nse.Message));

        var ioe = Assert.Throws<InvalidOperationException>(() => _ = default(Rational<int>).ToDouble());
        Assert.False(string.IsNullOrWhiteSpace(ioe.Message));
        var oe1 = Assert.Throws<OverflowException>(() => _ = (long)R128(Int128.MaxValue, 1));
        Assert.False(string.IsNullOrWhiteSpace(oe1.Message));
        var oe2 = Assert.Throws<OverflowException>(() => _ = (decimal)R128(Int128.MaxValue, 1));
        Assert.False(string.IsNullOrWhiteSpace(oe2.Message));

        // FormatException messages on Parse(string), Parse(span), Parse(utf8) for Rational<int>, Rational64, Rational128
        static void AssertFmtMsg(Action act)
        {
            var ex = Assert.Throws<FormatException>(act);
            Assert.False(string.IsNullOrWhiteSpace(ex.Message));
        }
        AssertFmtMsg(() => ParseStrViaInterface<Rational<int>>("bad"));
        AssertFmtMsg(() => ParseStrViaInterface<Rational64>("bad"));
        AssertFmtMsg(() => ParseStrViaInterface<Rational128>("bad"));
        AssertFmtMsg(() => ParseSpanViaInterface<Rational64>("bad"));
        AssertFmtMsg(() => ParseSpanViaInterface<Rational128>("bad"));
        AssertFmtMsg(() => ParseUtf8Fail<Rational64>("bad"u8));
        AssertFmtMsg(() => ParseUtf8Fail<Rational128>("bad"u8));
        Assert.False(TryParseNullViaInterface<Rational64>());
        Assert.False(TryParseNullViaInterface<Rational128>());

        // Multi-segment ReadOnlySequence<byte> to exercise HasValueSequence == true on all 3 JSON converters (Read & ReadAsPropertyName)
        static System.Buffers.ReadOnlySequence<byte> SplitSeq(string json)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            int mid = bytes.Length / 2;
            var first = new ByteSegment(bytes[..mid]);
            var last = first.Append(bytes[mid..]);
            return new System.Buffers.ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
        }
        static T ReadSplit<T>(System.Text.Json.Serialization.JsonConverter<T> conv, string json, JsonSerializerOptions o)
        {
            var r = new Utf8JsonReader(SplitSeq(json));
            Assert.True(r.Read());
            return conv.Read(ref r, typeof(T), o)!;
        }
        static T ReadPropSplit<T>(System.Text.Json.Serialization.JsonConverter<T> conv, string json, JsonSerializerOptions o)
        {
            var r = new Utf8JsonReader(SplitSeq(json));
            Assert.True(r.Read()); // StartObject
            Assert.True(r.Read()); // PropertyName
            return conv.ReadAsPropertyName(ref r, typeof(T), o);
        }
        var c32 = (System.Text.Json.Serialization.JsonConverter<Rational<int>>)new RationalJsonConverterFactory().CreateConverter(typeof(Rational<int>), opts)!;
        var c64 = new Rational64JsonConverter();
        var c128 = new Rational128JsonConverter();
        Assert.Equal(R32(12, 35), ReadSplit(c32, "\"12/35\"", opts));
        Assert.Equal(R32(12, 35), ReadPropSplit(c32, "{\"12/35\":1}", opts));
        Assert.Equal(R64(12, 35), ReadSplit(c64, "\"12/35\"", opts));
        Assert.Equal(R64(12, 35), ReadPropSplit(c64, "{\"12/35\":1}", opts));
        Assert.Equal(R128(12, 35), ReadSplit(c128, "\"12/35\"", opts));
        Assert.Equal(R128(12, 35), ReadPropSplit(c128, "{\"12/35\":1}", opts));

        // Rational128 < and > on equal values (L1387, L1389)
        var eq128a = R128(7, 11);
        var eq128b = R128(7, 11);
        Assert.False(eq128a < eq128b);
        Assert.False(eq128a > eq128b);

        // ToDecimal Overflow vs Underflow (L424)
        Assert.Equal(ArithmeticError.Overflow, R128(Int128.MaxValue, 1).ToDecimal(FixedRounding.ToEven).Error);
        Assert.Equal(ArithmeticError.Underflow, R128(Int128.MinValue, 1).ToDecimal(FixedRounding.ToEven).Error);

        // Rational<long> with long.MinValue (kills L767, L916) and Rational<int> with FixedRounding.ToEven exact half even vs odd (L883)
        var rLongMin = Rational<long>.Create(long.MinValue, 1);
        Assert.True(rLongMin.IsSuccess);
        Assert.Equal(long.MinValue, rLongMin.Value.Numerator);
        Assert.Equal(ArithmeticError.Overflow, Rational<long>.Create(long.MinValue, -1).Error);
        Assert.Equal(Fixed64.FromRaw(0), R32(1, 1).ToFixed64(FixedRounding.ToEven).IsSuccess ? Fixed64.FromRaw(0) : Fixed64.FromRaw(1));
        Assert.Equal(0L, R64(1, 1L << 33).ToFixed64(FixedRounding.ToEven).Value.RawValue); // exact half, q=0 even -> 0
        Assert.Equal(2L, R64(3, 1L << 33).ToFixed64(FixedRounding.ToEven).Value.RawValue); // exact half, q=1 odd -> 2

        // SafeRational Int64 SameDenominatorBatch subtract overflow & underflow (L818-819, L829)
        long[] subL = [long.MaxValue, long.MinValue];
        long[] subR = [long.MinValue, long.MaxValue];
        var subV = new Rational64[2];
        var subE = new ArithmeticError[2];
        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractSameDenominatorBatch(subL, subR, 1L, subV, subE));
        Assert.Equal(ArithmeticError.Overflow, subE[0]);
        Assert.Equal(ArithmeticError.Underflow, subE[1]);
        // Negative denominator flips Overflow/Underflow
        Assert.Equal(BatchArithmeticError.None, SafeRational.TrySubtractSameDenominatorBatch(subL, subR, -1L, subV, subE));
        Assert.Equal(ArithmeticError.Underflow, subE[0]);
        Assert.Equal(ArithmeticError.Overflow, subE[1]);
    }

    private sealed class ByteSegment : System.Buffers.ReadOnlySequenceSegment<byte>
    {
        public ByteSegment(ReadOnlyMemory<byte> memory) => Memory = memory;
        public ByteSegment Append(ReadOnlyMemory<byte> memory)
        {
            var next = new ByteSegment(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = next;
            return next;
        }
    }

    private static T ParseStrViaInterface<T>(string s) where T : IParsable<T> => T.Parse(s, null);
    private static T ParseSpanViaInterface<T>(string s) where T : ISpanParsable<T> => T.Parse(s.AsSpan(), null);
    private static T ParseStringNull<T>() where T : IParsable<T> => T.Parse(null!, null);
    private static T ParseUtf8Fail<T>(ReadOnlySpan<byte> u8) where T : IUtf8SpanParsable<T> => T.Parse(u8, null);
}

