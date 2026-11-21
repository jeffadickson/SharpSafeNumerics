// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using SharpSafeNumerics;
using Xunit;

public sealed class IeeeRepresentationTests
{
    [Fact] public void AllFormatsPreserveRepresentation() { Check<Decimal32>(); Check<Decimal64>(); Check<Decimal128>(); }
    private static void Check<T>() where T:struct,IFloatingPointIeee754<T>
    {
        var one=T.Parse("1.00",null); var other=T.Parse("1.0",null);
                Assert.False(IeeeDecimal<T>.SameQuantum(one,other).Value);
        Assert.Equal(-2,IeeeDecimal<T>.Quantum(one).Value);
        Assert.True(IeeeDecimal<T>.IsCanonical(one).Value);
        Assert.Equal(-1,IeeeDecimal<T>.Class(T.NegativeZero).Value);
        Assert.Equal(4,IeeeDecimal<T>.Class(T.PositiveInfinity).Value);
        Assert.Equal(2,IeeeDecimal<T>.Class(T.Epsilon).Value);
        Assert.Equal(T.Parse("100",null),IeeeDecimal<T>.ScaleB(T.One,2).Value);
        Assert.Equal(IeeeDecimalFlags.Overflow|IeeeDecimalFlags.Inexact,IeeeDecimal<T>.ScaleB(T.One,int.MaxValue).Flags);
        Assert.Equal(IeeeDecimalFlags.Underflow|IeeeDecimalFlags.Inexact,IeeeDecimal<T>.ScaleB(T.One,int.MinValue).Flags);
        Assert.True(IeeeDecimal<T>.TotalOrder(one,other).Value);
        Assert.True(IeeeDecimal<T>.TotalOrder(T.NegativeZero,T.Zero).Value);
        Assert.False(IeeeDecimal<T>.TotalOrder(T.Zero,T.NegativeZero).Value);
        var nan=IeeeDecimal<T>.CreateNaN(new BigInteger(123),true).Value;
                Assert.True(IeeeDecimal<T>.IsSignaling(nan).Value);
        Assert.True(IeeeDecimal<T>.TotalOrder(nan,IeeeDecimal<T>.SetPayload(0).Value).Value);
        Assert.True(IeeeDecimal<T>.TotalOrder(T.PositiveInfinity,nan).Value);
        Assert.True(IeeeDecimal<T>.TotalOrder(IeeeDecimal<T>.Negate(IeeeDecimal<T>.SetPayload(0).Value).Value,T.NegativeInfinity).Value);
        Assert.False(IeeeDecimal<T>.CompareSignaling(T.NaN,one,new(Traps:IeeeDecimalFlags.Invalid)).IsSuccess);
        Assert.Equal(new BigInteger(123),IeeeDecimal<T>.GetPayload(nan).Value);
        Assert.Equal(IeeeDecimalFlags.Invalid,IeeeDecimal<T>.CompareQuiet(nan,one).Flags);
        Assert.Equal(IeeeDecimalFlags.None,IeeeDecimal<T>.CompareQuiet(T.NaN,one).Flags);
        Assert.Equal(IeeeDecimalFlags.Invalid,IeeeDecimal<T>.CompareSignaling(T.NaN,one).Flags);
        foreach(var x in new[]{one,nan,T.NegativeZero,T.PositiveInfinity}) {
            var bid=IeeeDecimal<T>.EncodeBinary(x).Value;
            Assert.Equal(bid,IeeeDecimal<T>.EncodeBinary(IeeeDecimal<T>.DecodeBinary(bid).Value).Value);
            var dpd=IeeeDecimal<T>.EncodeDecimal(x).Value;
            Assert.Equal(dpd,IeeeDecimal<T>.EncodeDecimal(IeeeDecimal<T>.DecodeDecimal(dpd).Value).Value);
        }
        Assert.Equal(new BigInteger(123),IeeeDecimal<T>.GetPayload(IeeeDecimal<T>.Parse("sNaN123").Value).Value);
        Assert.False(IeeeDecimal<T>.Parse("1e+").IsSuccess);
        Assert.Equal(T.Parse("1.25",null),IeeeDecimal<T>.Parse("1.25").Value);
        Assert.Equal(T.One,IeeeDecimal<T>.NextDown(IeeeDecimal<T>.NextUp(T.One).Value).Value);
        Assert.Equal(T.Parse("2",null),IeeeDecimal<T>.RoundToIntegralExact(T.Parse("2.5",null)).Value);
        Assert.Equal(IeeeDecimalFlags.Inexact,IeeeDecimal<T>.RoundToIntegralExact(T.Parse("2.5",null)).Flags);
        Assert.Equal(IeeeDecimalFlags.None,IeeeDecimal<T>.RoundToIntegral(T.Parse("2.5",null)).Flags);
    }
    [Fact] public void MalformedInputsAreTypedFailures() {
        Assert.False(IeeeDecimal<double>.Copy(1).IsSuccess);
        Assert.False(IeeeDecimal<Decimal32>.DecodeBinary(BigInteger.One<<32).IsSuccess);
        // The BigInteger metadata helper validates its arguments; the IEEE
        // source-format overload instead returns the specified positive zero.
        Assert.False(IeeeDecimal<Decimal32>.CreateNaN(new BigInteger(-1)).IsSuccess);
        Assert.False(IeeeDecimal<Decimal32>.Copy(Decimal32.One,new((IeeeDecimalRounding)255)).IsSuccess);
    }
    [Fact] public void RawPatternsSeed981723AndTextRoundTrip() { Randomized<Decimal32>(32);Randomized<Decimal64>(64);Randomized<Decimal128>(128); }
    private static void Randomized<T>(int width) where T:struct,IFloatingPointIeee754<T>
    {
        var random=new Random(981723);var bytes=new byte[width/8];Span<char> text=stackalloc char[128];
        for(int i=0;i<256;i++){
            random.NextBytes(bytes);var bits=new BigInteger(bytes,true,false);
            var value=IeeeDecimal<T>.DecodeBinary(bits).Value;
            Assert.True(IeeeDecimal<T>.TotalOrder(value,value).Value);
            var negative=IeeeDecimal<T>.Negate(value).Value;
            Assert.Equal(IeeeDecimal<T>.EncodeBinary(value).Value,IeeeDecimal<T>.EncodeBinary(IeeeDecimal<T>.Negate(negative).Value).Value);
            int count=IeeeDecimal<T>.Format(value,text).Value;
            var restored=IeeeDecimal<T>.Parse(text[..count]);Assert.True(restored.IsSuccess,$"width={width} i={i} bits={bits:X} text={new string(text[..count])}");
            Assert.True(IeeeDecimal<T>.TotalOrder(value,restored.Value).Value);
            Assert.True(IeeeDecimal<T>.TotalOrder(restored.Value,value).Value);
        }
    }
    [Fact] public void DirectedIntegralRoundingAndTraps()
    {
        var x=Decimal64.Parse("-2.5",null);
        Assert.Equal(Decimal64.Parse("-3",null),IeeeDecimal<Decimal64>.RoundToIntegralExact(x,new(IeeeDecimalRounding.TowardNegative)).Value);
        Assert.Equal(Decimal64.Parse("-2",null),IeeeDecimal<Decimal64>.RoundToIntegralExact(x,new(IeeeDecimalRounding.TowardPositive)).Value);
        var trapped=IeeeDecimal<Decimal64>.RoundToIntegralExact(x,new(Traps:IeeeDecimalFlags.Inexact));
        Assert.False(trapped.IsSuccess);Assert.Equal(IeeeDecimalFlags.Inexact,trapped.Flags);Assert.False(trapped.TryGetValue(out var cleared));Assert.Equal(Decimal64.Zero,cleared);
        Span<char> shortBuffer=stackalloc char[1];Assert.False(IeeeDecimal<Decimal64>.Format(x,shortBuffer).IsSuccess);
    }

