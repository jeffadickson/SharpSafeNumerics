// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SharpSafeNumerics;

/// <summary>A signed Q32.32 value whose exact value is <see cref="RawValue"/> divided by 2^32. Default is zero.</summary>
[JsonConverter(typeof(Fixed64JsonConverter))]
public readonly struct Fixed64 : IEquatable<Fixed64>, IComparable<Fixed64>, ISpanFormattable, ISpanParsable<Fixed64>, IUtf8SpanFormattable, IUtf8SpanParsable<Fixed64>
{
    /// <summary>Exact width in bytes of a binary-serialized <see cref="Fixed64"/> value.</summary>
    public const int SerializationWidth = sizeof(long);

    // Exact powers of 5 from 5^0 through 5^32 (5^32 < 2.33e22 << UInt128.MaxValue).
    private static readonly UInt128[] Pow5 = BuildPow5();

    private static UInt128[] BuildPow5()
    {
        var table = new UInt128[33];
        table[0] = 1;
        for (int i = 1; i < table.Length; i++) table[i] = table[i - 1] * 5;
        return table;
    }

    /// <summary>The signed scaled integer representation; no floating-point conversion is performed.</summary>
    public long RawValue { get; }
    private Fixed64(long rawValue) => RawValue = rawValue;
    /// <summary>Construct from the exact signed scaled representation. Every raw bit pattern is valid.</summary>
    public static Fixed64 FromRaw(long rawValue) => new(rawValue);
    /// <summary>Compare exact raw representations.</summary>
    public bool Equals(Fixed64 other) => RawValue == other.RawValue;
    /// <summary>Compare another object to this value.</summary>
    public override bool Equals(object? obj) => obj is Fixed64 other && Equals(other);
    /// <summary>Hash the exact scaled representation.</summary>
    public override int GetHashCode() => RawValue.GetHashCode();
    /// <summary>Orders values by their exact scaled signed integer representation.</summary>
    public int CompareTo(Fixed64 other) => RawValue.CompareTo(other.RawValue);
    /// <summary>Tests exact equality.</summary>
    public static bool operator ==(Fixed64 left, Fixed64 right) => left.RawValue == right.RawValue;
    /// <summary>Tests exact inequality.</summary>
    public static bool operator !=(Fixed64 left, Fixed64 right) => left.RawValue != right.RawValue;
    /// <summary>Tests whether the left value is strictly less than the right value.</summary>
    public static bool operator <(Fixed64 left, Fixed64 right) => left.RawValue < right.RawValue;
    /// <summary>Tests whether the left value is strictly greater than the right value.</summary>
    public static bool operator >(Fixed64 left, Fixed64 right) => left.RawValue > right.RawValue;
    /// <summary>Tests whether the left value is less than or equal to the right value.</summary>
    public static bool operator <=(Fixed64 left, Fixed64 right) => left.RawValue <= right.RawValue;
    /// <summary>Tests whether the left value is greater than or equal to the right value.</summary>
    public static bool operator >=(Fixed64 left, Fixed64 right) => left.RawValue >= right.RawValue;

    /// <summary>Formats the exact terminating decimal value using invariant formatting without floating-point conversion.</summary>
    public override string ToString()
    {
        Span<char> buffer = stackalloc char[45];
        TryFormat(buffer, out int written);
        return new string(buffer[..written]);
    }

    /// <summary>Formats the exact terminating decimal value into the destination span without heap allocation.</summary>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        long raw = RawValue;
        if (raw == 0)
        {
            if (destination.Length < 1) { charsWritten = 0; return false; }
            destination[0] = '0';
            charsWritten = 1;
            return true;
        }

        bool negative = raw < 0;
        ulong magnitude = negative ? unchecked((ulong)(-raw)) : (ulong)raw;
        uint intPart = (uint)(magnitude >> 32);
        uint fracPart = (uint)magnitude;

        int pos = 0;
        if (negative)
        {
            if (destination.Length < 1) { charsWritten = 0; return false; }
            destination[pos++] = '-';
        }

        if (!intPart.TryFormat(destination[pos..], out int intChars, default, CultureInfo.InvariantCulture))
        {
            charsWritten = 0;
            return false;
        }
        pos += intChars;

        if (fracPart == 0)
        {
            charsWritten = pos;
            return true;
        }

        int trailingZeros = BitOperations.TrailingZeroCount(fracPart);
        int fracDigits = 32 - trailingZeros;
        if (destination.Length - pos < 1 + fracDigits)
        {
            charsWritten = 0;
            return false;
        }

        destination[pos++] = '.';
        uint oddPart = fracPart >> trailingZeros;
        UInt128 scaled = (UInt128)oddPart * Pow5[fracDigits];

        Span<char> fracBuffer = stackalloc char[32];
        scaled.TryFormat(fracBuffer, out int scaledChars, default, CultureInfo.InvariantCulture);
        int leadingZeros = fracDigits - scaledChars;
        for (int i = 0; i < leadingZeros; i++) destination[pos++] = '0';
        fracBuffer[..scaledChars].CopyTo(destination[pos..]);
        pos += scaledChars;

        charsWritten = pos;
        return true;
    }

    /// <summary>Parses an exact invariant decimal representation into a Q32.32 value without rounding.</summary>
    public static bool TryParse(ReadOnlySpan<char> s, out Fixed64 result)
    {
        var parsed = SafeFixed.Parse(s, FixedRounding.Exact);
        return parsed.TryGetValue(out result);
    }

    /// <summary>Decodes an exact 8-byte binary representation using the specified endianness.</summary>
    public static bool TryRead(ReadOnlySpan<byte> source, IntegerEndianness endianness, out Fixed64 value)
    {
        if (source.Length == SerializationWidth)
        {
            if (endianness == IntegerEndianness.LittleEndian)
            {
                value = FromRaw(BinaryPrimitives.ReadInt64LittleEndian(source));
                return true;
            }
            if (endianness == IntegerEndianness.BigEndian)
            {
                value = FromRaw(BinaryPrimitives.ReadInt64BigEndian(source));
                return true;
            }
        }
        value = default;
        return false;
    }

    /// <summary>Writes the 8-byte binary representation using the specified endianness.</summary>
    public bool TryWrite(Span<byte> destination, IntegerEndianness endianness, out int bytesWritten)
    {
        if (destination.Length >= SerializationWidth)
        {
            if (endianness == IntegerEndianness.LittleEndian)
            {
                BinaryPrimitives.WriteInt64LittleEndian(destination, RawValue);
                bytesWritten = SerializationWidth;
                return true;
            }
            if (endianness == IntegerEndianness.BigEndian)
            {
                BinaryPrimitives.WriteInt64BigEndian(destination, RawValue);
                bytesWritten = SerializationWidth;
                return true;
            }
        }
        bytesWritten = 0;
        return false;
    }

    bool ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        TryFormat(destination, out charsWritten);

    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) => ToString();

    static Fixed64 ISpanParsable<Fixed64>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) =>
        TryParse(s, out var result) ? result : throw new FormatException("Input is not an exact Q32.32 fixed-point value.");

    static bool ISpanParsable<Fixed64>.TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Fixed64 result) =>
        TryParse(s, out result);

    static Fixed64 IParsable<Fixed64>.Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return TryParse(s.AsSpan(), out var result)
            ? result
            : throw new FormatException("Input is not an exact Q32.32 fixed-point value.");
    }

    static bool IParsable<Fixed64>.TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Fixed64 result)
    {
        if (s is null) { result = default; return false; }
        return TryParse(s.AsSpan(), out result);
    }

    /// <summary>Formats the exact terminating decimal value into a UTF-8 byte span without heap allocation.</summary>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten)
    {
        Span<char> chars = stackalloc char[45];
        if (!TryFormat(chars, out int charCount) || utf8Destination.Length < charCount)
        {
            bytesWritten = 0;
            return false;
        }
        for (int i = 0; i < charCount; i++) utf8Destination[i] = (byte)chars[i];
        bytesWritten = charCount;
        return true;
    }

    /// <summary>Parses an exact invariant UTF-8 decimal representation into a Q32.32 value without rounding or heap allocation.</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8Text, out Fixed64 result)
    {
        if (utf8Text.IsEmpty || utf8Text.Length > 128)
        {
            result = default;
            return false;
        }
        Span<char> chars = stackalloc char[utf8Text.Length];
        for (int i = 0; i < utf8Text.Length; i++)
        {
            byte b = utf8Text[i];
            if (b >= 0x80) { result = default; return false; }
            chars[i] = (char)b;
        }
        return TryParse(chars, out result);
    }

    bool IUtf8SpanFormattable.TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        TryFormat(utf8Destination, out bytesWritten);

    static Fixed64 IUtf8SpanParsable<Fixed64>.Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider) =>
        TryParse(utf8Text, out var result) ? result : throw new FormatException("Input is not an exact Q32.32 fixed-point value.");

    static bool IUtf8SpanParsable<Fixed64>.TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out Fixed64 result) =>
        TryParse(utf8Text, out result);

    /// <summary>Explicitly converts this Q32.32 value to a <see cref="double"/> (exact for values with at most 53 significant bits).</summary>
    public static explicit operator double(Fixed64 value) => SafeFixed.ToDouble(value);

    /// <summary>Explicitly converts this Q32.32 value to a <see cref="decimal"/> using <see cref="FixedRounding.ToEven"/> when more than 28 significant digits are present.</summary>
    public static explicit operator decimal(Fixed64 value) => SafeFixed.ToDecimal(value, FixedRounding.ToEven).Value;

    /// <summary>Explicitly truncates this Q32.32 value toward zero to a signed 64-bit integer.</summary>
    public static explicit operator long(Fixed64 value) => SafeFixed.ToInt64(value, FixedRounding.ToZero).Value;

    internal static UInt128 GetPow5(int exponent) => Pow5[exponent];
}

