// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using Xunit;

namespace SharpSafeNumerics.UnitTests;

public sealed class BatchMutationKillTests
{
    private static bool Supports512Add => Avx512F.IsSupported && Vector512.IsHardwareAccelerated;
    private static bool Supports512Mul => Avx512DQ.IsSupported && Avx512F.IsSupported && Vector512.IsHardwareAccelerated;

    private static int ExpectedWidth(int count, int elementBytes, int maxWidth, bool multiply = false)
    {
        bool can512 = multiply ? Supports512Mul : Supports512Add;
        int lanes512 = 64 / elementBytes;
        int lanes256 = 32 / elementBytes;
        int lanes128 = 16 / elementBytes;

        if (maxWidth >= 512 && count >= 256 && can512 && count >= lanes512)
            return 512;
        if (maxWidth >= 256 && Vector256.IsHardwareAccelerated && count >= lanes256)
            return 256;
        if (maxWidth >= 128 && Vector128.IsHardwareAccelerated && count >= lanes128)
            return 128;
        return 0;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(13)]
    [InlineData(255)]
    [InlineData(256)]
    [InlineData(269)]
    public void Int32_BatchCore_AllWidths_AssertVectorWidthAndOracle(int count)
    {
        int[] left = new int[count];
        int[] right = new int[count];
        int[] vals = new int[count];
        var errs = new ArithmeticError[count];

        int[] seedsL = [0, 1, -1, int.MaxValue, int.MinValue, int.MaxValue - 5, int.MinValue + 5, 50_000, -50_000, 100];
        int[] seedsR = [0, 1, -1, 1, -1, 10, -10, 50_000, 50_000, -200];
        for (int i = 0; i < count; i++)
        {
            left[i] = seedsL[i % seedsL.Length];
            right[i] = seedsR[(i * 3) % seedsR.Length];
        }

        foreach (int maxWidth in new[] { 512, 256, 128, 0 })
        {
            // Add
            Array.Fill(vals, 12345);
            Array.Fill(errs, ArithmeticError.Overflow);
            var rc = SafeInteger.TryAddBatchCore(left, right, vals, errs, maxWidth, out int wAdd);
            Assert.Equal(BatchArithmeticError.None, rc);
            Assert.Equal(ExpectedWidth(count, 4, maxWidth), wAdd);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TryAdd(left[i], right[i], out int ev);
                Assert.Equal(ee, errs[i]);
                Assert.Equal(ev, vals[i]);
            }

            // Subtract
            rc = SafeInteger.TrySubtractBatchCore(left, right, vals, errs, maxWidth, out int wSub);
            Assert.Equal(BatchArithmeticError.None, rc);
            Assert.Equal(ExpectedWidth(count, 4, maxWidth), wSub);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TrySubtract(left[i], right[i], out int ev);
                Assert.Equal(ee, errs[i]);
                Assert.Equal(ev, vals[i]);
            }

