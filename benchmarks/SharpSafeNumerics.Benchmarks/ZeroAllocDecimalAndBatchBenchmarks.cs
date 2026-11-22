// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using BenchmarkDotNet.Attributes;
using SharpSafeNumerics;

namespace SharpSafeNumerics.Benchmarks;

/// <summary>
/// Benchmarks verifying throughput and 0-byte allocation of UInt128/UInt256 IEEE 754 decimal paths,
/// hardware-saturating SIMD batches, and Fixed64 exact formatting/sqrt.
/// </summary>
[MemoryDiagnoser]
public class ZeroAllocDecimalAndBatchBenchmarks
{
    private readonly Decimal64 _d64A = IeeeDecimal<Decimal64>.Parse("123456.7890123").Value;
    private readonly Decimal64 _d64B = IeeeDecimal<Decimal64>.Parse("987654.3210987").Value;
    private readonly Decimal128 _d128A = IeeeDecimal<Decimal128>.Parse("12345678901234567890.123456789012").Value;
    private readonly Decimal128 _d128B = IeeeDecimal<Decimal128>.Parse("98765432109876543210.987654321098").Value;
    private readonly Fixed64 _fixedTwo = SafeFixed.FromInt64(2).Value;
    private readonly Fixed64 _fixedUlp = Fixed64.FromRaw(1);

    private byte[] _leftB = null!;
    private byte[] _rightB = null!;
    private byte[] _dstB = null!;
    private short[] _leftS = null!;
    private short[] _rightS = null!;
    private short[] _dstS = null!;
    private int[] _leftI = null!;
    private int[] _rightI = null!;
    private int[] _dstI = null!;
    private ArithmeticError[] _errI = null!;

    [Params(1024)]
    public int Length { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _leftB = new byte[Length]; _rightB = new byte[Length]; _dstB = new byte[Length];
        _leftS = new short[Length]; _rightS = new short[Length]; _dstS = new short[Length];
        _leftI = new int[Length]; _rightI = new int[Length]; _dstI = new int[Length]; _errI = new ArithmeticError[Length];
        for (int i = 0; i < Length; i++)
        {
            _leftB[i] = (byte)(i * 13);
            _rightB[i] = (byte)(i * 7 + 100);
            _leftS[i] = (short)((i - 512) * 50);
            _rightS[i] = (short)((i - 256) * 40);
            _leftI[i] = (i - 512) * 1000;
            _rightI[i] = (i - 256) * 1000;
        }
    }

    [Benchmark]
    public Decimal64 Decimal64_Add_ZeroAlloc() => IeeeDecimal<Decimal64>.Add(_d64A, _d64B).Value;

    [Benchmark]
    public Decimal128 Decimal128_Add_ZeroAlloc() => IeeeDecimal<Decimal128>.Add(_d128A, _d128B).Value;

    [Benchmark]
    public Decimal128 Decimal128_Multiply_ZeroAlloc() => IeeeDecimal<Decimal128>.Multiply(_d128A, _d128B).Value;

    [Benchmark]
    public Decimal128 Decimal128_Divide_ZeroAlloc() => IeeeDecimal<Decimal128>.Divide(_d128A, _d128B).Value;

    [Benchmark]
    public BatchArithmeticError Byte_AddSaturateBatch() => SafeInteger.TryAddSaturateBatch(_leftB, _rightB, _dstB);

    [Benchmark]
    public BatchArithmeticError Short_AddSaturateBatch() => SafeInteger.TryAddSaturateBatch(_leftS, _rightS, _dstS);

    [Benchmark]
    public BatchArithmeticError Int32_MultiplyBatch() => SafeInteger.TryMultiplyBatch(_leftI, _rightI, _dstI, _errI);

    [Benchmark]
    public Fixed64 Fixed64_Sqrt_ToEven() => SafeFixed.Sqrt(_fixedTwo, FixedRounding.ToEven).Value;

    [Benchmark]
    public int Fixed64_TryFormat_32Digits()
    {
        Span<char> buf = stackalloc char[45];
        _fixedUlp.TryFormat(buf, out int written);
        return written;
    }
}
