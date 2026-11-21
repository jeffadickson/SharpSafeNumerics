// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Numerics;
using System.Runtime.CompilerServices;

namespace SharpSafeNumerics;

/// <summary>Classifies the representation categories carried by an IEEE decimal value.</summary>
internal enum DecimalKind { Finite, Infinity, QuietNaN, SignalingNaN }

/// <summary>
/// Holds a decoded decimal representation. Finite values denote
/// <c>(Negative ? -1 : 1) * Coefficient * 10^Exponent</c>; NaNs use <see cref="Payload"/>.
/// </summary>
internal readonly record struct DecimalParts(
    bool Negative,
    BigInteger Coefficient,
    int Exponent,
    DecimalKind Kind = DecimalKind.Finite,
    BigInteger Payload = default);

/// <summary>
/// Allocation-free decoded IEEE decimal representation backed by <see cref="UInt128"/>.
/// Covers all three IEEE 754 decimal interchange formats (Decimal32, Decimal64, Decimal128).
/// </summary>
internal readonly record struct FastParts(
    bool Negative,
    UInt128 Coefficient,
    int Exponent,
    DecimalKind Kind = DecimalKind.Finite,
    UInt128 Payload = default);

/// <summary>Zero-allocation base-10 helpers over <see cref="UInt128"/>.</summary>
internal static class DecimalUInt128Math
{
    /// <summary>Exact powers of ten from 10^0 through 10^38.</summary>
    internal static readonly UInt128[] Pow10 = BuildPow10();

    private static UInt128[] BuildPow10()
    {
        var table = new UInt128[39];
        table[0] = 1;
        for (int i = 1; i < table.Length; i++) table[i] = table[i - 1] * 10;
        return table;
    }

    /// <summary>Counts decimal digits of a nonnegative UInt128 value (0 returns 1) without allocation.</summary>
    internal static int Digits(UInt128 value)
    {
        int lo = 1, hi = 38;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (value < Pow10[mid]) hi = mid - 1;
            else lo = mid + 1;
        }
        return lo;
    }
}

