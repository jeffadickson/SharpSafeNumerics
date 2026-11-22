// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SharpSafeNumerics.DecimalTests;

public sealed class ZeroAllocDecimal128AndSerializationTests
{
    [Fact]
    public void Decimal128_CoreArithmeticAndConversions_AllocateZeroBytes()
    {
        var a = IeeeDecimal<Decimal128>.Parse("123456789012345678901234567890.1234").Value;
        var b = IeeeDecimal<Decimal128>.Parse("987654321098765432109876543210.5678").Value;
        var c = IeeeDecimal<Decimal128>.Parse("0.0001").Value;
        var q = IeeeDecimal<Decimal128>.Parse("0.01").Value;
        Span<char> charBuf = stackalloc char[64];
        Span<byte> utf8Buf = stackalloc byte[64];
        ReadOnlySpan<byte> utf8In = "12345678901234567890.12345678901234"u8;

        // Warm up JIT and static tables.
        _ = IeeeDecimal<Decimal128>.Add(a, b);
        _ = IeeeDecimal<Decimal128>.Subtract(a, b);
        _ = IeeeDecimal<Decimal128>.Multiply(a, b);
        _ = IeeeDecimal<Decimal128>.Divide(a, b);
        _ = IeeeDecimal<Decimal128>.FusedMultiplyAdd(a, c, b);
        _ = IeeeDecimal<Decimal128>.Quantize(a, q);
        _ = IeeeDecimal<Decimal128>.ScaleB(a, 5);
        _ = IeeeDecimal<Decimal128>.FromInteger(Int128.MinValue);
        _ = IeeeDecimal<Decimal128>.FromInteger(UInt128.MaxValue);
        _ = IeeeDecimal<Decimal128>.ToInteger<Int128>(a);
        _ = IeeeDecimal<Decimal128>.FromDecimal(12345.6700m);
        _ = IeeeDecimal<Decimal128>.ToDecimal(a);
        _ = IeeeDecimal<Decimal128>.Parse("12345678901234567890.12345678901234");
        _ = IeeeDecimal<Decimal128>.ParseUtf8(utf8In);
        _ = IeeeDecimal<Decimal128>.Format(a, charBuf);
        _ = IeeeDecimal<Decimal128>.FormatUtf8(a, utf8Buf);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var add = IeeeDecimal<Decimal128>.Add(a, b);
        var sub = IeeeDecimal<Decimal128>.Subtract(a, b);
        var mul = IeeeDecimal<Decimal128>.Multiply(a, b);
        var div = IeeeDecimal<Decimal128>.Divide(a, b);
        var fma = IeeeDecimal<Decimal128>.FusedMultiplyAdd(a, c, b);
        var qtz = IeeeDecimal<Decimal128>.Quantize(a, q);
        var scl = IeeeDecimal<Decimal128>.ScaleB(a, 5);
        var fi1 = IeeeDecimal<Decimal128>.FromInteger(Int128.MinValue);
        var fi2 = IeeeDecimal<Decimal128>.FromInteger(UInt128.MaxValue);
        var ti1 = IeeeDecimal<Decimal128>.ToInteger<Int128>(IeeeDecimal<Decimal128>.Parse("123456789012345678901234567890").Value);
        var fd = IeeeDecimal<Decimal128>.FromDecimal(12345.6700m);
        var td = IeeeDecimal<Decimal128>.ToDecimal(fd.Value);
        var p1 = IeeeDecimal<Decimal128>.Parse("12345678901234567890.12345678901234");
        var p2 = IeeeDecimal<Decimal128>.ParseUtf8(utf8In);
        var f1 = IeeeDecimal<Decimal128>.Format(a, charBuf);
        var f2 = IeeeDecimal<Decimal128>.FormatUtf8(a, utf8Buf);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
        Assert.True(add.IsSuccess && sub.IsSuccess && mul.IsSuccess && div.IsSuccess && fma.IsSuccess);
        Assert.True(qtz.IsSuccess && scl.IsSuccess && fi1.IsSuccess && fi2.IsSuccess && ti1.IsSuccess);
        Assert.True(fd.IsSuccess && td.IsSuccess && p1.IsSuccess && p2.IsSuccess && f1.IsSuccess && f2.IsSuccess);
        Assert.Equal(12345.6700m, td.Value);
    }

