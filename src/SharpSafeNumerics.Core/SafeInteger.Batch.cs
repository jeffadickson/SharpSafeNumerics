// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace SharpSafeNumerics;

public static partial class SafeInteger
{
    // The hosted comparison favored AVX-512 for mid-size batches and SIMD256 at 17 lanes.
    private const int BatchAdd512MinimumLength = 256;
    private static bool BatchAdd512Supported => Avx512F.IsSupported && Vector512.IsHardwareAccelerated;
    private static bool BatchMultiply512Supported => Avx512DQ.IsSupported && Avx512F.IsSupported && Vector512.IsHardwareAccelerated;

    /// <summary>
    /// Maximum hardware-accelerated width used for 32-bit batch addition: 512, 256, 128,
    /// or zero for scalar execution. Short batches and tails may use narrower paths.
    /// </summary>
    public static int BatchAddVectorWidth => BatchAdd512Supported ? 512 : Vector256.IsHardwareAccelerated ? 256 : Vector128.IsHardwareAccelerated ? 128 : 0;

    /// <summary>
    /// Add signed 32-bit input lanes with detected SIMD and scalar fallback. AVX-512 is used from 256 lanes.
    /// Each lane receives None and its exact sum, or Overflow/Underflow and zero.
    /// Inputs must have equal length and destinations sufficient capacity. Written
    /// destination prefixes must be disjoint from all inputs and each other;
    /// read-only inputs may alias. Contract failure leaves both destinations untouched.
    /// Unused destination suffixes remain untouched, including for an empty batch.
    /// </summary>
    public static BatchArithmeticError TryAddBatch(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, Span<ArithmeticError> errors) => TryAddBatchCore(left, right, values, errors, 512, out _);

    /// <summary>
    /// Add a batch with the same contract as TryAddBatch and report the widest vector
    /// loop actually executed (512, 256, 128 or zero). Contract failures report zero.
    /// This diagnostic describes execution width, not a timing or throughput guarantee.
    /// </summary>
    public static BatchArithmeticResult AddBatch(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, Span<ArithmeticError> errors)
    {
        // Return diagnostics by value. An out parameter could alias a lane/input
        // and overwrite either arithmetic data or a destination on contract failure.
        var error = TryAddBatchCore(left, right, values, errors, 512, out int vectorWidthUsed);
        return new BatchArithmeticResult(error, vectorWidthUsed);
    }

    /// <summary>
    /// Subtract signed 32-bit input lanes with detected SIMD and scalar fallback.
    /// Each lane receives None and its exact difference, or Overflow/Underflow and zero.
    /// Contract failure leaves both destinations untouched.
    /// </summary>
    public static BatchArithmeticError TrySubtractBatch(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, Span<ArithmeticError> errors) => TrySubtractBatchCore(left, right, values, errors, 512, out _);

    /// <summary>
    /// Subtract signed 32-bit input lanes with the same contract as TrySubtractBatch and report the widest vector loop executed.
    /// </summary>
    public static BatchArithmeticResult SubtractBatch(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, Span<ArithmeticError> errors)
    {
        var error = TrySubtractBatchCore(left, right, values, errors, 512, out int vectorWidthUsed);
        return new BatchArithmeticResult(error, vectorWidthUsed);
    }

    /// <summary>
    /// Multiply signed 32-bit input lanes using exact 64-bit widening SIMD and scalar fallback.
    /// Each lane receives None and its exact product, or Overflow/Underflow and zero.
    /// Contract failure leaves both destinations untouched.
    /// </summary>
    public static BatchArithmeticError TryMultiplyBatch(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, Span<ArithmeticError> errors) => TryMultiplyBatchCore(left, right, values, errors, 512, out _);

    /// <summary>
    /// Multiply signed 32-bit input lanes with the same contract as TryMultiplyBatch and report the widest vector loop executed.
    /// </summary>
    public static BatchArithmeticResult MultiplyBatch(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, Span<ArithmeticError> errors)
    {
        var error = TryMultiplyBatchCore(left, right, values, errors, 512, out int vectorWidthUsed);
        return new BatchArithmeticResult(error, vectorWidthUsed);
    }

    /// <summary>
    /// Add signed 64-bit input lanes with detected SIMD and scalar fallback.
    /// Each lane receives None and its exact sum, or Overflow/Underflow and zero.
    /// Contract failure leaves both destinations untouched.
    /// </summary>
    public static BatchArithmeticError TryAddBatch(ReadOnlySpan<long> left, ReadOnlySpan<long> right,
        Span<long> values, Span<ArithmeticError> errors) => TryAddBatchInt64Core(left, right, values, errors, 512, out _);

