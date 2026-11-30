// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace SharpSafeNumerics;

public static partial class SafeInteger
{
    private const byte ErrNone = (byte)ArithmeticError.None;
    private const byte ErrOverflow = (byte)ArithmeticError.Overflow;
    private const byte ErrUnderflow = (byte)ArithmeticError.Underflow;

    /// <summary>Add unsigned 8-bit lanes with hardware saturating SIMD (clamped to [0, 255]).</summary>
    public static BatchArithmeticError TryAddSaturateBatch(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, Span<byte> values) =>
        TryAddSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TryAddSaturateBatchCore(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        Span<byte> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref byte lRef = ref MemoryMarshal.GetReference(left);
        ref byte rRef = ref MemoryMarshal.GetReference(right);
        ref byte dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Avx2.IsSupported)
        {
            for (; i <= count - 32; i += 32)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                Avx2.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Sse2.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                Sse2.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        else if (maximumVectorWidth >= 128 && AdvSimd.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                AdvSimd.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int sum = left[i] + right[i];
            dst[i] = sum > byte.MaxValue ? byte.MaxValue : (byte)sum;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract unsigned 8-bit lanes with hardware saturating SIMD (clamped to [0, 255]).</summary>
    public static BatchArithmeticError TrySubtractSaturateBatch(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, Span<byte> values) =>
        TrySubtractSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TrySubtractSaturateBatchCore(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        Span<byte> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref byte lRef = ref MemoryMarshal.GetReference(left);
        ref byte rRef = ref MemoryMarshal.GetReference(right);
        ref byte dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Avx2.IsSupported)
        {
            for (; i <= count - 32; i += 32)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                Avx2.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Sse2.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                Sse2.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        else if (maximumVectorWidth >= 128 && AdvSimd.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                AdvSimd.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int diff = left[i] - right[i];
            dst[i] = diff < 0 ? (byte)0 : (byte)diff;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Add signed 8-bit lanes with hardware saturating SIMD (clamped to [-128, 127]).</summary>
    public static BatchArithmeticError TryAddSaturateBatch(ReadOnlySpan<sbyte> left, ReadOnlySpan<sbyte> right, Span<sbyte> values) =>
        TryAddSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TryAddSaturateBatchCore(ReadOnlySpan<sbyte> left, ReadOnlySpan<sbyte> right,
        Span<sbyte> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref sbyte lRef = ref MemoryMarshal.GetReference(left);
        ref sbyte rRef = ref MemoryMarshal.GetReference(right);
        ref sbyte dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Avx2.IsSupported)
        {
            for (; i <= count - 32; i += 32)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                Avx2.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Sse2.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                Sse2.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        else if (maximumVectorWidth >= 128 && AdvSimd.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                AdvSimd.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int sum = left[i] + right[i];
            dst[i] = sum > sbyte.MaxValue ? sbyte.MaxValue : sum < sbyte.MinValue ? sbyte.MinValue : (sbyte)sum;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract signed 8-bit lanes with hardware saturating SIMD (clamped to [-128, 127]).</summary>
    public static BatchArithmeticError TrySubtractSaturateBatch(ReadOnlySpan<sbyte> left, ReadOnlySpan<sbyte> right, Span<sbyte> values) =>
        TrySubtractSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TrySubtractSaturateBatchCore(ReadOnlySpan<sbyte> left, ReadOnlySpan<sbyte> right,
        Span<sbyte> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref sbyte lRef = ref MemoryMarshal.GetReference(left);
        ref sbyte rRef = ref MemoryMarshal.GetReference(right);
        ref sbyte dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Avx2.IsSupported)
        {
            for (; i <= count - 32; i += 32)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                Avx2.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Sse2.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                Sse2.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        else if (maximumVectorWidth >= 128 && AdvSimd.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                AdvSimd.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int diff = left[i] - right[i];
            dst[i] = diff > sbyte.MaxValue ? sbyte.MaxValue : diff < sbyte.MinValue ? sbyte.MinValue : (sbyte)diff;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Add signed 16-bit lanes with hardware saturating SIMD (clamped to [-32768, 32767]).</summary>
    public static BatchArithmeticError TryAddSaturateBatch(ReadOnlySpan<short> left, ReadOnlySpan<short> right, Span<short> values) =>
        TryAddSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TryAddSaturateBatchCore(ReadOnlySpan<short> left, ReadOnlySpan<short> right,
        Span<short> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref short lRef = ref MemoryMarshal.GetReference(left);
        ref short rRef = ref MemoryMarshal.GetReference(right);
        ref short dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Avx2.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                Avx2.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Sse2.IsSupported)
        {
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                Sse2.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        else if (maximumVectorWidth >= 128 && AdvSimd.IsSupported)
        {
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                AdvSimd.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int sum = left[i] + right[i];
            dst[i] = sum > short.MaxValue ? short.MaxValue : sum < short.MinValue ? short.MinValue : (short)sum;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract signed 16-bit lanes with hardware saturating SIMD (clamped to [-32768, 32767]).</summary>
    public static BatchArithmeticError TrySubtractSaturateBatch(ReadOnlySpan<short> left, ReadOnlySpan<short> right, Span<short> values) =>
        TrySubtractSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TrySubtractSaturateBatchCore(ReadOnlySpan<short> left, ReadOnlySpan<short> right,
        Span<short> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref short lRef = ref MemoryMarshal.GetReference(left);
        ref short rRef = ref MemoryMarshal.GetReference(right);
        ref short dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Avx2.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                Avx2.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Sse2.IsSupported)
        {
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                Sse2.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        else if (maximumVectorWidth >= 128 && AdvSimd.IsSupported)
        {
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                AdvSimd.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int diff = left[i] - right[i];
            dst[i] = diff > short.MaxValue ? short.MaxValue : diff < short.MinValue ? short.MinValue : (short)diff;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Add unsigned 16-bit lanes with hardware saturating SIMD (clamped to [0, 65535]).</summary>
    public static BatchArithmeticError TryAddSaturateBatch(ReadOnlySpan<ushort> left, ReadOnlySpan<ushort> right, Span<ushort> values) =>
        TryAddSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TryAddSaturateBatchCore(ReadOnlySpan<ushort> left, ReadOnlySpan<ushort> right,
        Span<ushort> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref ushort lRef = ref MemoryMarshal.GetReference(left);
        ref ushort rRef = ref MemoryMarshal.GetReference(right);
        ref ushort dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Avx2.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                Avx2.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Sse2.IsSupported)
        {
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                Sse2.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        else if (maximumVectorWidth >= 128 && AdvSimd.IsSupported)
        {
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                AdvSimd.AddSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int sum = left[i] + right[i];
            dst[i] = sum > ushort.MaxValue ? ushort.MaxValue : (ushort)sum;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract unsigned 16-bit lanes with hardware saturating SIMD (clamped to [0, 65535]).</summary>
    public static BatchArithmeticError TrySubtractSaturateBatch(ReadOnlySpan<ushort> left, ReadOnlySpan<ushort> right, Span<ushort> values) =>
        TrySubtractSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TrySubtractSaturateBatchCore(ReadOnlySpan<ushort> left, ReadOnlySpan<ushort> right,
        Span<ushort> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref ushort lRef = ref MemoryMarshal.GetReference(left);
        ref ushort rRef = ref MemoryMarshal.GetReference(right);
        ref ushort dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Avx2.IsSupported)
        {
            for (; i <= count - 16; i += 16)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                Avx2.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Sse2.IsSupported)
        {
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                Sse2.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        else if (maximumVectorWidth >= 128 && AdvSimd.IsSupported)
        {
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                AdvSimd.SubtractSaturate(a, b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int diff = left[i] - right[i];
            dst[i] = diff < 0 ? (ushort)0 : (ushort)diff;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Add unsigned 32-bit lanes with SIMD saturation to [0, uint.MaxValue].</summary>
    public static BatchArithmeticError TryAddSaturateBatch(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right, Span<uint> values) =>
        TryAddSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TryAddSaturateBatchCore(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right,
        Span<uint> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref uint lRef = ref MemoryMarshal.GetReference(left);
        ref uint rRef = ref MemoryMarshal.GetReference(right);
        ref uint dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var max = Vector256.Create(uint.MaxValue);
            for (; i <= count - 8; i += 8)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                Vector256.ConditionalSelect(Vector256.LessThan(sum, a), max, sum).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var max = Vector128.Create(uint.MaxValue);
            for (; i <= count - 4; i += 4)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                Vector128.ConditionalSelect(Vector128.LessThan(sum, a), max, sum).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            uint sum = unchecked(left[i] + right[i]);
            dst[i] = sum < left[i] ? uint.MaxValue : sum;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract unsigned 32-bit lanes with SIMD saturation to [0, uint.MaxValue].</summary>
    public static BatchArithmeticError TrySubtractSaturateBatch(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right, Span<uint> values) =>
        TrySubtractSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TrySubtractSaturateBatchCore(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right,
        Span<uint> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref uint lRef = ref MemoryMarshal.GetReference(left);
        ref uint rRef = ref MemoryMarshal.GetReference(right);
        ref uint dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            for (; i <= count - 8; i += 8)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                Vector256.ConditionalSelect(Vector256.LessThan(a, b), Vector256<uint>.Zero, a - b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            for (; i <= count - 4; i += 4)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                Vector128.ConditionalSelect(Vector128.LessThan(a, b), Vector128<uint>.Zero, a - b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
            dst[i] = left[i] < right[i] ? 0u : left[i] - right[i];
        return BatchArithmeticError.None;
    }

    /// <summary>Add signed 64-bit lanes with SIMD saturation to [long.MinValue, long.MaxValue].</summary>
    public static BatchArithmeticError TryAddSaturateBatch(ReadOnlySpan<long> left, ReadOnlySpan<long> right, Span<long> values) =>
        TryAddSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TryAddSaturateBatchCore(ReadOnlySpan<long> left, ReadOnlySpan<long> right,
        Span<long> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref long lRef = ref MemoryMarshal.GetReference(left);
        ref long rRef = ref MemoryMarshal.GetReference(right);
        ref long dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var min = Vector256.Create(long.MinValue);
            var max = Vector256.Create(long.MaxValue);
            for (; i <= count - 4; i += 4)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector256.LessThan(~(a ^ b) & (sum ^ a), Vector256<long>.Zero);
                var sat = Vector256.ConditionalSelect(Vector256.LessThan(a, Vector256<long>.Zero), min, max);
                Vector256.ConditionalSelect(ovf, sat, sum).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var min = Vector128.Create(long.MinValue);
            var max = Vector128.Create(long.MaxValue);
            for (; i <= count - 2; i += 2)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector128.LessThan(~(a ^ b) & (sum ^ a), Vector128<long>.Zero);
                var sat = Vector128.ConditionalSelect(Vector128.LessThan(a, Vector128<long>.Zero), min, max);
                Vector128.ConditionalSelect(ovf, sat, sum).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            long a = left[i], b = right[i], sum = unchecked(a + b);
            bool ovf = ((~(a ^ b)) & (sum ^ a)) < 0;
            dst[i] = ovf ? (a < 0 ? long.MinValue : long.MaxValue) : sum;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract signed 64-bit lanes with SIMD saturation to [long.MinValue, long.MaxValue].</summary>
    public static BatchArithmeticError TrySubtractSaturateBatch(ReadOnlySpan<long> left, ReadOnlySpan<long> right, Span<long> values) =>
        TrySubtractSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TrySubtractSaturateBatchCore(ReadOnlySpan<long> left, ReadOnlySpan<long> right,
        Span<long> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref long lRef = ref MemoryMarshal.GetReference(left);
        ref long rRef = ref MemoryMarshal.GetReference(right);
        ref long dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var min = Vector256.Create(long.MinValue);
            var max = Vector256.Create(long.MaxValue);
            for (; i <= count - 4; i += 4)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var ovf = Vector256.LessThan((a ^ b) & (diff ^ a), Vector256<long>.Zero);
                var sat = Vector256.ConditionalSelect(Vector256.LessThan(a, Vector256<long>.Zero), min, max);
                Vector256.ConditionalSelect(ovf, sat, diff).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var min = Vector128.Create(long.MinValue);
            var max = Vector128.Create(long.MaxValue);
            for (; i <= count - 2; i += 2)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var ovf = Vector128.LessThan((a ^ b) & (diff ^ a), Vector128<long>.Zero);
                var sat = Vector128.ConditionalSelect(Vector128.LessThan(a, Vector128<long>.Zero), min, max);
                Vector128.ConditionalSelect(ovf, sat, diff).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            long a = left[i], b = right[i], diff = unchecked(a - b);
            bool ovf = ((a ^ b) & (diff ^ a)) < 0;
            dst[i] = ovf ? (a < 0 ? long.MinValue : long.MaxValue) : diff;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Add unsigned 64-bit lanes with SIMD saturation to [0, ulong.MaxValue].</summary>
    public static BatchArithmeticError TryAddSaturateBatch(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right, Span<ulong> values) =>
        TryAddSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TryAddSaturateBatchCore(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right,
        Span<ulong> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref ulong lRef = ref MemoryMarshal.GetReference(left);
        ref ulong rRef = ref MemoryMarshal.GetReference(right);
        ref ulong dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var max = Vector256.Create(ulong.MaxValue);
            for (; i <= count - 4; i += 4)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                Vector256.ConditionalSelect(Vector256.LessThan(sum, a), max, sum).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var max = Vector128.Create(ulong.MaxValue);
            for (; i <= count - 2; i += 2)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                Vector128.ConditionalSelect(Vector128.LessThan(sum, a), max, sum).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            ulong sum = unchecked(left[i] + right[i]);
            dst[i] = sum < left[i] ? ulong.MaxValue : sum;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract unsigned 64-bit lanes with SIMD saturation to [0, ulong.MaxValue].</summary>
    public static BatchArithmeticError TrySubtractSaturateBatch(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right, Span<ulong> values) =>
        TrySubtractSaturateBatchCore(left, right, values, 256, out _);

    internal static BatchArithmeticError TrySubtractSaturateBatchCore(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right,
        Span<ulong> values, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateSaturatingBuffers(left, right, values, out var dst);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref ulong lRef = ref MemoryMarshal.GetReference(left);
        ref ulong rRef = ref MemoryMarshal.GetReference(right);
        ref ulong dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            for (; i <= count - 4; i += 4)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                Vector256.ConditionalSelect(Vector256.LessThan(a, b), Vector256<ulong>.Zero, a - b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            for (; i <= count - 2; i += 2)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                Vector128.ConditionalSelect(Vector128.LessThan(a, b), Vector128<ulong>.Zero, a - b).StoreUnsafe(ref dRef, (nuint)i);
            }
        }
        for (; i < count; i++)
            dst[i] = left[i] < right[i] ? 0UL : left[i] - right[i];
        return BatchArithmeticError.None;
    }

    /// <summary>Add unsigned 64-bit lanes with per-lane overflow diagnostics.</summary>
    public static BatchArithmeticError TryAddBatch(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right,
        Span<ulong> values, Span<ArithmeticError> errors) => TryAddBatchUInt64Core(left, right, values, errors, 256, out _);

    /// <summary>Add unsigned 64-bit lanes and report the widest vector loop executed.</summary>
    public static BatchArithmeticResult AddBatch(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right,
        Span<ulong> values, Span<ArithmeticError> errors)
    {
        var e = TryAddBatchUInt64Core(left, right, values, errors, 256, out int width);
        return new BatchArithmeticResult(e, width);
    }

    /// <summary>Subtract unsigned 64-bit lanes with per-lane underflow diagnostics.</summary>
    public static BatchArithmeticError TrySubtractBatch(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right,
        Span<ulong> values, Span<ArithmeticError> errors) => TrySubtractBatchUInt64Core(left, right, values, errors, 256, out _);

    /// <summary>Subtract unsigned 64-bit lanes and report the widest vector loop executed.</summary>
    public static BatchArithmeticResult SubtractBatch(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right,
        Span<ulong> values, Span<ArithmeticError> errors)
    {
        var e = TrySubtractBatchUInt64Core(left, right, values, errors, 256, out int width);
        return new BatchArithmeticResult(e, width);
    }

    /// <summary>Add unsigned 8-bit lanes with per-lane overflow diagnostics.</summary>
    public static BatchArithmeticError TryAddBatch(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        Span<byte> values, Span<ArithmeticError> errors) => TryAddBatchCore(left, right, values, errors, 256, out _);

    internal static BatchArithmeticError TryAddBatchCore(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        Span<byte> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateBuffers(left, right, values, errors, out var dst, out var errBytes);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref byte lRef = ref MemoryMarshal.GetReference(left);
        ref byte rRef = ref MemoryMarshal.GetReference(right);
        ref byte dRef = ref MemoryMarshal.GetReference(dst);
        ref byte eRef = ref MemoryMarshal.GetReference(errBytes);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var noneCode = Vector256.Create(ErrNone);
            var ovfCode = Vector256.Create(ErrOverflow);
            for (; i <= count - 32; i += 32)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector256.LessThan(sum, a);
                Vector256.AndNot(sum, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector256.ConditionalSelect(ovf, ovfCode, noneCode).StoreUnsafe(ref eRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var noneCode = Vector128.Create(ErrNone);
            var ovfCode = Vector128.Create(ErrOverflow);
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector128.LessThan(sum, a);
                Vector128.AndNot(sum, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.ConditionalSelect(ovf, ovfCode, noneCode).StoreUnsafe(ref eRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int sum = left[i] + right[i];
            if (sum > byte.MaxValue) { dst[i] = 0; errBytes[i] = ErrOverflow; }
            else { dst[i] = (byte)sum; errBytes[i] = ErrNone; }
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract unsigned 8-bit lanes with per-lane underflow diagnostics.</summary>
    public static BatchArithmeticError TrySubtractBatch(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        Span<byte> values, Span<ArithmeticError> errors) => TrySubtractBatchCore(left, right, values, errors, 256, out _);

    internal static BatchArithmeticError TrySubtractBatchCore(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        Span<byte> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateBuffers(left, right, values, errors, out var dst, out var errBytes);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref byte lRef = ref MemoryMarshal.GetReference(left);
        ref byte rRef = ref MemoryMarshal.GetReference(right);
        ref byte dRef = ref MemoryMarshal.GetReference(dst);
        ref byte eRef = ref MemoryMarshal.GetReference(errBytes);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var noneCode = Vector256.Create(ErrNone);
            var undCode = Vector256.Create(ErrUnderflow);
            for (; i <= count - 32; i += 32)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var und = Vector256.LessThan(a, b);
                Vector256.AndNot(diff, und).StoreUnsafe(ref dRef, (nuint)i);
                Vector256.ConditionalSelect(und, undCode, noneCode).StoreUnsafe(ref eRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var noneCode = Vector128.Create(ErrNone);
            var undCode = Vector128.Create(ErrUnderflow);
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var und = Vector128.LessThan(a, b);
                Vector128.AndNot(diff, und).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.ConditionalSelect(und, undCode, noneCode).StoreUnsafe(ref eRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            if (left[i] < right[i]) { dst[i] = 0; errBytes[i] = ErrUnderflow; }
            else { dst[i] = (byte)(left[i] - right[i]); errBytes[i] = ErrNone; }
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Add signed 8-bit lanes with per-lane overflow/underflow diagnostics.</summary>
    public static BatchArithmeticError TryAddBatch(ReadOnlySpan<sbyte> left, ReadOnlySpan<sbyte> right,
        Span<sbyte> values, Span<ArithmeticError> errors) => TryAddBatchCore(left, right, values, errors, 256, out _);

    internal static BatchArithmeticError TryAddBatchCore(ReadOnlySpan<sbyte> left, ReadOnlySpan<sbyte> right,
        Span<sbyte> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateBuffers(left, right, values, errors, out var dst, out var errBytes);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref sbyte lRef = ref MemoryMarshal.GetReference(left);
        ref sbyte rRef = ref MemoryMarshal.GetReference(right);
        ref sbyte dRef = ref MemoryMarshal.GetReference(dst);
        ref byte eRef = ref MemoryMarshal.GetReference(errBytes);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var noneCode = Vector256.Create(ErrNone);
            var ovfCode = Vector256.Create(ErrOverflow);
            var undCode = Vector256.Create(ErrUnderflow);
            for (; i <= count - 32; i += 32)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector256.LessThan(~(a ^ b) & (sum ^ a), Vector256<sbyte>.Zero);
                var isNeg = Vector256.LessThan(a, Vector256<sbyte>.Zero).AsByte();
                var code = Vector256.ConditionalSelect(isNeg, undCode, ovfCode);
                Vector256.AndNot(sum, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector256.ConditionalSelect(ovf.AsByte(), code, noneCode).StoreUnsafe(ref eRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var noneCode = Vector128.Create(ErrNone);
            var ovfCode = Vector128.Create(ErrOverflow);
            var undCode = Vector128.Create(ErrUnderflow);
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector128.LessThan(~(a ^ b) & (sum ^ a), Vector128<sbyte>.Zero);
                var isNeg = Vector128.LessThan(a, Vector128<sbyte>.Zero).AsByte();
                var code = Vector128.ConditionalSelect(isNeg, undCode, ovfCode);
                Vector128.AndNot(sum, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.ConditionalSelect(ovf.AsByte(), code, noneCode).StoreUnsafe(ref eRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int sum = left[i] + right[i];
            if (sum > sbyte.MaxValue) { dst[i] = 0; errBytes[i] = ErrOverflow; }
            else if (sum < sbyte.MinValue) { dst[i] = 0; errBytes[i] = ErrUnderflow; }
            else { dst[i] = (sbyte)sum; errBytes[i] = ErrNone; }
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract signed 8-bit lanes with per-lane overflow/underflow diagnostics.</summary>
    public static BatchArithmeticError TrySubtractBatch(ReadOnlySpan<sbyte> left, ReadOnlySpan<sbyte> right,
        Span<sbyte> values, Span<ArithmeticError> errors) => TrySubtractBatchCore(left, right, values, errors, 256, out _);

    internal static BatchArithmeticError TrySubtractBatchCore(ReadOnlySpan<sbyte> left, ReadOnlySpan<sbyte> right,
        Span<sbyte> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateBuffers(left, right, values, errors, out var dst, out var errBytes);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref sbyte lRef = ref MemoryMarshal.GetReference(left);
        ref sbyte rRef = ref MemoryMarshal.GetReference(right);
        ref sbyte dRef = ref MemoryMarshal.GetReference(dst);
        ref byte eRef = ref MemoryMarshal.GetReference(errBytes);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var noneCode = Vector256.Create(ErrNone);
            var ovfCode = Vector256.Create(ErrOverflow);
            var undCode = Vector256.Create(ErrUnderflow);
            for (; i <= count - 32; i += 32)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var ovf = Vector256.LessThan((a ^ b) & (diff ^ a), Vector256<sbyte>.Zero);
                var isNeg = Vector256.LessThan(a, Vector256<sbyte>.Zero).AsByte();
                var code = Vector256.ConditionalSelect(isNeg, undCode, ovfCode);
                Vector256.AndNot(diff, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector256.ConditionalSelect(ovf.AsByte(), code, noneCode).StoreUnsafe(ref eRef, (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var noneCode = Vector128.Create(ErrNone);
            var ovfCode = Vector128.Create(ErrOverflow);
            var undCode = Vector128.Create(ErrUnderflow);
            for (; i <= count - 16; i += 16)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var ovf = Vector128.LessThan((a ^ b) & (diff ^ a), Vector128<sbyte>.Zero);
                var isNeg = Vector128.LessThan(a, Vector128<sbyte>.Zero).AsByte();
                var code = Vector128.ConditionalSelect(isNeg, undCode, ovfCode);
                Vector128.AndNot(diff, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.ConditionalSelect(ovf.AsByte(), code, noneCode).StoreUnsafe(ref eRef, (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int diff = left[i] - right[i];
            if (diff > sbyte.MaxValue) { dst[i] = 0; errBytes[i] = ErrOverflow; }
            else if (diff < sbyte.MinValue) { dst[i] = 0; errBytes[i] = ErrUnderflow; }
            else { dst[i] = (sbyte)diff; errBytes[i] = ErrNone; }
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Add signed 16-bit lanes with per-lane overflow/underflow diagnostics.</summary>
    public static BatchArithmeticError TryAddBatch(ReadOnlySpan<short> left, ReadOnlySpan<short> right,
        Span<short> values, Span<ArithmeticError> errors) => TryAddBatchCore(left, right, values, errors, 256, out _);

    internal static BatchArithmeticError TryAddBatchCore(ReadOnlySpan<short> left, ReadOnlySpan<short> right,
        Span<short> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateBuffers(left, right, values, errors, out var dst, out var errBytes);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref short lRef = ref MemoryMarshal.GetReference(left);
        ref short rRef = ref MemoryMarshal.GetReference(right);
        ref short dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var noneCode = Vector256.Create((ushort)ErrNone);
            var ovfCode = Vector256.Create((ushort)ErrOverflow);
            var undCode = Vector256.Create((ushort)ErrUnderflow);
            for (; i <= count - 16; i += 16)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector256.LessThan(~(a ^ b) & (sum ^ a), Vector256<short>.Zero);
                var isNeg = Vector256.LessThan(a, Vector256<short>.Zero).AsUInt16();
                var status = Vector256.ConditionalSelect(ovf.AsUInt16(), Vector256.ConditionalSelect(isNeg, undCode, ovfCode), noneCode);
                Vector256.AndNot(sum, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.Narrow(status.GetLower(), status.GetUpper()).StoreUnsafe(ref MemoryMarshal.GetReference(errBytes), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var noneCode = Vector128.Create((ushort)ErrNone);
            var ovfCode = Vector128.Create((ushort)ErrOverflow);
            var undCode = Vector128.Create((ushort)ErrUnderflow);
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector128.LessThan(~(a ^ b) & (sum ^ a), Vector128<short>.Zero);
                var isNeg = Vector128.LessThan(a, Vector128<short>.Zero).AsUInt16();
                var status = Vector128.ConditionalSelect(ovf.AsUInt16(), Vector128.ConditionalSelect(isNeg, undCode, ovfCode), noneCode);
                Vector128.AndNot(sum, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.Narrow(status, Vector128<ushort>.Zero).GetLower().StoreUnsafe(ref MemoryMarshal.GetReference(errBytes), (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int sum = left[i] + right[i];
            if (sum > short.MaxValue) { dst[i] = 0; errBytes[i] = ErrOverflow; }
            else if (sum < short.MinValue) { dst[i] = 0; errBytes[i] = ErrUnderflow; }
            else { dst[i] = (short)sum; errBytes[i] = ErrNone; }
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract signed 16-bit lanes with per-lane overflow/underflow diagnostics.</summary>
    public static BatchArithmeticError TrySubtractBatch(ReadOnlySpan<short> left, ReadOnlySpan<short> right,
        Span<short> values, Span<ArithmeticError> errors) => TrySubtractBatchCore(left, right, values, errors, 256, out _);

    internal static BatchArithmeticError TrySubtractBatchCore(ReadOnlySpan<short> left, ReadOnlySpan<short> right,
        Span<short> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateBuffers(left, right, values, errors, out var dst, out var errBytes);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref short lRef = ref MemoryMarshal.GetReference(left);
        ref short rRef = ref MemoryMarshal.GetReference(right);
        ref short dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var noneCode = Vector256.Create((ushort)ErrNone);
            var ovfCode = Vector256.Create((ushort)ErrOverflow);
            var undCode = Vector256.Create((ushort)ErrUnderflow);
            for (; i <= count - 16; i += 16)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var ovf = Vector256.LessThan((a ^ b) & (diff ^ a), Vector256<short>.Zero);
                var isNeg = Vector256.LessThan(a, Vector256<short>.Zero).AsUInt16();
                var status = Vector256.ConditionalSelect(ovf.AsUInt16(), Vector256.ConditionalSelect(isNeg, undCode, ovfCode), noneCode);
                Vector256.AndNot(diff, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.Narrow(status.GetLower(), status.GetUpper()).StoreUnsafe(ref MemoryMarshal.GetReference(errBytes), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var noneCode = Vector128.Create((ushort)ErrNone);
            var ovfCode = Vector128.Create((ushort)ErrOverflow);
            var undCode = Vector128.Create((ushort)ErrUnderflow);
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var ovf = Vector128.LessThan((a ^ b) & (diff ^ a), Vector128<short>.Zero);
                var isNeg = Vector128.LessThan(a, Vector128<short>.Zero).AsUInt16();
                var status = Vector128.ConditionalSelect(ovf.AsUInt16(), Vector128.ConditionalSelect(isNeg, undCode, ovfCode), noneCode);
                Vector128.AndNot(diff, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.Narrow(status, Vector128<ushort>.Zero).GetLower().StoreUnsafe(ref MemoryMarshal.GetReference(errBytes), (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int diff = left[i] - right[i];
            if (diff > short.MaxValue) { dst[i] = 0; errBytes[i] = ErrOverflow; }
            else if (diff < short.MinValue) { dst[i] = 0; errBytes[i] = ErrUnderflow; }
            else { dst[i] = (short)diff; errBytes[i] = ErrNone; }
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Add unsigned 16-bit lanes with per-lane overflow diagnostics.</summary>
    public static BatchArithmeticError TryAddBatch(ReadOnlySpan<ushort> left, ReadOnlySpan<ushort> right,
        Span<ushort> values, Span<ArithmeticError> errors) => TryAddBatchCore(left, right, values, errors, 256, out _);

    internal static BatchArithmeticError TryAddBatchCore(ReadOnlySpan<ushort> left, ReadOnlySpan<ushort> right,
        Span<ushort> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateBuffers(left, right, values, errors, out var dst, out var errBytes);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref ushort lRef = ref MemoryMarshal.GetReference(left);
        ref ushort rRef = ref MemoryMarshal.GetReference(right);
        ref ushort dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var noneCode = Vector256.Create((ushort)ErrNone);
            var ovfCode = Vector256.Create((ushort)ErrOverflow);
            for (; i <= count - 16; i += 16)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector256.LessThan(sum, a);
                var status = Vector256.ConditionalSelect(ovf, ovfCode, noneCode);
                Vector256.AndNot(sum, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.Narrow(status.GetLower(), status.GetUpper()).StoreUnsafe(ref MemoryMarshal.GetReference(errBytes), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var noneCode = Vector128.Create((ushort)ErrNone);
            var ovfCode = Vector128.Create((ushort)ErrOverflow);
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector128.LessThan(sum, a);
                var status = Vector128.ConditionalSelect(ovf, ovfCode, noneCode);
                Vector128.AndNot(sum, ovf).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.Narrow(status, Vector128<ushort>.Zero).GetLower().StoreUnsafe(ref MemoryMarshal.GetReference(errBytes), (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            int sum = left[i] + right[i];
            if (sum > ushort.MaxValue) { dst[i] = 0; errBytes[i] = ErrOverflow; }
            else { dst[i] = (ushort)sum; errBytes[i] = ErrNone; }
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtract unsigned 16-bit lanes with per-lane underflow diagnostics.</summary>
    public static BatchArithmeticError TrySubtractBatch(ReadOnlySpan<ushort> left, ReadOnlySpan<ushort> right,
        Span<ushort> values, Span<ArithmeticError> errors) => TrySubtractBatchCore(left, right, values, errors, 256, out _);

    internal static BatchArithmeticError TrySubtractBatchCore(ReadOnlySpan<ushort> left, ReadOnlySpan<ushort> right,
        Span<ushort> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateBuffers(left, right, values, errors, out var dst, out var errBytes);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref ushort lRef = ref MemoryMarshal.GetReference(left);
        ref ushort rRef = ref MemoryMarshal.GetReference(right);
        ref ushort dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated)
        {
            var noneCode = Vector256.Create((ushort)ErrNone);
            var undCode = Vector256.Create((ushort)ErrUnderflow);
            for (; i <= count - 16; i += 16)
            {
                vectorWidthUsed = 256;
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var und = Vector256.LessThan(a, b);
                var status = Vector256.ConditionalSelect(und, undCode, noneCode);
                Vector256.AndNot(diff, und).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.Narrow(status.GetLower(), status.GetUpper()).StoreUnsafe(ref MemoryMarshal.GetReference(errBytes), (nuint)i);
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated)
        {
            var noneCode = Vector128.Create((ushort)ErrNone);
            var undCode = Vector128.Create((ushort)ErrUnderflow);
            for (; i <= count - 8; i += 8)
            {
                if (vectorWidthUsed == 0) vectorWidthUsed = 128;
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var und = Vector128.LessThan(a, b);
                var status = Vector128.ConditionalSelect(und, undCode, noneCode);
                Vector128.AndNot(diff, und).StoreUnsafe(ref dRef, (nuint)i);
                Vector128.Narrow(status, Vector128<ushort>.Zero).GetLower().StoreUnsafe(ref MemoryMarshal.GetReference(errBytes), (nuint)i);
            }
        }
        for (; i < count; i++)
        {
            if (left[i] < right[i]) { dst[i] = 0; errBytes[i] = ErrUnderflow; }
            else { dst[i] = (ushort)(left[i] - right[i]); errBytes[i] = ErrNone; }
        }
        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TryAddBatchUInt64Core(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right,
        Span<ulong> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateBuffers(left, right, values, errors, out var dst, out var errBytes);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref ulong lRef = ref MemoryMarshal.GetReference(left);
        ref ulong rRef = ref MemoryMarshal.GetReference(right);
        ref ulong dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated && count >= 4)
        {
            vectorWidthUsed = 256;
            for (; i <= count - 4; i += 4)
            {
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector256.LessThan(sum, a);
                Vector256.AndNot(sum, ovf).StoreUnsafe(ref dRef, (nuint)i);
                errBytes[i] = ovf.GetElement(0) != 0 ? ErrOverflow : ErrNone;
                errBytes[i + 1] = ovf.GetElement(1) != 0 ? ErrOverflow : ErrNone;
                errBytes[i + 2] = ovf.GetElement(2) != 0 ? ErrOverflow : ErrNone;
                errBytes[i + 3] = ovf.GetElement(3) != 0 ? ErrOverflow : ErrNone;
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated && count - i >= 2)
        {
            if (vectorWidthUsed == 0) vectorWidthUsed = 128;
            for (; i <= count - 2; i += 2)
            {
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var sum = a + b;
                var ovf = Vector128.LessThan(sum, a);
                Vector128.AndNot(sum, ovf).StoreUnsafe(ref dRef, (nuint)i);
                errBytes[i] = ovf.GetElement(0) != 0 ? ErrOverflow : ErrNone;
                errBytes[i + 1] = ovf.GetElement(1) != 0 ? ErrOverflow : ErrNone;
            }
        }
        for (; i < count; i++)
        {
            ulong sum = unchecked(left[i] + right[i]);
            if (sum < left[i]) { dst[i] = 0; errBytes[i] = ErrOverflow; }
            else { dst[i] = sum; errBytes[i] = ErrNone; }
        }
        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TrySubtractBatchUInt64Core(ReadOnlySpan<ulong> left, ReadOnlySpan<ulong> right,
        Span<ulong> values, Span<ArithmeticError> errors, int maximumVectorWidth, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var err = ValidateBuffers(left, right, values, errors, out var dst, out var errBytes);
        if (err != BatchArithmeticError.None) return err;
        int i = 0, count = left.Length;
        ref ulong lRef = ref MemoryMarshal.GetReference(left);
        ref ulong rRef = ref MemoryMarshal.GetReference(right);
        ref ulong dRef = ref MemoryMarshal.GetReference(dst);
        if (maximumVectorWidth >= 256 && Vector256.IsHardwareAccelerated && count >= 4)
        {
            vectorWidthUsed = 256;
            for (; i <= count - 4; i += 4)
            {
                var a = Vector256.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector256.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var und = Vector256.LessThan(a, b);
                Vector256.AndNot(diff, und).StoreUnsafe(ref dRef, (nuint)i);
                errBytes[i] = und.GetElement(0) != 0 ? ErrUnderflow : ErrNone;
                errBytes[i + 1] = und.GetElement(1) != 0 ? ErrUnderflow : ErrNone;
                errBytes[i + 2] = und.GetElement(2) != 0 ? ErrUnderflow : ErrNone;
                errBytes[i + 3] = und.GetElement(3) != 0 ? ErrUnderflow : ErrNone;
            }
        }
        if (maximumVectorWidth >= 128 && Vector128.IsHardwareAccelerated && count - i >= 2)
        {
            if (vectorWidthUsed == 0) vectorWidthUsed = 128;
            for (; i <= count - 2; i += 2)
            {
                var a = Vector128.LoadUnsafe(ref lRef, (nuint)i);
                var b = Vector128.LoadUnsafe(ref rRef, (nuint)i);
                var diff = a - b;
                var und = Vector128.LessThan(a, b);
                Vector128.AndNot(diff, und).StoreUnsafe(ref dRef, (nuint)i);
                errBytes[i] = und.GetElement(0) != 0 ? ErrUnderflow : ErrNone;
                errBytes[i + 1] = und.GetElement(1) != 0 ? ErrUnderflow : ErrNone;
            }
        }
        for (; i < count; i++)
        {
            if (left[i] < right[i]) { dst[i] = 0; errBytes[i] = ErrUnderflow; }
            else { dst[i] = left[i] - right[i]; errBytes[i] = ErrNone; }
        }
        return BatchArithmeticError.None;
    }
}