/// <summary>
/// AOT-safe <see cref="System.Text.Json"/> converter for <see cref="Fixed64"/>.
/// Serializes exact terminating decimal strings (preserving up to 32 fractional digits without binary floating-point drift)
/// and reads both JSON strings and JSON numbers.
/// </summary>
public sealed class Fixed64JsonConverter : JsonConverter<Fixed64>
{
    /// <inheritdoc />
    public override Fixed64 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.String or JsonTokenType.Number)
        {
            if (!reader.HasValueSequence)
                return ParseOrThrow(reader.ValueSpan);
            byte[] rented = reader.ValueSequence.ToArray();
            return ParseOrThrow(rented);
        }

        throw new JsonException($"Expected JSON string or number for Fixed64, got {reader.TokenType}.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Fixed64 value, JsonSerializerOptions options)
    {
        Span<byte> utf8 = stackalloc byte[45];
        value.TryFormat(utf8, out int written);
        writer.WriteStringValue(utf8[..written]);
    }

    /// <inheritdoc />
    public override Fixed64 ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (!reader.HasValueSequence)
            return ParseOrThrow(reader.ValueSpan);
        byte[] rented = reader.ValueSequence.ToArray();
        return ParseOrThrow(rented);
    }

    /// <inheritdoc />
    public override void WriteAsPropertyName(Utf8JsonWriter writer, Fixed64 value, JsonSerializerOptions options)
    {
        Span<byte> utf8 = stackalloc byte[45];
        value.TryFormat(utf8, out int written);
        writer.WritePropertyName(utf8[..written]);
    }

    private static Fixed64 ParseOrThrow(ReadOnlySpan<byte> utf8)
    {
        if (!Fixed64.TryParse(utf8, out var value))
            throw new JsonException("Input is not an exact Q32.32 Fixed64 value.");
        return value;
    }
}