    /// <summary>
    /// Add signed 64-bit input lanes and report the widest vector loop executed.
    /// </summary>
    public static BatchArithmeticResult AddBatch(ReadOnlySpan<long> left, ReadOnlySpan<long> right,
        Span<long> values, Span<ArithmeticError> errors)
    {
        var error = TryAddBatchInt64Core(left, right, values, errors, 512, out int vectorWidthUsed);
        return new BatchArithmeticResult(error, vectorWidthUsed);
    }

    /// <summary>
    /// Subtract signed 64-bit input lanes with detected SIMD and scalar fallback.
    /// Each lane receives None and its exact difference, or Overflow/Underflow and zero.
    /// Contract failure leaves both destinations untouched.
    /// </summary>
    public static BatchArithmeticError TrySubtractBatch(ReadOnlySpan<long> left, ReadOnlySpan<long> right,
        Span<long> values, Span<ArithmeticError> errors) => TrySubtractBatchInt64Core(left, right, values, errors, 512, out _);

    /// <summary>
    /// Subtract signed 64-bit input lanes and report the widest vector loop executed.
    /// </summary>
    public static BatchArithmeticResult SubtractBatch(ReadOnlySpan<long> left, ReadOnlySpan<long> right,
        Span<long> values, Span<ArithmeticError> errors)
    {
        var error = TrySubtractBatchInt64Core(left, right, values, errors, 512, out int vectorWidthUsed);
        return new BatchArithmeticResult(error, vectorWidthUsed);
    }

    /// <summary>
    /// Add unsigned 32-bit input lanes with detected SIMD and scalar fallback.
    /// Each lane receives None and its exact sum, or Overflow and zero.
    /// Contract failure leaves both destinations untouched.
    /// </summary>
    public static BatchArithmeticError TryAddBatch(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right,
        Span<uint> values, Span<ArithmeticError> errors) => TryAddBatchUInt32Core(left, right, values, errors, 512, out _);

    /// <summary>
    /// Add unsigned 32-bit input lanes and report the widest vector loop executed.
    /// </summary>
    public static BatchArithmeticResult AddBatch(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right,
        Span<uint> values, Span<ArithmeticError> errors)
    {
        var error = TryAddBatchUInt32Core(left, right, values, errors, 512, out int vectorWidthUsed);
        return new BatchArithmeticResult(error, vectorWidthUsed);
    }

    /// <summary>
    /// Subtract unsigned 32-bit input lanes with detected SIMD and scalar fallback.
    /// Each lane receives None and its exact difference, or Underflow and zero.
    /// Contract failure leaves both destinations untouched.
    /// </summary>
    public static BatchArithmeticError TrySubtractBatch(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right,
        Span<uint> values, Span<ArithmeticError> errors) => TrySubtractBatchUInt32Core(left, right, values, errors, 512, out _);

    /// <summary>
    /// Subtract unsigned 32-bit input lanes and report the widest vector loop executed.
    /// </summary>
    public static BatchArithmeticResult SubtractBatch(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right,
        Span<uint> values, Span<ArithmeticError> errors)
    {
        var error = TrySubtractBatchUInt32Core(left, right, values, errors, 512, out int vectorWidthUsed);
        return new BatchArithmeticResult(error, vectorWidthUsed);
    }

    /// <summary>
    /// Add signed 32-bit input lanes with saturation to [int.MinValue, int.MaxValue] using detected SIMD and scalar fallback.
    /// Contract failure leaves the destination untouched.
    /// </summary>
    public static BatchArithmeticError TryAddSaturateBatch(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> values)
        => TryAddSaturateBatchCore(left, right, values, 512, out _);

    /// <summary>
    /// Subtract signed 32-bit input lanes with saturation to [int.MinValue, int.MaxValue] using detected SIMD and scalar fallback.
    /// Contract failure leaves the destination untouched.
    /// </summary>
    public static BatchArithmeticError TrySubtractSaturateBatch(ReadOnlySpan<int> left, ReadOnlySpan<int> right, Span<int> values)
        => TrySubtractSaturateBatchCore(left, right, values, 512, out _);

