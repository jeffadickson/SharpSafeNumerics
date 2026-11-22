// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SharpSafeNumerics.UnitTests;

public sealed class ExpandedBatchAndSerializationTests
{
    private readonly struct ZeroToTen : IStaticIntegerRange<int>
    {
        public static int Minimum => 0;
        public static int Maximum => 10;
    }

    [Fact]
    public void ByteAndSByte_BatchSaturateAndChecked_Exhaustive65536Pairs()
    {
        // All 65,536 byte pairs tested through SIMD + tail!
        const int n = 256 * 256;
        var lb = new byte[n];
        var rb = new byte[n];
        var satAddB = new byte[n];
        var satSubB = new byte[n];
        var chkAddB = new byte[n];
        var chkSubB = new byte[n];
        var errAddB = new ArithmeticError[n];
        var errSubB = new ArithmeticError[n];

        var lsb = new sbyte[n];
        var rsb = new sbyte[n];
        var satAddS = new sbyte[n];
        var satSubS = new sbyte[n];
        var chkAddS = new sbyte[n];
        var chkSubS = new sbyte[n];
        var errAddS = new ArithmeticError[n];
        var errSubS = new ArithmeticError[n];

        int idx = 0;
        for (int a = 0; a < 256; a++)
        {
            for (int b = 0; b < 256; b++)
            {
                lb[idx] = (byte)a;
                rb[idx] = (byte)b;
                lsb[idx] = unchecked((sbyte)a);
                rsb[idx] = unchecked((sbyte)b);
                idx++;
            }
        }

        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(lb, rb, satAddB));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(lb, rb, satSubB));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch(lb, rb, chkAddB, errAddB));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatch(lb, rb, chkSubB, errSubB));

        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(lsb, rsb, satAddS));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(lsb, rsb, satSubS));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch(lsb, rsb, chkAddS, errAddS));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatch(lsb, rsb, chkSubS, errSubS));

        for (int i = 0; i < n; i++)
        {
            int ba = lb[i], bb = rb[i];
            Assert.Equal((byte)Math.Clamp(ba + bb, 0, 255), satAddB[i]);
            Assert.Equal((byte)Math.Clamp(ba - bb, 0, 255), satSubB[i]);
            Assert.Equal(ba + bb > 255 ? ArithmeticError.Overflow : ArithmeticError.None, errAddB[i]);
            Assert.Equal(ba + bb > 255 ? (byte)0 : (byte)(ba + bb), chkAddB[i]);
            Assert.Equal(ba - bb < 0 ? ArithmeticError.Underflow : ArithmeticError.None, errSubB[i]);
            Assert.Equal(ba - bb < 0 ? (byte)0 : (byte)(ba - bb), chkSubB[i]);

            int sa = lsb[i], sb = rsb[i];
            Assert.Equal((sbyte)Math.Clamp(sa + sb, -128, 127), satAddS[i]);
            Assert.Equal((sbyte)Math.Clamp(sa - sb, -128, 127), satSubS[i]);
            var expAddSErr = sa + sb > 127 ? ArithmeticError.Overflow : sa + sb < -128 ? ArithmeticError.Underflow : ArithmeticError.None;
            Assert.Equal(expAddSErr, errAddS[i]);
            Assert.Equal(expAddSErr == ArithmeticError.None ? (sbyte)(sa + sb) : (sbyte)0, chkAddS[i]);
            var expSubSErr = sa - sb > 127 ? ArithmeticError.Overflow : sa - sb < -128 ? ArithmeticError.Underflow : ArithmeticError.None;
            Assert.Equal(expSubSErr, errSubS[i]);
            Assert.Equal(expSubSErr == ArithmeticError.None ? (sbyte)(sa - sb) : (sbyte)0, chkSubS[i]);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(19)]
    [InlineData(35)]
    public void ShortUShortUIntLongULongAndFixed64_BatchKernels_MatchScalarOracle(int len)
    {
        short[] ls = [short.MinValue, short.MaxValue, -100, 100, 0, -1, 1, 20000, -20000];
        ushort[] lus = [0, 1, 100, 32768, 65000, ushort.MaxValue];
        uint[] lui = [0u, 1u, uint.MaxValue / 2, uint.MaxValue - 1, uint.MaxValue];
        long[] ll = [long.MinValue, long.MaxValue, -1, 0, 1, long.MaxValue / 2, long.MinValue / 2];
        ulong[] lul = [0UL, 1UL, ulong.MaxValue / 2, ulong.MaxValue - 1, ulong.MaxValue];

        var aS = new short[len]; var bS = new short[len];
        var aUS = new ushort[len]; var bUS = new ushort[len];
        var aUI = new uint[len]; var bUI = new uint[len];
        var aL = new long[len]; var bL = new long[len];
        var aUL = new ulong[len]; var bUL = new ulong[len];
        var aF = new Fixed64[len]; var bF = new Fixed64[len];

        for (int i = 0; i < len; i++)
        {
            aS[i] = ls[i % ls.Length]; bS[i] = ls[(i * 3 + 1) % ls.Length];
            aUS[i] = lus[i % lus.Length]; bUS[i] = lus[(i * 5 + 2) % lus.Length];
            aUI[i] = lui[i % lui.Length]; bUI[i] = lui[(i * 3 + 2) % lui.Length];
            aL[i] = ll[i % ll.Length]; bL[i] = ll[(i * 5 + 1) % ll.Length];
            aUL[i] = lul[i % lul.Length]; bUL[i] = lul[(i * 3 + 1) % lul.Length];
            aF[i] = Fixed64.FromRaw(aL[i]); bF[i] = Fixed64.FromRaw(bL[i]);
        }

        // short
        var outS = new short[len]; var errS = new ArithmeticError[len];
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(aS, bS, outS));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Add(aS[i], bS[i], ArithmeticPolicy.Saturate).Value, outS[i]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(aS, bS, outS));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Subtract(aS[i], bS[i], ArithmeticPolicy.Saturate).Value, outS[i]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch(aS, bS, outS, errS));
        for (int i = 0; i < len; i++) { var r = SafeInteger.Add(aS[i], bS[i]); Assert.Equal(r.Error, errS[i]); Assert.Equal(r.IsSuccess ? r.Value : (short)0, outS[i]); }
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatch(aS, bS, outS, errS));
        for (int i = 0; i < len; i++) { var r = SafeInteger.Subtract(aS[i], bS[i]); Assert.Equal(r.Error, errS[i]); Assert.Equal(r.IsSuccess ? r.Value : (short)0, outS[i]); }

        // ushort
        var outUS = new ushort[len]; var errUS = new ArithmeticError[len];
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(aUS, bUS, outUS));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Add(aUS[i], bUS[i], ArithmeticPolicy.Saturate).Value, outUS[i]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(aUS, bUS, outUS));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Subtract(aUS[i], bUS[i], ArithmeticPolicy.Saturate).Value, outUS[i]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch(aUS, bUS, outUS, errUS));
        for (int i = 0; i < len; i++) { var r = SafeInteger.Add(aUS[i], bUS[i]); Assert.Equal(r.Error, errUS[i]); Assert.Equal(r.IsSuccess ? r.Value : (ushort)0, outUS[i]); }
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatch(aUS, bUS, outUS, errUS));
        for (int i = 0; i < len; i++) { var r = SafeInteger.Subtract(aUS[i], bUS[i]); Assert.Equal(r.Error, errUS[i]); Assert.Equal(r.IsSuccess ? r.Value : (ushort)0, outUS[i]); }

        // uint saturate
        var outUI = new uint[len];
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(aUI, bUI, outUI));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Add(aUI[i], bUI[i], ArithmeticPolicy.Saturate).Value, outUI[i]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(aUI, bUI, outUI));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Subtract(aUI[i], bUI[i], ArithmeticPolicy.Saturate).Value, outUI[i]);

        // long & Fixed64 saturate + multiply
        var outL = new long[len];
        var outF = new Fixed64[len]; var errF = new ArithmeticError[len];
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(aL, bL, outL));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Add(aL[i], bL[i], ArithmeticPolicy.Saturate).Value, outL[i]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(aL, bL, outL));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Subtract(aL[i], bL[i], ArithmeticPolicy.Saturate).Value, outL[i]);

        Assert.Equal(BatchArithmeticError.None, SafeFixed.TryAddSaturateBatch(aF, bF, outF));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Add(aL[i], bL[i], ArithmeticPolicy.Saturate).Value, outF[i].RawValue);
        Assert.Equal(BatchArithmeticError.None, SafeFixed.TrySubtractSaturateBatch(aF, bF, outF));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Subtract(aL[i], bL[i], ArithmeticPolicy.Saturate).Value, outF[i].RawValue);

        Assert.Equal(BatchArithmeticError.None, SafeFixed.TryMultiplyBatch(aF, bF, outF, errF, FixedRounding.ToEven));
        for (int i = 0; i < len; i++)
        {
            var r = SafeFixed.Multiply(aF[i], bF[i], FixedRounding.ToEven);
            Assert.Equal(r.Error, errF[i]);
            Assert.Equal(r.IsSuccess ? r.Value : default, outF[i]);
        }

        // ulong
        var outUL = new ulong[len]; var errUL = new ArithmeticError[len];
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(aUL, bUL, outUL));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Add(aUL[i], bUL[i], ArithmeticPolicy.Saturate).Value, outUL[i]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(aUL, bUL, outUL));
        for (int i = 0; i < len; i++) Assert.Equal(SafeInteger.Subtract(aUL[i], bUL[i], ArithmeticPolicy.Saturate).Value, outUL[i]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.AddBatch(aUL, bUL, outUL, errUL).Error);
        for (int i = 0; i < len; i++) { var r = SafeInteger.Add(aUL[i], bUL[i]); Assert.Equal(r.Error, errUL[i]); Assert.Equal(r.IsSuccess ? r.Value : 0UL, outUL[i]); }
        Assert.Equal(BatchArithmeticError.None, SafeInteger.SubtractBatch(aUL, bUL, outUL, errUL).Error);
        for (int i = 0; i < len; i++) { var r = SafeInteger.Subtract(aUL[i], bUL[i]); Assert.Equal(r.Error, errUL[i]); Assert.Equal(r.IsSuccess ? r.Value : 0UL, outUL[i]); }
    }

    [Fact]
    public void Fixed64_ConversionsToNormalNumbers_AndJsonUtf8Serialization()
    {
        // Exact decimal round-trip for dyadic fractions.
        var half = SafeFixed.FromDecimal(123.625m).Value;
        Assert.Equal(123.625m, SafeFixed.ToDecimal(half).Value);
        Assert.Equal(123.625m, (decimal)half);
        Assert.Equal(123.625d, (double)half);
        Assert.Equal(123L, (long)half);

        // Non-dyadic decimal rejected in Exact mode, rounded in ToEven.
        Assert.Equal(ArithmeticError.Inexact, SafeFixed.FromDecimal(0.1m, FixedRounding.Exact).Error);
        var tenth = SafeFixed.FromDecimal(0.1m, FixedRounding.ToEven);
        Assert.True(tenth.IsSuccess);
        Assert.Equal(SafeFixed.FromRatio(1, 10, FixedRounding.ToEven).Value, tenth.Value);

        // Fixed64 smallest ULP (1 / 2^32) has 32 fractional digits (> decimal's 28 scale):
        // Exact ToDecimal rejects with Inexact; ToEven/Ceiling succeed!
        var ulp = Fixed64.FromRaw(1);
        Assert.Equal(ArithmeticError.Inexact, SafeFixed.ToDecimal(ulp, FixedRounding.Exact).Error);
        Assert.Equal(0.0000000002328306436538696289m, SafeFixed.ToDecimal(ulp, FixedRounding.ToEven).Value);
        Assert.Equal(0.0000000002328306436538696290m, SafeFixed.ToDecimal(ulp, FixedRounding.Ceiling).Value);

        // MinValue (-2147483648) exact round-trip through decimal!
        var minFixed = Fixed64.FromRaw(long.MinValue);
        Assert.Equal(-2147483648m, SafeFixed.ToDecimal(minFixed, FixedRounding.Exact).Value);
        Assert.Equal(minFixed, SafeFixed.FromDecimal(-2147483648m, FixedRounding.Exact).Value);
        Assert.Equal(ArithmeticError.Overflow, SafeFixed.FromDecimal(2147483648m, FixedRounding.Exact).Error);

        // UTF-8 zero-allocation round-trip.
        Span<byte> utf8 = stackalloc byte[45];
        _ = ulp.TryFormat(utf8, out _);
        _ = Fixed64.TryParse(utf8[..34], out _);
        long before = GC.GetAllocatedBytesForCurrentThread();
        bool fmtOk = ulp.TryFormat(utf8, out int written);
        bool parseOk = Fixed64.TryParse(utf8[..written], out var parsedUlp);
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, alloc);
        Assert.True(fmtOk && parseOk);
        Assert.Equal(ulp, parsedUlp);
        Assert.Equal("0.00000000023283064365386962890625", Encoding.UTF8.GetString(utf8[..written]));

        // Built-in [JsonConverter(typeof(Fixed64JsonConverter))] works out of the box with no options!
        string json = JsonSerializer.Serialize(ulp);
        Assert.Equal("\"0.00000000023283064365386962890625\"", json);
        Assert.Equal(ulp, JsonSerializer.Deserialize<Fixed64>(json));
        Assert.Equal(half, JsonSerializer.Deserialize<Fixed64>("123.625"));

        // Dictionary keys work via ReadAsPropertyName / WriteAsPropertyName.
        var dict = new Dictionary<Fixed64, string> { [half] = "ok" };
        var rtDict = JsonSerializer.Deserialize<Dictionary<Fixed64, string>>(JsonSerializer.Serialize(dict));
        Assert.NotNull(rtDict);
        Assert.Equal("ok", rtDict[half]);
    }

    [Fact]
    public void Bounded_ExplicitCastAndSpanUtf8Formatting()
    {
        Assert.Equal(ArithmeticError.None, Bounded<int, ZeroToTen>.TryCreate(7, out var v));
        Assert.Equal(7, (int)v);

        Span<char> cbuf = stackalloc char[16];
        Span<byte> ubuf = stackalloc byte[16];
        Assert.True(v.TryFormat(cbuf, out int clen));
        Assert.Equal("7", new string(cbuf[..clen]));
        Assert.True(v.TryFormat(ubuf, out int ulen));
        Assert.Equal("7", Encoding.UTF8.GetString(ubuf[..ulen]));

        Bounded<int, ZeroToTen> invalid = default;
        Assert.Throws<InvalidOperationException>(() => _ = (int)invalid);
        Assert.True(invalid.TryFormat(ubuf, out int invLen));
        Assert.Equal("<invalid>", Encoding.UTF8.GetString(ubuf[..invLen]));
    }
}
