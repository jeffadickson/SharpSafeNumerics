// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SharpSafeNumerics.UnitTests;

public sealed class Fixed64AndBoundedMutationKillTests
{
    private readonly struct Range0To100 : IStaticIntegerRange<int>
    {
        public static int Minimum => 0;
        public static int Maximum => 100;
    }

    private static Fixed64 F(long whole) => Fixed64.FromRaw(whole << 32);

    [Fact]
    public void Bounded_InvalidFormatting_HashCode_TryGetValue_And_OrderOperators()
    {
        Bounded<int, Range0To100> inv = default;
        Assert.Equal(ArithmeticError.None, Bounded<int, Range0To100>.TryCreate(42, out var a));
        Assert.Equal(ArithmeticError.None, Bounded<int, Range0To100>.TryCreate(42, out var b));
        Assert.Equal(ArithmeticError.None, Bounded<int, Range0To100>.TryCreate(50, out var c));

        Assert.False(inv.TryGetValue(out int iv));
        Assert.Equal(0, iv);
        Assert.True(a.TryGetValue(out int av));
        Assert.Equal(42, av);

        Assert.Equal(0, inv.GetHashCode());
        Assert.Equal(42.GetHashCode(), a.GetHashCode());

        // < and > on equal values must be false
        Assert.False(a < b);
        Assert.False(a > b);
        Assert.True(a < c);
        Assert.True(c > a);

        // ToString(format, provider) via IFormattable on valid & invalid
        Assert.Equal("<invalid>", ((IFormattable)inv).ToString("D", CultureInfo.InvariantCulture));
        Assert.Equal("<invalid>", ((IFormattable)inv).ToString("D", null));
        Assert.Equal("0042", ((IFormattable)a).ToString("D4", CultureInfo.InvariantCulture));
        Assert.Equal("42", ((IFormattable)a).ToString(null, null));

        // ISpanFormattable & IUtf8SpanFormattable on invalid (both sufficient and too-small buffers)
        Span<char> cbuf = stackalloc char[16];
        Span<char> ctiny = stackalloc char[3];
        Assert.True(((ISpanFormattable)inv).TryFormat(cbuf, out int cw, default, null));
        Assert.Equal("<invalid>", cbuf[..cw].ToString());
        Assert.False(((ISpanFormattable)inv).TryFormat(ctiny, out int cw0, default, null));
        Assert.Equal(0, cw0);

        Span<byte> bbuf = stackalloc byte[16];
        Span<byte> btiny = stackalloc byte[3];
        Assert.True(((IUtf8SpanFormattable)inv).TryFormat(bbuf, out int bw, default, null));
        Assert.Equal("<invalid>", Encoding.UTF8.GetString(bbuf[..bw]));
        Assert.False(((IUtf8SpanFormattable)inv).TryFormat(btiny, out int bw0, default, null));
        Assert.Equal(0, bw0);
    }