    private static BatchArithmeticError ValidateBuffers<T>(
        ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> values, Span<ArithmeticError> errors,
        out Span<T> writtenValues, out Span<byte> errorBytes)
        where T : struct
    {
        writtenValues = default;
        errorBytes = default;
        if (left.Length != right.Length) return BatchArithmeticError.LengthMismatch;
        int count = left.Length;
        int elementSize = System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
        // MemoryMarshal.AsBytes has an int byte length; reject very large valid
        // spans before its multiplication could throw, without touching memory.
        if (count > int.MaxValue / elementSize) return BatchArithmeticError.InputTooLarge;
        if (values.Length < count || errors.Length < count) return BatchArithmeticError.DestinationTooSmall;
        writtenValues = values[..count];
        errorBytes = MemoryMarshal.AsBytes(errors[..count]);
        ReadOnlySpan<byte> leftBytes = MemoryMarshal.AsBytes(left), rightBytes = MemoryMarshal.AsBytes(right);
        Span<byte> valueBytes = MemoryMarshal.AsBytes(writtenValues);
        if (valueBytes.Overlaps(leftBytes) || valueBytes.Overlaps(rightBytes) ||
            errorBytes.Overlaps(leftBytes) || errorBytes.Overlaps(rightBytes) || valueBytes.Overlaps(errorBytes))
            return BatchArithmeticError.OverlappingBuffers;
        return BatchArithmeticError.None;
    }

    private static BatchArithmeticError ValidateSaturatingBuffers<T>(
        ReadOnlySpan<T> left, ReadOnlySpan<T> right, Span<T> values, out Span<T> writtenValues)
        where T : struct
    {
        writtenValues = default;
        if (left.Length != right.Length) return BatchArithmeticError.LengthMismatch;
        int count = left.Length;
        int elementSize = System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
        if (count > int.MaxValue / elementSize) return BatchArithmeticError.InputTooLarge;
        if (values.Length < count) return BatchArithmeticError.DestinationTooSmall;
        writtenValues = values[..count];
        ReadOnlySpan<byte> leftBytes = MemoryMarshal.AsBytes(left), rightBytes = MemoryMarshal.AsBytes(right);
        Span<byte> valueBytes = MemoryMarshal.AsBytes(writtenValues);
        if (valueBytes.Overlaps(leftBytes) || valueBytes.Overlaps(rightBytes))
            return BatchArithmeticError.OverlappingBuffers;
        return BatchArithmeticError.None;
    }

    private static void StoreErrors256(Vector256<int> status, Span<byte> errorBytes, int index)
    {
        var words = Vector128.Narrow(status.GetLower().AsUInt32(), status.GetUpper().AsUInt32());
        Vector128.Narrow(words, Vector128<ushort>.Zero).GetLower()
            .StoreUnsafe(ref MemoryMarshal.GetReference(errorBytes), (nuint)index);
    }

    private static void StoreErrors128(Vector128<int> status, Span<byte> errorBytes, int index)
    {
        var words = Vector128.Narrow(status.AsUInt32(), Vector128<uint>.Zero);
        uint packed = Vector128.Narrow(words, Vector128<ushort>.Zero).AsUInt32().GetElement(0);
        MemoryMarshal.Write(errorBytes[index..], in packed);
    }

    private static void StoreErrors512Int64(Vector512<long> status, Span<byte> errorBytes, int index)
    {
        var ints = Vector256.Narrow(status.GetLower(), status.GetUpper());
        StoreErrors256(ints, errorBytes, index);
    }

    private static void StoreErrors256Int64(Vector256<long> status, Span<byte> errorBytes, int index)
    {
        var ints = Vector128.Narrow(status.GetLower(), status.GetUpper());
        StoreErrors128(ints, errorBytes, index);
    }

    private static void StoreErrors128Int64(Vector128<long> status, Span<byte> errorBytes, int index)
    {
        errorBytes[index] = (byte)status.GetElement(0);
        errorBytes[index + 1] = (byte)status.GetElement(1);
    }