/// <summary>Explicit policies for fractions discarded when quantizing to Q32.32.</summary>
public enum FixedRounding : byte
{
    /// <summary>Reject any nonzero discarded fraction.</summary>
    Exact = 0,
    /// <summary>Round to nearest, choosing the even raw integer on a tie.</summary>
    ToEven = 1,
    /// <summary>Discard the fraction toward zero.</summary>
    ToZero = 2,
    /// <summary>Round toward negative infinity.</summary>
    Floor = 3,
    /// <summary>Round toward positive infinity.</summary>
    Ceiling = 4,
    /// <summary>Round any nonzero discarded fraction away from zero.</summary>
    AwayFromZero = 5
}

/// <summary>Non-throwing, allocation-free fixed-point admission and arithmetic with typed failures.</summary>
/// <remarks>Quantization precedes range validation, so rounding may admit an endpoint. Exact mode rejects any discarded fraction with Inexact before testing range, even when the exact result also exceeds the range.</remarks>
public static class SafeFixed
{
    private const long Scale = 1L << 32;

    // Exact powers of 10 from 10^0 through 10^33 (2 * 10^33 < UInt128.MaxValue).
    private static readonly UInt128[] Pow10 = BuildPow10();

    private static UInt128[] BuildPow10()
    {
        var table = new UInt128[34];
        table[0] = 1;
        for (int i = 1; i < table.Length; i++) table[i] = table[i - 1] * 10;
        return table;
    }