    [Fact]
    public void FromDecimalAndToDecimal_PreserveSignCohortAndRoundingPolicies()
    {
        // Preserves trailing zeros (cohort) and sign.
        decimal negZero = -0.00m;
        var d64Zero = IeeeDecimal<Decimal64>.FromDecimal(negZero);
        Assert.True(d64Zero.IsSuccess);
        Assert.Equal(IeeeDecimalFlags.None, d64Zero.Flags);
        Assert.True(IeeeDecimal<Decimal64>.IsSignMinus(d64Zero.Value).Value);
        Assert.Equal(-2, IeeeDecimal<Decimal64>.Quantum(d64Zero.Value).Value);

        var backZero = IeeeDecimal<Decimal64>.ToDecimal(d64Zero.Value);
        Assert.True(backZero.IsSuccess);
        Assert.True(decimal.IsNegative(backZero.Value));
        Assert.Equal((byte)2, backZero.Value.Scale);
        Assert.Equal("0.00", backZero.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Exact decimal.MaxValue and decimal.MinValue round-trip through Decimal128.
        var max128 = IeeeDecimal<Decimal128>.FromDecimal(decimal.MaxValue);
        Assert.True(max128.IsSuccess);
        Assert.Equal(IeeeDecimalFlags.None, max128.Flags);
        Assert.Equal(decimal.MaxValue, IeeeDecimal<Decimal128>.ToDecimal(max128.Value).Value);

        var min128 = IeeeDecimal<Decimal128>.FromDecimal(decimal.MinValue);
        Assert.True(min128.IsSuccess);
        Assert.Equal(IeeeDecimalFlags.None, min128.Flags);
        Assert.Equal(decimal.MinValue, IeeeDecimal<Decimal128>.ToDecimal(min128.Value).Value);

        // Out-of-range Decimal128 signals Invalid when converting to System.Decimal.
        var huge = IeeeDecimal<Decimal128>.Parse("1E30").Value;
        var hugeToDec = IeeeDecimal<Decimal128>.ToDecimal(huge);
        Assert.Equal(IeeeDecimalFlags.Invalid, hugeToDec.Flags);
        Assert.Equal(0m, hugeToDec.Value);

        // High-precision Decimal128 rounds cleanly under directed rounding modes.
        var oneThird = IeeeDecimal<Decimal128>.Divide(
            IeeeDecimal<Decimal128>.Parse("1").Value,
            IeeeDecimal<Decimal128>.Parse("3").Value).Value;
        var toEven = IeeeDecimal<Decimal128>.ToDecimal(oneThird, new(IeeeDecimalRounding.ToNearestEven));
        var toPos = IeeeDecimal<Decimal128>.ToDecimal(oneThird, new(IeeeDecimalRounding.TowardPositive));
        Assert.Equal(IeeeDecimalFlags.Inexact, toEven.Flags);
        Assert.Equal(IeeeDecimalFlags.Inexact, toPos.Flags);
        Assert.True(toPos.Value > toEven.Value);
    }

    [Fact]
    public void JsonConverterFactory_RoundTripsAllThreeFormatsSpecialValuesAndDictionaryKeys()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new IeeeDecimalJsonConverterFactory());

        // Cohort preservation & exact string round-trip.
        var d64 = IeeeDecimal<Decimal64>.Parse("1.2500").Value;
        string json64 = JsonSerializer.Serialize(d64, options);
        Assert.Equal("\"12500E-4\"", json64);
        var rt64 = JsonSerializer.Deserialize<Decimal64>(json64, options);
        Assert.Equal(IeeeDecimal<Decimal64>.EncodeBinaryBits(d64).Value, IeeeDecimal<Decimal64>.EncodeBinaryBits(rt64).Value);

        // Raw JSON number deserialization without binary double precision loss (34 digits!).
        string rawJson128 = "123456789012345678901234567890.1234";
        var fromNum128 = JsonSerializer.Deserialize<Decimal128>(rawJson128, options);
        Assert.Equal(
            IeeeDecimal<Decimal128>.EncodeBinaryBits(IeeeDecimal<Decimal128>.Parse(rawJson128).Value).Value,
            IeeeDecimal<Decimal128>.EncodeBinaryBits(fromNum128).Value);

