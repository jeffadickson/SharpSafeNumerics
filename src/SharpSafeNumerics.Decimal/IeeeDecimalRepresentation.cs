// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace SharpSafeNumerics;

/// <summary>IEEE representation, comparison and nonarithmetic decimal operations.</summary>
public static partial class IeeeDecimal<T> where T : struct, IFloatingPointIeee754<T>
{
    // All boundaries validate the carrier before any static generic arithmetic executes.
    private static bool RepresentationValid(IeeeDecimalContext context) => IeeeDecimalCodec<T>.Supported && Valid(context);
    private static IeeeDecimalResult<U> RepresentationResult<U>(U value, IeeeDecimalFlags flags, IeeeDecimalContext context) where U : struct
    {
        var trapped = flags & context.Traps;
        var error = (trapped & IeeeDecimalFlags.Invalid) != 0 ? ArithmeticError.NonFinite : (trapped & IeeeDecimalFlags.DivisionByZero) != 0 ? ArithmeticError.DivideByZero : (trapped & IeeeDecimalFlags.Overflow) != 0 ? ArithmeticError.Overflow : (trapped & IeeeDecimalFlags.Underflow) != 0 ? ArithmeticError.Underflow : ArithmeticError.Inexact;
        return trapped != 0 ? IeeeDecimalResult<U>.Fail(error, flags) : IeeeDecimalResult<U>.Ok(value, flags);
    }
    private static IeeeDecimalResult<U> RepresentationFailure<U>() where U : struct => IeeeDecimalResult<U>.Fail(ArithmeticError.OutOfRange);
    /// <summary>Copies a representation, including signaling state and payload, without signaling.</summary>
    public static IeeeDecimalResult<T> Copy(T value, IeeeDecimalContext context = default) => RepresentationValid(context) ? Finish(value, 0, context) : RepresentationFailure<T>();
    /// <summary>Copies the representation with an inverted sign, without signaling.</summary>
    public static IeeeDecimalResult<T> Negate(T value, IeeeDecimalContext context = default) => RepresentationValid(context) ? SetSign(value, !T.IsNegative(value), context) : RepresentationFailure<T>();
    /// <summary>Copies the representation with a positive sign, without signaling.</summary>
    public static IeeeDecimalResult<T> Abs(T value, IeeeDecimalContext context = default) => SetSign(value, false, context);
    /// <summary>Copies the sign of the second operand onto the first, without signaling.</summary>
    public static IeeeDecimalResult<T> CopySign(T value, T sign, IeeeDecimalContext context = default) => RepresentationValid(context) ? SetSign(value, T.IsNegative(sign), context) : RepresentationFailure<T>();
    private static IeeeDecimalResult<T> SetSign(T value, bool negative, IeeeDecimalContext context)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<T>();
        if (typeof(T) == typeof(Decimal32))
        {
            uint bits = Decimal32.EncodeBinary(Unsafe.As<T, Decimal32>(ref value));
            bits = negative ? bits | (1u << 31) : bits & ~(1u << 31);
            var result = Decimal32.DecodeBinary(bits);
            return Finish(Unsafe.As<Decimal32, T>(ref result), 0, context);
        }
        if (typeof(T) == typeof(Decimal64))
        {
            ulong bits = Decimal64.EncodeBinary(Unsafe.As<T, Decimal64>(ref value));
            bits = negative ? bits | (1UL << 63) : bits & ~(1UL << 63);
            var result = Decimal64.DecodeBinary(bits);
            return Finish(Unsafe.As<Decimal64, T>(ref result), 0, context);
        }
        UInt128 bits128 = Decimal128.EncodeBinary(Unsafe.As<T, Decimal128>(ref value));
        UInt128 sign128 = UInt128.One << 127;
        bits128 = negative ? bits128 | sign128 : bits128 & ~sign128;
        var result128 = Decimal128.DecodeBinary(bits128);
        return Finish(Unsafe.As<Decimal128, T>(ref result128), 0, context);
    }
    /// <summary>Tests whether the BID carrier representation is canonical; never signals.</summary>
    public static IeeeDecimalResult<bool> IsCanonical(T value, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<bool>();
        var canonical = IeeeDecimalCodec<T>.EncodeFast(IeeeDecimalCodec<T>.DecodeFast(value));
        return RepresentationResult(EncodeRaw(value, false) == EncodeRaw(canonical, false), 0, context);
    }

    /// <summary>Returns whether the representation is a signaling NaN; never signals.</summary>
    public static IeeeDecimalResult<bool> IsSignaling(T value, IeeeDecimalContext context = default) => RepresentationValid(context) ? RepresentationResult(IeeeDecimalCodec<T>.DecodeFast(value).Kind == DecimalKind.SignalingNaN, 0, context) : RepresentationFailure<bool>();
    /// <summary>Returns the sign bit, including signs of zeros and NaNs.</summary>
    public static IeeeDecimalResult<bool> IsSignMinus(T value, IeeeDecimalContext context = default) => RepresentationValid(context) ? RepresentationResult(T.IsNegative(value), 0, context) : RepresentationFailure<bool>();
    /// <summary>Classifies as negative infinity (-4), normal (-3), subnormal (-2), zero (-1), positive zero (1), subnormal (2), normal (3), infinity (4), quiet NaN (5), or signaling NaN (6).</summary>
    public static IeeeDecimalResult<int> Class(T value, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<int>();
        var p = IeeeDecimalCodec<T>.DecodeFast(value);
        int c = p.Kind == DecimalKind.SignalingNaN ? 6 : p.Kind == DecimalKind.QuietNaN ? 5 : p.Kind == DecimalKind.Infinity ? 4 : p.Coefficient == 0 ? 1 : DecimalUInt128Math.Digits(p.Coefficient) - 1 + p.Exponent < IeeeDecimalCodec<T>.MinExponent + IeeeDecimalCodec<T>.Precision - 1 ? 2 : 3;
        if (c < 5 && p.Negative) c = -c;
        return RepresentationResult(c, 0, context);
    }
    /// <summary>Compares numerically; returns -1, 0, 1, or 2 for unordered. Only signaling NaNs signal invalid.</summary>
    public static IeeeDecimalResult<int> CompareQuiet(T left, T right, IeeeDecimalContext context = default) => CompareRepresentation(left, right, false, context);
    /// <summary>Compares numerically; returns -1, 0, 1, or 2 for unordered. Every NaN signals invalid.</summary>
    public static IeeeDecimalResult<int> CompareSignaling(T left, T right, IeeeDecimalContext context = default) => CompareRepresentation(left, right, true, context);
    private static IeeeDecimalResult<int> CompareRepresentation(T left, T right, bool signaling, IeeeDecimalContext context)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<int>();
        var a = IeeeDecimalCodec<T>.DecodeFast(left); var b = IeeeDecimalCodec<T>.DecodeFast(right);
        bool nan = a.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN || b.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN;
        bool invalid = nan && (signaling || a.Kind == DecimalKind.SignalingNaN || b.Kind == DecimalKind.SignalingNaN);
        return RepresentationResult(nan ? 2 : left < right ? -1 : left > right ? 1 : 0, invalid ? IeeeDecimalFlags.Invalid : 0, context);
    }
    /// <summary>Tests IEEE totalOrder, including sign, NaN kind and payload, and finite cohorts; never signals.</summary>
    public static IeeeDecimalResult<bool> TotalOrder(T left, T right, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<bool>();
        return RepresentationResult(TotalCompare(left, right) <= 0, 0, context);
    }
    /// <summary>Tests totalOrder after removing both signs; never signals.</summary>
    public static IeeeDecimalResult<bool> TotalOrderMag(T left, T right, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<bool>();
        return TotalOrder(Abs(left).Value, Abs(right).Value, context);
    }
    private static int TotalCompare(T left, T right)
    {
        var a = IeeeDecimalCodec<T>.DecodeFast(left); var b = IeeeDecimalCodec<T>.DecodeFast(right);
        if (a.Negative != b.Negative) return a.Negative ? -1 : 1;
        int direction = a.Negative ? -1 : 1;
        bool an = a.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN, bn = b.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN;
        if (an || bn)
        {
            if (an != bn) return (an ? 1 : -1) * direction;
            int c = (a.Kind == DecimalKind.QuietNaN ? 1 : 0).CompareTo(b.Kind == DecimalKind.QuietNaN ? 1 : 0);
            return (c != 0 ? c : a.Payload.CompareTo(b.Payload)) * direction;
        }
        if (left < right) return -1; if (left > right) return 1;
        return a.Exponent.CompareTo(b.Exponent) * direction;
    }
    /// <summary>Tests equal quantum; two NaNs or two infinities have equal quantum.</summary>
    public static IeeeDecimalResult<bool> SameQuantum(T left, T right, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<bool>();
        var a = IeeeDecimalCodec<T>.DecodeFast(left); var b = IeeeDecimalCodec<T>.DecodeFast(right);
        bool an = a.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN, bn = b.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN;
        return RepresentationResult(an && bn || a.Kind == DecimalKind.Infinity && b.Kind == DecimalKind.Infinity || a.Kind == DecimalKind.Finite && b.Kind == DecimalKind.Finite && a.Exponent == b.Exponent, 0, context);
    }
    /// <summary>Returns the stored finite quantum exponent. Nonfinite inputs have no integer quantum.</summary>
    public static IeeeDecimalResult<int> Quantum(T value, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<int>(); var p = IeeeDecimalCodec<T>.DecodeFast(value);
        return p.Kind == DecimalKind.Finite ? RepresentationResult(p.Exponent, 0, context) : IeeeDecimalResult<int>.Fail(ArithmeticError.NonFinite);
    }
    /// <summary>Returns the next representable value toward positive infinity; NaNs are quieted.</summary>
    public static IeeeDecimalResult<T> NextUp(T value, IeeeDecimalContext context = default) => Adjacent(value, true, context);
    /// <summary>Returns the next representable value toward negative infinity; NaNs are quieted.</summary>
    public static IeeeDecimalResult<T> NextDown(T value, IeeeDecimalContext context = default) => Adjacent(value, false, context);
    private static IeeeDecimalResult<T> Adjacent(T value, bool up, IeeeDecimalContext context)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<T>(); var p = IeeeDecimalCodec<T>.DecodeFast(value);
        if (p.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN) return Finish(IeeeDecimalCodec<T>.EncodeFast(p with { Kind = DecimalKind.QuietNaN }), p.Kind == DecimalKind.SignalingNaN ? IeeeDecimalFlags.Invalid : 0, context);
        return Finish(up ? T.BitIncrement(value) : T.BitDecrement(value), 0, context);
    }
    /// <summary>Scales by an integral power of ten, rounding once under the context.</summary>
    public static IeeeDecimalResult<T> ScaleB(T value, int scale, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<T>(); var p = IeeeDecimalCodec<T>.DecodeFast(value);
        if (p.Kind != DecimalKind.Finite) return AdjacentSpecialFast(p, context);
        // Saturating the exponent outside the format range bounds work without changing rounding.
        long exponent = (long)p.Exponent + scale; int bounded = (int)Math.Clamp(exponent, IeeeDecimalCodec<T>.MinExponent - IeeeDecimalCodec<T>.Precision - 2, IeeeDecimalCodec<T>.MaxExponent + IeeeDecimalCodec<T>.Precision + 2);
        return RoundFast(p.Coefficient, 1, bounded, p.Negative, bounded, context);
    }
    private static IeeeDecimalResult<T> AdjacentSpecialFast(FastParts p, IeeeDecimalContext context) =>
        Finish(IeeeDecimalCodec<T>.EncodeFast(p.Kind == DecimalKind.SignalingNaN ? p with { Kind = DecimalKind.QuietNaN } : p), p.Kind == DecimalKind.SignalingNaN ? IeeeDecimalFlags.Invalid : 0, context);
    /// <summary>Rounds to an integral value in the selected direction without signaling inexact.</summary>
    public static IeeeDecimalResult<T> RoundToIntegral(T value, IeeeDecimalContext context = default) => Integral(value, false, context);
    /// <summary>Rounds to an integral value in the selected direction and signals discarded fractional digits.</summary>
    public static IeeeDecimalResult<T> RoundToIntegralExact(T value, IeeeDecimalContext context = default) => Integral(value, true, context);
    private static IeeeDecimalResult<T> Integral(T value, bool exact, IeeeDecimalContext context)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<T>(); var p = IeeeDecimalCodec<T>.DecodeFast(value);
        if (p.Kind != DecimalKind.Finite) return AdjacentSpecialFast(p, context);
        if (p.Exponent >= 0) return Finish(IeeeDecimalCodec<T>.EncodeFast(p), 0, context);
        int negExp = -p.Exponent;
        UInt128 q;
        bool nonzeroRem;
        bool increment;
        if (negExp > IeeeDecimalCodec<T>.Precision)
        {
            q = 0;
            nonzeroRem = p.Coefficient != 0;
            increment = nonzeroRem && context.Rounding switch
            {
                IeeeDecimalRounding.TowardPositive => !p.Negative,
                IeeeDecimalRounding.TowardNegative => p.Negative,
                _ => false
            };
        }
        else
        {
            UInt128 divisor = DecimalUInt128Math.Pow10[negExp];
            (q, UInt128 remainder) = UInt128.DivRem(p.Coefficient, divisor);
            nonzeroRem = remainder != 0;
            increment = nonzeroRem && IncrementFast(q, remainder, divisor, p.Negative, context.Rounding);
        }
        if (increment) q++;
        return Finish(IeeeDecimalCodec<T>.EncodeFast(p with { Coefficient = q, Exponent = 0 }), exact && nonzeroRem ? IeeeDecimalFlags.Inexact : 0, context);
    }
    /// <summary>Extracts the canonical NaN diagnostic payload; non-NaNs return minus one without signaling.</summary>
    public static IeeeDecimalResult<BigInteger> GetPayload(T value, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<BigInteger>(); var p = IeeeDecimalCodec<T>.DecodeFast(value);
        return RepresentationResult(p.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN ? (BigInteger)p.Payload : -BigInteger.One, 0, context);
    }
    /// <summary>Extracts the canonical NaN diagnostic payload without allocation; non-NaNs return -1 without signaling.</summary>
    public static IeeeDecimalResult<Int128> GetPayloadBits(T value, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<Int128>(); var p = IeeeDecimalCodec<T>.DecodeFast(value);
        return RepresentationResult(p.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN ? (Int128)p.Payload : (Int128)(-1), 0, context);
    }
    /// <summary>Creates a positive NaN with a canonical diagnostic payload, without signaling.</summary>
    public static IeeeDecimalResult<T> CreateNaN(BigInteger payload, bool signaling = false, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context) || payload < 0 || payload >= (BigInteger)DecimalUInt128Math.Pow10[IeeeDecimalCodec<T>.Precision - 1]) return RepresentationFailure<T>();
        return Finish(IeeeDecimalCodec<T>.EncodeFast(new(false, 0, 0, signaling ? DecimalKind.SignalingNaN : DecimalKind.QuietNaN, (UInt128)payload)), 0, context);
    }
    /// <summary>Creates a positive NaN with a canonical diagnostic payload without allocation and without signaling.</summary>
    public static IeeeDecimalResult<T> CreateNaNBits(UInt128 payload, bool signaling = false, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context) || payload >= DecimalUInt128Math.Pow10[IeeeDecimalCodec<T>.Precision - 1]) return RepresentationFailure<T>();
        return Finish(IeeeDecimalCodec<T>.EncodeFast(new(false, 0, 0, signaling ? DecimalKind.SignalingNaN : DecimalKind.QuietNaN, payload)), 0, context);
    }
    /// <summary>Creates a quiet NaN from an admissible nonnegative integral payload operand; otherwise returns positive zero without signaling.</summary>
    public static IeeeDecimalResult<T> SetPayload(T payload) => PayloadOperand(payload, false, default);
    /// <summary>Creates a quiet NaN under an explicit context; an inadmissible operand returns positive zero without signaling.</summary>
    public static IeeeDecimalResult<T> SetPayload(T payload, IeeeDecimalContext context) => PayloadOperand(payload, false, context);
    /// <summary>Creates a signaling NaN from an admissible nonnegative integral payload operand; otherwise returns positive zero without signaling.</summary>
    public static IeeeDecimalResult<T> SetPayloadSignaling(T payload) => PayloadOperand(payload, true, default);
    /// <summary>Creates a signaling NaN from a source-format operand under an explicit context, without signaling.</summary>
    public static IeeeDecimalResult<T> SetPayloadSignaling(T payload, IeeeDecimalContext context) => PayloadOperand(payload, true, context);
    /// <summary>Creates a quiet NaN from an exact built-in integer payload operand; inadmissible payloads return positive zero.</summary>
    public static IeeeDecimalResult<T> SetPayload<TInteger>(TInteger payload) where TInteger : struct, IBinaryInteger<TInteger> => IntegerPayload(payload, false, default);
    /// <summary>Creates a quiet NaN from an exact integer payload under an explicit context.</summary>
    public static IeeeDecimalResult<T> SetPayload<TInteger>(TInteger payload, IeeeDecimalContext context) where TInteger : struct, IBinaryInteger<TInteger> => IntegerPayload(payload, false, context);
    /// <summary>Creates a signaling NaN from an exact built-in integer payload operand without raising Invalid.</summary>
    public static IeeeDecimalResult<T> SetPayloadSignaling<TInteger>(TInteger payload) where TInteger : struct, IBinaryInteger<TInteger> => IntegerPayload(payload, true, default);
    /// <summary>Creates a signaling NaN from an exact integer payload under an explicit context.</summary>
    public static IeeeDecimalResult<T> SetPayloadSignaling<TInteger>(TInteger payload, IeeeDecimalContext context) where TInteger : struct, IBinaryInteger<TInteger> => IntegerPayload(payload, true, context);
    private static IeeeDecimalResult<T> IntegerPayload<TInteger>(TInteger payload, bool signaling, IeeeDecimalContext context) where TInteger : struct, IBinaryInteger<TInteger>
    {
        if (!Valid(context) || !ConversionIntegerSupported<TInteger>()) return RepresentationFailure<T>();
        if (SafeInteger.TryConvert<TInteger, UInt128>(payload, out UInt128 bits) != ArithmeticError.None || bits >= DecimalUInt128Math.Pow10[IeeeDecimalCodec<T>.Precision - 1])
            return Finish(IeeeDecimalCodec<T>.EncodeFast(new(false, 0, 0)), 0, context);
        return CreateNaNBits(bits, signaling, context);
    }
    private static IeeeDecimalResult<T> PayloadOperand(T payload, bool signaling, IeeeDecimalContext context)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<T>();
        var p = IeeeDecimalCodec<T>.DecodeFast(payload);
        if (!TryFastIntegerPayload(p, out UInt128 integer))
            return Finish(IeeeDecimalCodec<T>.EncodeFast(new(false, 0, 0)), 0, context);
        return CreateNaNBits(integer, signaling, context);
    }
    private static bool TryFastIntegerPayload(FastParts p, out UInt128 payload)
    {
        payload = 0;
        if (p.Kind != DecimalKind.Finite || (p.Negative && p.Coefficient != 0)) return false;
        if (p.Coefficient == 0) return true;
        int maxDigits = IeeeDecimalCodec<T>.Precision - 1;
        UInt128 maxPayload = DecimalUInt128Math.Pow10[maxDigits];
        if (p.Exponent >= 0)
        {
            if (p.Exponent >= maxDigits) return false;
            UInt128 scale = DecimalUInt128Math.Pow10[p.Exponent];
            if (p.Coefficient > (maxPayload - 1) / scale) return false;
            payload = p.Coefficient * scale;
            return true;
        }
        int negExp = -p.Exponent;
        if (negExp >= IeeeDecimalCodec<T>.Precision) return false;
        UInt128 div = DecimalUInt128Math.Pow10[negExp];
        (UInt128 q, UInt128 r) = UInt128.DivRem(p.Coefficient, div);
        if (r != 0 || q >= maxPayload) return false;
        payload = q;
        return true;
    }
    /// <summary>Returns the unsigned binary-integer decimal interchange encoding.</summary>
    public static IeeeDecimalResult<BigInteger> EncodeBinary(T value, IeeeDecimalContext context = default) => EncodeInterchange(value, false, context);
    /// <summary>Returns the unsigned densely-packed decimal interchange encoding.</summary>
    public static IeeeDecimalResult<BigInteger> EncodeDecimal(T value, IeeeDecimalContext context = default) => EncodeInterchange(value, true, context);
    /// <summary>Returns the unsigned binary-integer decimal interchange encoding as <see cref="UInt128"/> without allocation.</summary>
    public static IeeeDecimalResult<UInt128> EncodeBinaryBits(T value, IeeeDecimalContext context = default) =>
        RepresentationValid(context) ? RepresentationResult(EncodeRaw(value, false), 0, context) : RepresentationFailure<UInt128>();
    /// <summary>Returns the unsigned densely-packed decimal interchange encoding as <see cref="UInt128"/> without allocation.</summary>
    public static IeeeDecimalResult<UInt128> EncodeDecimalBits(T value, IeeeDecimalContext context = default) =>
        RepresentationValid(context) ? RepresentationResult(EncodeRaw(value, true), 0, context) : RepresentationFailure<UInt128>();
    private static UInt128 EncodeRaw(T value, bool dpd)
    {
        if (typeof(T) == typeof(Decimal32))
            return dpd ? Decimal32.EncodeDecimal(Unsafe.As<T, Decimal32>(ref value)) : Decimal32.EncodeBinary(Unsafe.As<T, Decimal32>(ref value));
        if (typeof(T) == typeof(Decimal64))
            return dpd ? Decimal64.EncodeDecimal(Unsafe.As<T, Decimal64>(ref value)) : Decimal64.EncodeBinary(Unsafe.As<T, Decimal64>(ref value));
        return dpd ? Decimal128.EncodeDecimal(Unsafe.As<T, Decimal128>(ref value)) : Decimal128.EncodeBinary(Unsafe.As<T, Decimal128>(ref value));
    }
    private static IeeeDecimalResult<BigInteger> EncodeInterchange(T value, bool dpd, IeeeDecimalContext context)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<BigInteger>();
        return RepresentationResult((BigInteger)EncodeRaw(value, dpd), 0, context);
    }
    /// <summary>Decodes an unsigned binary-integer decimal encoding, preserving special values.</summary>
    public static IeeeDecimalResult<T> DecodeBinary(BigInteger encoding, IeeeDecimalContext context = default) => DecodeInterchange(encoding, false, context);
    /// <summary>Decodes an unsigned densely-packed decimal encoding, preserving special values.</summary>
    public static IeeeDecimalResult<T> DecodeDecimal(BigInteger encoding, IeeeDecimalContext context = default) => DecodeInterchange(encoding, true, context);
    /// <summary>Decodes an unsigned binary-integer decimal encoding from <see cref="UInt128"/> without allocation, preserving special values.</summary>
    public static IeeeDecimalResult<T> DecodeBinaryBits(UInt128 encoding, IeeeDecimalContext context = default) => DecodeInterchangeBits(encoding, false, context);
    /// <summary>Decodes an unsigned densely-packed decimal encoding from <see cref="UInt128"/> without allocation, preserving special values.</summary>
    public static IeeeDecimalResult<T> DecodeDecimalBits(UInt128 encoding, IeeeDecimalContext context = default) => DecodeInterchangeBits(encoding, true, context);
    private static IeeeDecimalResult<T> DecodeInterchangeBits(UInt128 encoding, bool dpd, IeeeDecimalContext context)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<T>();
        if (typeof(T) == typeof(Decimal32))
        {
            if (encoding > uint.MaxValue) return RepresentationFailure<T>();
            var result32 = dpd ? Decimal32.DecodeDecimal((uint)encoding) : Decimal32.DecodeBinary((uint)encoding);
            return Finish(Unsafe.As<Decimal32, T>(ref result32), 0, context);
        }
        if (typeof(T) == typeof(Decimal64))
        {
            if (encoding > ulong.MaxValue) return RepresentationFailure<T>();
            var result64 = dpd ? Decimal64.DecodeDecimal((ulong)encoding) : Decimal64.DecodeBinary((ulong)encoding);
            return Finish(Unsafe.As<Decimal64, T>(ref result64), 0, context);
        }
        var result128 = dpd ? Decimal128.DecodeDecimal(encoding) : Decimal128.DecodeBinary(encoding);
        return Finish(Unsafe.As<Decimal128, T>(ref result128), 0, context);
    }
    private static IeeeDecimalResult<T> DecodeInterchange(BigInteger encoding, bool dpd, IeeeDecimalContext context)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<T>();
        int bits = typeof(T) == typeof(Decimal32) ? 32 : typeof(T) == typeof(Decimal64) ? 64 : 128;
        if (encoding < 0 || encoding >= BigInteger.One << bits) return RepresentationFailure<T>();
        return DecodeInterchangeBits((UInt128)encoding, dpd, context);
    }
    /// <summary>Parses invariant decimal syntax, Infinity, NaN or sNaN with optional diagnostic digits, rounding once under the context. Whitespace and grouping are rejected.</summary>
    public static IeeeDecimalResult<T> Parse(ReadOnlySpan<char> text, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context) || text.IsEmpty) return RepresentationFailure<T>();
        bool negative = text[0] == '-'; if (text[0] is '-' or '+') text = text[1..]; if (text.IsEmpty) return RepresentationFailure<T>();
        if (text.SequenceEqual("Infinity")) return Finish(IeeeDecimalCodec<T>.EncodeFast(new(negative, 0, 0, DecimalKind.Infinity)), 0, context);
        bool signaling = text.StartsWith("sNaN", StringComparison.Ordinal); bool nan = signaling || text.StartsWith("NaN", StringComparison.Ordinal);
        if (nan)
        {
            var digits = text[(signaling ? 4 : 3)..];
            UInt128 maxPayload = DecimalUInt128Math.Pow10[IeeeDecimalCodec<T>.Precision - 1];
            UInt128 payload = 0;
            bool overflow = false;
            foreach (char c in digits)
            {
                if (c < '0' || c > '9') return RepresentationFailure<T>();
                if (!overflow)
                {
                    uint d = (uint)(c - '0');
                    if (payload > (maxPayload - 1 - d) / 10) overflow = true;
                    else payload = payload * 10 + d;
                }
            }
            if (overflow) return RepresentationFailure<T>();
            var result = CreateNaNBits(payload, signaling, context);
            return result.IsSuccess ? SetSign(result.Value, negative, context) : result;
        }
        UInt128 coeffFast = 0;
        int sigDigits = 0;
        bool useBig = false;
        int fractional = 0; bool point = false, any = false; int index = 0;
        for (; index < text.Length && text[index] is not ('e' or 'E'); index++)
        {
            char c = text[index]; if (c == '.' && !point) { point = true; continue; }
            if (c < '0' || c > '9') return RepresentationFailure<T>();
            any = true;
            if (point) fractional++;
            uint digit = (uint)(c - '0');
            if (!useBig)
            {
                if (sigDigits > 0 || digit != 0)
                {
                    if (sigDigits < 38)
                    {
                        coeffFast = coeffFast * 10 + digit;
                        sigDigits++;
                    }
                    else
                    {
                        useBig = true;
                    }
                }
            }
        }
        if (!any) return RepresentationFailure<T>();
        long exponent = 0;
        if (index < text.Length)
        {
            var exp = text[(index + 1)..]; if (exp.IsEmpty) return RepresentationFailure<T>();
            bool exponentNegative = exp[0] == '-'; if (exp[0] is '-' or '+') exp = exp[1..]; if (exp.IsEmpty) return RepresentationFailure<T>();
            // Validate even after saturation. Integer parsing accepts trailing
            // NULs and rejects syntactically valid very-large exponents. The
            // bound exceeds every possible span-length adjustment, preserving
            // the destination rounding decision without unbounded exponent work.
            const long limit = long.MaxValue / 4;
            foreach (char c in exp) { if (c < '0' || c > '9') return RepresentationFailure<T>(); exponent = exponent > (limit - (c - '0')) / 10 ? limit : exponent * 10 + c - '0'; }
            if (exponentNegative) exponent = -exponent;
        }
        long effective = exponent - fractional;
        if (!useBig)
        {
            int coeffLen = Math.Max(1, sigDigits);
            int boundedFast = (int)Math.Clamp(effective, (long)IeeeDecimalCodec<T>.MinExponent - coeffLen - 2, IeeeDecimalCodec<T>.MaxExponent + IeeeDecimalCodec<T>.Precision + 2);
            return RoundWide(coeffFast, UInt256.One, boundedFast, negative, boundedFast, context);
        }
        BigInteger coefficient = 0;
        for (int i = 0; i < index; i++)
        {
            char c = text[i];
            if (c != '.') coefficient = coefficient * 10 + (c - '0');
        }
        // Exponents beyond the representable envelope share the same overflow/underflow result.
        int bounded = (int)Math.Clamp(effective, (long)IeeeDecimalCodec<T>.MinExponent - coefficient.ToString(CultureInfo.InvariantCulture).Length - 2, IeeeDecimalCodec<T>.MaxExponent + IeeeDecimalCodec<T>.Precision + 2);
        return Round(coefficient, BigInteger.One, bounded, negative, bounded, context);
    }
    /// <summary>Parses invariant UTF-8 decimal syntax, Infinity, NaN or sNaN with optional diagnostic digits, rounding once under the context without heap allocation for typical inputs.</summary>
    public static IeeeDecimalResult<T> ParseUtf8(ReadOnlySpan<byte> utf8Text, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context) || utf8Text.IsEmpty) return RepresentationFailure<T>();
        if (utf8Text.Length <= 128)
        {
            Span<char> chars = stackalloc char[utf8Text.Length];
            for (int i = 0; i < utf8Text.Length; i++)
            {
                byte b = utf8Text[i];
                if (b >= 0x80) return RepresentationFailure<T>();
                chars[i] = (char)b;
            }
            return Parse(chars, context);
        }
        char[] rented = new char[utf8Text.Length];
        for (int i = 0; i < utf8Text.Length; i++)
        {
            byte b = utf8Text[i];
            if (b >= 0x80) return RepresentationFailure<T>();
            rented[i] = (char)b;
        }
        return Parse(rented, context);
    }
    /// <summary>Writes invariant exact coefficient/exponent syntax, including signed zeros, NaN signaling state and payload, directly into the span without heap allocation. Returns characters written or a typed failure when the destination is too short.</summary>
    public static IeeeDecimalResult<int> Format(T value, Span<char> destination, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<int>();
        var p = IeeeDecimalCodec<T>.DecodeFast(value);
        // Format into a bounded stack buffer first so a short destination stays untouched on failure.
        Span<char> scratch = stackalloc char[64];
        int pos = FormatIntoChars(p, scratch);
        if (!scratch[..pos].TryCopyTo(destination)) return RepresentationFailure<int>();
        return RepresentationResult(pos, 0, context);
    }
    /// <summary>Writes invariant exact coefficient/exponent UTF-8 syntax, including signed zeros, NaN signaling state and payload, directly into the byte span without heap allocation.</summary>
    public static IeeeDecimalResult<int> FormatUtf8(T value, Span<byte> destination, IeeeDecimalContext context = default)
    {
        if (!RepresentationValid(context)) return RepresentationFailure<int>();
        var p = IeeeDecimalCodec<T>.DecodeFast(value);
        Span<char> scratch = stackalloc char[64];
        int pos = FormatIntoChars(p, scratch);
        if (destination.Length < pos) return RepresentationFailure<int>();
        for (int i = 0; i < pos; i++) destination[i] = (byte)scratch[i];
        return RepresentationResult(pos, 0, context);
    }
    private static int FormatIntoChars(FastParts p, Span<char> scratch)
    {
        int pos = 0;
        if (p.Negative) scratch[pos++] = '-';
        switch (p.Kind)
        {
            case DecimalKind.Infinity:
                "Infinity".AsSpan().CopyTo(scratch[pos..]);
                pos += 8;
                break;
            case DecimalKind.SignalingNaN:
                "sNaN".AsSpan().CopyTo(scratch[pos..]);
                pos += 4;
                p.Payload.TryFormat(scratch[pos..], out int snWritten, default, CultureInfo.InvariantCulture);
                pos += snWritten;
                break;
            case DecimalKind.QuietNaN:
                "NaN".AsSpan().CopyTo(scratch[pos..]);
                pos += 3;
                p.Payload.TryFormat(scratch[pos..], out int qnWritten, default, CultureInfo.InvariantCulture);
                pos += qnWritten;
                break;
            default:
                p.Coefficient.TryFormat(scratch[pos..], out int coeffWritten, default, CultureInfo.InvariantCulture);
                pos += coeffWritten;
                scratch[pos++] = 'E';
                p.Exponent.TryFormat(scratch[pos..], out int expWritten, default, CultureInfo.InvariantCulture);
                pos += expWritten;
                break;
        }
        return pos;
    }
}





