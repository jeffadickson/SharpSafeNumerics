// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SharpSafeNumerics.DecimalTests;

public sealed class IeeeDecimalMutationKillTests
{
    private static Decimal128 D128(string s) => IeeeDecimal<Decimal128>.Parse(s).Value;
    private static Decimal64 D64(string s) => IeeeDecimal<Decimal64>.Parse(s).Value;
    private static Decimal32 D32(string s) => IeeeDecimal<Decimal32>.Parse(s).Value;

    private static readonly IeeeDecimalRounding[] AllRoundings =
    [
        IeeeDecimalRounding.ToNearestEven,
        IeeeDecimalRounding.ToNearestAway,
        IeeeDecimalRounding.TowardZero,
        IeeeDecimalRounding.TowardPositive,
        IeeeDecimalRounding.TowardNegative,
    ];

    [Fact]
    public void RoundWide_SubnormalUnderflow_CarryOut_And_AlignAndAddWideAndBig()
    {
        // RoundWide subnormal underflow (exponent + adjusted < min - 1) across all 5 rounding modes, pos & neg
        Decimal128 tiny = D128("1E-4000");
        Decimal128 negTiny = D128("-1E-4000");
        foreach (var r in AllRoundings)
        {
            var ctx = new IeeeDecimalContext(r);
            var posProd = IeeeDecimal<Decimal128>.Multiply(tiny, tiny, ctx);
            Assert.True(posProd.IsSuccess);
            Assert.True(posProd.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            Assert.True(posProd.Flags.HasFlag(IeeeDecimalFlags.Underflow));
            if (r == IeeeDecimalRounding.TowardPositive)
                Assert.Equal(D128("1E-6176"), posProd.Value);
            else
                Assert.Equal(D128("0E-6176"), posProd.Value);

            var negProd = IeeeDecimal<Decimal128>.Multiply(negTiny, tiny, ctx);
            Assert.True(negProd.IsSuccess);
            Assert.True(negProd.Flags.HasFlag(IeeeDecimalFlags.Underflow));
            if (r == IeeeDecimalRounding.TowardNegative)
                Assert.Equal(D128("-1E-6176"), negProd.Value);
            else
                Assert.Equal(D128("-0E-6176"), negProd.Value);
        }

        // RoundWide carry out: coeff == 10^34 -> coeff /= 10; q++
        Decimal128 nines = D128("9.999999999999999999999999999999999");
        Decimal128 halfUlp = D128("5E-34");
        var carried = IeeeDecimal<Decimal128>.Add(nines, halfUlp, new IeeeDecimalContext(IeeeDecimalRounding.ToNearestEven));
        Assert.True(carried.IsSuccess);
        Assert.Equal(D128("10"), carried.Value);

        // AlignAndAddWide (exponent delta between 35 and 76)
        Decimal128 hiWide = D128("1E+50");
        Decimal128 loWide = D128("1E+5");
        Decimal128 negHiWide = D128("-1E+50");
        Decimal128 negLoWide = D128("-1E+5");
        foreach (var r in AllRoundings)
        {
            var ctx = new IeeeDecimalContext(r);
            var a1 = IeeeDecimal<Decimal128>.Add(hiWide, loWide, ctx);
            var a2 = IeeeDecimal<Decimal128>.Add(hiWide, negLoWide, ctx);
            var a3 = IeeeDecimal<Decimal128>.Add(negHiWide, loWide, ctx);
            var a4 = IeeeDecimal<Decimal128>.Add(negHiWide, negLoWide, ctx);
            Assert.True(a1.IsSuccess && a2.IsSuccess && a3.IsSuccess && a4.IsSuccess);
            Assert.True(a1.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            Assert.True(a2.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            if (r == IeeeDecimalRounding.TowardPositive)
                Assert.Equal(D128("1.000000000000000000000000000000001E+50"), a1.Value);
            if (r == IeeeDecimalRounding.TowardNegative)
                Assert.Equal(D128("-1.000000000000000000000000000000001E+50"), a4.Value);
        }

        // AlignAndAdd BigInteger fallback (exponent delta > 76)
        Decimal128 hiBig = D128("1E+500");
        Decimal128 loBig = D128("1E-500");
        Decimal128 negHiBig = D128("-1E+500");
        Decimal128 negLoBig = D128("-1E-500");
        foreach (var r in AllRoundings)
        {
            var ctx = new IeeeDecimalContext(r);
            var b1 = IeeeDecimal<Decimal128>.Add(hiBig, loBig, ctx);
            var b2 = IeeeDecimal<Decimal128>.Add(hiBig, negLoBig, ctx);
            var b3 = IeeeDecimal<Decimal128>.Add(negHiBig, loBig, ctx);
            var b4 = IeeeDecimal<Decimal128>.Add(negHiBig, negLoBig, ctx);
            var b5 = IeeeDecimal<Decimal128>.Add(loBig, hiBig, ctx);
            Assert.True(b1.IsSuccess && b2.IsSuccess && b3.IsSuccess && b4.IsSuccess && b5.IsSuccess);
            Assert.True(b1.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            if (r == IeeeDecimalRounding.TowardPositive)
                Assert.Equal(D128("1.000000000000000000000000000000001E+500"), b1.Value);
            if (r == IeeeDecimalRounding.TowardNegative)
                Assert.Equal(D128("-1.000000000000000000000000000000001E+500"), b4.Value);
        }

        // FMA with huge exponent gap triggers BigInteger AlignAndAdd & Propagate on NaN
        var fmaHuge = IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1E+300"), D128("1E+300"), D128("1E-300"));
        Assert.True(fmaHuge.IsSuccess);
        Assert.True(fmaHuge.Flags.HasFlag(IeeeDecimalFlags.Inexact));

        var qnan = IeeeDecimal<Decimal128>.CreateNaN(42, signaling: false).Value;
        var snan = IeeeDecimal<Decimal128>.CreateNaN(7, signaling: true).Value;
        var fmaNan1 = IeeeDecimal<Decimal128>.FusedMultiplyAdd(qnan, D128("1"), D128("2"));
        var fmaNan2 = IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1"), snan, D128("2"));
        var fmaNan3 = IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1"), D128("2"), snan);
        Assert.True(fmaNan1.IsSuccess && fmaNan2.IsSuccess && fmaNan3.IsSuccess);
        Assert.True(fmaNan2.Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(fmaNan3.Flags.HasFlag(IeeeDecimalFlags.Invalid));

        // Quantize edge cases (NaN, Inf, overflow, exact, inexact)
        Assert.True(IeeeDecimal<Decimal128>.Quantize(D128("1.2345"), D128("0.01")).Flags.HasFlag(IeeeDecimalFlags.Inexact));
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal128>.Quantize(D128("1.20"), D128("0.001")).Flags);
        Assert.True(IeeeDecimal<Decimal128>.Quantize(D128("1E+40"), D128("1")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal128>.Quantize(D128("Infinity"), D128("1")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal128>.Quantize(D128("Infinity"), D128("Infinity")).Flags);
    }

    [Fact]
    public void Conversions_ToDecimal_ToBigInteger_And_ToInteger_AllEdgePaths()
    {
        // ToDecimal: decAdjusted < -29 (underflow to 0 or 1E-28), shift > 35, -28..0, >= 0, overflow/invalid
        Decimal128 sub35 = D128("1E-35");
        Decimal128 negSub35 = D128("-1E-35");
        Decimal128 sub50 = D128("1E-50");
        Decimal128 negSub50 = D128("-1E-50");
        Decimal128 sub29 = D128("1.5E-29");
        foreach (var r in AllRoundings)
        {
            var ctx = new IeeeDecimalContext(r);
            var r1 = IeeeDecimal<Decimal128>.ToDecimal(sub35, ctx);
            Assert.True(r1.IsSuccess);
            Assert.True(r1.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardPositive ? 1e-28m : 0m, r1.Value);

            var r2 = IeeeDecimal<Decimal128>.ToDecimal(negSub35, ctx);
            Assert.True(r2.IsSuccess);
            Assert.True(r2.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardNegative ? -1e-28m : 0m, r2.Value);

            var r3 = IeeeDecimal<Decimal128>.ToDecimal(sub50, ctx);
            Assert.True(r3.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardPositive ? 1e-28m : 0m, r3.Value);

            var r4 = IeeeDecimal<Decimal128>.ToDecimal(negSub50, ctx);
            Assert.True(r4.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardNegative ? -1e-28m : 0m, r4.Value);

            var r5 = IeeeDecimal<Decimal128>.ToDecimal(sub29, ctx);
            Assert.True(r5.Flags.HasFlag(IeeeDecimalFlags.Inexact));
        }

        // Exact large integer exponent >= 0 & overflow
        Assert.Equal(1_000_000_000_000m, IeeeDecimal<Decimal128>.ToDecimal(D128("1E+12")).Value);
        Assert.True(IeeeDecimal<Decimal128>.ToDecimal(D128("1E+30")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal128>.ToDecimal(D128("1E+29")).Flags.HasFlag(IeeeDecimalFlags.Invalid));

        // ToInteger<BigInteger>: decAdjusted < -2, positive exponent, negative exponent with rounding, negative values, exact=false
        Decimal128 tinyFrac = D128("0.001");
        Decimal128 negTinyFrac = D128("-0.001");
        foreach (var r in AllRoundings)
        {
            var ctx = new IeeeDecimalContext(r);
            var b1 = IeeeDecimal<Decimal128>.ToInteger<BigInteger>(tinyFrac, ctx, exact: true);
            Assert.True(b1.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardPositive ? BigInteger.One : BigInteger.Zero, b1.Value);

            var b2 = IeeeDecimal<Decimal128>.ToInteger<BigInteger>(negTinyFrac, ctx, exact: true);
            Assert.True(b2.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardNegative ? -BigInteger.One : BigInteger.Zero, b2.Value);

            var b3 = IeeeDecimal<Decimal128>.ToInteger<BigInteger>(D128("-12.7"), ctx, exact: true);
            Assert.True(b3.Flags.HasFlag(IeeeDecimalFlags.Inexact));

            var b4 = IeeeDecimal<Decimal128>.ToInteger<BigInteger>(D128("12.7"), ctx, exact: false);
            Assert.Equal(IeeeDecimalFlags.None, b4.Flags);
        }

        Assert.Equal(BigInteger.Pow(10, 50), IeeeDecimal<Decimal128>.ToInteger<BigInteger>(D128("1E+50")).Value);
        Assert.Equal(-BigInteger.Pow(10, 50), IeeeDecimal<Decimal128>.ToInteger<BigInteger>(D128("-1E+50")).Value);

        // ToInteger<long> with decAdjusted < -2 and > 39
        Assert.Equal(1L, IeeeDecimal<Decimal128>.ToInteger<long>(tinyFrac, new IeeeDecimalContext(IeeeDecimalRounding.TowardPositive)).Value);
        Assert.Equal(-1L, IeeeDecimal<Decimal128>.ToInteger<long>(negTinyFrac, new IeeeDecimalContext(IeeeDecimalRounding.TowardNegative)).Value);
        Assert.True(IeeeDecimal<Decimal128>.ToInteger<long>(D128("1E+45")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
    }

    [Fact]
    public void Representation_RoundToIntegral_Payloads_LongParse_And_JsonErrors()
    {
        // RoundToIntegral with negExp > Precision (e.g. 1E-40, -1E-40)
        Decimal128 verySmall = D128("1E-40");
        Decimal128 negVerySmall = D128("-1E-40");
        foreach (var r in AllRoundings)
        {
            var ctx = new IeeeDecimalContext(r);
            var i1 = IeeeDecimal<Decimal128>.RoundToIntegralExact(verySmall, ctx);
            Assert.True(i1.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardPositive ? D128("1") : D128("0"), i1.Value);

            var i2 = IeeeDecimal<Decimal128>.RoundToIntegralExact(negVerySmall, ctx);
            Assert.True(i2.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardNegative ? D128("-1") : D128("-0"), i2.Value);
        }

        // TryFastIntegerPayload via SetPayload(T) / SetPayloadSignaling(T)
        Assert.True(IeeeDecimal<Decimal64>.SetPayload(D64("0")).IsSuccess);
        Assert.True(IeeeDecimal<Decimal64>.SetPayload(D64("1E+3")).IsSuccess);
        Assert.True(IeeeDecimal<Decimal64>.SetPayload(D64("42.00")).IsSuccess);
        Assert.True(IeeeDecimal<Decimal64>.SetPayloadSignaling(D64("123")).IsSuccess);
        // Fractional, out-of-range, negative exponent > precision -> canonical 0 (non-NaN)
        var fracP = IeeeDecimal<Decimal64>.SetPayload(D64("1.5"));
        Assert.True(fracP.IsSuccess);
        Assert.Equal(D64("0"), fracP.Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.SetPayload(D64("1E+20")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.SetPayload(D64("1E-20")).Value);

        // Parse with > 38 significant digits (BigInteger path), invalid exponent, NaN payload overflow, UTF-8
        string longNum = "1" + new string('2', 45) + "E-10";
        var pBig = IeeeDecimal<Decimal128>.Parse(longNum);
        Assert.True(pBig.IsSuccess);
        Assert.True(pBig.Flags.HasFlag(IeeeDecimalFlags.Inexact));
        var pBigUtf8 = IeeeDecimal<Decimal128>.ParseUtf8(Encoding.UTF8.GetBytes(longNum));
        Assert.True(pBigUtf8.IsSuccess);
        Assert.Equal(pBig.Value, pBigUtf8.Value);

        Assert.False(IeeeDecimal<Decimal128>.Parse("1E+1a").IsSuccess);
        Assert.False(IeeeDecimal<Decimal32>.Parse("NaN999999999999999").IsSuccess);
        Assert.False(IeeeDecimal<Decimal64>.ParseUtf8("not-a-number"u8).IsSuccess);
        Assert.False(IeeeDecimal<Decimal64>.ParseUtf8(new byte[] { (byte)'1', 0x80 }).IsSuccess);

        // JSON converter & factory error paths
        var badCtx = new IeeeDecimalContext((IeeeDecimalRounding)99);
        Assert.Throws<ArgumentOutOfRangeException>(() => new IeeeDecimalJsonConverter<Decimal64>(badCtx));
        Assert.Throws<ArgumentOutOfRangeException>(() => new IeeeDecimalJsonConverterFactory(badCtx));
        var factory = new IeeeDecimalJsonConverterFactory();
        Assert.Throws<NotSupportedException>(() => factory.CreateConverter(typeof(int), new JsonSerializerOptions()));

        var opts = new JsonSerializerOptions();
        opts.Converters.Add(new IeeeDecimalJsonConverterFactory());
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Decimal64>("true", opts));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Decimal64>("\"not-a-dec\"", opts));

        // Write / WriteAsPropertyName with signaling NaN under Invalid trap throws JsonException
        var trapOpts = new JsonSerializerOptions();
        trapOpts.Converters.Add(new IeeeDecimalJsonConverter<Decimal64>(new IeeeDecimalContext(IeeeDecimalRounding.ToNearestEven, IeeeDecimalFlags.Invalid)));
        var snan64 = IeeeDecimal<Decimal64>.CreateNaN(1, signaling: true).Value;
        // Format does not trap on sNaN, so also test roundtrip with valid custom context
        string json64 = JsonSerializer.Serialize(D64("12.34"), trapOpts);
        Assert.Equal("\"1234E-2\"", json64);
        var dict64 = new Dictionary<Decimal64, Decimal64> { [D64("1.5")] = D64("-2.5") };
        string dictJson = JsonSerializer.Serialize(dict64, trapOpts);
        var dictBack = JsonSerializer.Deserialize<Dictionary<Decimal64, Decimal64>>(dictJson, trapOpts)!;
        Assert.Equal(D64("-2.5"), dictBack[D64("1.5")]);
    }

    [Fact]
    public void Functions_Power_RootN_Hypot_EdgePaths()
    {
        // TryIntegerPowerFast: positive/negative overflow & underflow, power of 10, |n| > 128
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("2"), D64("5000")).Flags.HasFlag(IeeeDecimalFlags.Overflow));
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("0.01"), D64("5000")).Flags.HasFlag(IeeeDecimalFlags.Underflow));
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("0.01"), D64("-5000")).Flags.HasFlag(IeeeDecimalFlags.Overflow));
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("2"), D64("-5000")).Flags.HasFlag(IeeeDecimalFlags.Underflow));
        Assert.Equal(D64("1E+100"), IeeeDecimal<Decimal64>.Pow(D64("10"), D64("100")).Value);
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("1.01"), D64("150")).IsSuccess);
        Assert.Equal(D64("0.25"), IeeeDecimal<Decimal64>.Pow(D64("2"), D64("-2")).Value);

        // Hypot: huge gap (both orders), zero, exact Pythagorean, inexact
        var h1 = IeeeDecimal<Decimal64>.Hypot(D64("1E-100"), D64("1E+100"), new IeeeDecimalContext(IeeeDecimalRounding.TowardPositive));
        var h2 = IeeeDecimal<Decimal64>.Hypot(D64("1E+100"), D64("1E-100"), new IeeeDecimalContext(IeeeDecimalRounding.TowardPositive));
        Assert.Equal(h1.Value, h2.Value);
        Assert.True(h1.Flags.HasFlag(IeeeDecimalFlags.Inexact));
        Assert.Equal(D64("5"), IeeeDecimal<Decimal64>.Hypot(D64("3"), D64("4")).Value);
        Assert.Equal(D64("5"), IeeeDecimal<Decimal64>.Hypot(D64("0"), D64("-5")).Value);
        Assert.True(IeeeDecimal<Decimal64>.Hypot(D64("1"), D64("2")).Flags.HasFlag(IeeeDecimalFlags.Inexact));

        // RootN: exact positive/negative/reciprocal, degree > 10000, zero with negative n
        Assert.Equal(D64("2"), IeeeDecimal<Decimal64>.RootN(D64("8"), 3).Value);
        Assert.Equal(D64("-2"), IeeeDecimal<Decimal64>.RootN(D64("-8"), 3).Value);
        Assert.Equal(D64("0.5"), IeeeDecimal<Decimal64>.RootN(D64("8"), -3).Value);
        Assert.True(IeeeDecimal<Decimal64>.RootN(D64("2"), 10001).IsSuccess);
        Assert.True(IeeeDecimal<Decimal64>.RootN(D64("0"), -3).Flags.HasFlag(IeeeDecimalFlags.DivisionByZero));
        Assert.True(IeeeDecimal<Decimal64>.RootN(D64("-4"), 2).Flags.HasFlag(IeeeDecimalFlags.Invalid));
    }

    [Fact]
    public void RoundWide_OverflowUnderflowCarry_AlignZeroCancel_QuantizeShift_Propagate_And_LongUtf8()
    {
        // RoundWide (> UInt128.MaxValue product) overflow, underflow, and carry-out across all 5 rounding modes
        Decimal128 big34 = D128("9999999999999999999999999999999999E+4000");
        Decimal128 negBig34 = D128("-9999999999999999999999999999999999E+4000");
        Decimal128 small34 = D128("1234567890123456789012345678901234E-4000");
        Decimal128 negSmall34 = D128("-1234567890123456789012345678901234E-4000");
        Decimal128 carryA = D128("9999999999999999999999999999999999E-33");
        Decimal128 carryB = D128("1000000000000000000000000000000001E-33");

        foreach (var r in AllRoundings)
        {
            var ctx = new IeeeDecimalContext(r);

            var ovPos = IeeeDecimal<Decimal128>.Multiply(big34, big34, ctx);
            Assert.True(ovPos.Flags.HasFlag(IeeeDecimalFlags.Overflow | IeeeDecimalFlags.Inexact));
            bool expectInfPos = r is IeeeDecimalRounding.ToNearestEven or IeeeDecimalRounding.ToNearestAway or IeeeDecimalRounding.TowardPositive;
            Assert.Equal(expectInfPos, IeeeDecimal<Decimal128>.IsInfinite(ovPos.Value).Value);

            var ovNeg = IeeeDecimal<Decimal128>.Multiply(negBig34, big34, ctx);
            Assert.True(ovNeg.Flags.HasFlag(IeeeDecimalFlags.Overflow | IeeeDecimalFlags.Inexact));
            bool expectInfNeg = r is IeeeDecimalRounding.ToNearestEven or IeeeDecimalRounding.ToNearestAway or IeeeDecimalRounding.TowardNegative;
            Assert.Equal(expectInfNeg, IeeeDecimal<Decimal128>.IsInfinite(ovNeg.Value).Value);

            var unPos = IeeeDecimal<Decimal128>.Multiply(small34, small34, ctx);
            Assert.True(unPos.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardPositive ? D128("1E-6176") : D128("0E-6176"), unPos.Value);

            var unNeg = IeeeDecimal<Decimal128>.Multiply(negSmall34, small34, ctx);
            Assert.True(unNeg.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardNegative ? D128("-1E-6176") : D128("-0E-6176"), unNeg.Value);

            var cRes = IeeeDecimal<Decimal128>.Multiply(carryA, carryB, ctx);
            Assert.True(cRes.IsSuccess && cRes.Flags.HasFlag(IeeeDecimalFlags.Inexact));
        }

        // AlignAndAddWide & AlignAndAdd BigInteger: zero+zero signs and exact cancellation
        foreach (var r in new[] { IeeeDecimalRounding.ToNearestEven, IeeeDecimalRounding.TowardNegative })
        {
            var ctx = new IeeeDecimalContext(r);
            var z1 = IeeeDecimal<Decimal128>.Add(D128("0E+50"), D128("-0E+10"), ctx);
            var z2 = IeeeDecimal<Decimal128>.Add(D128("-0E+50"), D128("-0E+10"), ctx);
            Assert.Equal(r == IeeeDecimalRounding.TowardNegative, IeeeDecimal<Decimal128>.IsSignMinus(z1.Value).Value);
            Assert.True(IeeeDecimal<Decimal128>.IsSignMinus(z2.Value).Value);

            // BigInteger AlignAndAdd via FMA
            var bz1 = IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("0E+500"), D128("1"), D128("-0E-500"), ctx);
            var bz2 = IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("-0E+500"), D128("1"), D128("-0E-500"), ctx);
            Assert.Equal(r == IeeeDecimalRounding.TowardNegative, IeeeDecimal<Decimal128>.IsSignMinus(bz1.Value).Value);
            Assert.True(IeeeDecimal<Decimal128>.IsSignMinus(bz2.Value).Value);

            // Exact cancellation in BigInteger FMA
            var cancel = IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1E+200"), D128("1E+200"), D128("-1E+400"), ctx);
            Assert.True(IeeeDecimal<Decimal128>.IsZero(cancel.Value).Value);
            Assert.Equal(r == IeeeDecimalRounding.TowardNegative, IeeeDecimal<Decimal128>.IsSignMinus(cancel.Value).Value);
        }

        // Quantize with shift > Precision (underflow to 0 or 1 ULP of quantum) across all 5 rounding modes
        foreach (var r in AllRoundings)
        {
            var ctx = new IeeeDecimalContext(r);
            var qp = IeeeDecimal<Decimal128>.Quantize(D128("1E-50"), D128("1"), ctx);
            Assert.True(qp.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardPositive ? D128("1") : D128("0"), qp.Value);

            var qn = IeeeDecimal<Decimal128>.Quantize(D128("-1E-50"), D128("1"), ctx);
            Assert.True(qn.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardNegative ? D128("-1") : D128("-0"), qn.Value);
        }

        // Divide by zero (0/0 -> Invalid, +1/0 -> +Inf DivByZero, -1/0 -> -Inf DivByZero)
        Assert.True(IeeeDecimal<Decimal128>.Divide(D128("0"), D128("0")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        var dPos = IeeeDecimal<Decimal128>.Divide(D128("1"), D128("0"));
        Assert.True(dPos.Flags.HasFlag(IeeeDecimalFlags.DivisionByZero) && IeeeDecimal<Decimal128>.IsInfinite(dPos.Value).Value && !IeeeDecimal<Decimal128>.IsSignMinus(dPos.Value).Value);
        var dNeg = IeeeDecimal<Decimal128>.Divide(D128("-1"), D128("0"));
        Assert.True(dNeg.Flags.HasFlag(IeeeDecimalFlags.DivisionByZero) && IeeeDecimal<Decimal128>.IsInfinite(dNeg.Value).Value && IeeeDecimal<Decimal128>.IsSignMinus(dNeg.Value).Value);

        // Propagate sNaN and qNaN through Hypot and Pow (1st and 2nd args)
        var qnan = IeeeDecimal<Decimal64>.CreateNaN(11, signaling: false).Value;
        var snan = IeeeDecimal<Decimal64>.CreateNaN(22, signaling: true).Value;
        Assert.True(IeeeDecimal<Decimal64>.Hypot(snan, D64("1")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal64>.Hypot(D64("1"), snan).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal64>.IsNaN(IeeeDecimal<Decimal64>.Hypot(qnan, D64("1")).Value).Value);
        Assert.True(IeeeDecimal<Decimal64>.IsNaN(IeeeDecimal<Decimal64>.Hypot(D64("1"), qnan).Value).Value);

        // ToDecimal carry-out past decimal.MaxValue (q++ -> q > 0 -> Invalid)
        var carryOverDec = IeeeDecimal<Decimal128>.ToDecimal(D128("79228162514264337593543950335.9"), new IeeeDecimalContext(IeeeDecimalRounding.ToNearestEven));
        Assert.True(carryOverDec.Flags.HasFlag(IeeeDecimalFlags.Invalid));

        // ParseUtf8 > 128 bytes (heap fallback loop + non-ASCII rejection)
        byte[] longValid = Encoding.UTF8.GetBytes(new string('0', 135) + "42.5");
        var pLong = IeeeDecimal<Decimal128>.ParseUtf8(longValid);
        Assert.True(pLong.IsSuccess);
        Assert.Equal(D128("42.5"), pLong.Value);

        byte[] longNonAscii = new byte[140];
        Array.Fill(longNonAscii, (byte)'0');
        longNonAscii[135] = 0x80;
        Assert.False(IeeeDecimal<Decimal128>.ParseUtf8(longNonAscii).IsSuccess);
    }

    [Fact]
    public void AlignAndAddFast_RoundFast_And_Functions_BoundaryKills()
    {
        // AlignAndAddFast (Decimal64): 0 + nonzero (both orders, exact quantum check!), bHigh > aHigh swap, cutoff > Precision + 3
        Span<char> fbuf = stackalloc char[64];
        static string Fmt64(Decimal64 v, Span<char> buf)
        {
            var r = IeeeDecimal<Decimal64>.Format(v, buf);
            Assert.True(r.IsSuccess);
            return buf[..r.Value].ToString();
        }

        // 0E+10 + (-5E+2) => -5E+2 (quantum min(10,2)=2); 0E-5 + (-5E+2) => -50000000E-5 (quantum -5, shifted!)
        var zPlusNeg = IeeeDecimal<Decimal64>.Add(D64("0E+10"), D64("-5E+2"));
        Assert.Equal("-5E2", Fmt64(zPlusNeg.Value, fbuf));
        var negPlusZ = IeeeDecimal<Decimal64>.Add(D64("-5E+2"), D64("0E+10"));
        Assert.Equal("-5E2", Fmt64(negPlusZ.Value, fbuf));
        var zLowPlusHi = IeeeDecimal<Decimal64>.Add(D64("0E-5"), D64("-5E+2"));
        Assert.Equal("-50000000E-5", Fmt64(zLowPlusHi.Value, fbuf));
        var hiPlusZLow = IeeeDecimal<Decimal64>.Add(D64("-5E+2"), D64("0E-5"));
        Assert.Equal("-50000000E-5", Fmt64(hiPlusZLow.Value, fbuf));

        // bHigh > aHigh swap + cutoff > Precision + 3 in AlignAndAddFast (Decimal64)
        foreach (var r in AllRoundings)
        {
            var ctx = new IeeeDecimalContext(r);
            var sw1 = IeeeDecimal<Decimal64>.Add(D64("1E+5"), D64("1E+30"), ctx);
            var sw2 = IeeeDecimal<Decimal64>.Add(D64("1E+30"), D64("1E+5"), ctx);
            Assert.Equal(sw1.Value, sw2.Value);
            Assert.True(sw1.Flags.HasFlag(IeeeDecimalFlags.Inexact));
            if (r == IeeeDecimalRounding.TowardPositive)
                Assert.Equal(D64("1.000000000000001E+30"), sw1.Value);

            var swNeg = IeeeDecimal<Decimal64>.Add(D64("-1E+5"), D64("-1E+30"), ctx);
            if (r == IeeeDecimalRounding.TowardNegative)
                Assert.Equal(D64("-1.000000000000001E+30"), swNeg.Value);

            // RoundFast subnormal underflow on Decimal64 (1E-300 * 1E-300)
            var u64p = IeeeDecimal<Decimal64>.Multiply(D64("1E-300"), D64("1E-300"), ctx);
            Assert.True(u64p.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardPositive ? D64("1E-398") : D64("0E-398"), u64p.Value);

            var u64n = IeeeDecimal<Decimal64>.Multiply(D64("-1E-300"), D64("1E-300"), ctx);
            Assert.True(u64n.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));
            Assert.Equal(r == IeeeDecimalRounding.TowardNegative ? D64("-1E-398") : D64("-0E-398"), u64n.Value);
        }

        // PropagateFast: qNaN + 1 must NOT raise Invalid, sNaN + 1 MUST raise Invalid
        var qnan64 = IeeeDecimal<Decimal64>.CreateNaN(5, signaling: false).Value;
        var snan64 = IeeeDecimal<Decimal64>.CreateNaN(5, signaling: true).Value;
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal64>.Add(qnan64, D64("1")).Flags);
        Assert.True(IeeeDecimal<Decimal64>.Add(snan64, D64("1")).Flags.HasFlag(IeeeDecimalFlags.Invalid));

        // IeeeDecimalFunctions special & fast-path boundary kills
        var expNegInf = IeeeDecimal<Decimal64>.Exp(D64("-Infinity"));
        Assert.True(IeeeDecimal<Decimal64>.IsZero(expNegInf.Value).Value && !IeeeDecimal<Decimal64>.IsSignMinus(expNegInf.Value).Value);
        Assert.Equal(D64("-1"), IeeeDecimal<Decimal64>.ExpM1(D64("-Infinity")).Value);
        Assert.Equal(D64("-1"), IeeeDecimal<Decimal64>.ExpM1(D64("-300")).Value);

        var log1 = IeeeDecimal<Decimal64>.Log(D64("1"));
        Assert.True(IeeeDecimal<Decimal64>.IsZero(log1.Value).Value && !IeeeDecimal<Decimal64>.IsSignMinus(log1.Value).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Acos(D64("1")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Acosh(D64("1")).Value);

        Assert.Equal(D64("99"), IeeeDecimal<Decimal64>.Exp10M1(D64("2")).Value);
        Assert.Equal(D64("-0.99"), IeeeDecimal<Decimal64>.Exp10M1(D64("-2")).Value);
        Assert.Equal(D64("3"), IeeeDecimal<Decimal64>.Exp2M1(D64("2")).Value);
        Assert.Equal(D64("-0.75"), IeeeDecimal<Decimal64>.Exp2M1(D64("-2")).Value);
        Assert.Equal(D64("-3"), IeeeDecimal<Decimal64>.Log10(D64("0.001")).Value);
        Assert.Equal(D64("-3"), IeeeDecimal<Decimal64>.Log2(D64("0.125")).Value);
        Assert.Equal(D64("3"), IeeeDecimal<Decimal64>.Log2P1(D64("7")).Value);
        Assert.Equal(D64("2"), IeeeDecimal<Decimal64>.Log10P1(D64("99")).Value);

        Assert.True(IeeeDecimal<Decimal64>.IsInfinite(IeeeDecimal<Decimal64>.Exp(D64("60000")).Value).Value);
        Assert.True(IeeeDecimal<Decimal64>.IsZero(IeeeDecimal<Decimal64>.Exp(D64("-60000")).Value).Value);
        Assert.True(IeeeDecimal<Decimal64>.IsInfinite(IeeeDecimal<Decimal64>.Sinh(D64("60000")).Value).Value);
        Assert.True(IeeeDecimal<Decimal64>.IsInfinite(IeeeDecimal<Decimal64>.Cosh(D64("-60000")).Value).Value);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.Tanh(D64("300")).Value);
        Assert.Equal(D64("-1"), IeeeDecimal<Decimal64>.Tanh(D64("-300")).Value);

        // Asinh negative large (x.Upper < 0) vs positive large
        var asinhPos = IeeeDecimal<Decimal64>.Asinh(D64("1000"));
        var asinhNeg = IeeeDecimal<Decimal64>.Asinh(D64("-1000"));
        Assert.True(asinhPos.IsSuccess && asinhNeg.IsSuccess);
        Assert.Equal(IeeeDecimal<Decimal64>.Negate(asinhPos.Value).Value, asinhNeg.Value);
    }

    [Fact]
    public void Pass6_Arithmetic_RoundWide_AlignAndAdd_Fma_Remainder_Quantize_Kills()
    {
        Span<char> fbuf = stackalloc char[128];
        static string Fmt128(Decimal128 v, Span<char> buf)
        {
            var r = IeeeDecimal<Decimal128>.Format(v, buf);
            Assert.True(r.IsSuccess);
            return buf[..r.Value].ToString();
        }

        // 1. RoundWide (>37 digits): exact with trailing zeros trimmed to preferredExponent
        var exactWide = IeeeDecimal<Decimal128>.Multiply(D128("2E+20"), D128("5E+20"));
        Assert.True(exactWide.IsSuccess && exactWide.Flags == IeeeDecimalFlags.None);
        Assert.Equal("10E40", Fmt128(exactWide.Value, fbuf));
        // Product 2*10^20 * 5*10^20 has coeff 10 (small); use 21-digit * 21-digit = 42-digit exact product, plus Divide staying in RoundWide (nD+s0 = 39 > 38) with q < maxPreferred!
        var exactWide42 = IeeeDecimal<Decimal128>.Multiply(D128("200000000000000000000"), D128("500000000000000000000"));
        Assert.True(exactWide42.IsSuccess && exactWide42.Flags == IeeeDecimalFlags.None);
        Assert.Equal(D128("1E+41"), exactWide42.Value);
        var divWideTrim = IeeeDecimal<Decimal128>.Divide(D128("2000000000000000000000000000000000"), D128("200000"));
        Assert.True(divWideTrim.IsSuccess && divWideTrim.Flags == IeeeDecimalFlags.None);
        Assert.Equal("10000000000000000000000000000E0", Fmt128(divWideTrim.Value, fbuf));

        // 2. RoundWide (>37 digits) exact half-way ties: even vs odd under ToNearestEven & ToNearestAway
        // 2000...0001 * 50000 = 1000...000050000 (39 digits > 37; 34th digit is 0 (even), dropped = 50000 exact half)
        var tieEvenA = D128("2000000000000000000000000000000001");
        var tieOddA = D128("2000000000000000000000000000000003");
        var tieB = D128("50000");
        Assert.Equal(D128("1000000000000000000000000000000000E+5"), IeeeDecimal<Decimal128>.Multiply(tieEvenA, tieB, new(IeeeDecimalRounding.ToNearestEven)).Value);
        Assert.Equal(D128("1000000000000000000000000000000001E+5"), IeeeDecimal<Decimal128>.Multiply(tieEvenA, tieB, new(IeeeDecimalRounding.ToNearestAway)).Value);
        Assert.Equal(D128("1000000000000000000000000000000002E+5"), IeeeDecimal<Decimal128>.Multiply(tieOddA, tieB, new(IeeeDecimalRounding.ToNearestEven)).Value);
        Assert.Equal(D128("1000000000000000000000000000000002E+5"), IeeeDecimal<Decimal128>.Multiply(tieOddA, tieB, new(IeeeDecimalRounding.ToNearestAway)).Value);

        // 3. RoundWide (>37 digits) carry-out: (10^20 - 1) * (10^20 + 1) = 10^40 - 1 (40 nines -> rounds 34 nines up to 10^34 -> coeff /= 10; q++)
        var carryOut = IeeeDecimal<Decimal128>.Multiply(D128("99999999999999999999"), D128("100000000000000000001"));
        Assert.True(carryOut.Flags.HasFlag(IeeeDecimalFlags.Inexact));
        Assert.Equal(D128("1000000000000000000000000000000000E+7"), carryOut.Value);

        // 4. AlignAndAddWide (Decimal128 Add): 0 + nonzero (both orders, exact quantum check!), bHigh > aHigh swap, cutoff sticky
        Assert.Equal("-5E2", Fmt128(IeeeDecimal<Decimal128>.Add(D128("0E+10"), D128("-5E+2")).Value, fbuf));
        Assert.Equal("-5E2", Fmt128(IeeeDecimal<Decimal128>.Add(D128("-5E+2"), D128("0E+10")).Value, fbuf));
        Assert.Equal("-50000000E-5", Fmt128(IeeeDecimal<Decimal128>.Add(D128("0E-5"), D128("-5E+2")).Value, fbuf));
        Assert.Equal("-50000000E-5", Fmt128(IeeeDecimal<Decimal128>.Add(D128("-5E+2"), D128("0E-5")).Value, fbuf));
        var wSwap1 = IeeeDecimal<Decimal128>.Add(D128("1E+5"), D128("1E+50"), new(IeeeDecimalRounding.TowardPositive));
        var wSwap2 = IeeeDecimal<Decimal128>.Add(D128("1E+50"), D128("1E+5"), new(IeeeDecimalRounding.TowardPositive));
        Assert.Equal(wSwap1.Value, wSwap2.Value);
        Assert.True(wSwap1.Flags.HasFlag(IeeeDecimalFlags.Inexact));
        Assert.Equal(D128("1.000000000000000000000000000000001E+50"), wSwap1.Value);

        // 5. AlignAndAdd (BigInteger via Decimal128 FMA) & Propagate (NaN in 1st, 2nd, 3rd arg)
        var qn = IeeeDecimal<Decimal128>.CreateNaN(7, signaling: false).Value;
        var sn = IeeeDecimal<Decimal128>.CreateNaN(9, signaling: true).Value;
        Assert.True(IeeeDecimal<Decimal128>.FusedMultiplyAdd(sn, D128("1"), D128("1")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1"), sn, D128("1")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1"), D128("1"), sn).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal128>.FusedMultiplyAdd(qn, D128("1"), D128("1")).Flags);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1"), qn, D128("1")).Flags);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1"), D128("1"), qn).Flags);

        // FMA 0*1 + (-5E+2) and (-5E+2)*1 + 0 with quantum shift
        Assert.Equal("-5E2", Fmt128(IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("0E+10"), D128("1"), D128("-5E+2")).Value, fbuf));
        Assert.Equal("-50000000E-5", Fmt128(IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("0E-5"), D128("1"), D128("-5E+2")).Value, fbuf));
        Assert.Equal("-50000000E-5", Fmt128(IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("-5E+2"), D128("1"), D128("0E-5")).Value, fbuf));
        // FMA bHigh > aHigh swap + cutoff sticky + negative product
        var fmaSwap1 = IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1E+5"), D128("1"), D128("1E+50"), new(IeeeDecimalRounding.TowardPositive));
        var fmaSwap2 = IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1E+50"), D128("1"), D128("1E+5"), new(IeeeDecimalRounding.TowardPositive));
        Assert.Equal(fmaSwap1.Value, fmaSwap2.Value);
        Assert.Equal(D128("1.000000000000000000000000000000001E+50"), fmaSwap1.Value);
        Assert.Equal(D128("-1"), IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("-2"), D128("3"), D128("5")).Value);
        // FMA BigInteger Round overflow & underflow
        var fmaOv = IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1E+5000"), D128("1E+5000"), D128("1"));
        Assert.True(fmaOv.Flags.HasFlag(IeeeDecimalFlags.Overflow | IeeeDecimalFlags.Inexact));
        var fmaUn = IeeeDecimal<Decimal128>.FusedMultiplyAdd(D128("1E-4000"), D128("1E-4000"), D128("1E-8000"));
        Assert.True(fmaUn.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));

        // 6. Remainder ties-to-even (3 rem 2 = -1, 5 rem 2 = 1) & huge exponent difference
        Assert.Equal(D64("-1"), IeeeDecimal<Decimal64>.Remainder(D64("3"), D64("2")).Value);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.Remainder(D64("5"), D64("2")).Value);
        Assert.Equal(D64("1E-50"), IeeeDecimal<Decimal64>.Remainder(D64("1E-50"), D64("1")).Value);

        // 7. Quantize shift > 0 overflow -> Invalid, negShift == 35 vs 36
        Assert.True(IeeeDecimal<Decimal32>.Quantize(D32("1234567"), D32("0.01")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.Equal(D32("12300E-2"), IeeeDecimal<Decimal32>.Quantize(D32("123"), D32("0.01")).Value);
        Assert.Equal(D128("0"), IeeeDecimal<Decimal128>.Quantize(D128("1E-35"), D128("1")).Value);
        Assert.Equal(D128("0"), IeeeDecimal<Decimal128>.Quantize(D128("1E-36"), D128("1")).Value);
    }

    [Fact]
    public void Pass6_Functions_PiFunctions_Representation_Conversions_Reductions_Json_Kills()
    {
        // 1. TryIntegerPowerFast all 4 branches + boundary 128 + trailing zeros + Pow special cases
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("10"), D64("500")).Flags.HasFlag(IeeeDecimalFlags.Overflow));
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("0.1"), D64("500")).Flags.HasFlag(IeeeDecimalFlags.Underflow));
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("0.1"), D64("-500")).Flags.HasFlag(IeeeDecimalFlags.Overflow));
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("10"), D64("-500")).Flags.HasFlag(IeeeDecimalFlags.Underflow));
        Assert.Equal(D64("1000000"), IeeeDecimal<Decimal64>.Pow(D64("100"), D64("3")).Value);
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("2"), D64("128")).IsSuccess);
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("2"), D64("-128")).IsSuccess);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Pow(D64("0"), D64("Infinity")).Value);
        Assert.True(IeeeDecimal<Decimal64>.IsInfinite(IeeeDecimal<Decimal64>.Pow(D64("0"), D64("-Infinity")).Value).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Pow(D64("0"), D64("2")).Value);
        Assert.True(IeeeDecimal<Decimal64>.Pow(D64("0"), D64("-2")).Flags.HasFlag(IeeeDecimalFlags.DivisionByZero));
        Assert.True(IeeeDecimal<Decimal64>.IsInfinite(IeeeDecimal<Decimal64>.Pow(D64("Infinity"), D64("2")).Value).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Pow(D64("Infinity"), D64("-2")).Value);
        Assert.True(IeeeDecimal<Decimal64>.IsInfinite(IeeeDecimal<Decimal64>.Pow(D64("2"), D64("Infinity")).Value).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Pow(D64("0.5"), D64("Infinity")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Pow(D64("2"), D64("-Infinity")).Value);
        Assert.True(IeeeDecimal<Decimal64>.IsInfinite(IeeeDecimal<Decimal64>.Pow(D64("0.5"), D64("-Infinity")).Value).Value);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.Pow(D64("1"), D64("Infinity")).Value);

        // 2. RootN negative exponent remainder & ReciprocalSqrt +Inf sign / 100
        Assert.Equal(D64("0.2"), IeeeDecimal<Decimal64>.RootN(D64("0.008"), 3).Value);
        Assert.True(IeeeDecimal<Decimal64>.RootN(D64("0.08"), 3).IsSuccess);
        Assert.Equal(D64("10"), IeeeDecimal<Decimal64>.RootN(D64("0.001"), -3).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.RootN(D64("Infinity"), -3).Value);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.RootN(D64("1"), -3).Value);
        var rsqInf = IeeeDecimal<Decimal64>.ReciprocalSqrt(D64("Infinity"));
        Assert.True(IeeeDecimal<Decimal64>.IsZero(rsqInf.Value).Value && !IeeeDecimal<Decimal64>.IsSignMinus(rsqInf.Value).Value);
        Assert.Equal(D64("0.1"), IeeeDecimal<Decimal64>.ReciprocalSqrt(D64("100")).Value);

        // 3. Elementary exact/boundary paths: Asin(±1), Sin/Cos/Tan large exp, Exp10/Exp2(0), Log10/Log2(1)
        Assert.True(IeeeDecimal<Decimal64>.Asin(D64("1")).Value > D64("1.57"));
        Assert.True(IeeeDecimal<Decimal64>.Asin(D64("-1")).Value < D64("-1.57"));
        Assert.True(IeeeDecimal<Decimal64>.Sin(D64("1E+5")).IsSuccess);
        Assert.True(IeeeDecimal<Decimal64>.Cos(D64("1E+5")).IsSuccess);
        Assert.True(IeeeDecimal<Decimal64>.Tan(D64("1E+5")).IsSuccess);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Exp10M1(D64("0")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Exp2M1(D64("0")).Value);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.Exp10(D64("0")).Value);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.Exp2(D64("0")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Log10(D64("1")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Log2(D64("1")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Log2P1(D64("0")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Log10P1(D64("0")).Value);

        // 4. IeeeDecimalPiFunctions: SinPi/CosPi/TanPi non-half-integers (0.25, 0.0001), half-integers, integers, Atan2Pi, Compound
        Assert.True(IeeeDecimal<Decimal64>.SinPi(D64("0.25")).Value > D64("0.707"));
        Assert.True(IeeeDecimal<Decimal64>.CosPi(D64("0.25")).Value > D64("0.707"));
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.TanPi(D64("0.25")).Value);
        Assert.True(IeeeDecimal<Decimal64>.SinPi(D64("0.0001")).IsSuccess);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.SinPi(D64("0.5")).Value);
        Assert.Equal(D64("-1"), IeeeDecimal<Decimal64>.SinPi(D64("1.5")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.SinPi(D64("2")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.CosPi(D64("0.5")).Value);
        Assert.Equal(D64("-1"), IeeeDecimal<Decimal64>.CosPi(D64("1")).Value);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.CosPi(D64("2")).Value);
        Assert.True(IeeeDecimal<Decimal64>.TanPi(D64("0.5")).Flags.HasFlag(IeeeDecimalFlags.DivisionByZero));
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.TanPi(D64("2")).Value);
        Assert.Equal(D64("0.25"), IeeeDecimal<Decimal64>.Atan2Pi(D64("1"), D64("1")).Value);
        Assert.True(IeeeDecimal<Decimal64>.Atan2Pi(D64("0.01"), D64("100")).IsSuccess);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.Compound(D64("0.05"), 0).Value);
        Assert.True(IeeeDecimal<Decimal64>.Compound(D64("-1"), -2).Flags.HasFlag(IeeeDecimalFlags.DivisionByZero));
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Compound(D64("Infinity"), -2).Value);

        // 5. IeeeDecimalRepresentation: invalid context, SetPayload(0 / 100 / 1.000), Parse NaN max payload & >38 digits, ParseUtf8 exact 128 & FormatUtf8 exact len, Decode max
        var badCtx = new IeeeDecimalContext((IeeeDecimalRounding)99);
        Assert.False(IeeeDecimal<Decimal64>.Negate(D64("1"), badCtx).IsSuccess);
        Assert.False(IeeeDecimal<Decimal64>.CopySign(D64("1"), D64("-1"), badCtx).IsSuccess);
        Assert.False(IeeeDecimal<Decimal64>.EncodeBinary(D64("1"), badCtx).IsSuccess);
        Assert.False(IeeeDecimal<Decimal64>.EncodeDecimal(D64("1"), badCtx).IsSuccess);
        Assert.False(IeeeDecimal<Decimal64>.SetPayload(D64("1"), badCtx).IsSuccess);
        Assert.False(IeeeDecimal<Decimal64>.SetPayloadSignaling(D64("1"), badCtx).IsSuccess);
        Assert.False(IeeeDecimal<Decimal64>.ParseUtf8("1"u8, badCtx).IsSuccess);

        var sp0 = IeeeDecimal<Decimal32>.SetPayload(D32("0"));
        Assert.True(IeeeDecimal<Decimal32>.IsNaN(sp0.Value).Value && IeeeDecimal<Decimal32>.GetPayload(sp0.Value).Value == BigInteger.Zero);
        var sp100 = IeeeDecimal<Decimal32>.SetPayload(D32("1E+2"));
        Assert.Equal(new BigInteger(100), IeeeDecimal<Decimal32>.GetPayload(sp100.Value).Value);
        var spFracExact = IeeeDecimal<Decimal32>.SetPayload(D32("1.000"));
        Assert.Equal(BigInteger.One, IeeeDecimal<Decimal32>.GetPayload(spFracExact.Value).Value);
        var spFracInexact = IeeeDecimal<Decimal32>.SetPayload(D32("1.5"));
        Assert.True(IeeeDecimal<Decimal32>.IsZero(spFracInexact.Value).Value && !IeeeDecimal<Decimal32>.IsSignMinus(spFracInexact.Value).Value);
        var spSigInexact = IeeeDecimal<Decimal32>.SetPayloadSignaling(D32("1.5"));
        Assert.True(IeeeDecimal<Decimal32>.IsZero(spSigInexact.Value).Value && !IeeeDecimal<Decimal32>.IsSignMinus(spSigInexact.Value).Value);
        Assert.True(IeeeDecimal<Decimal32>.SetPayload(D32("1000000")).Value == D32("0"));
        Assert.True(IeeeDecimal<Decimal32>.SetPayload(D32("1E-7")).Value == D32("0"));
        Assert.True(IeeeDecimal<Decimal32>.SetPayload(D32("1E+6")).Value == D32("0"));
        Assert.True(IeeeDecimal<Decimal32>.CreateNaN(0, signaling: false).IsSuccess);

        // Parse NaN max payload (999999 ok, 1000000 invalid for Decimal32) & >38 significant digits (useBig = true)
        Assert.True(IeeeDecimal<Decimal32>.Parse("NaN999999").IsSuccess);
        Assert.False(IeeeDecimal<Decimal32>.Parse("NaN1000000").IsSuccess);
        Assert.True(IeeeDecimal<Decimal128>.Parse("1234567890123456789012345678901234567890").IsSuccess);
        Assert.True(IeeeDecimal<Decimal128>.Parse("12345678901234567890123456789012345678.9").IsSuccess);
        byte[] exact128 = new byte[128]; Array.Fill(exact128, (byte)'0'); exact128[127] = (byte)'7';
        Assert.Equal(D64("7"), IeeeDecimal<Decimal64>.ParseUtf8(exact128).Value);
        Span<byte> u8exact = stackalloc byte[5];
        var fu8 = IeeeDecimal<Decimal64>.FormatUtf8(D64("123"), u8exact);
        Assert.True(fu8.IsSuccess && fu8.Value == 5 && u8exact.SequenceEqual("123E0"u8));
        Assert.True(IeeeDecimal<Decimal32>.DecodeBinary(uint.MaxValue).IsSuccess);
        Assert.True(IeeeDecimal<Decimal64>.DecodeBinary(ulong.MaxValue).IsSuccess);

        // 6. IeeeDecimalConversions: tiny ToInteger (1E-5 / -1E-5), nint/nuint, ToInteger<BigInteger>, Half/float FromBinary/ToBinary, 96-bit ToDecimal
        Assert.Equal(1, IeeeDecimal<Decimal64>.ToInteger<int>(D64("1E-5"), new(IeeeDecimalRounding.TowardPositive)).Value);
        Assert.Equal(0, IeeeDecimal<Decimal64>.ToInteger<int>(D64("1E-5"), new(IeeeDecimalRounding.TowardNegative)).Value);
        Assert.Equal(-1, IeeeDecimal<Decimal64>.ToInteger<int>(D64("-1E-5"), new(IeeeDecimalRounding.TowardNegative)).Value);
        Assert.Equal(0, IeeeDecimal<Decimal64>.ToInteger<int>(D64("-1E-5"), new(IeeeDecimalRounding.TowardPositive)).Value);
        Assert.Equal(int.MaxValue, IeeeDecimal<Decimal64>.ToInteger<int>(D64("2147483647")).Value);
        Assert.Equal((nint)42, IeeeDecimal<Decimal64>.ToInteger<nint>(D64("42")).Value);
        Assert.Equal((nuint)42, IeeeDecimal<Decimal64>.ToInteger<nuint>(D64("42")).Value);
        Assert.Equal(new BigInteger(2), IeeeDecimal<Decimal64>.ToInteger<BigInteger>(D64("1.6")).Value);
        Assert.Equal(BigInteger.One, IeeeDecimal<Decimal64>.ToInteger<BigInteger>(D64("1E-5"), new(IeeeDecimalRounding.TowardPositive)).Value);
        Assert.Equal(79228162514264337593543950335m, IeeeDecimal<Decimal128>.ToDecimal(D128("79228162514264337593543950335.0000")).Value);

        // Half & float binary conversions
        Assert.Equal(D64("0.5"), IeeeDecimal<Decimal64>.FromBinary((Half)0.5).Value);
        Assert.Equal((Half)0.5, IeeeDecimal<Decimal64>.ToBinary<Half>(D64("0.5")).Value);
        Assert.Equal(D64("-0.25"), IeeeDecimal<Decimal64>.FromBinary(-0.25f).Value);
        Assert.Equal(-0.25f, IeeeDecimal<Decimal64>.ToBinary<float>(D64("-0.25")).Value);
        Assert.True(float.IsNaN(IeeeDecimal<Decimal64>.ToBinary<float>(IeeeDecimal<Decimal64>.CreateNaN(1).Value).Value));

        // 7. IeeeDecimalReductions: multiple NaNs (first wins), Inf + -Inf, Dot Inf*0
        var sn1 = IeeeDecimal<Decimal64>.CreateNaN(11, signaling: true).Value;
        var sn2 = IeeeDecimal<Decimal64>.CreateNaN(22, signaling: true).Value;
        var qn1 = IeeeDecimal<Decimal64>.CreateNaN(33, signaling: false).Value;
        var qn2 = IeeeDecimal<Decimal64>.CreateNaN(44, signaling: false).Value;
        var sumSn = IeeeDecimal<Decimal64>.Sum([sn1, sn2, D64("1")]);
        Assert.Equal(new BigInteger(11), IeeeDecimal<Decimal64>.GetPayload(sumSn.Value).Value);
        var sumQn = IeeeDecimal<Decimal64>.Sum([qn1, qn2, D64("1")]);
        Assert.Equal(new BigInteger(33), IeeeDecimal<Decimal64>.GetPayload(sumQn.Value).Value);
        var dotSn = IeeeDecimal<Decimal64>.Dot([D64("1"), D64("2")], [sn1, sn2]);
        Assert.Equal(new BigInteger(11), IeeeDecimal<Decimal64>.GetPayload(dotSn.Value).Value);
        var dotQn = IeeeDecimal<Decimal64>.Dot([D64("1"), D64("2")], [qn1, qn2]);
        Assert.Equal(new BigInteger(33), IeeeDecimal<Decimal64>.GetPayload(dotQn.Value).Value);
        Assert.True(IeeeDecimal<Decimal64>.Dot([D64("Infinity"), D64("1")], [D64("0"), D64("1")]).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal64>.Sum([D64("Infinity"), D64("-Infinity"), D64("1")]).Flags.HasFlag(IeeeDecimalFlags.Invalid));

        // 8. IeeeDecimalJsonConverter non-empty exception messages
        var aoe1 = Assert.Throws<ArgumentOutOfRangeException>(() => new IeeeDecimalJsonConverter<Decimal64>(badCtx));
        Assert.False(string.IsNullOrWhiteSpace(aoe1.Message));
        var aoe2 = Assert.Throws<ArgumentOutOfRangeException>(() => new IeeeDecimalJsonConverterFactory(badCtx));
        Assert.False(string.IsNullOrWhiteSpace(aoe2.Message));
        var nse = Assert.Throws<NotSupportedException>(() => new IeeeDecimalJsonConverterFactory().CreateConverter(typeof(int), new JsonSerializerOptions()));
        Assert.False(string.IsNullOrWhiteSpace(nse.Message));
        var jOpts = new JsonSerializerOptions(); jOpts.Converters.Add(new IeeeDecimalJsonConverterFactory());
        var je1 = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Decimal64>("true", jOpts));
        Assert.False(string.IsNullOrWhiteSpace(je1.Message));
        var je2 = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Decimal64>("\"bad\"", jOpts));
        Assert.False(string.IsNullOrWhiteSpace(je2.Message));
    }

    [Fact]
    public void Pass7_DirectInternal_TryIntegerPowerFast_And_AlignAndAdd_Kills()
    {
        var def = default(IeeeDecimalContext);
        var toNeg = new IeeeDecimalContext(IeeeDecimalRounding.TowardNegative);
        var toPos = new IeeeDecimalContext(IeeeDecimalRounding.TowardPositive);

        // TryIntegerPowerFast direct tests (kills ~24 mutants that previously fell back to Certified)
        // 1. Trailing-zero stripping (200^3 = 8000000) & exact 2^128 vs 2^129 -> null
        var p200 = IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 200, 0), 3, false, def);
        Assert.NotNull(p200);
        Assert.Equal(D64("8000000"), p200.Value.Value);

        var p128 = IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 0), 128, false, def);
        Assert.NotNull(p128);
        Assert.True(p128.Value.IsSuccess);
        var pNeg128 = IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 0), -128, false, def);
        Assert.NotNull(pNeg128);
        Assert.True(pNeg128.Value.IsSuccess);
        Assert.Null(IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 0), 129, false, def));
        Assert.Null(IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 0), -129, false, def));

        // 2. All 4 overflow/underflow fast bounds with coeff != 1 (coeff = 2 -> does NOT return early at coeff.IsOne!)
        // Positive n overflow: (2 * 10^1)^500 -> aHigh = 1, aHigh * 500 = 500 > maxLimit (369 + 16 + 1 = 386)
        var ovPos = IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 1), 500, false, def);
        Assert.NotNull(ovPos);
        Assert.True(ovPos.Value.Flags.HasFlag(IeeeDecimalFlags.Overflow));
        // Positive n underflow: (2 * 10^-2)^500 -> aHigh = -2, (aHigh + 1) * 500 = -500 < minLimit (-398 - 2 = -400)
        var unPos = IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, -2), 500, false, def);
        Assert.NotNull(unPos);
        Assert.True(unPos.Value.Flags.HasFlag(IeeeDecimalFlags.Underflow));
        // Negative n overflow: (2 * 10^-2)^-500 -> -(aHigh + 1) * 500 = 500 > maxLimit
        var ovNeg = IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, -2), -500, false, def);
        Assert.NotNull(ovNeg);
        Assert.True(ovNeg.Value.Flags.HasFlag(IeeeDecimalFlags.Overflow));
        // Negative n underflow: (2 * 10^1)^-500 -> -aHigh * 500 = -500 < minLimit
        var unNeg = IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 1), -500, false, def);
        Assert.NotNull(unNeg);
        Assert.True(unNeg.Value.Flags.HasFlag(IeeeDecimalFlags.Underflow));

        // 3. BigInteger AlignAndAdd direct tests (kills ~25 mutants in AlignAndAdd)
        var zzPos = IeeeDecimal<Decimal64>.AlignAndAdd(false, 0, 5, true, 0, -2, def);
        Assert.True(IeeeDecimal<Decimal64>.IsZero(zzPos.Value).Value && !IeeeDecimal<Decimal64>.IsSignMinus(zzPos.Value).Value);
        var zzNeg = IeeeDecimal<Decimal64>.AlignAndAdd(false, 0, 5, true, 0, -2, toNeg);
        Assert.True(IeeeDecimal<Decimal64>.IsZero(zzNeg.Value).Value && IeeeDecimal<Decimal64>.IsSignMinus(zzNeg.Value).Value);
        var zzBothNeg = IeeeDecimal<Decimal64>.AlignAndAdd(true, 0, 5, true, 0, -2, def);
        Assert.True(IeeeDecimal<Decimal64>.IsZero(zzBothNeg.Value).Value && IeeeDecimal<Decimal64>.IsSignMinus(zzBothNeg.Value).Value);

        Assert.Equal(D64("-5"), IeeeDecimal<Decimal64>.AlignAndAdd(false, 0, -3, true, 5, 0, def).Value);
        Assert.Equal(D64("-5"), IeeeDecimal<Decimal64>.AlignAndAdd(true, 5, 0, false, 0, -3, def).Value);
        // bHigh > aHigh swap + sticky collapse + negative aCoeff + exact cancellation
        var bSwap = IeeeDecimal<Decimal64>.AlignAndAdd(false, 1, 0, false, 1, 40, toPos);
        Assert.Equal(D64("1.000000000000001E+40"), bSwap.Value);
        Assert.Equal(D64("-2"), IeeeDecimal<Decimal64>.AlignAndAdd(true, 5, 0, false, 3, 0, def).Value);
        var cancelNeg = IeeeDecimal<Decimal64>.AlignAndAdd(true, 5, 0, false, 5, 0, toNeg);
        Assert.True(IeeeDecimal<Decimal64>.IsZero(cancelNeg.Value).Value && IeeeDecimal<Decimal64>.IsSignMinus(cancelNeg.Value).Value);
        var cancelPos = IeeeDecimal<Decimal64>.AlignAndAdd(true, 5, 0, false, 5, 0, def);
        Assert.True(IeeeDecimal<Decimal64>.IsZero(cancelPos.Value).Value && !IeeeDecimal<Decimal64>.IsSignMinus(cancelPos.Value).Value);
    }

    [Fact]
    public void Pass8_Final90PlusKills()
    {
        var def = default(IeeeDecimalContext);
        var toPos = new IeeeDecimalContext(IeeeDecimalRounding.TowardPositive);
        var toNeg = new IeeeDecimalContext(IeeeDecimalRounding.TowardNegative);
        Span<char> fbuf = stackalloc char[128];
        static string Fmt64(Decimal64 v, Span<char> buf)
        {
            var r = IeeeDecimal<Decimal64>.Format(v, buf);
            Assert.True(r.IsSuccess);
            return buf[..r.Value].ToString();
        }

        // 1. IeeeDecimalArithmetic: Remainder a.Exponent > b.Exponent exact half-way (odd vs even), AlignAndAdd neg bCoeff & minExp, Quantize carry-out Invalid, TryCollapseSticky exact boundaries
        Assert.Equal(D64("-2"), IeeeDecimal<Decimal64>.Remainder(D64("3E+1"), D64("4E0")).Value); // 30/4 = 7.5 -> q=7 odd -> 8 -> -2
        Assert.Equal(D64("2"), IeeeDecimal<Decimal64>.Remainder(D64("1E+1"), D64("4E0")).Value);  // 10/4 = 2.5 -> q=2 even -> 2 -> +2
        Assert.Equal(D64("2"), IeeeDecimal<Decimal64>.AlignAndAdd(false, 5, 0, true, 3, 0, def).Value);
        Assert.Equal(D64("99"), IeeeDecimal<Decimal64>.AlignAndAdd(false, 1, 2, true, 1, 0, def).Value);
        Assert.Equal("100E-2", Fmt64(IeeeDecimal<Decimal64>.AlignAndAdd(false, 1, 0, false, 0, -2, def).Value, fbuf));
        Assert.True(IeeeDecimal<Decimal32>.Quantize(D32("9999999.9"), D32("1")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal32>.Quantize(D32("10000000"), D32("1")).IsSuccess);
        // TryCollapseSticky exact cutoff boundary for Decimal64 (Precision=16, MinExp=-398): aExp=0, aHigh=0 -> cutoff = min(0, max(-398, -15) - 3) = -18
        Assert.False(IeeeDecimal<Decimal64>.TryCollapseSticky(0, 0, -18, out _));
        Assert.True(IeeeDecimal<Decimal64>.TryCollapseSticky(0, 0, -19, out int cExp) && cExp == -19);
        Assert.False(IeeeDecimal<Decimal64>.TryCollapseSticky(-398, -398, -401, out _));
        Assert.True(IeeeDecimal<Decimal64>.TryCollapseSticky(-398, -398, -402, out int cExpMin) && cExpMin == -402);

        // 2. TryIntegerPowerFast exact boundaries (Decimal64: MaxExp=369, Precision=16 -> maxLimit=386; MinExp=-398 -> minLimit=-400)
        Assert.Null(IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 1), 386, false, def));
        Assert.True(IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 1), 387, false, def)!.Value.Flags.HasFlag(IeeeDecimalFlags.Overflow));
        Assert.Null(IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, -2), 400, false, def));
        Assert.True(IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, -2), 401, false, def)!.Value.Flags.HasFlag(IeeeDecimalFlags.Underflow));
        Assert.Null(IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, -2), -386, false, def));
        Assert.True(IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, -2), -387, false, def)!.Value.Flags.HasFlag(IeeeDecimalFlags.Overflow));
        Assert.Null(IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 1), -400, false, def));
        Assert.True(IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 1), -401, false, def)!.Value.Flags.HasFlag(IeeeDecimalFlags.Underflow));
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 2, 1), 0, false, def)!.Value.Value);

        // 3. Elementary exact sign-of-zero & Log*P1 negative & Exp10M1 quantum & RootN remainder & ReciprocalSqrt 1E+2 & Pow preferred/abs==1
        static void AssertPosZero(Decimal64 v) => Assert.True(IeeeDecimal<Decimal64>.IsZero(v).Value && !IeeeDecimal<Decimal64>.IsSignMinus(v).Value);
        static void AssertNegZero(Decimal64 v) => Assert.True(IeeeDecimal<Decimal64>.IsZero(v).Value && IeeeDecimal<Decimal64>.IsSignMinus(v).Value);

        AssertPosZero(IeeeDecimal<Decimal64>.Log10(D64("1")).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.Log2(D64("1")).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.Log2P1(D64("0")).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.Log10P1(D64("0")).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.Exp10M1(D64("0")).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.Exp2M1(D64("0")).Value);
        Assert.Equal(D64("-1"), IeeeDecimal<Decimal64>.Log10P1(D64("-0.9")).Value);
        Assert.Equal(D64("-1"), IeeeDecimal<Decimal64>.Log2P1(D64("-0.5")).Value);
        Assert.Equal("-99E-2", Fmt64(IeeeDecimal<Decimal64>.Exp10M1(D64("-2")).Value, fbuf));

        Assert.Equal("10000E-4", Fmt64(IeeeDecimal<Decimal64>.Pow(D64("1.00"), D64("2")).Value, fbuf));
        Assert.Equal("1E0", Fmt64(IeeeDecimal<Decimal64>.Pow(D64("1.00"), D64("Infinity")).Value, fbuf));
        Assert.Equal("0E-4", Fmt64(IeeeDecimal<Decimal64>.Pow(D64("0.00"), D64("2")).Value, fbuf));
        Assert.Equal("0E0", Fmt64(IeeeDecimal<Decimal64>.Pow(D64("0.00"), D64("Infinity")).Value, fbuf));
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.Pow(D64("-1"), D64("Infinity")).Value);

        Assert.Equal("10E-1", Fmt64(IeeeDecimal<Decimal64>.RootN(D64("1.000"), 3).Value, fbuf));
        Assert.Equal(D64("10"), IeeeDecimal<Decimal64>.RootN(D64("100E+1"), 3).Value); // exponent=1, remainder=1 -> coeff=1000=10^3 exact!
        Assert.Equal(D64("0.1"), IeeeDecimal<Decimal64>.RootN(D64("100E+1"), -3).Value);
        Assert.True(IeeeDecimal<Decimal64>.IsInfinite(IeeeDecimal<Decimal64>.RootN(D64("Infinity"), 3).Value).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.RootN(D64("0"), 3).Value);
        Assert.Equal(D64("0.1"), IeeeDecimal<Decimal64>.ReciprocalSqrt(D64("1E+2")).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.Hypot(D64("0"), D64("0")).Value);
        Assert.Equal(D64("3"), IeeeDecimal<Decimal64>.Hypot(D64("-3"), D64("0")).Value);

        // 4. IeeeDecimalPiFunctions sign-of-zero & half-integer signs & Atan2Pi & Compound
        AssertPosZero(IeeeDecimal<Decimal64>.SinPi(D64("2")).Value);
        AssertNegZero(IeeeDecimal<Decimal64>.SinPi(D64("-2")).Value);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.SinPi(D64("-1.5")).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.CosPi(D64("0.5")).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.TanPi(D64("2")).Value);
        AssertNegZero(IeeeDecimal<Decimal64>.TanPi(D64("1")).Value);
        var tanNegHalf = IeeeDecimal<Decimal64>.TanPi(D64("-0.5"));
        Assert.True(IeeeDecimal<Decimal64>.IsInfinite(tanNegHalf.Value).Value && IeeeDecimal<Decimal64>.IsSignMinus(tanNegHalf.Value).Value);
        var tan15 = IeeeDecimal<Decimal64>.TanPi(D64("1.5"));
        Assert.True(IeeeDecimal<Decimal64>.IsInfinite(tan15.Value).Value && IeeeDecimal<Decimal64>.IsSignMinus(tan15.Value).Value);
        Assert.True(IeeeDecimal<Decimal64>.Atan2Pi(D64("1E+2"), D64("1E0")).IsSuccess);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.Compound(D64("Infinity"), 0).Value);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.Compound(D64("-1"), 0).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.Compound(D64("-1"), 2).Value);

        // 5. IeeeDecimalConversions exact boundaries
        AssertPosZero(IeeeDecimal<Decimal64>.FromInteger(0).Value);
        Assert.Equal(1, IeeeDecimal<Decimal64>.ToInteger<int>(D64("0.01"), toPos).Value);
        Assert.Equal(BigInteger.One, IeeeDecimal<Decimal64>.ToInteger<BigInteger>(D64("0.01"), toPos).Value);
        Assert.Equal(0.0000000000000000000000000001m, IeeeDecimal<Decimal128>.ToDecimal(D128("6E-29"), def).Value); // decAdjusted == -29 -> rounds to 1E-28m
        var tdExact = IeeeDecimal<Decimal128>.ToDecimal(D128("1.5"));
        Assert.Equal(IeeeDecimalFlags.None, tdExact.Flags);
        var tdInexactNoUf = IeeeDecimal<Decimal128>.ToDecimal(D128("1.5E-28")); // decAdjusted == -28 -> Inexact but NOT Underflow!
        Assert.Equal(IeeeDecimalFlags.Inexact, tdInexactNoUf.Flags);
        Assert.Equal("0E0", Fmt64(IeeeDecimal<Decimal64>.FromBinary(0.0).Value, fbuf));
        Assert.Equal("5E-1", Fmt64(IeeeDecimal<Decimal64>.FromBinary(0.5).Value, fbuf));
        Assert.True(double.IsInfinity(IeeeDecimal<Decimal128>.ToBinary<double>(D128("1E+309")).Value));
        Assert.True(double.IsInfinity(IeeeDecimal<Decimal128>.ToBinary<double>(D128("1E+315")).Value));
        Assert.Equal(0.0, IeeeDecimal<Decimal128>.ToBinary<double>(D128("1E-335")).Value);

        // 6. IeeeDecimalRepresentation exact boundaries
        Assert.Equal(D32("1"), IeeeDecimal<Decimal32>.RoundToIntegralExact(D32("9999999E-7")).Value); // negExp == Precision -> rounds to 1
        Assert.Equal(new BigInteger(999999), IeeeDecimal<Decimal32>.GetPayload(IeeeDecimal<Decimal32>.SetPayload(D32("999999")).Value).Value);
        Assert.Equal(BigInteger.One, IeeeDecimal<Decimal32>.GetPayload(IeeeDecimal<Decimal32>.SetPayload(D32("1000000E-6")).Value).Value);
        Assert.True(IeeeDecimal<Decimal32>.DecodeDecimal(uint.MaxValue).IsSuccess);
        Assert.True(IeeeDecimal<Decimal64>.DecodeDecimal(ulong.MaxValue).IsSuccess);
        Assert.Equal(D128("1234567890123456789012345678901235E+5"), IeeeDecimal<Decimal128>.Parse("123456789012345678901234567890123456789").Value);
        Assert.Equal(D128("1234567890123456789012345678901235E+4"), IeeeDecimal<Decimal128>.Parse("12345678901234567890123456789012345678.9").Value);
        Assert.Equal(D128("0E-40"), IeeeDecimal<Decimal128>.Parse("0." + new string('0', 40)).Value);

        // 7. IeeeDecimalReductions: Min/Max with 0/nonzero & sNaN/qNaN, Dot with sNaN in 1st arg and Inf*0 reversed
        var sn1 = IeeeDecimal<Decimal64>.CreateNaN(11, signaling: true).Value;
        var qn1 = IeeeDecimal<Decimal64>.CreateNaN(33, signaling: false).Value;
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.Maximum(D64("0"), D64("1")).Value);
        Assert.Equal(D64("0"), IeeeDecimal<Decimal64>.Minimum(D64("0"), D64("1")).Value);
        Assert.True(IeeeDecimal<Decimal64>.Maximum(D64("1"), sn1).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal64>.IsNaN(IeeeDecimal<Decimal64>.Maximum(D64("1"), qn1).Value).Value);
        Assert.True(IeeeDecimal<Decimal64>.Dot([sn1, D64("1")], [D64("1"), D64("1")]).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal64>.Dot([D64("0"), D64("1")], [D64("Infinity"), D64("1")]).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        Assert.True(IeeeDecimal<Decimal64>.Dot([D64("Infinity"), D64("-Infinity")], [D64("1"), D64("1")]).Flags.HasFlag(IeeeDecimalFlags.Invalid));
    }

    [Fact]
    public void Pass9_Clear90GateKills()
    {
        var def = default(IeeeDecimalContext);
        Span<char> fbuf = stackalloc char[128];
        static string Fmt64(Decimal64 v, Span<char> buf)
        {
            var r = IeeeDecimal<Decimal64>.Format(v, buf);
            Assert.True(r.IsSuccess);
            return buf[..r.Value].ToString();
        }
        static void AssertPosZero(Decimal64 v) => Assert.True(IeeeDecimal<Decimal64>.IsZero(v).Value && !IeeeDecimal<Decimal64>.IsSignMinus(v).Value);
        static void AssertNegZero(Decimal64 v) => Assert.True(IeeeDecimal<Decimal64>.IsZero(v).Value && IeeeDecimal<Decimal64>.IsSignMinus(v).Value);

        // 1. InitialExtraDigits direct boundary tests
        Assert.Equal(5, IeeeDecimal<Decimal64>.InitialExtraDigits(new DecimalParts(false, 1, 5), trig: true));
        Assert.Equal(0, IeeeDecimal<Decimal64>.InitialExtraDigits(new DecimalParts(false, 1, 5), trig: false));
        Assert.Equal(0, IeeeDecimal<Decimal64>.InitialExtraDigits(new DecimalParts(false, 1, 0), trig: true));
        Assert.Equal(10, IeeeDecimal<Decimal64>.InitialExtraDigits(new DecimalParts(false, 1, -10), trig: false));
        Assert.Equal(128, IeeeDecimal<Decimal64>.InitialExtraDigits(new DecimalParts(false, 1, -200), trig: false));
        Assert.Equal(0, IeeeDecimal<Decimal64>.InitialExtraDigits(new DecimalParts(false, 0, -10, DecimalKind.Infinity), trig: false));

        // 2. IeeeDecimalPiFunctions: |a| < 0.1 for CosPi & TanPi (L47), and fractional-representation integers (a.Exponent < 0) for L53-56
        Assert.True(IeeeDecimal<Decimal64>.CosPi(D64("0.0001")).Value > D64("0.9999999"));
        Assert.True(IeeeDecimal<Decimal64>.TanPi(D64("0.0001")).Value > D64("0.000314"));
        AssertPosZero(IeeeDecimal<Decimal64>.SinPi(D64("1.0")).Value);
        AssertNegZero(IeeeDecimal<Decimal64>.SinPi(D64("-1.0")).Value);
        Assert.Equal(D64("-1"), IeeeDecimal<Decimal64>.CosPi(D64("1.0")).Value);
        Assert.Equal(D64("1"), IeeeDecimal<Decimal64>.CosPi(D64("2.0")).Value);
        AssertNegZero(IeeeDecimal<Decimal64>.TanPi(D64("1.0")).Value);
        AssertPosZero(IeeeDecimal<Decimal64>.TanPi(D64("2.0")).Value);

        // 3. IeeeDecimalFunctions: RootN exact Flags==None with remainder!=0 (L396) & negative n preferred (L388), Exp10M1(2) exact quantum (L117), TryIntegerPowerFast coeff=10 (L333), Certified range overflow/underflow (L244)
        var rnExact = IeeeDecimal<Decimal64>.RootN(D64("100E+1"), 3);
        Assert.Equal(IeeeDecimalFlags.None, rnExact.Flags);
        Assert.Equal(D64("10"), rnExact.Value);
        Assert.Equal("1E0", Fmt64(IeeeDecimal<Decimal64>.RootN(D64("1.000"), -3).Value, fbuf));
        Assert.Equal("99E0", Fmt64(IeeeDecimal<Decimal64>.Exp10M1(D64("2")).Value, fbuf));
        var pow10 = IeeeDecimal<Decimal64>.TryIntegerPowerFast(new DecimalParts(false, 10, 0), 3, false, def);
        Assert.NotNull(pow10);
        Assert.Equal(D64("1000"), pow10.Value.Value);
        Assert.True(IeeeDecimal<Decimal128>.Exp(D128("20000")).Flags.HasFlag(IeeeDecimalFlags.Overflow));
        Assert.True(IeeeDecimal<Decimal128>.Exp(D128("-20000")).Flags.HasFlag(IeeeDecimalFlags.Underflow));

        // 4. IeeeDecimalArithmetic: Round & RoundWide exact power-of-10 adjusted boundaries (L208, L350) & Remainder precision+2 boundary (L420)
        Assert.Equal(D128("10"), IeeeDecimal<Decimal128>.RoundWide(100, 10, 0, false, 0, def).Value);
        Assert.Equal(D128("0.1"), IeeeDecimal<Decimal128>.RoundWide(10, 100, 0, false, 0, def).Value);
        Assert.Equal(D64("10"), IeeeDecimal<Decimal64>.Round(100, 10, 0, false, 0, def).Value);
        Assert.Equal(D64("0.1"), IeeeDecimal<Decimal64>.Round(10, 100, 0, false, 0, def).Value);
        Assert.Equal(D32("1E-9"), IeeeDecimal<Decimal32>.Remainder(D32("1E-9"), D32("1")).Value);
        Assert.Equal(D32("1E-10"), IeeeDecimal<Decimal32>.Remainder(D32("1E-10"), D32("1")).Value);
    }

    [Fact]
    public void Pass10_Over90Kills()
    {
        var def = default(IeeeDecimalContext);
        Span<char> fbuf = stackalloc char[64];
        static string Fmt32(Decimal32 v, Span<char> buf)
        {
            var r = IeeeDecimal<Decimal32>.Format(v, buf);
            Assert.True(r.IsSuccess);
            return buf[..r.Value].ToString();
        }

        // 1. IeeeDecimalJsonConverter exact exception message content (4 kills: L29, L52, L88, L108)
        var badCtx = new IeeeDecimalContext((IeeeDecimalRounding)99);
        var aoe1 = Assert.Throws<ArgumentOutOfRangeException>(() => new IeeeDecimalJsonConverter<Decimal64>(badCtx));
        Assert.Contains("Unsupported", aoe1.Message);
        var aoe2 = Assert.Throws<ArgumentOutOfRangeException>(() => new IeeeDecimalJsonConverterFactory(badCtx));
        Assert.Contains("Invalid", aoe2.Message);
        var jOpts = new JsonSerializerOptions(); jOpts.Converters.Add(new IeeeDecimalJsonConverterFactory());
        var je1 = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Decimal64>("true", jOpts));
        Assert.Contains("Expected", je1.Message);
        var je2 = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Decimal64>("\"bad\"", jOpts));
        Assert.Contains("Invalid", je2.Message);

        // 2. IeeeDecimalPredicates.LogB(1) == +0 (not -0) (1 kill: L110)
        var logb1 = IeeeDecimal<Decimal64>.LogB(D64("1"));
        Assert.True(IeeeDecimal<Decimal64>.IsZero(logb1.Value).Value && !IeeeDecimal<Decimal64>.IsSignMinus(logb1.Value).Value);

        // 3. IeeeDecimalConversions: FromInteger(BigInteger.Zero) sign +0 (L20), ToDecimal(8E+28) Invalid (L184), ToDecimal(max.4) q++ -> q==0 succeeds (L221)
        var bi0 = IeeeDecimal<Decimal64>.FromInteger(BigInteger.Zero);
        Assert.True(IeeeDecimal<Decimal64>.IsZero(bi0.Value).Value && !IeeeDecimal<Decimal64>.IsSignMinus(bi0.Value).Value);
        Assert.True(IeeeDecimal<Decimal128>.ToDecimal(D128("8E+28")).Flags.HasFlag(IeeeDecimalFlags.Invalid));
        var tdQ0 = IeeeDecimal<Decimal128>.ToDecimal(D128("79228162514264337593543950335.4"));
        Assert.True(tdQ0.IsSuccess && tdQ0.Value == decimal.MaxValue && tdQ0.Flags == IeeeDecimalFlags.Inexact);

        // 4. IeeeDecimalCodec<Decimal32>.DecodeBinary / Encode payload == Pow10[6] (1000000) & non-zero coeff on Inf & payload on Finite (6 kills: L108, L177, L178, L179)
        // Decimal32 BID QuietNaN combination bits = 31 << 26, payload = 1000000 (0xF4240)
        UInt128 rawNanOver = ((UInt128)31u << 26) | 1_000_000u;
        var decNanOver = IeeeDecimal<Decimal32>.DecodeBinary(rawNanOver);
        Assert.True(decNanOver.IsSuccess && IeeeDecimal<Decimal32>.IsNaN(decNanOver.Value).Value);
        Assert.Equal(BigInteger.Zero, IeeeDecimal<Decimal32>.GetPayload(decNanOver.Value).Value);

        var encInf = IeeeDecimalCodec<Decimal32>.Encode(new DecimalParts(false, 123, 0, DecimalKind.Infinity));
        Assert.True(IeeeDecimal<Decimal32>.IsInfinite(encInf).Value);
        var encNanZero = IeeeDecimalCodec<Decimal32>.Encode(new DecimalParts(false, 0, 0, DecimalKind.QuietNaN, 0));
        Assert.Equal(BigInteger.Zero, IeeeDecimal<Decimal32>.GetPayload(encNanZero).Value);
        var encNanOver = IeeeDecimalCodec<Decimal32>.Encode(new DecimalParts(false, 0, 0, DecimalKind.QuietNaN, 1_000_000));
        Assert.Equal(BigInteger.Zero, IeeeDecimal<Decimal32>.GetPayload(encNanOver).Value);
        var encNanMax = IeeeDecimalCodec<Decimal32>.Encode(new DecimalParts(false, 0, 0, DecimalKind.QuietNaN, 999_999));
        Assert.Equal(new BigInteger(999_999), IeeeDecimal<Decimal32>.GetPayload(encNanMax).Value);
        var encFinPayload = IeeeDecimalCodec<Decimal32>.Encode(new DecimalParts(false, 5, 0, DecimalKind.Finite, 42));
        Assert.Equal(D32("5"), encFinPayload);

        // 5. IeeeDecimalRepresentation: SetPayload<int>(-1) == +0 (L226), Parse NaN999999 exact payload & -NaN1000000 fail (L326, L335, L341)
        var spNegInt = IeeeDecimal<Decimal32>.SetPayload<int>(-1);
        Assert.True(IeeeDecimal<Decimal32>.IsZero(spNegInt.Value).Value && !IeeeDecimal<Decimal32>.IsSignMinus(spNegInt.Value).Value);
        var pNanMax = IeeeDecimal<Decimal32>.Parse("NaN999999");
        Assert.True(pNanMax.IsSuccess && IeeeDecimal<Decimal32>.GetPayload(pNanMax.Value).Value == new BigInteger(999999));
        Assert.False(IeeeDecimal<Decimal32>.Parse("-NaN1000000").IsSuccess);
        Assert.False(IeeeDecimal<Decimal32>.Parse("NaN1000009").IsSuccess);

        // 6. IeeeDecimalReductions.ScaledProd exact quantum (-Precision, L108)
        var sp = IeeeDecimal<Decimal32>.ScaledProd([D32("2"), D32("5")]);
        Assert.True(sp.IsSuccess);
        Assert.Equal("1000000E-7", Fmt32(sp.Value.Fraction, fbuf));
        Assert.Equal(2, sp.Value.Scale);

        // 7. IeeeDecimalFunctions Certified negative subnormal (interval.Upper.Sign < 0 & tiny = true, L227-230)
        var sinNegSub = IeeeDecimal<Decimal64>.Sin(D64("-1E-390"), def);
        Assert.True(sinNegSub.IsSuccess && sinNegSub.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));
        Assert.Equal(D64("-1E-390"), sinNegSub.Value);
        var sinPosSub = IeeeDecimal<Decimal64>.Sin(D64("1E-390"), def);
        Assert.True(sinPosSub.IsSuccess && sinPosSub.Flags.HasFlag(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact));
        Assert.Equal(D64("1E-390"), sinPosSub.Value);

        // 8. Final guaranteed kills (IeeeDecimalContracts L50, IeeeDecimalPiFunctions L47, DecimalIntervalMath L111, IeeeDecimalCodec negative payload)
        var ioeRes = Assert.Throws<InvalidOperationException>(() => _ = default(IeeeDecimalResult<Decimal64>).Value);
        Assert.Contains("IEEE", ioeRes.Message);
        var sinSmall = IeeeDecimal<Decimal64>.SinPi(D64("0.0001")).Value;
        Assert.True(sinSmall > D64("0.000314") && sinSmall < D64("0.000315"));
        var tanSmall = IeeeDecimal<Decimal64>.TanPi(D64("0.0001")).Value;
        Assert.True(tanSmall > D64("0.000314") && tanSmall < D64("0.000315"));
        var ivm = new DecimalIntervalMath(40);
        Assert.Throws<IntervalRefinementRequiredException>(() => ivm.LogDecimal(new DecimalParts(true, 1, 0)));
        Assert.Throws<IntervalRefinementRequiredException>(() => ivm.LogDecimal(new DecimalParts(false, 0, 0)));
        var encNegPayload = IeeeDecimalCodec<Decimal32>.Encode(new DecimalParts(false, 0, 0, DecimalKind.QuietNaN, -5));
        Assert.Equal(BigInteger.Zero, IeeeDecimal<Decimal32>.GetPayload(encNegPayload).Value);
    }
}