        // Special values: -0, Infinity, -Infinity, NaN42, sNaN7.
        var specials = new[]
        {
            IeeeDecimal<Decimal32>.Parse("-0.0").Value,
            IeeeDecimal<Decimal32>.Parse("Infinity").Value,
            IeeeDecimal<Decimal32>.Parse("-Infinity").Value,
            IeeeDecimal<Decimal32>.CreateNaNBits(42, signaling: false).Value,
            IeeeDecimal<Decimal32>.CreateNaNBits(7, signaling: true).Value,
        };
        foreach (var s in specials)
        {
            string j = JsonSerializer.Serialize(s, options);
            var back = JsonSerializer.Deserialize<Decimal32>(j, options);
            Assert.Equal(IeeeDecimal<Decimal32>.EncodeBinaryBits(s).Value, IeeeDecimal<Decimal32>.EncodeBinaryBits(back).Value);
        }

        // Dictionary key serialization via ReadAsPropertyName / WriteAsPropertyName.
        var map = new Dictionary<Decimal64, int>
        {
            [IeeeDecimal<Decimal64>.Parse("10.50").Value] = 1,
            [IeeeDecimal<Decimal64>.Parse("-0.25").Value] = 2,
        };
        string mapJson = JsonSerializer.Serialize(map, options);
        var rtMap = JsonSerializer.Deserialize<Dictionary<Decimal64, int>>(mapJson, options);
        Assert.NotNull(rtMap);
        Assert.Equal(2, rtMap.Count);

        // Invalid token rejected with JsonException.
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Decimal64>("true", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Decimal64>("\"not-a-decimal\"", options));
    }

    [Fact]
    public void FormatUtf8AndParseUtf8_MatchCharFormatAndParse()
    {
        var values = new[]
        {
            IeeeDecimal<Decimal128>.Parse("-0.00").Value,
            IeeeDecimal<Decimal128>.Parse("1234567890123456789012345678901234E-10").Value,
            IeeeDecimal<Decimal128>.Parse("-Infinity").Value,
            IeeeDecimal<Decimal128>.CreateNaNBits(987654321, signaling: true).Value,
        };

        Span<char> chars = stackalloc char[64];
        Span<byte> utf8 = stackalloc byte[64];
        foreach (var v in values)
        {
            var fc = IeeeDecimal<Decimal128>.Format(v, chars);
            var fu = IeeeDecimal<Decimal128>.FormatUtf8(v, utf8);
            Assert.True(fc.IsSuccess && fu.IsSuccess);
            Assert.Equal(new string(chars[..fc.Value]), Encoding.UTF8.GetString(utf8[..fu.Value]));

            var parsed = IeeeDecimal<Decimal128>.ParseUtf8(utf8[..fu.Value]);
            Assert.True(parsed.IsSuccess);
            Assert.Equal(IeeeDecimal<Decimal128>.EncodeBinaryBits(v).Value, IeeeDecimal<Decimal128>.EncodeBinaryBits(parsed.Value).Value);
        }

        // Non-ASCII byte rejected cleanly.
        Assert.False(IeeeDecimal<Decimal64>.ParseUtf8(new byte[] { 0xC2, 0xA0 }).IsSuccess);
    }

    [Fact]
    public void Decimal128_IntegerBoundaryConversions_MatchExactValues()
    {
        var min128 = IeeeDecimal<Decimal128>.FromInteger(Int128.MinValue);
        Assert.True(min128.IsSuccess);
        Assert.Equal(IeeeDecimalFlags.Inexact, min128.Flags);

        var max128 = IeeeDecimal<Decimal128>.FromInteger(UInt128.MaxValue);
        Assert.True(max128.IsSuccess);
        Assert.Equal(IeeeDecimalFlags.Inexact, max128.Flags);

        long exactLong = -9_000_000_000_000_000_000L;
        var decLong = IeeeDecimal<Decimal128>.FromInteger(exactLong);
        Assert.Equal(IeeeDecimalFlags.None, decLong.Flags);
        var backLong = IeeeDecimal<Decimal128>.ToInteger<long>(decLong.Value);
        Assert.Equal(exactLong, backLong.Value);
        Assert.Equal(IeeeDecimalFlags.None, backLong.Flags);

        // Negative into unsigned must signal Invalid.
        var negToUlong = IeeeDecimal<Decimal128>.ToInteger<ulong>(decLong.Value);
        Assert.Equal(IeeeDecimalFlags.Invalid, negToUlong.Flags);
        Assert.Equal(0UL, negToUlong.Value);
    }
}
