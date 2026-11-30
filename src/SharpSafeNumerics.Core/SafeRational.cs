// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace SharpSafeNumerics;

/// <summary>
/// Batch and SIMD-accelerated arithmetic for normalized rationals (<see cref="Rational{T}"/>, <see cref="Rational64"/>,
/// and <see cref="Rational128"/>). All methods validate buffer contracts before mutating any destination lane, preserve
/// untouched destination suffixes, and never throw or allocate.
/// </summary>
public static class SafeRational
{
    /// <summary>
    /// Maximum hardware-accelerated vector width (256, 128, or 0 for scalar) used by widening rational batch kernels.
    /// </summary>
    public static int BatchVectorWidth =>
        Vector256.IsHardwareAccelerated ? 256 : Vector128.IsHardwareAccelerated ? 128 : 0;

    /// <summary>Adds pairs of 32-bit rationals using widening 64-bit SIMD intermediates and GCD canonicalization.</summary>
    public static BatchArithmeticError TryAddBatch(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors) =>
        TryAddSubtractBatchInt32Core(left, right, values, errors, subtract: false, out _);

    /// <summary>Adds pairs of 32-bit rationals and reports the widest SIMD vector loop executed.</summary>
    public static BatchArithmeticResult AddBatch(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors)
    {
        var error = TryAddSubtractBatchInt32Core(left, right, values, errors, subtract: false, out int width);
        return new BatchArithmeticResult(error, width);
    }

    /// <summary>Subtracts pairs of 32-bit rationals using widening 64-bit SIMD intermediates and GCD canonicalization.</summary>
    public static BatchArithmeticError TrySubtractBatch(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors) =>
        TryAddSubtractBatchInt32Core(left, right, values, errors, subtract: true, out _);

    /// <summary>Subtracts pairs of 32-bit rationals and reports the widest SIMD vector loop executed.</summary>
    public static BatchArithmeticResult SubtractBatch(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors)
    {
        var error = TryAddSubtractBatchInt32Core(left, right, values, errors, subtract: true, out int width);
        return new BatchArithmeticResult(error, width);
    }

    /// <summary>Multiplies pairs of 32-bit rationals using widening 64-bit SIMD intermediates and GCD canonicalization.</summary>
    public static BatchArithmeticError TryMultiplyBatch(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors) =>
        TryMultiplyBatchInt32Core(left, right, values, errors, out _);

    /// <summary>Multiplies pairs of 32-bit rationals and reports the widest SIMD vector loop executed.</summary>
    public static BatchArithmeticResult MultiplyBatch(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors)
    {
        var error = TryMultiplyBatchInt32Core(left, right, values, errors, out int width);
        return new BatchArithmeticResult(error, width);
    }

    /// <summary>Divides pairs of 32-bit rationals using widening 64-bit SIMD intermediates and GCD canonicalization.</summary>
    public static BatchArithmeticError TryDivideBatch(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors) =>
        TryDivideBatchInt32Core(left, right, values, errors, out _);

    /// <summary>Divides pairs of 32-bit rationals and reports the widest SIMD vector loop executed.</summary>
    public static BatchArithmeticResult DivideBatch(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors)
    {
        var error = TryDivideBatchInt32Core(left, right, values, errors, out int width);
        return new BatchArithmeticResult(error, width);
    }

    /// <summary>Scales a batch of 32-bit rationals by a signed 32-bit integer factor using widening 64-bit SIMD.</summary>
    public static BatchArithmeticError TryScaleBatch(
        ReadOnlySpan<Rational<int>> input, int factor,
        Span<Rational<int>> values, Span<ArithmeticError> errors) =>
        TryScaleBatchInt32Core(input, factor, values, errors, out _);

    /// <summary>Scales a batch of 32-bit rationals by a signed 32-bit integer factor and reports the widest SIMD loop executed.</summary>
    public static BatchArithmeticResult ScaleBatch(
        ReadOnlySpan<Rational<int>> input, int factor,
        Span<Rational<int>> values, Span<ArithmeticError> errors)
    {
        var error = TryScaleBatchInt32Core(input, factor, values, errors, out int width);
        return new BatchArithmeticResult(error, width);
    }

    /// <summary>
    /// Adds pairs of 32-bit numerators sharing a common 32-bit denominator using widening 64-bit SIMD, then reduces each lane.
    /// Zero denominator sets every lane to <see cref="ArithmeticError.DivideByZero"/>.
    /// </summary>
    public static BatchArithmeticError TryAddSameDenominatorBatch(
        ReadOnlySpan<int> leftNumerators, ReadOnlySpan<int> rightNumerators, int denominator,
        Span<Rational<int>> values, Span<ArithmeticError> errors) =>
        TrySameDenominatorBatchInt32Core(leftNumerators, rightNumerators, denominator, values, errors, subtract: false, out _);

