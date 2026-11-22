// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SharpSafeNumerics;

/// <summary>
/// AOT-safe <see cref="System.Text.Json"/> converter for IEEE 754 decimal interchange carriers
/// (<see cref="Decimal32"/>, <see cref="Decimal64"/>, and <see cref="Decimal128"/>).
/// Serializes exact coefficient/exponent syntax as a JSON string to preserve cohorts, signed zeros,
/// infinities, and NaN payloads without JSON number precision loss, and reads both JSON strings and numbers.
/// </summary>
public sealed class IeeeDecimalJsonConverter<T> : JsonConverter<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private readonly IeeeDecimalContext _context;

    /// <summary>Creates a converter using the default IEEE decimal context (ToNearestEven, no traps).</summary>
    public IeeeDecimalJsonConverter() : this(default) { }

    /// <summary>Creates a converter using an explicit IEEE decimal context for parsing and formatting.</summary>
    public IeeeDecimalJsonConverter(IeeeDecimalContext context)
    {
        if (!IeeeDecimal<T>.Valid(context))
            throw new ArgumentOutOfRangeException(nameof(context), "Unsupported decimal carrier or invalid IEEE decimal context.");
        _context = context;
    }

    /// <inheritdoc />
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            if (!reader.HasValueSequence)
                return ParseOrThrow(reader.ValueSpan);
            byte[] rented = reader.ValueSequence.ToArray();
            return ParseOrThrow(rented);
        }

        if (reader.TokenType == JsonTokenType.Number)
        {
            if (!reader.HasValueSequence)
                return ParseOrThrow(reader.ValueSpan);
            byte[] rented = reader.ValueSequence.ToArray();
            return ParseOrThrow(rented);
        }

        throw new JsonException($"Expected JSON string or number for {typeof(T).Name}, got {reader.TokenType}.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        Span<byte> utf8 = stackalloc byte[64];
        var formatted = IeeeDecimal<T>.FormatUtf8(value, utf8, _context);
        if (!formatted.IsSuccess)
            throw new JsonException($"Failed to format {typeof(T).Name}: {formatted.Error}.");
        writer.WriteStringValue(utf8[..formatted.Value]);
    }

    /// <inheritdoc />
    public override T ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (!reader.HasValueSequence)
            return ParseOrThrow(reader.ValueSpan);
        byte[] rented = reader.ValueSequence.ToArray();
        return ParseOrThrow(rented);
    }

    /// <inheritdoc />
    public override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        Span<byte> utf8 = stackalloc byte[64];
        var formatted = IeeeDecimal<T>.FormatUtf8(value, utf8, _context);
        if (!formatted.IsSuccess)
            throw new JsonException($"Failed to format {typeof(T).Name} property name: {formatted.Error}.");
        writer.WritePropertyName(utf8[..formatted.Value]);
    }

    private T ParseOrThrow(ReadOnlySpan<byte> utf8)
    {
        var parsed = IeeeDecimal<T>.ParseUtf8(utf8, _context);
        if (!parsed.IsSuccess)
            throw new JsonException($"Invalid {typeof(T).Name} value ({parsed.Error}).");
        return parsed.Value;
    }
}

/// <summary>
/// AOT-safe <see cref="JsonConverterFactory"/> that provides <see cref="IeeeDecimalJsonConverter{T}"/>
/// instances for <see cref="Decimal32"/>, <see cref="Decimal64"/>, and <see cref="Decimal128"/> without reflection.
/// </summary>
public sealed class IeeeDecimalJsonConverterFactory : JsonConverterFactory
{
    private readonly IeeeDecimalContext _context;

    /// <summary>Creates a converter factory using the default IEEE decimal context.</summary>
    public IeeeDecimalJsonConverterFactory() : this(default) { }

    /// <summary>Creates a converter factory using an explicit IEEE decimal context.</summary>
    public IeeeDecimalJsonConverterFactory(IeeeDecimalContext context)
    {
        if (!IeeeDecimal<Decimal64>.Valid(context))
            throw new ArgumentOutOfRangeException(nameof(context), "Invalid IEEE decimal context.");
        _context = context;
    }

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert == typeof(Decimal32) || typeToConvert == typeof(Decimal64) || typeToConvert == typeof(Decimal128);

    /// <inheritdoc />
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        if (typeToConvert == typeof(Decimal32)) return new IeeeDecimalJsonConverter<Decimal32>(_context);
        if (typeToConvert == typeof(Decimal64)) return new IeeeDecimalJsonConverter<Decimal64>(_context);
        if (typeToConvert == typeof(Decimal128)) return new IeeeDecimalJsonConverter<Decimal128>(_context);
        throw new NotSupportedException($"Unsupported IEEE decimal type: {typeToConvert.FullName}.");
    }
}