    [Fact]
    public void WarmSignOperationsAllocateZeroBytesAllFormats()
    {
        CheckZeroAllocSignOps(Decimal32.Parse("-12.5", null), Decimal32.One);
        CheckZeroAllocSignOps(Decimal64.Parse("-12.5", null), Decimal64.One);
        CheckZeroAllocSignOps(Decimal128.Parse("-12.5", null), Decimal128.One);
    }

    private static void CheckZeroAllocSignOps<T>(T value, T sign) where T : struct, IFloatingPointIeee754<T>
    {
        bool acc = false;
        for (int i = 0; i < 1000; i++)
        {
            acc ^= IeeeDecimal<T>.Copy(value).IsSuccess;
            acc ^= IeeeDecimal<T>.Negate(value).IsSuccess;
            acc ^= IeeeDecimal<T>.Abs(value).IsSuccess;
            acc ^= IeeeDecimal<T>.CopySign(value, sign).IsSuccess;
            acc ^= IeeeDecimal<T>.IsSignMinus(value).Value;
            acc ^= IeeeDecimal<T>.Radix().Value == 10;
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++)
        {
            var c = IeeeDecimal<T>.Copy(value);
            var n = IeeeDecimal<T>.Negate(c.Value);
            var a = IeeeDecimal<T>.Abs(n.Value);
            var cs = IeeeDecimal<T>.CopySign(a.Value, sign);
            acc ^= IeeeDecimal<T>.IsSignMinus(cs.Value).Value;
            acc ^= IeeeDecimal<T>.Radix().Value == 10;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(acc);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void BitsInterchangeAndPayloadApisMatchBigIntegerAndValidateRanges()
    {
        CheckBits<Decimal32>();
        CheckBits<Decimal64>();
        CheckBits<Decimal128>();

        Assert.False(IeeeDecimal<Decimal32>.DecodeBinaryBits((UInt128)1 << 32).IsSuccess);
        Assert.False(IeeeDecimal<Decimal32>.DecodeDecimalBits((UInt128)1 << 32).IsSuccess);
        Assert.False(IeeeDecimal<Decimal64>.DecodeBinaryBits((UInt128)1 << 64).IsSuccess);
        Assert.False(IeeeDecimal<Decimal64>.DecodeDecimalBits((UInt128)1 << 64).IsSuccess);
        Assert.False(IeeeDecimal<Decimal32>.CreateNaNBits(1_000_000).IsSuccess);
        Assert.True(IeeeDecimal<Decimal32>.CreateNaNBits(999_999).IsSuccess);
        Assert.Equal((Int128)(-1), IeeeDecimal<Decimal64>.GetPayloadBits(Decimal64.One).Value);
    }

    private static void CheckBits<T>() where T : struct, IFloatingPointIeee754<T>
    {
        var sample = T.Parse("-123.450", null);
        var snan = IeeeDecimal<T>.CreateNaNBits(42, signaling: true).Value;
        Assert.True(IeeeDecimal<T>.IsSignaling(snan).Value);
        Assert.Equal((Int128)42, IeeeDecimal<T>.GetPayloadBits(snan).Value);
        Assert.Equal(new BigInteger(42), IeeeDecimal<T>.GetPayload(snan).Value);

        foreach (var v in new[] { sample, snan, T.NegativeZero, T.PositiveInfinity })
        {
            var bidBits = IeeeDecimal<T>.EncodeBinaryBits(v).Value;
            var dpdBits = IeeeDecimal<T>.EncodeDecimalBits(v).Value;
            Assert.Equal((BigInteger)bidBits, IeeeDecimal<T>.EncodeBinary(v).Value);
            Assert.Equal((BigInteger)dpdBits, IeeeDecimal<T>.EncodeDecimal(v).Value);
            Assert.Equal(bidBits, IeeeDecimal<T>.EncodeBinaryBits(IeeeDecimal<T>.DecodeBinaryBits(bidBits).Value).Value);
            Assert.Equal(dpdBits, IeeeDecimal<T>.EncodeDecimalBits(IeeeDecimal<T>.DecodeDecimalBits(dpdBits).Value).Value);
        }
    }

    [Fact]
    public void WarmRepresentationPredicatesExtremumAndFastArithmeticAllocateZeroBytes()
    {
        CheckZeroAllocRepresentation(Decimal32.Parse("-12.50", null), Decimal32.Parse("3.25", null));
        CheckZeroAllocRepresentation(Decimal64.Parse("-12.50", null), Decimal64.Parse("3.25", null));
        CheckZeroAllocRepresentation(Decimal128.Parse("-12.50", null), Decimal128.Parse("3.25", null));

        CheckZeroAllocArithmetic(Decimal32.Parse("123.45", null), Decimal32.Parse("-0.75", null), Decimal32.Parse("1.5", null));
        CheckZeroAllocArithmetic(Decimal64.Parse("1234567890.125", null), Decimal64.Parse("-0.375", null), Decimal64.Parse("42.5", null));
    }

    private static void CheckZeroAllocRepresentation<T>(T a, T b) where T : struct, IFloatingPointIeee754<T>
    {
        Span<char> buf = stackalloc char[64];
        long acc = 0;
        for (int i = 0; i < 500; i++) acc ^= RunRepresentationStep(a, b, buf);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++) acc ^= RunRepresentationStep(a, b, buf);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(acc);
        Assert.Equal(0, allocated);
    }

    private static long RunRepresentationStep<T>(T a, T b, Span<char> buf) where T : struct, IFloatingPointIeee754<T>
    {
        long acc = 0;
        acc ^= IeeeDecimal<T>.Format(a, buf).Value;
        acc ^= IeeeDecimal<T>.IsCanonical(a).Value ? 1 : 0;
        acc ^= IeeeDecimal<T>.IsSignaling(a).Value ? 2 : 0;
        acc ^= IeeeDecimal<T>.Class(a).Value;
        acc ^= IeeeDecimal<T>.CompareQuiet(a, b).Value;
        acc ^= IeeeDecimal<T>.CompareSignaling(a, b).Value;
        acc ^= IeeeDecimal<T>.TotalOrder(a, b).Value ? 4 : 0;
        acc ^= IeeeDecimal<T>.TotalOrderMag(a, b).Value ? 8 : 0;
        acc ^= IeeeDecimal<T>.SameQuantum(a, b).Value ? 16 : 0;
        acc ^= IeeeDecimal<T>.Quantum(a).Value;
        acc ^= IeeeDecimal<T>.NextUp(a).IsSuccess ? 32 : 0;
        acc ^= IeeeDecimal<T>.NextDown(a).IsSuccess ? 64 : 0;
        acc ^= IeeeDecimal<T>.RoundToIntegral(a).IsSuccess ? 128 : 0;
        acc ^= IeeeDecimal<T>.RoundToIntegralExact(a).IsSuccess ? 256 : 0;
        var bits = IeeeDecimal<T>.EncodeBinaryBits(a).Value;
        acc ^= (long)(ulong)bits;
        acc ^= IeeeDecimal<T>.DecodeBinaryBits(bits).IsSuccess ? 512 : 0;
        var dpd = IeeeDecimal<T>.EncodeDecimalBits(a).Value;
        acc ^= IeeeDecimal<T>.DecodeDecimalBits(dpd).IsSuccess ? 1024 : 0;
        var nan = IeeeDecimal<T>.CreateNaNBits(7, signaling: false).Value;
        acc ^= (long)IeeeDecimal<T>.GetPayloadBits(nan).Value;
        acc ^= IeeeDecimal<T>.SetPayload(7).IsSuccess ? 2048 : 0;
        acc ^= IeeeDecimal<T>.SetPayload(b).IsSuccess ? 4096 : 0;
        acc ^= IeeeDecimal<T>.IsFinite(a).Value ? 1 : 0;
        acc ^= IeeeDecimal<T>.IsNormal(a).Value ? 2 : 0;
        acc ^= IeeeDecimal<T>.LogB(a).IsSuccess ? 4 : 0;
        acc ^= IeeeDecimal<T>.GetQuantum(a).IsSuccess ? 8 : 0;
        acc ^= IeeeDecimal<T>.Minimum(a, b).IsSuccess ? 16 : 0;
        acc ^= IeeeDecimal<T>.MaximumMagnitudeNumber(a, b).IsSuccess ? 32 : 0;
        acc ^= IeeeDecimal<T>.QuietLessEqual(a, b).Value ? 64 : 0;
        return acc;
    }

    private static void CheckZeroAllocArithmetic<T>(T a, T b, T z) where T : struct, IFloatingPointIeee754<T>
    {
        long acc = 0;
        for (int i = 0; i < 500; i++)
        {
            acc ^= IeeeDecimal<T>.Add(a, b).IsSuccess ? 1 : 0;
            acc ^= IeeeDecimal<T>.Subtract(a, b).IsSuccess ? 2 : 0;
            acc ^= IeeeDecimal<T>.Multiply(a, b).IsSuccess ? 4 : 0;
            acc ^= IeeeDecimal<T>.Divide(a, b).IsSuccess ? 8 : 0;
            acc ^= IeeeDecimal<T>.FusedMultiplyAdd(a, b, z).IsSuccess ? 16 : 0;
            acc ^= IeeeDecimal<T>.ScaleB(a, 3).IsSuccess ? 32 : 0;
            acc ^= IeeeDecimal<T>.Convert(a).IsSuccess ? 64 : 0;
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++)
        {
            acc ^= IeeeDecimal<T>.Add(a, b).IsSuccess ? 1 : 0;
            acc ^= IeeeDecimal<T>.Subtract(a, b).IsSuccess ? 2 : 0;
            acc ^= IeeeDecimal<T>.Multiply(a, b).IsSuccess ? 4 : 0;
            acc ^= IeeeDecimal<T>.Divide(a, b).IsSuccess ? 8 : 0;
            acc ^= IeeeDecimal<T>.FusedMultiplyAdd(a, b, z).IsSuccess ? 16 : 0;
            acc ^= IeeeDecimal<T>.ScaleB(a, 3).IsSuccess ? 32 : 0;
            acc ^= IeeeDecimal<T>.Convert(a).IsSuccess ? 64 : 0;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(acc);
        Assert.Equal(0, allocated);
    }
}