    /// <summary>
    /// Subtracts pairs of 32-bit numerators sharing a common 32-bit denominator using widening 64-bit SIMD, then reduces each lane.
    /// Zero denominator sets every lane to <see cref="ArithmeticError.DivideByZero"/>.
    /// </summary>
    public static BatchArithmeticError TrySubtractSameDenominatorBatch(
        ReadOnlySpan<int> leftNumerators, ReadOnlySpan<int> rightNumerators, int denominator,
        Span<Rational<int>> values, Span<ArithmeticError> errors) =>
        TrySameDenominatorBatchInt32Core(leftNumerators, rightNumerators, denominator, values, errors, subtract: true, out _);

    /// <summary>
    /// Adds pairs of 64-bit numerators sharing a common 64-bit denominator using <see cref="SafeInteger"/> SIMD fast paths
    /// with exact 128-bit fallback for lanes whose unreduced sum exceeds 64 bits before GCD reduction.
    /// </summary>
    public static BatchArithmeticError TryAddSameDenominatorBatch(
        ReadOnlySpan<long> leftNumerators, ReadOnlySpan<long> rightNumerators, long denominator,
        Span<Rational64> values, Span<ArithmeticError> errors) =>
        TrySameDenominatorBatchInt64Core(leftNumerators, rightNumerators, denominator, values, errors, subtract: false);

    /// <summary>
    /// Subtracts pairs of 64-bit numerators sharing a common 64-bit denominator using <see cref="SafeInteger"/> SIMD fast paths
    /// with exact 128-bit fallback for lanes whose unreduced difference exceeds 64 bits before GCD reduction.
    /// </summary>
    public static BatchArithmeticError TrySubtractSameDenominatorBatch(
        ReadOnlySpan<long> leftNumerators, ReadOnlySpan<long> rightNumerators, long denominator,
        Span<Rational64> values, Span<ArithmeticError> errors) =>
        TrySameDenominatorBatchInt64Core(leftNumerators, rightNumerators, denominator, values, errors, subtract: true);