    /// <summary>Admit an exact signed integer, rejecting directional range overflow.</summary>
    public static NumericResult<Fixed64> FromInt64(long value) => Finish((Int128)value * Scale);

    /// <summary>Convert a Q32.32 value to a signed 64-bit integer under the chosen rounding policy.</summary>
    public static NumericResult<long> ToInt64(Fixed64 value, FixedRounding rounding = FixedRounding.Exact)
    {
        if ((byte)rounding > (byte)FixedRounding.AwayFromZero) return NumericResult<long>.Fail(ArithmeticError.OutOfRange);
        long raw = value.RawValue;
        long quotient = raw / Scale;
        long remainder = raw % Scale;
        if (remainder != 0)
        {
            if (rounding == FixedRounding.Exact) return NumericResult<long>.Fail(ArithmeticError.Inexact);
            long magnitude = remainder < 0 ? -remainder : remainder;
            bool increment = rounding switch
            {
                FixedRounding.AwayFromZero => true,
                FixedRounding.Floor => raw < 0,
                FixedRounding.Ceiling => raw > 0,
                FixedRounding.ToEven => magnitude * 2 > Scale || (magnitude * 2 == Scale && (quotient & 1) != 0),
                _ => false
            };
            if (increment) quotient += raw < 0 ? -1 : 1;
        }
        return NumericResult<long>.Ok(quotient);
    }

    /// <summary>Quantize an exact signed ratio. Invalid rounding is rejected before checking the denominator.</summary>
    public static NumericResult<Fixed64> FromRatio(long numerator, long denominator, FixedRounding rounding = FixedRounding.Exact)
        => Quantize((Int128)numerator * Scale, denominator, rounding);