            // Multiply
            rc = SafeInteger.TryMultiplyBatchCore(left, right, vals, errs, maxWidth, out int wMul);
            Assert.Equal(BatchArithmeticError.None, rc);
            Assert.Equal(ExpectedWidth(count, 4, maxWidth, multiply: true), wMul);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TryMultiply(left[i], right[i], out int ev);
                Assert.Equal(ee, errs[i]);
                Assert.Equal(ev, vals[i]);
            }

            // AddSaturate
            rc = SafeInteger.TryAddSaturateBatchCore(left, right, vals, maxWidth, out int wAddSat);
            Assert.Equal(BatchArithmeticError.None, rc);
            Assert.Equal(ExpectedWidth(count, 4, maxWidth), wAddSat);
            for (int i = 0; i < count; i++)
            {
                long exact = (long)left[i] + right[i];
                int expected = exact > int.MaxValue ? int.MaxValue : exact < int.MinValue ? int.MinValue : (int)exact;
                Assert.Equal(expected, vals[i]);
            }

            // SubtractSaturate
            rc = SafeInteger.TrySubtractSaturateBatchCore(left, right, vals, maxWidth, out int wSubSat);
            Assert.Equal(BatchArithmeticError.None, rc);
            Assert.Equal(ExpectedWidth(count, 4, maxWidth), wSubSat);
            for (int i = 0; i < count; i++)
            {
                long exact = (long)left[i] - right[i];
                int expected = exact > int.MaxValue ? int.MaxValue : exact < int.MinValue ? int.MinValue : (int)exact;
                Assert.Equal(expected, vals[i]);
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(255)]
    [InlineData(256)]
    [InlineData(263)]
    public void Int64_And_UInt32_BatchCore_AllWidths_AssertVectorWidthAndOracle(int count)
    {
        long[] l64 = new long[count];
        long[] r64 = new long[count];
        long[] v64 = new long[count];
        var e64 = new ArithmeticError[count];

        long[] sL64 = [0, 1, -1, long.MaxValue, long.MinValue, long.MaxValue - 7, long.MinValue + 7, 1000];
        long[] sR64 = [0, 1, -1, 1, -1, 10, -10, -2000];
        for (int i = 0; i < count; i++)
        {
            l64[i] = sL64[i % sL64.Length];
            r64[i] = sR64[(i * 3) % sR64.Length];
        }

        uint[] l32 = new uint[count];
        uint[] r32 = new uint[count];
        uint[] v32 = new uint[count];
        var e32 = new ArithmeticError[count];

        uint[] sL32 = [0, 1, uint.MaxValue, uint.MaxValue - 5, 100, 10];
        uint[] sR32 = [0, 1, 1, 10, 200, 5];
        for (int i = 0; i < count; i++)
        {
            l32[i] = sL32[i % sL32.Length];
            r32[i] = sR32[(i * 5) % sR32.Length];
        }

        foreach (int maxWidth in new[] { 512, 256, 128, 0 })
        {
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatchInt64Core(l64, r64, v64, e64, maxWidth, out int wAdd64));
            Assert.Equal(ExpectedWidth(count, 8, maxWidth), wAdd64);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TryAdd(l64[i], r64[i], out long ev);
                Assert.Equal(ee, e64[i]);
                Assert.Equal(ev, v64[i]);
            }

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatchInt64Core(l64, r64, v64, e64, maxWidth, out int wSub64));
            Assert.Equal(ExpectedWidth(count, 8, maxWidth), wSub64);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TrySubtract(l64[i], r64[i], out long ev);
                Assert.Equal(ee, e64[i]);
                Assert.Equal(ev, v64[i]);
            }

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatchUInt32Core(l32, r32, v32, e32, maxWidth, out int wAdd32));
            Assert.Equal(ExpectedWidth(count, 4, maxWidth), wAdd32);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TryAdd(l32[i], r32[i], out uint ev);
                Assert.Equal(ee, e32[i]);
                Assert.Equal(ev, v32[i]);
            }

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatchUInt32Core(l32, r32, v32, e32, maxWidth, out int wSub32));
            Assert.Equal(ExpectedWidth(count, 4, maxWidth), wSub32);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TrySubtract(l32[i], r32[i], out uint ev);
                Assert.Equal(ee, e32[i]);
                Assert.Equal(ev, v32[i]);
            }
        }
    }

    [Fact]
    public void SaturatingBuffers_RejectOverlapWithLeftAndRight()
    {
        int[] a = [1, 2, 3, 4];
        int[] b = [5, 6, 7, 8];
        Assert.Equal(BatchArithmeticError.OverlappingBuffers, SafeInteger.TryAddSaturateBatch(a, b, a));
        Assert.Equal(BatchArithmeticError.OverlappingBuffers, SafeInteger.TryAddSaturateBatch(a, b, b));
        Assert.Equal(BatchArithmeticError.OverlappingBuffers, SafeInteger.TrySubtractSaturateBatch(a, b, a));
        Assert.Equal(BatchArithmeticError.OverlappingBuffers, SafeInteger.TrySubtractSaturateBatch(a, b, b));
        Assert.Equal(BatchArithmeticError.LengthMismatch, SafeInteger.TryAddSaturateBatch(a, b.AsSpan(0, 3), new int[4]));
        Assert.Equal(BatchArithmeticError.DestinationTooSmall, SafeInteger.TryAddSaturateBatch(a, b, new int[3]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(16)]
    [InlineData(21)]
    [InlineData(32)]
    [InlineData(53)]
    public void ExpandedBatch_8Bit_AllLengthsHitAvx2Sse2AndScalarTail(int count)
    {
        byte[] lb = new byte[count], rb = new byte[count], vb = new byte[count];
        var eb = new ArithmeticError[count];
        byte[] slb = [0, 1, 100, 200, 255, 250, 10];
        byte[] srb = [0, 1, 200, 100, 1, 5, 250];
        for (int i = 0; i < count; i++) { lb[i] = slb[i % slb.Length]; rb[i] = srb[(i * 2) % srb.Length]; }

        foreach (int maxWidth in new[] { 256, 128, 0 })
        {
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(lb, rb, vb, maxWidth, out int w1));
            Assert.Equal(ExpectedWidth(count, 1, maxWidth), w1);
            for (int i = 0; i < count; i++)
                Assert.Equal((byte)Math.Min(255, lb[i] + rb[i]), vb[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(lb, rb, vb, maxWidth, out int w2));
            Assert.Equal(ExpectedWidth(count, 1, maxWidth), w2);
            for (int i = 0; i < count; i++)
                Assert.Equal((byte)Math.Max(0, lb[i] - rb[i]), vb[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatchCore(lb, rb, vb, eb, maxWidth, out int w3));
            Assert.Equal(ExpectedWidth(count, 1, maxWidth), w3);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TryAdd(lb[i], rb[i], out byte ev);
                Assert.Equal(ee, eb[i]);
                Assert.Equal(ev, vb[i]);
            }

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatchCore(lb, rb, vb, eb, maxWidth, out int w4));
            Assert.Equal(ExpectedWidth(count, 1, maxWidth), w4);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TrySubtract(lb[i], rb[i], out byte ev);
                Assert.Equal(ee, eb[i]);
                Assert.Equal(ev, vb[i]);
            }
        }
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(lb, rb, vb));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(lb, rb, vb));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch(lb, rb, vb, eb));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatch(lb, rb, vb, eb));

        sbyte[] lsb = new sbyte[count], rsb = new sbyte[count], vsb = new sbyte[count];
        var esb = new ArithmeticError[count];
        sbyte[] slsb = [0, 1, -1, 127, -128, 100, -100, 50];
        sbyte[] srsb = [0, 1, -1, 1, -1, 50, -50, -100];
        for (int i = 0; i < count; i++) { lsb[i] = slsb[i % slsb.Length]; rsb[i] = srsb[(i * 3) % srsb.Length]; }

        foreach (int maxWidth in new[] { 256, 128, 0 })
        {
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(lsb, rsb, vsb, maxWidth, out int w1));
            Assert.Equal(ExpectedWidth(count, 1, maxWidth), w1);
            for (int i = 0; i < count; i++)
                Assert.Equal((sbyte)Math.Clamp(lsb[i] + rsb[i], sbyte.MinValue, sbyte.MaxValue), vsb[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(lsb, rsb, vsb, maxWidth, out int w2));
            Assert.Equal(ExpectedWidth(count, 1, maxWidth), w2);
            for (int i = 0; i < count; i++)
                Assert.Equal((sbyte)Math.Clamp(lsb[i] - rsb[i], sbyte.MinValue, sbyte.MaxValue), vsb[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatchCore(lsb, rsb, vsb, esb, maxWidth, out int w3));
            Assert.Equal(ExpectedWidth(count, 1, maxWidth), w3);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TryAdd(lsb[i], rsb[i], out sbyte ev);
                Assert.Equal(ee, esb[i]);
                Assert.Equal(ev, vsb[i]);
            }

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatchCore(lsb, rsb, vsb, esb, maxWidth, out int w4));
            Assert.Equal(ExpectedWidth(count, 1, maxWidth), w4);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TrySubtract(lsb[i], rsb[i], out sbyte ev);
                Assert.Equal(ee, esb[i]);
                Assert.Equal(ev, vsb[i]);
            }
        }
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(lsb, rsb, vsb));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(lsb, rsb, vsb));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch(lsb, rsb, vsb, esb));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatch(lsb, rsb, vsb, esb));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(13)]
    [InlineData(16)]
    [InlineData(27)]
    public void ExpandedBatch_16Bit_AllLengthsHitAvx2Sse2AndScalarTail(int count)
    {
        short[] ls = new short[count], rs = new short[count], vs = new short[count];
        var es = new ArithmeticError[count];
        short[] sls = [0, 1, -1, short.MaxValue, short.MinValue, 20000, -20000];
        short[] srs = [0, 1, -1, 1, -1, 20000, -20000];
        for (int i = 0; i < count; i++) { ls[i] = sls[i % sls.Length]; rs[i] = srs[(i * 2) % srs.Length]; }

        foreach (int maxWidth in new[] { 256, 128, 0 })
        {
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(ls, rs, vs, maxWidth, out int w1));
            Assert.Equal(ExpectedWidth(count, 2, maxWidth), w1);
            for (int i = 0; i < count; i++)
                Assert.Equal((short)Math.Clamp(ls[i] + rs[i], short.MinValue, short.MaxValue), vs[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(ls, rs, vs, maxWidth, out int w2));
            Assert.Equal(ExpectedWidth(count, 2, maxWidth), w2);
            for (int i = 0; i < count; i++)
                Assert.Equal((short)Math.Clamp(ls[i] - rs[i], short.MinValue, short.MaxValue), vs[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatchCore(ls, rs, vs, es, maxWidth, out int w3));
            Assert.Equal(ExpectedWidth(count, 2, maxWidth), w3);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TryAdd(ls[i], rs[i], out short ev);
                Assert.Equal(ee, es[i]);
                Assert.Equal(ev, vs[i]);
            }

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatchCore(ls, rs, vs, es, maxWidth, out int w4));
            Assert.Equal(ExpectedWidth(count, 2, maxWidth), w4);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TrySubtract(ls[i], rs[i], out short ev);
                Assert.Equal(ee, es[i]);
                Assert.Equal(ev, vs[i]);
            }
        }
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(ls, rs, vs));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(ls, rs, vs));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch(ls, rs, vs, es));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatch(ls, rs, vs, es));

        ushort[] lu = new ushort[count], ru = new ushort[count], vu = new ushort[count];
        var eu = new ArithmeticError[count];
        ushort[] slu = [0, 1, 40000, 60000, ushort.MaxValue, 100];
        ushort[] sru = [0, 1, 30000, 10000, 1, 200];
        for (int i = 0; i < count; i++) { lu[i] = slu[i % slu.Length]; ru[i] = sru[(i * 3) % sru.Length]; }

        foreach (int maxWidth in new[] { 256, 128, 0 })
        {
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(lu, ru, vu, maxWidth, out int w1));
            Assert.Equal(ExpectedWidth(count, 2, maxWidth), w1);
            for (int i = 0; i < count; i++)
                Assert.Equal((ushort)Math.Min(ushort.MaxValue, lu[i] + ru[i]), vu[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(lu, ru, vu, maxWidth, out int w2));
            Assert.Equal(ExpectedWidth(count, 2, maxWidth), w2);
            for (int i = 0; i < count; i++)
                Assert.Equal((ushort)Math.Max(0, lu[i] - ru[i]), vu[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatchCore(lu, ru, vu, eu, maxWidth, out int w3));
            Assert.Equal(ExpectedWidth(count, 2, maxWidth), w3);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TryAdd(lu[i], ru[i], out ushort ev);
                Assert.Equal(ee, eu[i]);
                Assert.Equal(ev, vu[i]);
            }

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatchCore(lu, ru, vu, eu, maxWidth, out int w4));
            Assert.Equal(ExpectedWidth(count, 2, maxWidth), w4);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TrySubtract(lu[i], ru[i], out ushort ev);
                Assert.Equal(ee, eu[i]);
                Assert.Equal(ev, vu[i]);
            }
        }
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(lu, ru, vu));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(lu, ru, vu));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch(lu, ru, vu, eu));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatch(lu, ru, vu, eu));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(13)]
    [InlineData(263)]
    public void ExpandedBatch_32BitAnd64Bit_AllLengthsAndBoundaries(int count)
    {
        uint[] lu32 = new uint[count], ru32 = new uint[count], vu32 = new uint[count];
        uint[] slu32 = [0, 1, uint.MaxValue, uint.MaxValue - 10, 100];
        uint[] sru32 = [0, 1, 1, 20, 200];
        for (int i = 0; i < count; i++) { lu32[i] = slu32[i % slu32.Length]; ru32[i] = sru32[(i * 2) % sru32.Length]; }

        foreach (int maxWidth in new[] { 256, 128, 0 })
        {
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(lu32, ru32, vu32, maxWidth, out int w1));
            Assert.Equal(ExpectedWidth(count, 4, maxWidth), w1);
            for (int i = 0; i < count; i++)
                Assert.Equal((ulong)lu32[i] + ru32[i] > uint.MaxValue ? uint.MaxValue : lu32[i] + ru32[i], vu32[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(lu32, ru32, vu32, maxWidth, out int w2));
            Assert.Equal(ExpectedWidth(count, 4, maxWidth), w2);
            for (int i = 0; i < count; i++)
                Assert.Equal(lu32[i] < ru32[i] ? 0u : lu32[i] - ru32[i], vu32[i]);
        }
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(lu32, ru32, vu32));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(lu32, ru32, vu32));

        long[] l64 = new long[count], r64 = new long[count], v64 = new long[count];
        long[] sl64 = [0, 1, -1, long.MaxValue, long.MinValue, long.MaxValue - 5, long.MinValue + 5];
        long[] sr64 = [0, 1, -1, 1, -1, 10, -10];
        for (int i = 0; i < count; i++) { l64[i] = sl64[i % sl64.Length]; r64[i] = sr64[(i * 3) % sr64.Length]; }

        foreach (int maxWidth in new[] { 256, 128, 0 })
        {
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(l64, r64, v64, maxWidth, out int w1));
            Assert.Equal(ExpectedWidth(count, 8, maxWidth), w1);
            for (int i = 0; i < count; i++)
            {
                BigInteger ex = (BigInteger)l64[i] + r64[i];
                long exp = ex > long.MaxValue ? long.MaxValue : ex < long.MinValue ? long.MinValue : (long)ex;
                Assert.Equal(exp, v64[i]);
            }

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(l64, r64, v64, maxWidth, out int w2));
            Assert.Equal(ExpectedWidth(count, 8, maxWidth), w2);
            for (int i = 0; i < count; i++)
            {
                BigInteger ex = (BigInteger)l64[i] - r64[i];
                long exp = ex > long.MaxValue ? long.MaxValue : ex < long.MinValue ? long.MinValue : (long)ex;
                Assert.Equal(exp, v64[i]);
            }
        }
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(l64, r64, v64));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(l64, r64, v64));

        ulong[] lu64 = new ulong[count], ru64 = new ulong[count], vu64 = new ulong[count];
        var eu64 = new ArithmeticError[count];
        ulong[] slu64 = [0, 1, ulong.MaxValue, ulong.MaxValue - 5, 100];
        ulong[] sru64 = [0, 1, 1, 10, 200];
        for (int i = 0; i < count; i++) { lu64[i] = slu64[i % slu64.Length]; ru64[i] = sru64[(i * 2) % sru64.Length]; }

        foreach (int maxWidth in new[] { 256, 128, 0 })
        {
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(lu64, ru64, vu64, maxWidth, out int w1));
            Assert.Equal(ExpectedWidth(count, 8, maxWidth), w1);
            for (int i = 0; i < count; i++)
                Assert.Equal((BigInteger)lu64[i] + ru64[i] > ulong.MaxValue ? ulong.MaxValue : lu64[i] + ru64[i], vu64[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(lu64, ru64, vu64, maxWidth, out int w2));
            Assert.Equal(ExpectedWidth(count, 8, maxWidth), w2);
            for (int i = 0; i < count; i++)
                Assert.Equal(lu64[i] < ru64[i] ? 0UL : lu64[i] - ru64[i], vu64[i]);

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatchUInt64Core(lu64, ru64, vu64, eu64, maxWidth, out int w3));
            Assert.Equal(ExpectedWidth(count, 8, maxWidth), w3);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TryAdd(lu64[i], ru64[i], out ulong ev);
                Assert.Equal(ee, eu64[i]);
                Assert.Equal(ev, vu64[i]);
            }

            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatchUInt64Core(lu64, ru64, vu64, eu64, maxWidth, out int w4));
            Assert.Equal(ExpectedWidth(count, 8, maxWidth), w4);
            for (int i = 0; i < count; i++)
            {
                var ee = SafeInteger.TrySubtract(lu64[i], ru64[i], out ulong ev);
                Assert.Equal(ee, eu64[i]);
                Assert.Equal(ev, vu64[i]);
            }
        }

        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatch(lu64, ru64, vu64));
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatch(lu64, ru64, vu64));
        var addU64Res = SafeInteger.AddBatch(lu64, ru64, vu64, eu64);
        Assert.Equal(BatchArithmeticError.None, addU64Res.Error);
        Assert.Equal(ExpectedWidth(count, 8, 256), addU64Res.VectorWidthUsed);
        var subU64Res = SafeInteger.SubtractBatch(lu64, ru64, vu64, eu64);
        Assert.Equal(BatchArithmeticError.None, subU64Res.Error);
        Assert.Equal(ExpectedWidth(count, 8, 256), subU64Res.VectorWidthUsed);
    }

    [Fact]
    public void ExpandedBatch_ExactBoundary_And_MultipleCount_Kills()
    {
        // Scalar exact-boundary tests (maxWidth = 0) so sum/diff == MaxValue/MinValue/0 are NOT marked overflow/underflow
        byte[] bL = [byte.MaxValue, 0], bR = [0, 0], bV = new byte[2];
        var bE = new ArithmeticError[2];
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(bL, bR, bV, 0, out _));
        Assert.Equal(byte.MaxValue, bV[0]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(bL, bL, bV, 0, out _));
        Assert.Equal(0, bV[0]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch(bL, bR, bV, bE));
        Assert.Equal(ArithmeticError.None, bE[0]);
        Assert.Equal(byte.MaxValue, bV[0]);

        sbyte[] sbL = [sbyte.MaxValue, sbyte.MinValue, 0], sbR = [0, 0, sbyte.MinValue], sbV = new sbyte[3];
        var sbE = new ArithmeticError[3];
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(sbL, sbR, sbV, 0, out _));
        Assert.Equal(sbyte.MaxValue, sbV[0]);
        Assert.Equal(sbyte.MinValue, sbV[1]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore([sbyte.MaxValue, sbyte.MinValue, -100], [0, 0, 100], sbV, 0, out _));
        Assert.Equal(sbyte.MaxValue, sbV[0]);
        Assert.Equal(sbyte.MinValue, sbV[1]);
        Assert.Equal(sbyte.MinValue, sbV[2]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch(sbL, sbR, sbV, sbE));
        Assert.Equal(ArithmeticError.None, sbE[0]);
        Assert.Equal(ArithmeticError.None, sbE[1]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatch([sbyte.MaxValue, sbyte.MinValue], [0, 0], sbV.AsSpan(0, 2), sbE.AsSpan(0, 2)));
        Assert.Equal(ArithmeticError.None, sbE[0]);
        Assert.Equal(ArithmeticError.None, sbE[1]);

        short[] s16L = [short.MaxValue, short.MinValue, -20000], s16R = [0, 0, -20000], s16V = new short[3];
        var s16E = new ArithmeticError[3];
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(s16L, s16R, s16V, 0, out _));
        Assert.Equal(short.MaxValue, s16V[0]);
        Assert.Equal(short.MinValue, s16V[1]);
        Assert.Equal(short.MinValue, s16V[2]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore([short.MaxValue, short.MinValue], [0, 0], s16V.AsSpan(0, 2), 0, out _));
        Assert.Equal(short.MaxValue, s16V[0]);
        Assert.Equal(short.MinValue, s16V[1]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatch([short.MinValue], [0], s16V.AsSpan(0, 1), s16E.AsSpan(0, 1)));
        Assert.Equal(ArithmeticError.None, s16E[0]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatch([short.MinValue], [0], s16V.AsSpan(0, 1), s16E.AsSpan(0, 1)));
        Assert.Equal(ArithmeticError.None, s16E[0]);

        ushort[] u16L = [ushort.MaxValue, 0], u16R = [0, 0], u16V = new ushort[2];
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(u16L, u16R, u16V, 0, out _));
        Assert.Equal(ushort.MaxValue, u16V[0]);
        Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(u16L, u16L, u16V, 0, out _));
        Assert.Equal(0, u16V[0]);

        // Exact vector-multiple counts (2, 4, 6, 8) for UInt32/Int64/UInt64 saturate & UInt64 checked batches (kills i < count - K)
        foreach (int cnt in new[] { 2, 4, 6, 8 })
        {
            uint[] u32L = new uint[cnt], u32R = new uint[cnt], u32V = new uint[cnt];
            Array.Fill(u32L, 100u); Array.Fill(u32R, 100u);
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(u32L, u32R, u32V, 256, out _));
            Assert.All(u32V, x => Assert.Equal(200u, x));
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(u32L, u32R, u32V, 256, out _));
            Assert.All(u32V, x => Assert.Equal(0u, x));

            long[] i64L = new long[cnt], i64R = new long[cnt], i64V = new long[cnt];
            Array.Fill(i64L, long.MaxValue); Array.Fill(i64R, 1L);
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(i64L, i64R, i64V, 256, out _));
            Assert.All(i64V, x => Assert.Equal(long.MaxValue, x));
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(i64L, i64R, i64V, 0, out _));
            Assert.All(i64V, x => Assert.Equal(long.MaxValue, x));

            ulong[] u64L = new ulong[cnt], u64R = new ulong[cnt], u64V = new ulong[cnt];
            var u64E = new ArithmeticError[cnt];
            Array.Fill(u64L, 10UL); Array.Fill(u64R, 10UL);
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddSaturateBatchCore(u64L, u64R, u64V, 256, out _));
            Assert.All(u64V, x => Assert.Equal(20UL, x));
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractSaturateBatchCore(u64L, u64R, u64V, 256, out _));
            Assert.All(u64V, x => Assert.Equal(0UL, x));
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TryAddBatchUInt64Core(u64L, u64R, u64V, u64E, 256, out int wAdd));
            Assert.Equal(ExpectedWidth(cnt, 8, 256), wAdd);
            Assert.All(u64V, x => Assert.Equal(20UL, x));
            Assert.Equal(BatchArithmeticError.None, SafeInteger.TrySubtractBatchUInt64Core(u64L, u64R, u64V, u64E, 256, out int wSub));
            Assert.Equal(ExpectedWidth(cnt, 8, 256), wSub);
            Assert.All(u64V, x => Assert.Equal(0UL, x));
        }
    }
}