    internal static BatchArithmeticError TryAddBatchCore(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBuffers(left, right, values, errors, out Span<int> writtenValues, out Span<byte> errorBytes);
        if (contract != BatchArithmeticError.None) return contract;
        int count = left.Length;
        int i = 0;
        if (maximumVectorWidth >= 512 && count >= BatchAdd512MinimumLength && BatchAdd512Supported)
        {
            for (; i <= count - Vector512<int>.Count; i += Vector512<int>.Count)
            {
                vectorWidthUsed = 512;
                var a = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                // Candidate low bits never escape until per-lane sign overflow is resolved.
                var overflow = Vector512.LessThan((a ^ sum) & (b ^ sum), Vector512<int>.Zero);
                var failure = Vector512.ConditionalSelect(Vector512.LessThan(a, Vector512<int>.Zero),
                    Vector512.Create((int)ArithmeticError.Underflow), Vector512.Create((int)ArithmeticError.Overflow));
                var status = Vector512.ConditionalSelect(overflow, failure, Vector512.Create((int)ArithmeticError.None));
                Vector512.ConditionalSelect(overflow, Vector512<int>.Zero, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                // All status values fit in a byte. Narrowing only packs already-validated
                // internal enum codes; it never truncates a caller's numeric value.
                Avx512F.ConvertToVector128Byte(status.AsUInt32())
                    .StoreUnsafe(ref MemoryMarshal.GetReference(errorBytes), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            for (; i <= count - Vector256<int>.Count; i += Vector256<int>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                // Candidate low bits never escape until per-lane sign overflow is resolved.
                var overflow = Vector256.LessThan((a ^ sum) & (b ^ sum), Vector256<int>.Zero);
                var failure = Vector256.ConditionalSelect(Vector256.LessThan(a, Vector256<int>.Zero),
                    Vector256.Create((int)ArithmeticError.Underflow), Vector256.Create((int)ArithmeticError.Overflow));
                var status = Vector256.ConditionalSelect(overflow, failure, Vector256.Create((int)ArithmeticError.None));
                Vector256.ConditionalSelect(overflow, Vector256<int>.Zero, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors256(status, errorBytes, i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            for (; i <= count - Vector128<int>.Count; i += Vector128<int>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                var overflow = Vector128.LessThan((a ^ sum) & (b ^ sum), Vector128<int>.Zero);
                var failure = Vector128.ConditionalSelect(Vector128.LessThan(a, Vector128<int>.Zero),
                    Vector128.Create((int)ArithmeticError.Underflow), Vector128.Create((int)ArithmeticError.Overflow));
                var status = Vector128.ConditionalSelect(overflow, failure, Vector128.Create((int)ArithmeticError.None));
                Vector128.ConditionalSelect(overflow, Vector128<int>.Zero, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors128(status, errorBytes, i);
            }
        }
        for (; i < count; i++) errors[i] = TryAdd(left[i], right[i], out writtenValues[i]);
        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TrySubtractBatchCore(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBuffers(left, right, values, errors, out Span<int> writtenValues, out Span<byte> errorBytes);
        if (contract != BatchArithmeticError.None) return contract;
        int count = left.Length;
        int i = 0;
        if (maximumVectorWidth >= 512 && count >= BatchAdd512MinimumLength && BatchAdd512Supported)
        {
            for (; i <= count - Vector512<int>.Count; i += Vector512<int>.Count)
            {
                vectorWidthUsed = 512;
                var a = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var overflow = Vector512.LessThan((a ^ b) & (a ^ diff), Vector512<int>.Zero);
                var failure = Vector512.ConditionalSelect(Vector512.LessThan(a, Vector512<int>.Zero),
                    Vector512.Create((int)ArithmeticError.Underflow), Vector512.Create((int)ArithmeticError.Overflow));
                var status = Vector512.ConditionalSelect(overflow, failure, Vector512.Create((int)ArithmeticError.None));
                Vector512.ConditionalSelect(overflow, Vector512<int>.Zero, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                Avx512F.ConvertToVector128Byte(status.AsUInt32())
                    .StoreUnsafe(ref MemoryMarshal.GetReference(errorBytes), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            for (; i <= count - Vector256<int>.Count; i += Vector256<int>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var overflow = Vector256.LessThan((a ^ b) & (a ^ diff), Vector256<int>.Zero);
                var failure = Vector256.ConditionalSelect(Vector256.LessThan(a, Vector256<int>.Zero),
                    Vector256.Create((int)ArithmeticError.Underflow), Vector256.Create((int)ArithmeticError.Overflow));
                var status = Vector256.ConditionalSelect(overflow, failure, Vector256.Create((int)ArithmeticError.None));
                Vector256.ConditionalSelect(overflow, Vector256<int>.Zero, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors256(status, errorBytes, i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            for (; i <= count - Vector128<int>.Count; i += Vector128<int>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var overflow = Vector128.LessThan((a ^ b) & (a ^ diff), Vector128<int>.Zero);
                var failure = Vector128.ConditionalSelect(Vector128.LessThan(a, Vector128<int>.Zero),
                    Vector128.Create((int)ArithmeticError.Underflow), Vector128.Create((int)ArithmeticError.Overflow));
                var status = Vector128.ConditionalSelect(overflow, failure, Vector128.Create((int)ArithmeticError.None));
                Vector128.ConditionalSelect(overflow, Vector128<int>.Zero, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors128(status, errorBytes, i);
            }
        }
        for (; i < count; i++) errors[i] = TrySubtract(left[i], right[i], out writtenValues[i]);
        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TryMultiplyBatchCore(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBuffers(left, right, values, errors, out Span<int> writtenValues, out Span<byte> errorBytes);
        if (contract != BatchArithmeticError.None) return contract;
        int count = left.Length;
        int i = 0;
        if (maximumVectorWidth >= 512 && count >= BatchAdd512MinimumLength && BatchMultiply512Supported)
        {
            var max512 = Vector512.Create((long)int.MaxValue);
            var min512 = Vector512.Create((long)int.MinValue);
            var ok512 = Vector512.Create((long)ArithmeticError.None);
            var ovf512 = Vector512.Create((long)ArithmeticError.Overflow);
            var udf512 = Vector512.Create((long)ArithmeticError.Underflow);
            for (; i <= count - Vector512<int>.Count; i += Vector512<int>.Count)
            {
                vectorWidthUsed = 512;
                var a = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var (aLo, aHi) = Vector512.Widen(a);
                var (bLo, bHi) = Vector512.Widen(b);
                var pLo = aLo * bLo;
                var pHi = aHi * bHi;
                var overLo = Vector512.GreaterThan(pLo, max512);
                var underLo = Vector512.LessThan(pLo, min512);
                var overHi = Vector512.GreaterThan(pHi, max512);
                var underHi = Vector512.LessThan(pHi, min512);
                var valLo = Vector512.ConditionalSelect(overLo | underLo, Vector512<long>.Zero, pLo);
                var valHi = Vector512.ConditionalSelect(overHi | underHi, Vector512<long>.Zero, pHi);
                var errLo = Vector512.ConditionalSelect(overLo, ovf512, Vector512.ConditionalSelect(underLo, udf512, ok512));
                var errHi = Vector512.ConditionalSelect(overHi, ovf512, Vector512.ConditionalSelect(underHi, udf512, ok512));
                Vector512.Narrow(valLo, valHi).StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                Avx512F.ConvertToVector128Byte(Vector512.Narrow(errLo, errHi).AsUInt32())
                    .StoreUnsafe(ref MemoryMarshal.GetReference(errorBytes), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var max256 = Vector256.Create((long)int.MaxValue);
            var min256 = Vector256.Create((long)int.MinValue);
            var ok256 = Vector256.Create((long)ArithmeticError.None);
            var ovf256 = Vector256.Create((long)ArithmeticError.Overflow);
            var udf256 = Vector256.Create((long)ArithmeticError.Underflow);
            for (; i <= count - Vector256<int>.Count; i += Vector256<int>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var (aLo, aHi) = Vector256.Widen(a);
                var (bLo, bHi) = Vector256.Widen(b);
                var pLo = aLo * bLo;
                var pHi = aHi * bHi;
                var overLo = Vector256.GreaterThan(pLo, max256);
                var underLo = Vector256.LessThan(pLo, min256);
                var overHi = Vector256.GreaterThan(pHi, max256);
                var underHi = Vector256.LessThan(pHi, min256);
                var valLo = Vector256.ConditionalSelect(overLo | underLo, Vector256<long>.Zero, pLo);
                var valHi = Vector256.ConditionalSelect(overHi | underHi, Vector256<long>.Zero, pHi);
                var errLo = Vector256.ConditionalSelect(overLo, ovf256, Vector256.ConditionalSelect(underLo, udf256, ok256));
                var errHi = Vector256.ConditionalSelect(overHi, ovf256, Vector256.ConditionalSelect(underHi, udf256, ok256));
                Vector256.Narrow(valLo, valHi).StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors256(Vector256.Narrow(errLo, errHi), errorBytes, i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var max128 = Vector128.Create((long)int.MaxValue);
            var min128 = Vector128.Create((long)int.MinValue);
            var ok128 = Vector128.Create((long)ArithmeticError.None);
            var ovf128 = Vector128.Create((long)ArithmeticError.Overflow);
            var udf128 = Vector128.Create((long)ArithmeticError.Underflow);
            for (; i <= count - Vector128<int>.Count; i += Vector128<int>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var (aLo, aHi) = Vector128.Widen(a);
                var (bLo, bHi) = Vector128.Widen(b);
                var pLo = aLo * bLo;
                var pHi = aHi * bHi;
                var overLo = Vector128.GreaterThan(pLo, max128);
                var underLo = Vector128.LessThan(pLo, min128);
                var overHi = Vector128.GreaterThan(pHi, max128);
                var underHi = Vector128.LessThan(pHi, min128);
                var valLo = Vector128.ConditionalSelect(overLo | underLo, Vector128<long>.Zero, pLo);
                var valHi = Vector128.ConditionalSelect(overHi | underHi, Vector128<long>.Zero, pHi);
                var errLo = Vector128.ConditionalSelect(overLo, ovf128, Vector128.ConditionalSelect(underLo, udf128, ok128));
                var errHi = Vector128.ConditionalSelect(overHi, ovf128, Vector128.ConditionalSelect(underHi, udf128, ok128));
                Vector128.Narrow(valLo, valHi).StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors128(Vector128.Narrow(errLo, errHi), errorBytes, i);
            }
        }
        for (; i < count; i++) errors[i] = TryMultiply(left[i], right[i], out writtenValues[i]);
        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TryAddBatchInt64Core(ReadOnlySpan<long> left, ReadOnlySpan<long> right,
        Span<long> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBuffers(left, right, values, errors, out Span<long> writtenValues, out Span<byte> errorBytes);
        if (contract != BatchArithmeticError.None) return contract;
        int count = left.Length;
        int i = 0;
        if (maximumVectorWidth >= 512 && count >= BatchAdd512MinimumLength && BatchAdd512Supported)
        {
            for (; i <= count - Vector512<long>.Count; i += Vector512<long>.Count)
            {
                vectorWidthUsed = 512;
                var a = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                var overflow = Vector512.LessThan((a ^ sum) & (b ^ sum), Vector512<long>.Zero);
                var failure = Vector512.ConditionalSelect(Vector512.LessThan(a, Vector512<long>.Zero),
                    Vector512.Create((long)ArithmeticError.Underflow), Vector512.Create((long)ArithmeticError.Overflow));
                var status = Vector512.ConditionalSelect(overflow, failure, Vector512.Create((long)ArithmeticError.None));
                Vector512.ConditionalSelect(overflow, Vector512<long>.Zero, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors512Int64(status, errorBytes, i);
            }
        }
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            for (; i <= count - Vector256<long>.Count; i += Vector256<long>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                var overflow = Vector256.LessThan((a ^ sum) & (b ^ sum), Vector256<long>.Zero);
                var failure = Vector256.ConditionalSelect(Vector256.LessThan(a, Vector256<long>.Zero),
                    Vector256.Create((long)ArithmeticError.Underflow), Vector256.Create((long)ArithmeticError.Overflow));
                var status = Vector256.ConditionalSelect(overflow, failure, Vector256.Create((long)ArithmeticError.None));
                Vector256.ConditionalSelect(overflow, Vector256<long>.Zero, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors256Int64(status, errorBytes, i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            for (; i <= count - Vector128<long>.Count; i += Vector128<long>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                var overflow = Vector128.LessThan((a ^ sum) & (b ^ sum), Vector128<long>.Zero);
                var failure = Vector128.ConditionalSelect(Vector128.LessThan(a, Vector128<long>.Zero),
                    Vector128.Create((long)ArithmeticError.Underflow), Vector128.Create((long)ArithmeticError.Overflow));
                var status = Vector128.ConditionalSelect(overflow, failure, Vector128.Create((long)ArithmeticError.None));
                Vector128.ConditionalSelect(overflow, Vector128<long>.Zero, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors128Int64(status, errorBytes, i);
            }
        }
        for (; i < count; i++) errors[i] = TryAdd(left[i], right[i], out writtenValues[i]);
        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TrySubtractBatchInt64Core(ReadOnlySpan<long> left, ReadOnlySpan<long> right,
        Span<long> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBuffers(left, right, values, errors, out Span<long> writtenValues, out Span<byte> errorBytes);
        if (contract != BatchArithmeticError.None) return contract;
        int count = left.Length;
        int i = 0;
        if (maximumVectorWidth >= 512 && count >= BatchAdd512MinimumLength && BatchAdd512Supported)
        {
            for (; i <= count - Vector512<long>.Count; i += Vector512<long>.Count)
            {
                vectorWidthUsed = 512;
                var a = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var overflow = Vector512.LessThan((a ^ b) & (a ^ diff), Vector512<long>.Zero);
                var failure = Vector512.ConditionalSelect(Vector512.LessThan(a, Vector512<long>.Zero),
                    Vector512.Create((long)ArithmeticError.Underflow), Vector512.Create((long)ArithmeticError.Overflow));
                var status = Vector512.ConditionalSelect(overflow, failure, Vector512.Create((long)ArithmeticError.None));
                Vector512.ConditionalSelect(overflow, Vector512<long>.Zero, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors512Int64(status, errorBytes, i);
            }
        }
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            for (; i <= count - Vector256<long>.Count; i += Vector256<long>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var overflow = Vector256.LessThan((a ^ b) & (a ^ diff), Vector256<long>.Zero);
                var failure = Vector256.ConditionalSelect(Vector256.LessThan(a, Vector256<long>.Zero),
                    Vector256.Create((long)ArithmeticError.Underflow), Vector256.Create((long)ArithmeticError.Overflow));
                var status = Vector256.ConditionalSelect(overflow, failure, Vector256.Create((long)ArithmeticError.None));
                Vector256.ConditionalSelect(overflow, Vector256<long>.Zero, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors256Int64(status, errorBytes, i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            for (; i <= count - Vector128<long>.Count; i += Vector128<long>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var overflow = Vector128.LessThan((a ^ b) & (a ^ diff), Vector128<long>.Zero);
                var failure = Vector128.ConditionalSelect(Vector128.LessThan(a, Vector128<long>.Zero),
                    Vector128.Create((long)ArithmeticError.Underflow), Vector128.Create((long)ArithmeticError.Overflow));
                var status = Vector128.ConditionalSelect(overflow, failure, Vector128.Create((long)ArithmeticError.None));
                Vector128.ConditionalSelect(overflow, Vector128<long>.Zero, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors128Int64(status, errorBytes, i);
            }
        }
        for (; i < count; i++) errors[i] = TrySubtract(left[i], right[i], out writtenValues[i]);
        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TryAddBatchUInt32Core(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right,
        Span<uint> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBuffers(left, right, values, errors, out Span<uint> writtenValues, out Span<byte> errorBytes);
        if (contract != BatchArithmeticError.None) return contract;
        int count = left.Length;
        int i = 0;
        if (maximumVectorWidth >= 512 && count >= BatchAdd512MinimumLength && BatchAdd512Supported)
        {
            for (; i <= count - Vector512<uint>.Count; i += Vector512<uint>.Count)
            {
                vectorWidthUsed = 512;
                var a = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                var overflow = Vector512.LessThan(sum, a);
                var status = Vector512.ConditionalSelect(overflow,
                    Vector512.Create((uint)ArithmeticError.Overflow), Vector512.Create((uint)ArithmeticError.None));
                Vector512.ConditionalSelect(overflow, Vector512<uint>.Zero, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                Avx512F.ConvertToVector128Byte(status)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(errorBytes), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            for (; i <= count - Vector256<uint>.Count; i += Vector256<uint>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                var overflow = Vector256.LessThan(sum, a);
                var status = Vector256.ConditionalSelect(overflow,
                    Vector256.Create((uint)ArithmeticError.Overflow), Vector256.Create((uint)ArithmeticError.None));
                Vector256.ConditionalSelect(overflow, Vector256<uint>.Zero, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors256(status.AsInt32(), errorBytes, i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            for (; i <= count - Vector128<uint>.Count; i += Vector128<uint>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                var overflow = Vector128.LessThan(sum, a);
                var status = Vector128.ConditionalSelect(overflow,
                    Vector128.Create((uint)ArithmeticError.Overflow), Vector128.Create((uint)ArithmeticError.None));
                Vector128.ConditionalSelect(overflow, Vector128<uint>.Zero, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors128(status.AsInt32(), errorBytes, i);
            }
        }
        for (; i < count; i++) errors[i] = TryAdd(left[i], right[i], out writtenValues[i]);
        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TrySubtractBatchUInt32Core(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right,
        Span<uint> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBuffers(left, right, values, errors, out Span<uint> writtenValues, out Span<byte> errorBytes);
        if (contract != BatchArithmeticError.None) return contract;
        int count = left.Length;
        int i = 0;
        if (maximumVectorWidth >= 512 && count >= BatchAdd512MinimumLength && BatchAdd512Supported)
        {
            for (; i <= count - Vector512<uint>.Count; i += Vector512<uint>.Count)
            {
                vectorWidthUsed = 512;
                var a = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var underflow = Vector512.LessThan(a, b);
                var status = Vector512.ConditionalSelect(underflow,
                    Vector512.Create((uint)ArithmeticError.Underflow), Vector512.Create((uint)ArithmeticError.None));
                Vector512.ConditionalSelect(underflow, Vector512<uint>.Zero, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                Avx512F.ConvertToVector128Byte(status)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(errorBytes), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            for (; i <= count - Vector256<uint>.Count; i += Vector256<uint>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var underflow = Vector256.LessThan(a, b);
                var status = Vector256.ConditionalSelect(underflow,
                    Vector256.Create((uint)ArithmeticError.Underflow), Vector256.Create((uint)ArithmeticError.None));
                Vector256.ConditionalSelect(underflow, Vector256<uint>.Zero, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors256(status.AsInt32(), errorBytes, i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            for (; i <= count - Vector128<uint>.Count; i += Vector128<uint>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var underflow = Vector128.LessThan(a, b);
                var status = Vector128.ConditionalSelect(underflow,
                    Vector128.Create((uint)ArithmeticError.Underflow), Vector128.Create((uint)ArithmeticError.None));
                Vector128.ConditionalSelect(underflow, Vector128<uint>.Zero, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
                StoreErrors128(status.AsInt32(), errorBytes, i);
            }
        }
        for (; i < count; i++) errors[i] = TrySubtract(left[i], right[i], out writtenValues[i]);
        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TryAddSaturateBatchCore(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateSaturatingBuffers(left, right, values, out Span<int> writtenValues);
        if (contract != BatchArithmeticError.None) return contract;
        int count = left.Length;
        int i = 0;
        if (maximumVectorWidth >= 512 && count >= BatchAdd512MinimumLength && BatchAdd512Supported)
        {
            var min512 = Vector512.Create(int.MinValue);
            var max512 = Vector512.Create(int.MaxValue);
            for (; i <= count - Vector512<int>.Count; i += Vector512<int>.Count)
            {
                vectorWidthUsed = 512;
                var a = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                var overflow = Vector512.LessThan((a ^ sum) & (b ^ sum), Vector512<int>.Zero);
                var saturated = Vector512.ConditionalSelect(Vector512.LessThan(a, Vector512<int>.Zero), min512, max512);
                Vector512.ConditionalSelect(overflow, saturated, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var min256 = Vector256.Create(int.MinValue);
            var max256 = Vector256.Create(int.MaxValue);
            for (; i <= count - Vector256<int>.Count; i += Vector256<int>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                var overflow = Vector256.LessThan((a ^ sum) & (b ^ sum), Vector256<int>.Zero);
                var saturated = Vector256.ConditionalSelect(Vector256.LessThan(a, Vector256<int>.Zero), min256, max256);
                Vector256.ConditionalSelect(overflow, saturated, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var min128 = Vector128.Create(int.MinValue);
            var max128 = Vector128.Create(int.MaxValue);
            for (; i <= count - Vector128<int>.Count; i += Vector128<int>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var sum = a + b;
                var overflow = Vector128.LessThan((a ^ sum) & (b ^ sum), Vector128<int>.Zero);
                var saturated = Vector128.ConditionalSelect(Vector128.LessThan(a, Vector128<int>.Zero), min128, max128);
                Vector128.ConditionalSelect(overflow, saturated, sum)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            var error = TryAdd(left[i], right[i], out int sum);
            writtenValues[i] = error switch
            {
                ArithmeticError.None => sum,
                ArithmeticError.Overflow => int.MaxValue,
                _ => int.MinValue
            };
        }
        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TrySubtractSaturateBatchCore(ReadOnlySpan<int> left, ReadOnlySpan<int> right,
        Span<int> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateSaturatingBuffers(left, right, values, out Span<int> writtenValues);
        if (contract != BatchArithmeticError.None) return contract;
        int count = left.Length;
        int i = 0;
        if (maximumVectorWidth >= 512 && count >= BatchAdd512MinimumLength && BatchAdd512Supported)
        {
            var min512 = Vector512.Create(int.MinValue);
            var max512 = Vector512.Create(int.MaxValue);
            for (; i <= count - Vector512<int>.Count; i += Vector512<int>.Count)
            {
                vectorWidthUsed = 512;
                var a = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector512.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var overflow = Vector512.LessThan((a ^ b) & (a ^ diff), Vector512<int>.Zero);
                var saturated = Vector512.ConditionalSelect(Vector512.LessThan(a, Vector512<int>.Zero), min512, max512);
                Vector512.ConditionalSelect(overflow, saturated, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var min256 = Vector256.Create(int.MinValue);
            var max256 = Vector256.Create(int.MaxValue);
            for (; i <= count - Vector256<int>.Count; i += Vector256<int>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var overflow = Vector256.LessThan((a ^ b) & (a ^ diff), Vector256<int>.Zero);
                var saturated = Vector256.ConditionalSelect(Vector256.LessThan(a, Vector256<int>.Zero), min256, max256);
                Vector256.ConditionalSelect(overflow, saturated, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var min128 = Vector128.Create(int.MinValue);
            var max128 = Vector128.Create(int.MaxValue);
            for (; i <= count - Vector128<int>.Count; i += Vector128<int>.Count)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(left), (nuint)i);
                var b = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(right), (nuint)i);
                var diff = a - b;
                var overflow = Vector128.LessThan((a ^ b) & (a ^ diff), Vector128<int>.Zero);
                var saturated = Vector128.ConditionalSelect(Vector128.LessThan(a, Vector128<int>.Zero), min128, max128);
                Vector128.ConditionalSelect(overflow, saturated, diff)
                    .StoreUnsafe(ref MemoryMarshal.GetReference(writtenValues), (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            var error = TrySubtract(left[i], right[i], out int diff);
            writtenValues[i] = error switch
            {
                ArithmeticError.None => diff,
                ArithmeticError.Overflow => int.MaxValue,
                _ => int.MinValue
            };
        }
        return BatchArithmeticError.None;
    }
}