    /// <summary>Parse an invariant decimal string into Q32.32 under the chosen rounding policy without floating-point conversion.</summary>
    public static NumericResult<Fixed64> Parse(ReadOnlySpan<char> text, FixedRounding rounding = FixedRounding.Exact)
    {
        if ((byte)rounding > (byte)FixedRounding.AwayFromZero) return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);
        if (text.IsEmpty) return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);

        int idx = 0;
        bool negative = false;
        if (text[0] == '-') { negative = true; idx = 1; }
        else if (text[0] == '+') { idx = 1; }

        int intStart = idx;
        while (idx < text.Length && (uint)(text[idx] - '0') <= 9) idx++;
        int intEnd = idx;
        if (intEnd == intStart) return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);

        ReadOnlySpan<char> fracSpan = default;
        if (idx < text.Length)
        {
            if (text[idx] != '.') return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);
            idx++;
            int fracStart = idx;
            while (idx < text.Length && (uint)(text[idx] - '0') <= 9) idx++;
            if (idx == fracStart || idx != text.Length) return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);
            fracSpan = text[fracStart..idx];
        }

        // Trim leading zeros from integer part and trailing zeros from fractional part.
        ReadOnlySpan<char> intSpan = text[intStart..intEnd];
        while (intSpan.Length > 0 && intSpan[0] == '0') intSpan = intSpan[1..];
        while (fracSpan.Length > 0 && fracSpan[^1] == '0') fracSpan = fracSpan[..^1];

        bool intOverflow = false;
        ulong intPart = 0;
        if (intSpan.Length > 10)
        {
            intOverflow = true;
        }
        else
        {
            foreach (char c in intSpan) intPart = intPart * 10 + (uint)(c - '0');
            if (intPart > (1UL << 31)) intOverflow = true;
        }

        ulong fracRaw = 0;
        bool hasRemainder = false;
        bool aboveHalf = false;
        bool exactHalf = false;

        if (fracSpan.Length > 0)
        {
            int prefixLen = Math.Min(fracSpan.Length, 33);
            UInt128 rem = 0;
            for (int i = 0; i < prefixLen; i++) rem = rem * 10 + (uint)(fracSpan[i] - '0');
            bool sticky = false;
            for (int i = prefixLen; i < fracSpan.Length; i++)
            {
                if (fracSpan[i] != '0') { sticky = true; break; }
            }

            UInt128 base10 = Pow10[prefixLen];
            for (int bit = 0; bit < 32; bit++)
            {
                rem <<= 1;
                fracRaw <<= 1;
                if (rem >= base10)
                {
                    rem -= base10;
                    fracRaw |= 1UL;
                }
            }

            hasRemainder = rem != 0 || sticky;
            if (hasRemainder)
            {
                UInt128 doubled = rem << 1;
                if (doubled > base10 || (doubled == base10 && sticky)) aboveHalf = true;
                else if (doubled == base10) exactHalf = true;
            }
        }

        if (hasRemainder && rounding == FixedRounding.Exact)
            return NumericResult<Fixed64>.Fail(ArithmeticError.Inexact);

        if (intOverflow)
            return NumericResult<Fixed64>.Fail(negative ? ArithmeticError.Underflow : ArithmeticError.Overflow);

        UInt128 mag = ((UInt128)intPart << 32) + fracRaw;
        if (hasRemainder)
        {
            bool incrementMagnitude = rounding switch
            {
                FixedRounding.AwayFromZero => true,
                FixedRounding.Floor => negative,
                FixedRounding.Ceiling => !negative,
                FixedRounding.ToEven => aboveHalf || (exactHalf && (mag & 1) != 0),
                _ => false
            };
            if (incrementMagnitude) mag += 1;
        }

        Int128 signedRaw = negative ? -(Int128)mag : (Int128)mag;
        return Finish(signedRaw);
    }

    /// <summary>Add without wrapping or saturation.</summary>
    public static NumericResult<Fixed64> Add(Fixed64 left, Fixed64 right) => Finish((Int128)left.RawValue + right.RawValue);

    /// <summary>Subtract without wrapping or saturation.</summary>
    public static NumericResult<Fixed64> Subtract(Fixed64 left, Fixed64 right) => Finish((Int128)left.RawValue - right.RawValue);

    /// <summary>Multiply with an exact wide intermediate before quantizing.</summary>
    public static NumericResult<Fixed64> Multiply(Fixed64 left, Fixed64 right, FixedRounding rounding = FixedRounding.Exact)
        => Quantize((Int128)left.RawValue * right.RawValue, Scale, rounding);

    /// <summary>Divide with an exact scaled wide numerator before quantizing.</summary>
    public static NumericResult<Fixed64> Divide(Fixed64 left, Fixed64 right, FixedRounding rounding = FixedRounding.Exact)
        => Quantize((Int128)left.RawValue * Scale, right.RawValue, rounding);

    /// <summary>Negate, rejecting the unrepresentable positive counterpart of the minimum value.</summary>
    public static NumericResult<Fixed64> Negate(Fixed64 value) => Finish(-(Int128)value.RawValue);

    /// <summary>Compute the exact absolute value, rejecting the minimum value whose magnitude overflows.</summary>
    public static NumericResult<Fixed64> Abs(Fixed64 value) =>
        value.RawValue < 0 ? Finish(-(Int128)value.RawValue) : NumericResult<Fixed64>.Ok(value);

    /// <summary>Compute the square root of a non-negative Q32.32 value under the chosen rounding policy.</summary>
    public static NumericResult<Fixed64> Sqrt(Fixed64 value, FixedRounding rounding = FixedRounding.Exact)
    {
        if ((byte)rounding > (byte)FixedRounding.AwayFromZero) return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);
        if (value.RawValue < 0) return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);
        if (value.RawValue == 0) return NumericResult<Fixed64>.Ok(Fixed64.FromRaw(0));

        // Exact scaled target is sqrt(raw * 2^32). Since raw < 2^63, n < 2^95 and floor(sqrt(n)) < 2^48.
        UInt128 n = (UInt128)(ulong)value.RawValue << 32;
        int bitLength = 128 - (int)UInt128.LeadingZeroCount(n);
        UInt128 r = (UInt128)1 << ((bitLength + 1) >> 1);
        while (true)
        {
            UInt128 next = (r + n / r) >> 1;
            if (next >= r) break;
            r = next;
        }
        while (r * r > n) r--;
        while ((r + 1) * (r + 1) <= n) r++;

        UInt128 rem = n - r * r;
        if (rem != 0)
        {
            if (rounding == FixedRounding.Exact) return NumericResult<Fixed64>.Fail(ArithmeticError.Inexact);
            // For positive square roots, 4*n is even while (2*r+1)^2 is odd, so an exact half-way tie cannot occur.
            // sqrt(n) > r + 1/2 iff n - r^2 > r.
            bool increment = rounding switch
            {
                FixedRounding.Ceiling or FixedRounding.AwayFromZero => true,
                FixedRounding.ToEven => rem > r,
                _ => false
            };
            if (increment) r++;
        }

        return NumericResult<Fixed64>.Ok(Fixed64.FromRaw((long)r));
    }

    /// <summary>Return the smaller of two Q32.32 values.</summary>
    public static Fixed64 Min(Fixed64 left, Fixed64 right) => left.RawValue <= right.RawValue ? left : right;

    /// <summary>Return the larger of two Q32.32 values.</summary>
    public static Fixed64 Max(Fixed64 left, Fixed64 right) => left.RawValue >= right.RawValue ? left : right;

    /// <summary>Clamp a Q32.32 value to an inclusive range, rejecting inverted bounds with OutOfRange.</summary>
    public static NumericResult<Fixed64> Clamp(Fixed64 value, Fixed64 minimum, Fixed64 maximum)
    {
        if (minimum.RawValue > maximum.RawValue) return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);
        if (value.RawValue < minimum.RawValue) return NumericResult<Fixed64>.Ok(minimum);
        if (value.RawValue > maximum.RawValue) return NumericResult<Fixed64>.Ok(maximum);
        return NumericResult<Fixed64>.Ok(value);
    }

    /// <summary>Admit a built-in <see cref="decimal"/> into Q32.32 under the chosen rounding policy without allocation.</summary>
    public static NumericResult<Fixed64> FromDecimal(decimal value, FixedRounding rounding = FixedRounding.Exact)
    {
        if ((byte)rounding > (byte)FixedRounding.AwayFromZero) return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(value, bits);
        bool negative = (bits[3] & unchecked((int)0x8000_0000)) != 0;
        int scale = (bits[3] >> 16) & 0x7F;
        UInt128 coeff = ((UInt128)(uint)bits[2] << 64) | ((UInt128)(uint)bits[1] << 32) | (uint)bits[0];
        if (coeff == 0) return NumericResult<Fixed64>.Ok(Fixed64.FromRaw(0));

        UInt128 divisor = Pow10[scale];
        (UInt128 whole, UInt128 rem) = UInt128.DivRem(coeff, divisor);
        UInt128 scaledRem = rem << 32;
        (UInt128 fracQ, UInt128 fracR) = UInt128.DivRem(scaledRem, divisor);
        if (fracR != 0 && rounding == FixedRounding.Exact)
            return NumericResult<Fixed64>.Fail(ArithmeticError.Inexact);

        if (whole > (UInt128)int.MaxValue + 1)
            return NumericResult<Fixed64>.Fail(negative ? ArithmeticError.Underflow : ArithmeticError.Overflow);

        UInt128 rawMag = (whole << 32) + fracQ;
        if (fracR != 0)
        {
            UInt128 diff = divisor - fracR;
            bool increment = rounding switch
            {
                FixedRounding.AwayFromZero => true,
                FixedRounding.Floor => negative,
                FixedRounding.Ceiling => !negative,
                FixedRounding.ToEven => fracR > diff || (fracR == diff && (rawMag & 1) != 0),
                _ => false
            };
            if (increment) rawMag++;
        }

        if (negative)
        {
            const ulong maxNeg = 1UL << 63;
            if (rawMag > maxNeg) return NumericResult<Fixed64>.Fail(ArithmeticError.Underflow);
            return NumericResult<Fixed64>.Ok(Fixed64.FromRaw(unchecked((long)(0UL - (ulong)rawMag))));
        }

        if (rawMag > (ulong)long.MaxValue) return NumericResult<Fixed64>.Fail(ArithmeticError.Overflow);
        return NumericResult<Fixed64>.Ok(Fixed64.FromRaw((long)(ulong)rawMag));
    }

    /// <summary>Convert a Q32.32 value to a built-in <see cref="decimal"/> under the chosen rounding policy without allocation.</summary>
    public static NumericResult<decimal> ToDecimal(Fixed64 value, FixedRounding rounding = FixedRounding.Exact)
    {
        if ((byte)rounding > (byte)FixedRounding.AwayFromZero) return NumericResult<decimal>.Fail(ArithmeticError.OutOfRange);
        long raw = value.RawValue;
        if (raw == 0) return NumericResult<decimal>.Ok(0m);

        bool negative = raw < 0;
        ulong magnitude = negative ? unchecked((ulong)(-raw)) : (ulong)raw;
        uint intPart = (uint)(magnitude >> 32);
        uint fracPart = (uint)magnitude;
        if (fracPart == 0)
        {
            UInt128 c = intPart;
            return NumericResult<decimal>.Ok(new decimal((int)(uint)c, (int)(uint)(c >> 32), 0, negative, 0));
        }

        UInt128 max96 = (UInt128.One << 96) - 1;
        int trailingZeros = BitOperations.TrailingZeroCount(fracPart);
        int exactFracDigits = 32 - trailingZeros;
        if (exactFracDigits <= 28)
        {
            UInt128 exactCoeff = (UInt128)intPart * Pow10[exactFracDigits] + (UInt128)(fracPart >> trailingZeros) * Fixed64.GetPow5(exactFracDigits);
            if (exactCoeff <= max96)
            {
                return NumericResult<decimal>.Ok(new decimal(
                    (int)(uint)exactCoeff, (int)(uint)(exactCoeff >> 32), (int)(uint)(exactCoeff >> 64),
                    negative, (byte)exactFracDigits));
            }
        }

        if (rounding == FixedRounding.Exact) return NumericResult<decimal>.Fail(ArithmeticError.Inexact);

        int intDigits = intPart == 0 ? 0 : CountUInt32Digits(intPart);
        int scale = Math.Min(28, intPart == 0 ? 28 : 29 - intDigits);
        while (true)
        {
            UInt128 prod = (UInt128)fracPart * Pow10[scale];
            UInt128 fracScaledQ = prod >> 32;
            ulong fracScaledR = (ulong)(uint)prod;
            UInt128 coeff = (UInt128)intPart * Pow10[scale] + fracScaledQ;
            if (fracScaledR != 0)
            {
                const ulong half = 1UL << 31;
                bool increment = rounding switch
                {
                    FixedRounding.AwayFromZero => true,
                    FixedRounding.Floor => negative,
                    FixedRounding.Ceiling => !negative,
                    FixedRounding.ToEven => fracScaledR > half || (fracScaledR == half && (coeff & 1) != 0),
                    _ => false
                };
                if (increment) coeff++;
            }

            if (coeff <= max96)
            {
                return NumericResult<decimal>.Ok(new decimal(
                    (int)(uint)coeff, (int)(uint)(coeff >> 32), (int)(uint)(coeff >> 64),
                    negative, (byte)scale));
            }

            scale--;
        }
    }

    /// <summary>Convert a Q32.32 value to a <see cref="double"/> (exact whenever the significand has at most 53 bits).</summary>
    public static double ToDouble(Fixed64 value) => value.RawValue / 4294967296.0;

    private static int CountUInt32Digits(uint value)
    {
        int digits = 1;
        while (value >= 10u) { value /= 10u; digits++; }
        return digits;
    }

    /// <summary>Add Q32.32 batches using SIMD 64-bit integer kernels with per-lane overflow diagnostics.</summary>
    public static BatchArithmeticError TryAddBatch(ReadOnlySpan<Fixed64> left, ReadOnlySpan<Fixed64> right,
        Span<Fixed64> values, Span<ArithmeticError> errors) =>
        SafeInteger.TryAddBatch(
            MemoryMarshal.Cast<Fixed64, long>(left),
            MemoryMarshal.Cast<Fixed64, long>(right),
            MemoryMarshal.Cast<Fixed64, long>(values),
            errors);

    /// <summary>Subtract Q32.32 batches using SIMD 64-bit integer kernels with per-lane overflow diagnostics.</summary>
    public static BatchArithmeticError TrySubtractBatch(ReadOnlySpan<Fixed64> left, ReadOnlySpan<Fixed64> right,
        Span<Fixed64> values, Span<ArithmeticError> errors) =>
        SafeInteger.TrySubtractBatch(
            MemoryMarshal.Cast<Fixed64, long>(left),
            MemoryMarshal.Cast<Fixed64, long>(right),
            MemoryMarshal.Cast<Fixed64, long>(values),
            errors);

    /// <summary>Add Q32.32 batches with saturation to [Fixed64.FromRaw(long.MinValue), Fixed64.FromRaw(long.MaxValue)].</summary>
    public static BatchArithmeticError TryAddSaturateBatch(ReadOnlySpan<Fixed64> left, ReadOnlySpan<Fixed64> right,
        Span<Fixed64> values) =>
        SafeInteger.TryAddSaturateBatch(
            MemoryMarshal.Cast<Fixed64, long>(left),
            MemoryMarshal.Cast<Fixed64, long>(right),
            MemoryMarshal.Cast<Fixed64, long>(values));

    /// <summary>Subtract Q32.32 batches with saturation to [Fixed64.FromRaw(long.MinValue), Fixed64.FromRaw(long.MaxValue)].</summary>
    public static BatchArithmeticError TrySubtractSaturateBatch(ReadOnlySpan<Fixed64> left, ReadOnlySpan<Fixed64> right,
        Span<Fixed64> values) =>
        SafeInteger.TrySubtractSaturateBatch(
            MemoryMarshal.Cast<Fixed64, long>(left),
            MemoryMarshal.Cast<Fixed64, long>(right),
            MemoryMarshal.Cast<Fixed64, long>(values));

    /// <summary>Multiply Q32.32 batches using exact Int128 quantization with per-lane status and buffer contract validation.</summary>
    public static BatchArithmeticError TryMultiplyBatch(ReadOnlySpan<Fixed64> left, ReadOnlySpan<Fixed64> right,
        Span<Fixed64> values, Span<ArithmeticError> errors, FixedRounding rounding = FixedRounding.Exact)
    {
        if (left.Length != right.Length) return BatchArithmeticError.LengthMismatch;
        int count = left.Length;
        if (count > int.MaxValue / sizeof(long)) return BatchArithmeticError.InputTooLarge;
        if (values.Length < count || errors.Length < count) return BatchArithmeticError.DestinationTooSmall;
        Span<Fixed64> writtenValues = values[..count];
        Span<ArithmeticError> writtenErrors = errors[..count];
        ReadOnlySpan<byte> leftBytes = MemoryMarshal.AsBytes(left), rightBytes = MemoryMarshal.AsBytes(right);
        Span<byte> valueBytes = MemoryMarshal.AsBytes(writtenValues), errorBytes = MemoryMarshal.AsBytes(writtenErrors);
        if (valueBytes.Overlaps(leftBytes) || valueBytes.Overlaps(rightBytes) ||
            errorBytes.Overlaps(leftBytes) || errorBytes.Overlaps(rightBytes) || valueBytes.Overlaps(errorBytes))
            return BatchArithmeticError.OverlappingBuffers;

        for (int i = 0; i < count; i++)
        {
            var r = Multiply(left[i], right[i], rounding);
            writtenValues[i] = r.IsSuccess ? r.Value : default;
            writtenErrors[i] = r.Error;
        }
        return BatchArithmeticError.None;
    }

    private static NumericResult<Fixed64> Quantize(Int128 numerator, Int128 denominator, FixedRounding rounding)
    {
        if ((byte)rounding > (byte)FixedRounding.AwayFromZero) return NumericResult<Fixed64>.Fail(ArithmeticError.OutOfRange);
        if (denominator == 0) return NumericResult<Fixed64>.Fail(ArithmeticError.DivideByZero);
        // All callers produce at most 126 numerator magnitude bits and 64 denominator bits;
        // normalization, doubled remainder and the final rounding carry therefore fit Int128.
        if (denominator < 0) { numerator = -numerator; denominator = -denominator; }
        Int128 quotient = numerator / denominator;
        Int128 remainder = numerator % denominator;
        if (remainder != 0)
        {
            if (rounding == FixedRounding.Exact) return NumericResult<Fixed64>.Fail(ArithmeticError.Inexact);
            Int128 magnitude = remainder < 0 ? -remainder : remainder;
            bool increment = rounding switch
            {
                FixedRounding.AwayFromZero => true,
                FixedRounding.Floor => numerator < 0,
                FixedRounding.Ceiling => numerator > 0,
                FixedRounding.ToEven => magnitude * 2 > denominator || (magnitude * 2 == denominator && (quotient & 1) != 0),
                _ => false
            };
            if (increment) quotient += numerator < 0 ? -1 : 1;
        }
        return Finish(quotient);
    }

    private static NumericResult<Fixed64> Finish(Int128 raw)
    {
        if (raw > long.MaxValue) return NumericResult<Fixed64>.Fail(ArithmeticError.Overflow);
        if (raw < long.MinValue) return NumericResult<Fixed64>.Fail(ArithmeticError.Underflow);
        return NumericResult<Fixed64>.Ok(Fixed64.FromRaw((long)raw));
    }
}

