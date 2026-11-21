// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using SharpSafeNumerics;
using Xunit;

public sealed class SafeIntegerTests
{
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 2, 3)]
    [InlineData(-2, 1, -1)]
    [InlineData(int.MaxValue - 1, 1, int.MaxValue)]
    [InlineData(int.MinValue + 1, -1, int.MinValue)]
    public void Add_valid_values(int a, int b, int expected)
    {
        Assert.Equal(ArithmeticError.None, SafeInteger.TryAdd(a, b, out var actual));
        Assert.Equal(expected, actual);
    }

    [Fact] public void Add_detects_overflow() =>
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryAdd(int.MaxValue, 1, out _));

    [Fact] public void Add_detects_underflow() =>
        Assert.Equal(ArithmeticError.Underflow, SafeInteger.TryAdd(int.MinValue, -1, out _));

    [Fact] public void Subtract_detects_underflow() =>
        Assert.Equal(ArithmeticError.Underflow, SafeInteger.TrySubtract(int.MinValue, 1, out _));

    [Fact] public void Subtract_detects_overflow() =>
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TrySubtract(int.MaxValue, -1, out _));

    [Fact] public void Multiply_detects_positive_overflow() =>
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryMultiply(int.MaxValue, 2, out _));

    [Fact] public void Multiply_detects_negative_overflow() =>
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryMultiply(int.MinValue, -1, out _));

    [Fact] public void Multiply_detects_underflow() =>
        Assert.Equal(ArithmeticError.Underflow, SafeInteger.TryMultiply(int.MinValue, 2, out _));

    [Fact] public void Divide_rejects_zero() =>
        Assert.Equal(ArithmeticError.DivideByZero, SafeInteger.TryDivide(1, 0, out _));

    [Fact] public void Divide_detects_min_by_minus_one() =>
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryDivide(int.MinValue, -1, out _));

    [Fact] public void Negate_detects_signed_min() =>
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryNegate(int.MinValue, out _));

    [Fact] public void Negate_rejects_unsigned_nonzero() =>
        Assert.Equal(ArithmeticError.Underflow, SafeInteger.TryNegate(1u, out _));

    [Fact] public void Saturate_clamps_high() =>
        Assert.Equal(byte.MaxValue, SafeInteger.Add((byte)250, (byte)10, ArithmeticPolicy.Saturate).Value);

    [Fact] public void Wrap_is_explicit() =>
        Assert.Equal((byte)4, SafeInteger.Add((byte)250, (byte)10, ArithmeticPolicy.Wrap).Value);

    [Fact] public void Reject_returns_failure() =>
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.Add((byte)250, (byte)10).Error);

    [Fact] public void Default_result_is_not_success() =>
        Assert.False(default(NumericResult<int>).IsSuccess);

    [Fact] public void Range_is_inclusive()
    {
        Assert.Equal(ArithmeticError.None, SafeInteger.TryInRange(0, 0, 10, out _));
        Assert.Equal(ArithmeticError.None, SafeInteger.TryInRange(10, 0, 10, out _));
        Assert.Equal(ArithmeticError.OutOfRange, SafeInteger.TryInRange(11, 0, 10, out _));
    }

    [Fact] public void Conversion_rejects_narrowing_overflow() =>
        Assert.Equal(ArithmeticError.OutOfRange, SafeInteger.TryConvert<int, byte>(256, out _));

    [Fact] public void UInt128_overflow_is_detected() =>
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryAdd(UInt128.MaxValue, UInt128.One, out _));

    [Fact] public void Output_is_cleared_on_failure()
    {
        _ = SafeInteger.TryAdd(int.MaxValue, 1, out var value);
        Assert.Equal(0, value);
    }

    [Fact]
    public void TryAbs_handles_signed_unsigned_and_min_value()
    {
        Assert.Equal(ArithmeticError.None, SafeInteger.TryAbs(-42, out int a));
        Assert.Equal(42, a);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryAbs(0, out int z));
        Assert.Equal(0, z);
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryAbs(int.MinValue, out int ovf));
        Assert.Equal(0, ovf);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryAbs(uint.MaxValue, out uint u));
        Assert.Equal(uint.MaxValue, u);
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryAbs(Int128.MinValue, out Int128 ovf128));
        Assert.Equal(Int128.Zero, ovf128);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryAbs(-Int128.One, out Int128 one128));
        Assert.Equal(Int128.One, one128);
    }

    [Fact]
    public void TryRemainder_and_TryDivRem_match_exact_quotient_remainder_and_errors()
    {
        Assert.Equal(ArithmeticError.None, SafeInteger.TryRemainder(-7, 3, out int rem));
        Assert.Equal(-1, rem);
        Assert.Equal(ArithmeticError.DivideByZero, SafeInteger.TryRemainder(7, 0, out int dz));
        Assert.Equal(0, dz);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryRemainder(int.MinValue, -1, out int minRem));
        Assert.Equal(0, minRem);

        Assert.Equal(ArithmeticError.None, SafeInteger.TryDivRem(-7, 3, out int q, out int r));
        Assert.Equal((-2, -1), (q, r));
        Assert.Equal(ArithmeticError.DivideByZero, SafeInteger.TryDivRem(7, 0, out int qz, out int rz));
        Assert.Equal((0, 0), (qz, rz));
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryDivRem(int.MinValue, -1, out int qm, out int rm));
        Assert.Equal((0, 0), (qm, rm));
    }

    [Fact]
    public void TryShiftLeft_and_TryShiftRight_validate_shift_range_and_overflow()
    {
        Assert.Equal(ArithmeticError.OutOfRange, SafeInteger.TryShiftLeft(1, -1, out int negL));
        Assert.Equal(0, negL);
        Assert.Equal(ArithmeticError.OutOfRange, SafeInteger.TryShiftLeft(1, 32, out int wideL));
        Assert.Equal(0, wideL);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryShiftLeft(1, 30, out int okL));
        Assert.Equal(1 << 30, okL);
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryShiftLeft(1, 31, out int ovfL));
        Assert.Equal(0, ovfL);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryShiftLeft(-1, 31, out int minShift));
        Assert.Equal(int.MinValue, minShift);
        Assert.Equal(ArithmeticError.Underflow, SafeInteger.TryShiftLeft(-2, 31, out int udfL));
        Assert.Equal(0, udfL);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryShiftLeft(0, 31, out int zeroL));
        Assert.Equal(0, zeroL);

        Assert.Equal(ArithmeticError.None, SafeInteger.TryShiftLeft(1u, 31, out uint uOk));
        Assert.Equal(0x8000_0000u, uOk);
        Assert.Equal(ArithmeticError.Overflow, SafeInteger.TryShiftLeft(3u, 31, out uint uOvf));
        Assert.Equal(0u, uOvf);

        Assert.Equal(ArithmeticError.OutOfRange, SafeInteger.TryShiftRight(8, -1, out int negR));
        Assert.Equal(0, negR);
        Assert.Equal(ArithmeticError.OutOfRange, SafeInteger.TryShiftRight(8, 32, out int wideR));
        Assert.Equal(0, wideR);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryShiftRight(8, 2, out int okR));
        Assert.Equal(2, okR);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryShiftRight(-8, 2, out int okNegR));
        Assert.Equal(-2, okNegR);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryShiftRight(UInt128.One << 127, 127, out UInt128 ok128R));
        Assert.Equal(UInt128.One, ok128R);
        Assert.Equal(ArithmeticError.OutOfRange, SafeInteger.TryShiftRight(UInt128.One, 128, out UInt128 wide128R));
        Assert.Equal(UInt128.Zero, wide128R);
    }

    [Fact]
    public void TryClamp_clamps_in_bounds_and_rejects_inverted_bounds()
    {
        Assert.Equal(ArithmeticError.None, SafeInteger.TryClamp(5, 0, 10, out int mid));
        Assert.Equal(5, mid);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryClamp(-5, 0, 10, out int lo));
        Assert.Equal(0, lo);
        Assert.Equal(ArithmeticError.None, SafeInteger.TryClamp(25, 0, 10, out int hi));
        Assert.Equal(10, hi);
        Assert.Equal(ArithmeticError.OutOfRange, SafeInteger.TryClamp(5, 10, 0, out int inv));
        Assert.Equal(0, inv);
    }

    [Fact]
    public void Divide_and_Negate_honor_all_policies_and_reject_invalid_policy()
    {
        Assert.Equal(ArithmeticError.DivideByZero, SafeInteger.Divide(5, 0, ArithmeticPolicy.Reject).Error);
        Assert.Equal(ArithmeticError.DivideByZero, SafeInteger.Divide(5, 0, ArithmeticPolicy.Saturate).Error);
        Assert.Equal(ArithmeticError.DivideByZero, SafeInteger.Divide(5, 0, ArithmeticPolicy.Wrap).Error);
        Assert.Throws<DivideByZeroException>(() => SafeInteger.Divide(5, 0, ArithmeticPolicy.Throw));

        Assert.Equal(ArithmeticError.Overflow, SafeInteger.Divide(int.MinValue, -1, ArithmeticPolicy.Reject).Error);
        Assert.Equal(int.MaxValue, SafeInteger.Divide(int.MinValue, -1, ArithmeticPolicy.Saturate).Value);
        Assert.Equal(int.MinValue, SafeInteger.Divide(int.MinValue, -1, ArithmeticPolicy.Wrap).Value);
        Assert.Throws<OverflowException>(() => SafeInteger.Divide(int.MinValue, -1, ArithmeticPolicy.Throw));
        Assert.Throws<ArgumentOutOfRangeException>(() => SafeInteger.Divide(10, 2, (ArithmeticPolicy)99));

        Assert.Equal(ArithmeticError.Overflow, SafeInteger.Negate(int.MinValue, ArithmeticPolicy.Reject).Error);
        Assert.Equal(int.MaxValue, SafeInteger.Negate(int.MinValue, ArithmeticPolicy.Saturate).Value);
        Assert.Equal(int.MinValue, SafeInteger.Negate(int.MinValue, ArithmeticPolicy.Wrap).Value);
        Assert.Throws<OverflowException>(() => SafeInteger.Negate(int.MinValue, ArithmeticPolicy.Throw));

        Assert.Equal(ArithmeticError.Underflow, SafeInteger.Negate(5u, ArithmeticPolicy.Reject).Error);
        Assert.Equal(0u, SafeInteger.Negate(5u, ArithmeticPolicy.Saturate).Value);
        Assert.Equal(unchecked((uint)(0u - 5u)), SafeInteger.Negate(5u, ArithmeticPolicy.Wrap).Value);
        Assert.Throws<OverflowException>(() => SafeInteger.Negate(5u, ArithmeticPolicy.Throw));
        Assert.Throws<ArgumentOutOfRangeException>(() => SafeInteger.Negate(5, (ArithmeticPolicy)99));
    }
}