    /// <summary>Adds pairs of <see cref="Rational64"/> values with fail-closed buffer validation.</summary>
    public static BatchArithmeticError TryAddBatch(
        ReadOnlySpan<Rational64> left, ReadOnlySpan<Rational64> right,
        Span<Rational64> values, Span<ArithmeticError> errors)
    {
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational64> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;
        for (int i = 0; i < left.Length; i++)
        {
            var r = Rational64.Add(left[i], right[i]);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtracts pairs of <see cref="Rational64"/> values with fail-closed buffer validation.</summary>
    public static BatchArithmeticError TrySubtractBatch(
        ReadOnlySpan<Rational64> left, ReadOnlySpan<Rational64> right,
        Span<Rational64> values, Span<ArithmeticError> errors)
    {
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational64> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;
        for (int i = 0; i < left.Length; i++)
        {
            var r = Rational64.Subtract(left[i], right[i]);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Multiplies pairs of <see cref="Rational64"/> values with fail-closed buffer validation.</summary>
    public static BatchArithmeticError TryMultiplyBatch(
        ReadOnlySpan<Rational64> left, ReadOnlySpan<Rational64> right,
        Span<Rational64> values, Span<ArithmeticError> errors)
    {
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational64> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;
        for (int i = 0; i < left.Length; i++)
        {
            var r = Rational64.Multiply(left[i], right[i]);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Divides pairs of <see cref="Rational64"/> values with fail-closed buffer validation.</summary>
    public static BatchArithmeticError TryDivideBatch(
        ReadOnlySpan<Rational64> left, ReadOnlySpan<Rational64> right,
        Span<Rational64> values, Span<ArithmeticError> errors)
    {
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational64> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;
        for (int i = 0; i < left.Length; i++)
        {
            var r = Rational64.Divide(left[i], right[i]);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Scales a batch of <see cref="Rational64"/> values by a signed 64-bit integer factor.</summary>
    public static BatchArithmeticError TryScaleBatch(
        ReadOnlySpan<Rational64> input, long factor,
        Span<Rational64> values, Span<ArithmeticError> errors)
    {
        var contract = ValidateUnaryBuffers(input, values, errors, out Span<Rational64> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;
        var scale = Rational64.FromInt64(factor);
        for (int i = 0; i < input.Length; i++)
        {
            var r = Rational64.Multiply(input[i], scale);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Adds pairs of <see cref="Rational128"/> values with fail-closed buffer validation.</summary>
    public static BatchArithmeticError TryAddBatch(
        ReadOnlySpan<Rational128> left, ReadOnlySpan<Rational128> right,
        Span<Rational128> values, Span<ArithmeticError> errors)
    {
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational128> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;
        for (int i = 0; i < left.Length; i++)
        {
            var r = Rational128.Add(left[i], right[i]);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Subtracts pairs of <see cref="Rational128"/> values with fail-closed buffer validation.</summary>
    public static BatchArithmeticError TrySubtractBatch(
        ReadOnlySpan<Rational128> left, ReadOnlySpan<Rational128> right,
        Span<Rational128> values, Span<ArithmeticError> errors)
    {
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational128> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;
        for (int i = 0; i < left.Length; i++)
        {
            var r = Rational128.Subtract(left[i], right[i]);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Multiplies pairs of <see cref="Rational128"/> values with fail-closed buffer validation.</summary>
    public static BatchArithmeticError TryMultiplyBatch(
        ReadOnlySpan<Rational128> left, ReadOnlySpan<Rational128> right,
        Span<Rational128> values, Span<ArithmeticError> errors)
    {
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational128> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;
        for (int i = 0; i < left.Length; i++)
        {
            var r = Rational128.Multiply(left[i], right[i]);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Divides pairs of <see cref="Rational128"/> values with fail-closed buffer validation.</summary>
    public static BatchArithmeticError TryDivideBatch(
        ReadOnlySpan<Rational128> left, ReadOnlySpan<Rational128> right,
        Span<Rational128> values, Span<ArithmeticError> errors)
    {
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational128> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;
        for (int i = 0; i < left.Length; i++)
        {
            var r = Rational128.Divide(left[i], right[i]);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    /// <summary>Scales a batch of <see cref="Rational128"/> values by a signed 128-bit integer factor.</summary>
    public static BatchArithmeticError TryScaleBatch(
        ReadOnlySpan<Rational128> input, Int128 factor,
        Span<Rational128> values, Span<ArithmeticError> errors)
    {
        var contract = ValidateUnaryBuffers(input, values, errors, out Span<Rational128> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;
        var scale = Rational128.FromInt128(factor);
        for (int i = 0; i < input.Length; i++)
        {
            var r = Rational128.Multiply(input[i], scale);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    // ---- Widening 64-bit SIMD kernels for Rational<int> ----
    // For Rational<int>, |n| <= 2^31 and 1 <= d <= 2^31 - 1, so:
    //   |n1 * d2 +/- n2 * d1| <= 2^63 - 2^32 < long.MaxValue
    //   d1 * d2 <= (2^31 - 1)^2 < 2^62 < long.MaxValue
    //   |n1 * n2| <= 2^62 < long.MaxValue
    //   |d1 * n2| <= 2^62 - 2^31 < long.MaxValue
    // Thus all widening products and cross-sums fit strictly inside signed 64-bit lanes without overflow.

    private static BatchArithmeticError TryAddSubtractBatchInt32Core(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors, bool subtract, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational<int>> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;

        int count = left.Length;
        int i = 0;

        if (Vector256.IsHardwareAccelerated && count >= 4)
        {
            var zero = Vector256<long>.Zero;
            for (; i <= count - 4; i += 4)
            {
                vectorWidthUsed = 256;
                var n1 = Vector256.Create((long)left[i].RawNumerator, left[i + 1].RawNumerator, left[i + 2].RawNumerator, left[i + 3].RawNumerator);
                var d1 = Vector256.Create((long)left[i].RawDenominator, left[i + 1].RawDenominator, left[i + 2].RawDenominator, left[i + 3].RawDenominator);
                var n2 = Vector256.Create((long)right[i].RawNumerator, right[i + 1].RawNumerator, right[i + 2].RawNumerator, right[i + 3].RawNumerator);
                var d2 = Vector256.Create((long)right[i].RawDenominator, right[i + 1].RawDenominator, right[i + 2].RawDenominator, right[i + 3].RawDenominator);

                var invalidMask = Vector256.LessThanOrEqual(d1, zero) | Vector256.LessThanOrEqual(d2, zero);

                Vector256<long> num;
                Vector256<long> den;
                if (Vector256.EqualsAll(d1, d2))
                {
                    num = subtract ? n1 - n2 : n1 + n2;
                    den = d1;
                }
                else
                {
                    var t1 = n1 * d2;
                    var t2 = n2 * d1;
                    num = subtract ? t1 - t2 : t1 + t2;
                    den = d1 * d2;
                }

                for (int lane = 0; lane < 4; lane++)
                {
                    if (invalidMask.GetElement(lane) != 0)
                    {
                        writtenValues[i + lane] = default;
                        writtenErrors[i + lane] = ArithmeticError.Uninitialized;
                    }
                    else
                    {
                        writtenErrors[i + lane] = ReduceAndAdmitInt32(num.GetElement(lane), den.GetElement(lane), out writtenValues[i + lane]);
                    }
                }
            }
        }

        if (Vector128.IsHardwareAccelerated && i <= count - 2)
        {
            var zero = Vector128<long>.Zero;
            for (; i <= count - 2; i += 2)
            {
                if (vectorWidthUsed < 128) vectorWidthUsed = 128;
                var n1 = Vector128.Create((long)left[i].RawNumerator, left[i + 1].RawNumerator);
                var d1 = Vector128.Create((long)left[i].RawDenominator, left[i + 1].RawDenominator);
                var n2 = Vector128.Create((long)right[i].RawNumerator, right[i + 1].RawNumerator);
                var d2 = Vector128.Create((long)right[i].RawDenominator, right[i + 1].RawDenominator);

                var invalidMask = Vector128.LessThanOrEqual(d1, zero) | Vector128.LessThanOrEqual(d2, zero);
                Vector128<long> num;
                Vector128<long> den;
                if (Vector128.EqualsAll(d1, d2))
                {
                    num = subtract ? n1 - n2 : n1 + n2;
                    den = d1;
                }
                else
                {
                    var t1 = n1 * d2;
                    var t2 = n2 * d1;
                    num = subtract ? t1 - t2 : t1 + t2;
                    den = d1 * d2;
                }

                for (int lane = 0; lane < 2; lane++)
                {
                    if (invalidMask.GetElement(lane) != 0)
                    {
                        writtenValues[i + lane] = default;
                        writtenErrors[i + lane] = ArithmeticError.Uninitialized;
                    }
                    else
                    {
                        writtenErrors[i + lane] = ReduceAndAdmitInt32(num.GetElement(lane), den.GetElement(lane), out writtenValues[i + lane]);
                    }
                }
            }
        }

        for (; i < count; i++)
        {
            long d1 = left[i].RawDenominator;
            long d2 = right[i].RawDenominator;
            if (d1 <= 0 || d2 <= 0)
            {
                writtenValues[i] = default;
                writtenErrors[i] = ArithmeticError.Uninitialized;
                continue;
            }
            long n1 = left[i].RawNumerator;
            long n2 = right[i].RawNumerator;
            long num = d1 == d2 ? (subtract ? n1 - n2 : n1 + n2) : (subtract ? n1 * d2 - n2 * d1 : n1 * d2 + n2 * d1);
            long den = d1 == d2 ? d1 : d1 * d2;
            writtenErrors[i] = ReduceAndAdmitInt32(num, den, out writtenValues[i]);
        }

        return BatchArithmeticError.None;
    }

    private static BatchArithmeticError TryMultiplyBatchInt32Core(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational<int>> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;

        int count = left.Length;
        int i = 0;

        if (Vector256.IsHardwareAccelerated && count >= 4)
        {
            var zero = Vector256<long>.Zero;
            for (; i <= count - 4; i += 4)
            {
                vectorWidthUsed = 256;
                var n1 = Vector256.Create((long)left[i].RawNumerator, left[i + 1].RawNumerator, left[i + 2].RawNumerator, left[i + 3].RawNumerator);
                var d1 = Vector256.Create((long)left[i].RawDenominator, left[i + 1].RawDenominator, left[i + 2].RawDenominator, left[i + 3].RawDenominator);
                var n2 = Vector256.Create((long)right[i].RawNumerator, right[i + 1].RawNumerator, right[i + 2].RawNumerator, right[i + 3].RawNumerator);
                var d2 = Vector256.Create((long)right[i].RawDenominator, right[i + 1].RawDenominator, right[i + 2].RawDenominator, right[i + 3].RawDenominator);

                var invalidMask = Vector256.LessThanOrEqual(d1, zero) | Vector256.LessThanOrEqual(d2, zero);
                var num = n1 * n2;
                var den = d1 * d2;

                for (int lane = 0; lane < 4; lane++)
                {
                    if (invalidMask.GetElement(lane) != 0)
                    {
                        writtenValues[i + lane] = default;
                        writtenErrors[i + lane] = ArithmeticError.Uninitialized;
                    }
                    else
                    {
                        writtenErrors[i + lane] = ReduceAndAdmitInt32(num.GetElement(lane), den.GetElement(lane), out writtenValues[i + lane]);
                    }
                }
            }
        }

        if (Vector128.IsHardwareAccelerated && i <= count - 2)
        {
            var zero = Vector128<long>.Zero;
            for (; i <= count - 2; i += 2)
            {
                if (vectorWidthUsed < 128) vectorWidthUsed = 128;
                var n1 = Vector128.Create((long)left[i].RawNumerator, left[i + 1].RawNumerator);
                var d1 = Vector128.Create((long)left[i].RawDenominator, left[i + 1].RawDenominator);
                var n2 = Vector128.Create((long)right[i].RawNumerator, right[i + 1].RawNumerator);
                var d2 = Vector128.Create((long)right[i].RawDenominator, right[i + 1].RawDenominator);

                var invalidMask = Vector128.LessThanOrEqual(d1, zero) | Vector128.LessThanOrEqual(d2, zero);
                var num = n1 * n2;
                var den = d1 * d2;

                for (int lane = 0; lane < 2; lane++)
                {
                    if (invalidMask.GetElement(lane) != 0)
                    {
                        writtenValues[i + lane] = default;
                        writtenErrors[i + lane] = ArithmeticError.Uninitialized;
                    }
                    else
                    {
                        writtenErrors[i + lane] = ReduceAndAdmitInt32(num.GetElement(lane), den.GetElement(lane), out writtenValues[i + lane]);
                    }
                }
            }
        }

        for (; i < count; i++)
        {
            long d1 = left[i].RawDenominator;
            long d2 = right[i].RawDenominator;
            if (d1 <= 0 || d2 <= 0)
            {
                writtenValues[i] = default;
                writtenErrors[i] = ArithmeticError.Uninitialized;
                continue;
            }
            writtenErrors[i] = ReduceAndAdmitInt32((long)left[i].RawNumerator * right[i].RawNumerator, d1 * d2, out writtenValues[i]);
        }

        return BatchArithmeticError.None;
    }

    private static BatchArithmeticError TryDivideBatchInt32Core(
        ReadOnlySpan<Rational<int>> left, ReadOnlySpan<Rational<int>> right,
        Span<Rational<int>> values, Span<ArithmeticError> errors, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBinaryBuffers(left, right, values, errors, out Span<Rational<int>> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;

        int count = left.Length;
        int i = 0;

        if (Vector256.IsHardwareAccelerated && count >= 4)
        {
            var zero = Vector256<long>.Zero;
            for (; i <= count - 4; i += 4)
            {
                vectorWidthUsed = 256;
                var n1 = Vector256.Create((long)left[i].RawNumerator, left[i + 1].RawNumerator, left[i + 2].RawNumerator, left[i + 3].RawNumerator);
                var d1 = Vector256.Create((long)left[i].RawDenominator, left[i + 1].RawDenominator, left[i + 2].RawDenominator, left[i + 3].RawDenominator);
                var n2 = Vector256.Create((long)right[i].RawNumerator, right[i + 1].RawNumerator, right[i + 2].RawNumerator, right[i + 3].RawNumerator);
                var d2 = Vector256.Create((long)right[i].RawDenominator, right[i + 1].RawDenominator, right[i + 2].RawDenominator, right[i + 3].RawDenominator);

                var invalidMask = Vector256.LessThanOrEqual(d1, zero) | Vector256.LessThanOrEqual(d2, zero);
                var num = n1 * d2;
                var den = d1 * n2;

                for (int lane = 0; lane < 4; lane++)
                {
                    if (invalidMask.GetElement(lane) != 0)
                    {
                        writtenValues[i + lane] = default;
                        writtenErrors[i + lane] = ArithmeticError.Uninitialized;
                    }
                    else
                    {
                        long dv = den.GetElement(lane);
                        if (dv == 0)
                        {
                            writtenValues[i + lane] = default;
                            writtenErrors[i + lane] = ArithmeticError.DivideByZero;
                        }
                        else
                        {
                            long nv = num.GetElement(lane);
                            if (dv < 0) { nv = -nv; dv = -dv; }
                            writtenErrors[i + lane] = ReduceAndAdmitInt32(nv, dv, out writtenValues[i + lane]);
                        }
                    }
                }
            }
        }

        if (Vector128.IsHardwareAccelerated && i <= count - 2)
        {
            var zero = Vector128<long>.Zero;
            for (; i <= count - 2; i += 2)
            {
                if (vectorWidthUsed < 128) vectorWidthUsed = 128;
                var n1 = Vector128.Create((long)left[i].RawNumerator, left[i + 1].RawNumerator);
                var d1 = Vector128.Create((long)left[i].RawDenominator, left[i + 1].RawDenominator);
                var n2 = Vector128.Create((long)right[i].RawNumerator, right[i + 1].RawNumerator);
                var d2 = Vector128.Create((long)right[i].RawDenominator, right[i + 1].RawDenominator);

                var invalidMask = Vector128.LessThanOrEqual(d1, zero) | Vector128.LessThanOrEqual(d2, zero);
                var num = n1 * d2;
                var den = d1 * n2;

                for (int lane = 0; lane < 2; lane++)
                {
                    if (invalidMask.GetElement(lane) != 0)
                    {
                        writtenValues[i + lane] = default;
                        writtenErrors[i + lane] = ArithmeticError.Uninitialized;
                    }
                    else
                    {
                        long dv = den.GetElement(lane);
                        if (dv == 0)
                        {
                            writtenValues[i + lane] = default;
                            writtenErrors[i + lane] = ArithmeticError.DivideByZero;
                        }
                        else
                        {
                            long nv = num.GetElement(lane);
                            if (dv < 0) { nv = -nv; dv = -dv; }
                            writtenErrors[i + lane] = ReduceAndAdmitInt32(nv, dv, out writtenValues[i + lane]);
                        }
                    }
                }
            }
        }

        for (; i < count; i++)
        {
            long d1 = left[i].RawDenominator;
            long d2 = right[i].RawDenominator;
            if (d1 <= 0 || d2 <= 0)
            {
                writtenValues[i] = default;
                writtenErrors[i] = ArithmeticError.Uninitialized;
                continue;
            }
            long n2 = right[i].RawNumerator;
            if (n2 == 0)
            {
                writtenValues[i] = default;
                writtenErrors[i] = ArithmeticError.DivideByZero;
                continue;
            }
            long nv = (long)left[i].RawNumerator * d2;
            long dv = d1 * n2;
            if (dv < 0) { nv = -nv; dv = -dv; }
            writtenErrors[i] = ReduceAndAdmitInt32(nv, dv, out writtenValues[i]);
        }

        return BatchArithmeticError.None;
    }

    private static BatchArithmeticError TryScaleBatchInt32Core(
        ReadOnlySpan<Rational<int>> input, int factor,
        Span<Rational<int>> values, Span<ArithmeticError> errors, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateUnaryBuffers(input, values, errors, out Span<Rational<int>> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;

        int count = input.Length;
        int i = 0;
        long scale = factor;

        if (Vector256.IsHardwareAccelerated && count >= 4)
        {
            var zero = Vector256<long>.Zero;
            var factorVec = Vector256.Create(scale);
            for (; i <= count - 4; i += 4)
            {
                vectorWidthUsed = 256;
                var n1 = Vector256.Create((long)input[i].RawNumerator, input[i + 1].RawNumerator, input[i + 2].RawNumerator, input[i + 3].RawNumerator);
                var d1 = Vector256.Create((long)input[i].RawDenominator, input[i + 1].RawDenominator, input[i + 2].RawDenominator, input[i + 3].RawDenominator);
                var invalidMask = Vector256.LessThanOrEqual(d1, zero);
                var num = n1 * factorVec;

                for (int lane = 0; lane < 4; lane++)
                {
                    if (invalidMask.GetElement(lane) != 0)
                    {
                        writtenValues[i + lane] = default;
                        writtenErrors[i + lane] = ArithmeticError.Uninitialized;
                    }
                    else
                    {
                        writtenErrors[i + lane] = ReduceAndAdmitInt32(num.GetElement(lane), d1.GetElement(lane), out writtenValues[i + lane]);
                    }
                }
            }
        }

        if (Vector128.IsHardwareAccelerated && i <= count - 2)
        {
            var zero = Vector128<long>.Zero;
            var factorVec = Vector128.Create(scale);
            for (; i <= count - 2; i += 2)
            {
                if (vectorWidthUsed < 128) vectorWidthUsed = 128;
                var n1 = Vector128.Create((long)input[i].RawNumerator, input[i + 1].RawNumerator);
                var d1 = Vector128.Create((long)input[i].RawDenominator, input[i + 1].RawDenominator);
                var invalidMask = Vector128.LessThanOrEqual(d1, zero);
                var num = n1 * factorVec;

                for (int lane = 0; lane < 2; lane++)
                {
                    if (invalidMask.GetElement(lane) != 0)
                    {
                        writtenValues[i + lane] = default;
                        writtenErrors[i + lane] = ArithmeticError.Uninitialized;
                    }
                    else
                    {
                        writtenErrors[i + lane] = ReduceAndAdmitInt32(num.GetElement(lane), d1.GetElement(lane), out writtenValues[i + lane]);
                    }
                }
            }
        }

        for (; i < count; i++)
        {
            long d1 = input[i].RawDenominator;
            if (d1 <= 0)
            {
                writtenValues[i] = default;
                writtenErrors[i] = ArithmeticError.Uninitialized;
                continue;
            }
            writtenErrors[i] = ReduceAndAdmitInt32(input[i].RawNumerator * scale, d1, out writtenValues[i]);
        }

        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TrySameDenominatorBatchInt32Core(
        ReadOnlySpan<int> leftNumerators, ReadOnlySpan<int> rightNumerators, int denominator,
        Span<Rational<int>> values, Span<ArithmeticError> errors, bool subtract, out int vectorWidthUsed)
    {
        vectorWidthUsed = 0;
        var contract = ValidateBinaryBuffers(leftNumerators, rightNumerators, values, errors, out Span<Rational<int>> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;

        int count = leftNumerators.Length;
        if (denominator == 0)
        {
            writtenValues.Clear();
            writtenErrors.Fill(ArithmeticError.DivideByZero);
            return BatchArithmeticError.None;
        }

        bool negDen = denominator < 0;
        long posDen = negDen ? -(long)denominator : denominator;
        int i = 0;

        if (Vector256.IsHardwareAccelerated && count >= 4)
        {
            for (; i <= count - 4; i += 4)
            {
                vectorWidthUsed = 256;
                var a = Vector256.Create((long)leftNumerators[i], leftNumerators[i + 1], leftNumerators[i + 2], leftNumerators[i + 3]);
                var b = Vector256.Create((long)rightNumerators[i], rightNumerators[i + 1], rightNumerators[i + 2], rightNumerators[i + 3]);
                var sum = subtract ? a - b : a + b;
                if (negDen) sum = -sum;

                for (int lane = 0; lane < 4; lane++)
                    writtenErrors[i + lane] = ReduceAndAdmitInt32(sum.GetElement(lane), posDen, out writtenValues[i + lane]);
            }
        }

        if (Vector128.IsHardwareAccelerated && i <= count - 2)
        {
            for (; i <= count - 2; i += 2)
            {
                if (vectorWidthUsed < 128) vectorWidthUsed = 128;
                var a = Vector128.Create((long)leftNumerators[i], leftNumerators[i + 1]);
                var b = Vector128.Create((long)rightNumerators[i], rightNumerators[i + 1]);
                var sum = subtract ? a - b : a + b;
                if (negDen) sum = -sum;

                for (int lane = 0; lane < 2; lane++)
                    writtenErrors[i + lane] = ReduceAndAdmitInt32(sum.GetElement(lane), posDen, out writtenValues[i + lane]);
            }
        }

        for (; i < count; i++)
        {
            long sum = subtract ? (long)leftNumerators[i] - rightNumerators[i] : (long)leftNumerators[i] + rightNumerators[i];
            if (negDen) sum = -sum;
            writtenErrors[i] = ReduceAndAdmitInt32(sum, posDen, out writtenValues[i]);
        }

        return BatchArithmeticError.None;
    }

    internal static BatchArithmeticError TrySameDenominatorBatchInt64Core(
        ReadOnlySpan<long> leftNumerators, ReadOnlySpan<long> rightNumerators, long denominator,
        Span<Rational64> values, Span<ArithmeticError> errors, bool subtract)
    {
        var contract = ValidateBinaryBuffers(leftNumerators, rightNumerators, values, errors, out Span<Rational64> writtenValues, out Span<ArithmeticError> writtenErrors);
        if (contract != BatchArithmeticError.None) return contract;

        int count = leftNumerators.Length;
        if (denominator == 0)
        {
            writtenValues.Clear();
            writtenErrors.Fill(ArithmeticError.DivideByZero);
            return BatchArithmeticError.None;
        }

        const int ChunkSize = 64;
        Span<long> sumChunk = stackalloc long[ChunkSize];
        Span<ArithmeticError> errChunk = stackalloc ArithmeticError[ChunkSize];
        bool negDen = denominator < 0;
        ulong denMag = negDen ? unchecked((ulong)(-denominator)) : (ulong)denominator;

        for (int offset = 0; offset < count; offset += ChunkSize)
        {
            int len = Math.Min(ChunkSize, count - offset);
            var lSlice = leftNumerators.Slice(offset, len);
            var rSlice = rightNumerators.Slice(offset, len);
            var sSlice = sumChunk[..len];
            var eSlice = errChunk[..len];

            _ = subtract
                ? SafeInteger.TrySubtractBatch(lSlice, rSlice, sSlice, eSlice)
                : SafeInteger.TryAddBatch(lSlice, rSlice, sSlice, eSlice);

            for (int k = 0; k < len; k++)
            {
                if (eSlice[k] == ArithmeticError.None)
                {
                    long num = sSlice[k];
                    if (num == 0)
                    {
                        writtenValues[offset + k] = Rational64.Zero;
                        writtenErrors[offset + k] = ArithmeticError.None;
                        continue;
                    }
                    bool resNeg = (num < 0) ^ negDen;
                    ulong numMag = num < 0 ? unchecked((ulong)(-num)) : (ulong)num;
                    ulong g = denMag == 1 ? 1UL : CoreUInt256.Gcd64(numMag, denMag);
                    writtenErrors[offset + k] = AdmitReducedInt64(resNeg, numMag / g, denMag / g, out writtenValues[offset + k]);
                }
                else
                {
                    Int128 wideNum = subtract
                        ? (Int128)lSlice[k] - (Int128)rSlice[k]
                        : (Int128)lSlice[k] + (Int128)rSlice[k];
                    bool resNeg = (wideNum < 0) ^ negDen;
                    UInt128 numMag = wideNum < 0 ? unchecked(UInt128.Zero - (UInt128)wideNum) : (UInt128)wideNum;
                    UInt128 g = CoreUInt256.Gcd(numMag, denMag);
                    UInt128 redNum = numMag / g;
                    UInt128 redDen = (UInt128)denMag / g;
                    if (redNum > ulong.MaxValue)
                    {
                        writtenValues[offset + k] = default;
                        writtenErrors[offset + k] = resNeg ? ArithmeticError.Underflow : ArithmeticError.Overflow;
                    }
                    else
                    {
                        writtenErrors[offset + k] = AdmitReducedInt64(resNeg, (ulong)redNum, (ulong)redDen, out writtenValues[offset + k]);
                    }
                }
            }
        }

        return BatchArithmeticError.None;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ArithmeticError ReduceAndAdmitInt32(long num64, long den64, out Rational<int> value)
    {
        if (num64 == 0)
        {
            value = Rational<int>.Zero;
            return ArithmeticError.None;
        }

        if (den64 > 1)
        {
            ulong nMag = num64 < 0 ? unchecked((ulong)(-num64)) : (ulong)num64;
            ulong g = CoreUInt256.Gcd64(nMag, (ulong)den64);
            if (g > 1)
            {
                num64 /= (long)g;
                den64 /= (long)g;
            }
        }

        if (num64 > int.MaxValue) { value = default; return ArithmeticError.Overflow; }
        if (num64 < int.MinValue) { value = default; return ArithmeticError.Underflow; }
        if (den64 > int.MaxValue) { value = default; return ArithmeticError.Overflow; }

        value = Rational<int>.CreateCanonicalUnchecked((int)num64, (int)den64);
        return ArithmeticError.None;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ArithmeticError AdmitReducedInt64(bool negative, ulong nMag, ulong dMag, out Rational64 value)
    {
        if (!negative)
        {
            if (nMag > (ulong)long.MaxValue) { value = default; return ArithmeticError.Overflow; }
        }
        else
        {
            if (nMag > (1UL << 63)) { value = default; return ArithmeticError.Underflow; }
        }

        if (dMag == 0 || dMag > (ulong)long.MaxValue) { value = default; return ArithmeticError.Overflow; }

        long signedNum = negative ? unchecked((long)(0UL - nMag)) : (long)nMag;
        value = new Rational64(Rational<long>.CreateCanonicalUnchecked(signedNum, (long)dMag));
        return ArithmeticError.None;
    }

    private static BatchArithmeticError ValidateBinaryBuffers<TIn, TOut>(
        ReadOnlySpan<TIn> left, ReadOnlySpan<TIn> right,
        Span<TOut> values, Span<ArithmeticError> errors,
        out Span<TOut> writtenValues, out Span<ArithmeticError> writtenErrors)
        where TIn : struct
        where TOut : struct
    {
        writtenValues = default;
        writtenErrors = default;
        if (left.Length != right.Length) return BatchArithmeticError.LengthMismatch;
        int count = left.Length;
        int maxElementSize = Math.Max(Unsafe.SizeOf<TIn>(), Unsafe.SizeOf<TOut>());
        if (count > int.MaxValue / maxElementSize) return BatchArithmeticError.InputTooLarge;
        if (values.Length < count || errors.Length < count) return BatchArithmeticError.DestinationTooSmall;

        writtenValues = values[..count];
        writtenErrors = errors[..count];
        ReadOnlySpan<byte> leftBytes = MemoryMarshal.AsBytes(left);
        ReadOnlySpan<byte> rightBytes = MemoryMarshal.AsBytes(right);
        Span<byte> valueBytes = MemoryMarshal.AsBytes(writtenValues);
        Span<byte> errorBytes = MemoryMarshal.AsBytes(writtenErrors);
        if (valueBytes.Overlaps(leftBytes) || valueBytes.Overlaps(rightBytes) ||
            errorBytes.Overlaps(leftBytes) || errorBytes.Overlaps(rightBytes) ||
            valueBytes.Overlaps(errorBytes))
            return BatchArithmeticError.OverlappingBuffers;

        return BatchArithmeticError.None;
    }

    private static BatchArithmeticError ValidateUnaryBuffers<TIn, TOut>(
        ReadOnlySpan<TIn> input, Span<TOut> values, Span<ArithmeticError> errors,
        out Span<TOut> writtenValues, out Span<ArithmeticError> writtenErrors)
        where TIn : struct
        where TOut : struct
    {
        writtenValues = default;
        writtenErrors = default;
        int count = input.Length;
        int maxElementSize = Math.Max(Unsafe.SizeOf<TIn>(), Unsafe.SizeOf<TOut>());
        if (count > int.MaxValue / maxElementSize) return BatchArithmeticError.InputTooLarge;
        if (values.Length < count || errors.Length < count) return BatchArithmeticError.DestinationTooSmall;

        writtenValues = values[..count];
        writtenErrors = errors[..count];
        ReadOnlySpan<byte> inputBytes = MemoryMarshal.AsBytes(input);
        Span<byte> valueBytes = MemoryMarshal.AsBytes(writtenValues);
        Span<byte> errorBytes = MemoryMarshal.AsBytes(writtenErrors);
        if (valueBytes.Overlaps(inputBytes) || errorBytes.Overlaps(inputBytes) || valueBytes.Overlaps(errorBytes))
            return BatchArithmeticError.OverlappingBuffers;

        return BatchArithmeticError.None;
    }
}