/// <summary>
/// Encodes and decodes .NET decimal carriers through their unsigned
/// binary-integer-decimal (BID) interchange representations.
/// </summary>
/// <remarks>
/// Text conversion is unsuitable here because it loses finite cohorts as well
/// as NaN signaling state and diagnostic payload bits.
/// </remarks>
internal static class IeeeDecimalCodec<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Whether <typeparamref name="T"/> is a supported decimal carrier.</summary>
    internal static bool Supported => typeof(T) == typeof(Decimal32) || typeof(T) == typeof(Decimal64) || typeof(T) == typeof(Decimal128);

    /// <summary>Maximum significant decimal digits in the selected format.</summary>
    internal static int Precision => typeof(T) == typeof(Decimal32) ? 7 : typeof(T) == typeof(Decimal64) ? 16 : 34;

    /// <summary>Minimum unbiased quantum exponent in the selected format.</summary>
    internal static int MinExponent => typeof(T) == typeof(Decimal32) ? -101 : typeof(T) == typeof(Decimal64) ? -398 : -6176;

    /// <summary>Maximum unbiased quantum exponent in the selected format.</summary>
    internal static int MaxExponent => typeof(T) == typeof(Decimal32) ? 90 : typeof(T) == typeof(Decimal64) ? 369 : 6111;

    private static int Width => typeof(T) == typeof(Decimal32) ? 32 : typeof(T) == typeof(Decimal64) ? 64 : 128;
    private static int PayloadBits => typeof(T) == typeof(Decimal32) ? 20 : typeof(T) == typeof(Decimal64) ? 50 : 110;
    private static int ExponentBits => typeof(T) == typeof(Decimal32) ? 8 : typeof(T) == typeof(Decimal64) ? 10 : 14;

    /// <summary>Allocation-free BID decode into <see cref="FastParts"/> for Decimal32, Decimal64, and Decimal128.</summary>
    internal static FastParts DecodeFast(T value)
    {
        UInt128 bits = typeof(T) == typeof(Decimal32)
            ? Decimal32.EncodeBinary(Unsafe.As<T, Decimal32>(ref value))
            : typeof(T) == typeof(Decimal64)
                ? Decimal64.EncodeBinary(Unsafe.As<T, Decimal64>(ref value))
                : Decimal128.EncodeBinary(Unsafe.As<T, Decimal128>(ref value));
        int width = Width;
        int coefficientBits = width - ExponentBits - 1;
        bool negative = ((bits >> (width - 1)) & 1) != 0;

        int combination = (int)((bits >> (width - 6)) & 31);
        if (combination >= 30)
        {
            var kind = combination == 30
                ? DecimalKind.Infinity
                : ((bits >> (width - 7)) & 1) == 0 ? DecimalKind.QuietNaN : DecimalKind.SignalingNaN;
            UInt128 payloadMask = (UInt128.One << PayloadBits) - 1;
            UInt128 payload = bits & payloadMask;
            if (payload >= DecimalUInt128Math.Pow10[Precision - 1]) payload = 0;
            return new(negative, 0, 0, kind, payload);
        }

        bool steering = ((bits >> (width - 3)) & 3) == 3;
        UInt128 coefficient = steering
            ? (bits & ((UInt128.One << (coefficientBits - 2)) - 1)) + (UInt128.One << coefficientBits)
            : bits & ((UInt128.One << coefficientBits) - 1);
        int exponent = (int)((bits >> (steering ? coefficientBits - 2 : coefficientBits)) & ((1u << ExponentBits) - 1)) + MinExponent;

        if (coefficient >= DecimalUInt128Math.Pow10[Precision])
            coefficient = 0;
        return new(negative, coefficient, exponent);
    }

    /// <summary>Allocation-free BID encode from <see cref="FastParts"/> for Decimal32, Decimal64, and Decimal128.</summary>
    internal static T EncodeFast(FastParts value)
    {
        int width = Width;
        int coefficientBits = width - ExponentBits - 1;
        UInt128 bits = value.Negative ? UInt128.One << (width - 1) : 0;

        if (value.Kind != DecimalKind.Finite)
        {
            bits |= (UInt128)(value.Kind == DecimalKind.Infinity ? 30u : 31u) << (width - 6);
            if (value.Kind == DecimalKind.SignalingNaN)
                bits |= UInt128.One << (width - 7);
            if (value.Kind != DecimalKind.Infinity && value.Payload < DecimalUInt128Math.Pow10[Precision - 1])
                bits |= value.Payload;
        }
        else
        {
            uint biasedExponent = (uint)(value.Exponent - MinExponent);
            if (value.Coefficient < (UInt128.One << coefficientBits))
            {
                bits |= ((UInt128)biasedExponent << coefficientBits) | value.Coefficient;
            }
            else
            {
                bits |= ((UInt128)3u << (width - 3)) |
                    ((UInt128)biasedExponent << (coefficientBits - 2)) |
                    (value.Coefficient & ((UInt128.One << (coefficientBits - 2)) - 1));
            }
        }

        if (typeof(T) == typeof(Decimal32))
        {
            var result = Decimal32.DecodeBinary((uint)bits);
            return Unsafe.As<Decimal32, T>(ref result);
        }
        if (typeof(T) == typeof(Decimal64))
        {
            var result = Decimal64.DecodeBinary((ulong)bits);
            return Unsafe.As<Decimal64, T>(ref result);
        }
        var decimal128 = Decimal128.DecodeBinary(bits);
        return Unsafe.As<Decimal128, T>(ref decimal128);
    }

    /// <summary>Decodes sign, coefficient, quantum exponent, and special-value metadata.</summary>
    internal static DecimalParts Decode(T value)
    {
        var fast = DecodeFast(value);
        return new(fast.Negative, fast.Coefficient, fast.Exponent, fast.Kind, fast.Payload);
    }

    /// <summary>Encodes decoded parts into the exact BID carrier representation.</summary>
    internal static T Encode(DecimalParts value)
    {
        UInt128 coeff = value.Kind == DecimalKind.Finite ? (UInt128)value.Coefficient : 0;
        UInt128 payload = value.Kind is DecimalKind.QuietNaN or DecimalKind.SignalingNaN &&
            value.Payload >= 0 && value.Payload < DecimalUInt128Math.Pow10[Precision - 1]
            ? (UInt128)value.Payload
            : 0;
        return EncodeFast(new(value.Negative, coeff, value.Exponent, value.Kind, payload));
    }
}