    [Fact]
    public void Fixed64_Parsing_Formatting_Utf8_Json_And_MinMaxClamp()
    {
        // Explicit IParsable / ISpanParsable / IUtf8SpanParsable
        Assert.Equal(F(3), ParseViaInterface<Fixed64>("3"));
        Assert.Throws<FormatException>(() => ParseViaInterface<Fixed64>("not-a-number"));
        Assert.Throws<FormatException>(() => ParseSpanViaInterface<Fixed64>("bad"));
        Assert.False(TryParseNullViaInterface<Fixed64>());
        Assert.Throws<ArgumentNullException>(() => ParseStringViaInterface<Fixed64>(null!));
        Assert.Throws<FormatException>(() => ParseUtf8ViaInterface<Fixed64>("bad"u8));

        // UTF-8 format & parse edge cases
        Span<byte> u8 = stackalloc byte[64];
        Span<byte> tiny8 = stackalloc byte[1];
        var half = Fixed64.FromRaw(1L << 31);
        Assert.True(half.TryFormat(u8, out int bw));
        Assert.Equal("0.5", Encoding.UTF8.GetString(u8[..bw]));
        Assert.False(half.TryFormat(tiny8, out _));
        Assert.False(Fixed64.TryParse(ReadOnlySpan<byte>.Empty, out _));
        Assert.False(Fixed64.TryParse(new byte[129], out _));
        Assert.False(Fixed64.TryParse(new byte[] { (byte)'1', 0x80 }, out _));

        // JSON converter error paths
        var opts = new JsonSerializerOptions();
        opts.Converters.Add(new Fixed64JsonConverter());
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Fixed64>("true", opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Fixed64>("\"0.3\"", opts));

        // Min / Max / Clamp
        var neg = F(-2);
        var zero = F(0);
        var pos = F(5);
        Assert.Equal(neg, SafeFixed.Min(neg, pos));
        Assert.Equal(neg, SafeFixed.Min(pos, neg));
        Assert.Equal(pos, SafeFixed.Max(neg, pos));
        Assert.Equal(pos, SafeFixed.Max(pos, neg));
        Assert.Equal(zero, SafeFixed.Clamp(zero, neg, pos).Value);
        Assert.Equal(neg, SafeFixed.Clamp(F(-9), neg, pos).Value);
        Assert.Equal(pos, SafeFixed.Clamp(F(9), neg, pos).Value);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Clamp(zero, pos, neg).Error);
    }

    private static T ParseSpanViaInterface<T>(ReadOnlySpan<char> s) where T : ISpanParsable<T> => T.Parse(s, null);
    private static T ParseStringViaInterface<T>(string s) where T : IParsable<T> => T.Parse(s, null);
    private static bool TryParseNullViaInterface<T>() where T : IParsable<T> => T.TryParse(null, null, out _);
    private static T ParseUtf8ViaInterface<T>(ReadOnlySpan<byte> utf8) where T : IUtf8SpanParsable<T> => T.Parse(utf8, null);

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

    [Fact]
    public void Fixed64_ToInt64_Parse_FromDecimal_ToDecimal_AllRoundingModes()
    {
        // Invalid rounding enum
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.ToInt64(F(1), (FixedRounding)99).Error);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.Parse("1.5", (FixedRounding)99).Error);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.FromDecimal(1.5m, (FixedRounding)99).Error);
        Assert.Equal(ArithmeticError.OutOfRange, SafeFixed.ToDecimal(F(1), (FixedRounding)99).Error);

        // ToInt64 all rounding modes on +1.5, -1.5, +2.5, -2.5, +1.25, -1.25
        var p15 = Fixed64.FromRaw((1L << 32) + (1L << 31));
        var n15 = Fixed64.FromRaw(-((1L << 32) + (1L << 31)));
        var p25 = Fixed64.FromRaw((2L << 32) + (1L << 31));
        var p125 = Fixed64.FromRaw((1L << 32) + (1L << 30));
        var n125 = Fixed64.FromRaw(-((1L << 32) + (1L << 30)));

        Assert.Equal(2L, SafeFixed.ToInt64(p15, FixedRounding.ToEven).Value);
        Assert.Equal(-2L, SafeFixed.ToInt64(n15, FixedRounding.ToEven).Value);
        Assert.Equal(2L, SafeFixed.ToInt64(p25, FixedRounding.ToEven).Value);
        Assert.Equal(2L, SafeFixed.ToInt64(p125, FixedRounding.AwayFromZero).Value);
        Assert.Equal(-2L, SafeFixed.ToInt64(n125, FixedRounding.AwayFromZero).Value);
        Assert.Equal(1L, SafeFixed.ToInt64(p125, FixedRounding.Floor).Value);
        Assert.Equal(-2L, SafeFixed.ToInt64(n125, FixedRounding.Floor).Value);
        Assert.Equal(2L, SafeFixed.ToInt64(p125, FixedRounding.Ceiling).Value);
        Assert.Equal(-1L, SafeFixed.ToInt64(n125, FixedRounding.Ceiling).Value);
        Assert.Equal(1L, SafeFixed.ToInt64(p15, FixedRounding.ToZero).Value);
        Assert.Equal(-1L, SafeFixed.ToInt64(n15, FixedRounding.ToZero).Value);

        // Parse with '+', leading/trailing zeros, overflow/underflow, long fraction with sticky digits, all rounding modes
        Assert.Equal(F(42), SafeFixed.Parse("+0042.000", FixedRounding.Exact).Value);
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.Parse("2147483649", FixedRounding.Exact).Error);
        Assert.Equal(ArithmeticError.Underflow, SafeFixed.Parse("-2147483649", FixedRounding.Exact).Error);
        const string longFrac = "0.333333333333333333333333333333333333";
        var pfZero = SafeFixed.Parse(longFrac, FixedRounding.ToZero);
        var pfAway = SafeFixed.Parse(longFrac, FixedRounding.AwayFromZero);
        var pfEven = SafeFixed.Parse(longFrac, FixedRounding.ToEven);
        var pfCeil = SafeFixed.Parse(longFrac, FixedRounding.Ceiling);
        var pfFloor = SafeFixed.Parse("-" + longFrac, FixedRounding.Floor);
        Assert.True(pfZero.IsSuccess && pfAway.IsSuccess && pfEven.IsSuccess && pfCeil.IsSuccess && pfFloor.IsSuccess);
        Assert.Equal(pfZero.Value.RawValue + 1, pfAway.Value.RawValue);
        Assert.Equal(pfAway.Value.RawValue, pfCeil.Value.RawValue);
        Assert.Equal(-(pfZero.Value.RawValue + 1), pfFloor.Value.RawValue);

        // FromDecimal: overflow/underflow, exact, inexact across all rounding modes
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.FromDecimal(3_000_000_000m, FixedRounding.ToEven).Error);
        Assert.Equal(ArithmeticError.Underflow, SafeFixed.FromDecimal(-3_000_000_000m, FixedRounding.ToEven).Error);
        Assert.Equal(ArithmeticError.Inexact, SafeFixed.FromDecimal(0.1m, FixedRounding.Exact).Error);
        var fdZero = SafeFixed.FromDecimal(0.1m, FixedRounding.ToZero);
        var fdAway = SafeFixed.FromDecimal(0.1m, FixedRounding.AwayFromZero);
        var fdFloor = SafeFixed.FromDecimal(-0.1m, FixedRounding.Floor);
        var fdCeil = SafeFixed.FromDecimal(0.1m, FixedRounding.Ceiling);
        var fdEven = SafeFixed.FromDecimal(0.1m, FixedRounding.ToEven);
        Assert.True(fdZero.IsSuccess && fdAway.IsSuccess && fdFloor.IsSuccess && fdCeil.IsSuccess && fdEven.IsSuccess);
        Assert.Equal(fdZero.Value.RawValue + 1, fdAway.Value.RawValue);
        Assert.Equal(fdAway.Value.RawValue, fdCeil.Value.RawValue);
        Assert.Equal(-(fdZero.Value.RawValue + 1), fdFloor.Value.RawValue);
        var fdMin = SafeFixed.FromDecimal(int.MinValue, FixedRounding.Exact);
        Assert.True(fdMin.IsSuccess);
        Assert.Equal(Fixed64.FromRaw(long.MinValue), fdMin.Value);

        // ToDecimal: integer-only pos/neg, exact fraction, and inexact large intPart (hits CountUInt32Digits & scale loop)
        Assert.Equal(123m, SafeFixed.ToDecimal(F(123), FixedRounding.Exact).Value);
        Assert.Equal(-123m, SafeFixed.ToDecimal(F(-123), FixedRounding.Exact).Value);
        Assert.Equal(0.25m, SafeFixed.ToDecimal(Fixed64.FromRaw(1L << 30), FixedRounding.Exact).Value);

        var maxF = Fixed64.FromRaw(long.MaxValue);
        var minPlus1 = Fixed64.FromRaw(long.MinValue + 1);
        Assert.Equal(ArithmeticError.Inexact, SafeFixed.ToDecimal(maxF, FixedRounding.Exact).Error);
        var tdZero = SafeFixed.ToDecimal(maxF, FixedRounding.ToZero);
        var tdAway = SafeFixed.ToDecimal(maxF, FixedRounding.AwayFromZero);
        var tdEven = SafeFixed.ToDecimal(maxF, FixedRounding.ToEven);
        var tdCeil = SafeFixed.ToDecimal(maxF, FixedRounding.Ceiling);
        var tdFloorNeg = SafeFixed.ToDecimal(minPlus1, FixedRounding.Floor);
        Assert.True(tdZero.IsSuccess && tdAway.IsSuccess && tdEven.IsSuccess && tdCeil.IsSuccess && tdFloorNeg.IsSuccess);
        Assert.True(tdAway.Value > tdZero.Value);
        Assert.Equal(tdAway.Value, tdCeil.Value);
        Assert.True(tdFloorNeg.Value < SafeFixed.ToDecimal(minPlus1, FixedRounding.ToZero).Value);

        var eps = Fixed64.FromRaw(1);
        Assert.Equal(ArithmeticError.Inexact, SafeFixed.ToDecimal(eps, FixedRounding.Exact).Error);
        Assert.True(SafeFixed.ToDecimal(eps, FixedRounding.ToEven).IsSuccess);
        Assert.Equal(0.0000000002328306436538696290m, SafeFixed.ToDecimal(eps, FixedRounding.AwayFromZero).Value);
        Assert.Equal(0.0000000002328306436538696289m, SafeFixed.ToDecimal(eps, FixedRounding.ToZero).Value);

        // Sqrt across rounding modes
        var two = F(2);
        var sZero = SafeFixed.Sqrt(two, FixedRounding.ToZero);
        var sAway = SafeFixed.Sqrt(two, FixedRounding.AwayFromZero);
        var sEven = SafeFixed.Sqrt(two, FixedRounding.ToEven);
        Assert.True(sZero.IsSuccess && sAway.IsSuccess && sEven.IsSuccess);
        Assert.Equal(sZero.Value.RawValue + 1, sAway.Value.RawValue);
    }

    [Fact]
    public void Fixed64_TryMultiplyBatch_AllBufferContractErrors()
    {
        Fixed64[] a = [F(1), F(2), Fixed64.FromRaw(long.MaxValue)];
        Fixed64[] b = [F(3), F(-4), F(2)];
        var v = new Fixed64[3];
        var e = new ArithmeticError[3];

        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeFixed.TryMultiplyBatch(a, b.AsSpan(0, 2), v, e));
        Assert.Equal(BatchArithmeticError.DestinationTooSmall, SafeFixed.TryMultiplyBatch(a, b, v.AsSpan(0, 2), e));
        Assert.Equal(BatchArithmeticError.DestinationTooSmall, SafeFixed.TryMultiplyBatch(a, b, v, e.AsSpan(0, 2)));
        Assert.Equal(BatchArithmeticError.OverlappingBuffers, SafeFixed.TryMultiplyBatch(a, b, a, e));
        Assert.Equal(BatchArithmeticError.OverlappingBuffers, SafeFixed.TryMultiplyBatch(a, b, b, e));
        Assert.Equal(BatchArithmeticError.None, SafeFixed.TryMultiplyBatch(a, b, v, e));
        Assert.Equal(F(3), v[0]);
        Assert.Equal(ArithmeticError.None, e[0]);
        Assert.Equal(F(-8), v[1]);
        Assert.Equal(ArithmeticError.Overflow, e[2]);
    }

    [Fact]
    public void Fixed64_TryFormat_EmptyAndTiny_And_ExactHalfToEven()
    {
        Assert.False(F(0).TryFormat(Span<char>.Empty, out _));
        Assert.False(F(-1).TryFormat(Span<char>.Empty, out _));
        Assert.False(F(123).TryFormat(stackalloc char[2], out _));
        Assert.False(Fixed64.FromRaw((1L << 32) + (1L << 31)).TryFormat(stackalloc char[2], out _));

        // Exact half ULP in Q32.32 = 2^-33 = 0.000000000116415321826934814453125
        // Parse & FromDecimal with 1*2^-33 (even=0 -> stays 0) and 3*2^-33 (odd=1 -> rounds to 2)
        const string halfUlpStr = "0.000000000116415321826934814453125";
        const string threeHalfUlpStr = "0.000000000349245965480804443359375";
        Assert.Equal(0L, SafeFixed.Parse(halfUlpStr, FixedRounding.ToEven).Value.RawValue);
        Assert.Equal(2L, SafeFixed.Parse(threeHalfUlpStr, FixedRounding.ToEven).Value.RawValue);
        Assert.Equal(1L, SafeFixed.Parse(halfUlpStr, FixedRounding.AwayFromZero).Value.RawValue);
        Assert.Equal(-1L, SafeFixed.Parse("-" + halfUlpStr, FixedRounding.Floor).Value.RawValue);

        // FromDecimal ToEven & AwayFromZero with 0.5m * 2^-0 -> exact, and 0.1m / -0.1m
        Assert.True(SafeFixed.FromDecimal(-0.1m, FixedRounding.ToEven).IsSuccess);
        Assert.True(SafeFixed.FromDecimal(-0.1m, FixedRounding.AwayFromZero).IsSuccess);
        Assert.True(SafeFixed.FromDecimal(-0.1m, FixedRounding.Ceiling).IsSuccess);
        Assert.True(SafeFixed.FromDecimal(-0.1m, FixedRounding.ToZero).IsSuccess);

        // Additional Fixed64 boundary kills: <, >, exact buffer lengths, 128-byte UTF-8, 0x80, exception messages, tiny ToInt64, sticky half, Abs, Clamp(min==max), large bits[2] decimal
        Fixed64 f1a = F(1), f1b = F(1);
        Assert.False(f1a < f1b);
        Assert.False(f1a > f1b);
        Span<char> c1 = stackalloc char[1];
        Assert.True(F(0).TryFormat(c1, out int cw1) && cw1 == 1);
        Span<char> c2 = stackalloc char[2];
        Assert.True(F(-1).TryFormat(c2, out int cw2) && cw2 == 2);
        Span<byte> b1 = stackalloc byte[1];
        Assert.True(F(0).TryFormat(b1, out int bw1) && bw1 == 1);
        byte[] exact128 = new byte[128];
        Array.Fill(exact128, (byte)'0');
        Assert.True(Fixed64.TryParse(exact128, out var z128) && z128 == F(0));
        Assert.False(Fixed64.TryParse(new byte[] { 0x80 }, out _));

        var fe1 = Assert.Throws<FormatException>(() => ParseSpanViaInterface<Fixed64>("bad"));
        Assert.False(string.IsNullOrWhiteSpace(fe1.Message));
        var fe2 = Assert.Throws<FormatException>(() => ParseUtf8ViaInterface<Fixed64>("bad"u8));
        Assert.False(string.IsNullOrWhiteSpace(fe2.Message));
        var opts = new JsonSerializerOptions(); opts.Converters.Add(new Fixed64JsonConverter());
        var je1 = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Fixed64>("true", opts));
        Assert.False(string.IsNullOrWhiteSpace(je1.Message));
        var je2 = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Fixed64>("\"0.3\"", opts));
        Assert.False(string.IsNullOrWhiteSpace(je2.Message));

        // Tiny positive/negative ToInt64 across Floor/Ceiling/ToEven
        Assert.Equal(0L, SafeFixed.ToInt64(Fixed64.FromRaw(1), FixedRounding.Floor).Value);
        Assert.Equal(1L, SafeFixed.ToInt64(Fixed64.FromRaw(1), FixedRounding.Ceiling).Value);
        Assert.Equal(-1L, SafeFixed.ToInt64(Fixed64.FromRaw(-1), FixedRounding.Floor).Value);
        Assert.Equal(0L, SafeFixed.ToInt64(Fixed64.FromRaw(-1), FixedRounding.Ceiling).Value);
        Assert.Equal(0L, SafeFixed.ToInt64(Fixed64.FromRaw(1), FixedRounding.ToEven).Value);
        Assert.Equal(0L, SafeFixed.ToInt64(Fixed64.FromRaw(1L << 31), FixedRounding.ToEven).Value);

        // Parse overflow with intPart == 2^31 and sticky digit on exact half
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.Parse("2147483648.5", FixedRounding.ToZero).Error);
        const string stickyHalf = "0.000000000116415321826934814453125000001";
        Assert.Equal(1L, SafeFixed.Parse(stickyHalf, FixedRounding.ToEven).Value.RawValue);

        // Abs positive/zero, Clamp min == max, FromDecimal with non-zero bits[2]
        Assert.Equal(F(5), SafeFixed.Abs(F(5)).Value);
        Assert.Equal(F(0), SafeFixed.Abs(F(0)).Value);
        Assert.Equal(F(3), SafeFixed.Clamp(F(3), F(3), F(3)).Value);
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.FromDecimal(decimal.MaxValue, FixedRounding.ToEven).Error);
        Assert.True(SafeFixed.FromDecimal(123456.7890123456789012345678m, FixedRounding.ToEven).IsSuccess);

        // Fixed64 ToDecimal: exactFracDigits == 28 (raw = 1<<4 = 2^-28, uses bits[2]) and multi-digit intPart + fracPart=1
        var twoNeg28 = SafeFixed.ToDecimal(Fixed64.FromRaw(1L << 4), FixedRounding.Exact);
        Assert.True(twoNeg28.IsSuccess);
        Assert.Equal(0.0000000037252902984619140625m, twoNeg28.Value);
        Assert.Equal(1.0000000002328306436538696289m, SafeFixed.ToDecimal(Fixed64.FromRaw((1L << 32) + 1), FixedRounding.ToZero).Value);
        Assert.Equal(1000.0000000002328306436538696m, SafeFixed.ToDecimal(Fixed64.FromRaw((1000L << 32) + 1), FixedRounding.ToZero).Value);
        Assert.Equal(2147483647m, SafeFixed.ToDecimal(Fixed64.FromRaw((long)int.MaxValue << 32), FixedRounding.Exact).Value);
    }

    [Fact]
    public void Fixed64_Pass7_MutationKills()
    {
        // TryFormat exact buffer length = 1 + fracDigits (L106)
        var half = Fixed64.FromRaw(1L << 31); // "0.5" -> 3 chars (int=1, dot=1, frac=1)
        Span<char> c3 = stackalloc char[3];
        Assert.True(half.TryFormat(c3, out int cw3) && cw3 == 3 && c3.SequenceEqual("0.5"));
        Assert.False(half.TryFormat(stackalloc char[2], out _));

        // Parse(string?) throwing FormatException with non-empty message (L192), TryParse((string?)null) (L197)
        var feStr = Assert.Throws<FormatException>(() => ParseStringViaInterface<Fixed64>("not_a_fixed"));
        Assert.False(string.IsNullOrWhiteSpace(feStr.Message));
        Assert.False(TryParseStringNullViaInterface<Fixed64>());

        // ToInt64 FixedRounding.ToEven: 0.5 -> 0 (even), 1.5 -> 2 (odd->even), 0.75 -> 1 (L361)
        Assert.Equal(0L, SafeFixed.ToInt64(Fixed64.FromRaw(1L << 31), FixedRounding.ToEven).Value);
        Assert.Equal(2L, SafeFixed.ToInt64(Fixed64.FromRaw((1L << 32) + (1L << 31)), FixedRounding.ToEven).Value);
        Assert.Equal(1L, SafeFixed.ToInt64(Fixed64.FromRaw((1L << 31) + (1L << 30)), FixedRounding.ToEven).Value);
        Assert.Equal(-2L, SafeFixed.ToInt64(Fixed64.FromRaw(-((1L << 32) + (1L << 31))), FixedRounding.ToEven).Value);

        // Parse: exact half with >19 fractional digits and sticky digit beyond prefixLen (L428, L430), intPart == 2^31 + 1 (L414)
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.Parse("2147483649", FixedRounding.ToZero).Error);
        const string stickyFar = "0.00000000011641532182693481445312500000000001";
        Assert.Equal(1L, SafeFixed.Parse(stickyFar, FixedRounding.ToEven).Value.RawValue);

        // FromDecimal: exact half ULP in decimal? 2^-33 = 0.000000000116415321826934814453125 (33 frac digits > 28),
        // but 1/5^10 or 5*2^-33? No, decimal max scale is 28, so fracR == diff happens when (coeff * 2^32) % 10^scale == 10^scale / 2!
        // That happens whenever 10^scale / 2 is divisible by 2^32? No, 10^scale = 2^scale * 5^scale; for scale=28, 2^32 * coeff / (2^28 * 5^28) = 16*coeff / 5^28 (odd denom, never exact half).
        // Still test rawMag == long.MaxValue boundary (L595): 2147483647.999999999767169356346130371 -> raw = long.MaxValue
        var nearMax = SafeFixed.FromDecimal(2147483647.9999999997671693563m, FixedRounding.AwayFromZero);
        Assert.True(nearMax.IsSuccess);
        Assert.Equal(long.MaxValue, nearMax.Value.RawValue);
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.FromDecimal(2147483647.9999999999m, FixedRounding.AwayFromZero).Error);
        // 96-bit decimal (bits[2] != 0) with scale 28 -> e.g. 7.9228162514264337593543950335m
        var bigBits2 = SafeFixed.FromDecimal(7.9228162514264337593543950335m, FixedRounding.ToEven);
        Assert.True(bigBits2.IsSuccess);
        Assert.Equal(7L, SafeFixed.ToInt64(bigBits2.Value, FixedRounding.ToZero).Value);

        // ToDecimal: exactFracDigits == 28 with intPart > 0, and inexact scale-- overflow (coeff > max96 when rounded up!)
        // When intPart = 792281625 (9 digits -> scale = 20), wait max96 is 7.9228e28, so intPart = 792281625 (9 digits) has scale = 20 -> intPart * 10^20 = 7.92281625e28!
        // If fracPart = 0xFFFFFFFF (almost 1), coeff rounds up past 7.9228162514264337593543950335 -> exceeds max96 -> triggers scale-- (L661)!
        var triggerScaleDec = Fixed64.FromRaw((792_281_625L << 32) | 0xFFFF_FFFFL);
        var tdScaleDec = SafeFixed.ToDecimal(triggerScaleDec, FixedRounding.AwayFromZero);
        Assert.True(tdScaleDec.IsSuccess);
        Assert.True(tdScaleDec.Value > 792_281_625m);
        var tdScaleDecEven = SafeFixed.ToDecimal(triggerScaleDec, FixedRounding.ToEven);
        Assert.True(tdScaleDecEven.IsSuccess);

        // CountUInt32Digits exact powers of 10 (10u, 100u, 1000u) (L671)
        Assert.Equal(10.000000000232830643653869629m, SafeFixed.ToDecimal(Fixed64.FromRaw((10L << 32) | 1), FixedRounding.ToEven).Value);
        Assert.Equal(100.00000000023283064365386963m, SafeFixed.ToDecimal(Fixed64.FromRaw((100L << 32) | 1), FixedRounding.ToEven).Value);

        // Sqrt ToEven exact boundary (L528)
        Assert.Equal(F(3), SafeFixed.Sqrt(F(9), FixedRounding.ToEven).Value);
        Assert.True(SafeFixed.Sqrt(Fixed64.FromRaw(3), FixedRounding.ToEven).IsSuccess);
    }

    private static bool TryParseStringNullViaInterface<T>() where T : IParsable<T> => T.TryParse(null, null, out _);
}

