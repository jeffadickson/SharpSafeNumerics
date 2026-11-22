// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Numerics;

namespace SharpSafeNumerics;

/// <summary>Supply static inclusive limits for a bounded integer domain.</summary>
/// <typeparam name="T">A built-in binary integer type.</typeparam>
public interface IStaticIntegerRange<T>
    where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
{
    /// <summary>The minimum permitted value.</summary>
    static abstract T Minimum { get; }
    /// <summary>The maximum permitted value.</summary>
    static abstract T Maximum { get; }
}

/// <summary>
/// Value-constrained integer with explicit validity. default(Bounded&lt;T,TRange&gt;) is invalid.
/// Does not allocate in its built-in integer Try* paths.
/// </summary>
public readonly struct Bounded<T, TRange> : IEquatable<Bounded<T, TRange>>, IComparable<Bounded<T, TRange>>, ISpanFormattable, IUtf8SpanFormattable
    where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    where TRange : IStaticIntegerRange<T>
{
    private readonly T _value;
    private readonly bool _valid;

    private Bounded(T value) { _value = value; _valid = true; }

    /// <summary>Whether a valid bounded value was constructed.</summary>
    public bool IsValid => _valid;

    /// <summary>Read the value; use TryGetValue in strict paths.</summary>
    public T Value => _valid ? _value : throw new InvalidOperationException("Uninitialized bounded number.");

    /// <summary>Read a bounded value without throwing.</summary>
    public bool TryGetValue(out T value)
    {
        value = _valid ? _value : T.Zero;
        return _valid;
    }

    /// <summary>Create a value if within the inclusive domain bounds.</summary>
    public static ArithmeticError TryCreate(T input, out Bounded<T, TRange> value)
    {
        value = default;
        var error = SafeInteger.TryInRange(input, TRange.Minimum, TRange.Maximum, out _);
        if (error != ArithmeticError.None) return error;
        value = new Bounded<T, TRange>(input);
        return ArithmeticError.None;
    }

    /// <summary>Add within both the primitive limits and the declared domain limits.</summary>
    public ArithmeticError TryAdd(T delta, out Bounded<T, TRange> value)
    {
        // The caller may use its receiver as the out destination. Snapshot before
        // clearing that destination so the original value and validity survive.
        T current = _value;
        bool valid = _valid;
        value = default;
        if (!valid) return ArithmeticError.Uninitialized;
        var error = SafeInteger.TryAdd(current, delta, out T sum);
        if (error != ArithmeticError.None) return error;
        return TryCreate(sum, out value);
    }

    /// <summary>Subtract within both the primitive and declared domain limits.</summary>
    public ArithmeticError TrySubtract(T delta, out Bounded<T, TRange> value)
    {
        T current = _value;
        bool valid = _valid;
        value = default;
        if (!valid) return ArithmeticError.Uninitialized;
        var error = SafeInteger.TrySubtract(current, delta, out T difference);
        if (error != ArithmeticError.None) return error;
        return TryCreate(difference, out value);
    }

    /// <summary>Formats a valid value in invariant decimal text, or &lt;invalid&gt; when uninitialized.</summary>
    public override string ToString() =>
        _valid ? _value.ToString(null, CultureInfo.InvariantCulture) : "<invalid>";

    /// <summary>Explicitly unwraps a valid bounded value to its underlying primitive, throwing on uninitialized default.</summary>
    public static explicit operator T(Bounded<T, TRange> value) => value.Value;

    /// <summary>Formats a valid value into a character span without allocation, or writes &lt;invalid&gt; when uninitialized.</summary>
    public bool TryFormat(Span<char> destination, out int charsWritten) =>
        TryFormatCore(destination, out charsWritten, default, CultureInfo.InvariantCulture);

    private bool TryFormatCore(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (_valid) return _value.TryFormat(destination, out charsWritten, format, provider ?? CultureInfo.InvariantCulture);
        ReadOnlySpan<char> invalid = "<invalid>";
        if (!invalid.TryCopyTo(destination)) { charsWritten = 0; return false; }
        charsWritten = invalid.Length;
        return true;
    }

    bool ISpanFormattable.TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        TryFormatCore(destination, out charsWritten, format, provider);

    string IFormattable.ToString(string? format, IFormatProvider? formatProvider) =>
        _valid ? _value.ToString(format, formatProvider ?? CultureInfo.InvariantCulture) : "<invalid>";

    /// <summary>Formats a valid value into a UTF-8 byte span without allocation, or writes &lt;invalid&gt; when uninitialized.</summary>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten) =>
        TryFormatUtf8Core(utf8Destination, out bytesWritten, default, CultureInfo.InvariantCulture);

    private bool TryFormatUtf8Core(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (_valid) return _value.TryFormat(utf8Destination, out bytesWritten, format, provider ?? CultureInfo.InvariantCulture);
        ReadOnlySpan<byte> invalid = "<invalid>"u8;
        if (!invalid.TryCopyTo(utf8Destination)) { bytesWritten = 0; return false; }
        bytesWritten = invalid.Length;
        return true;
    }

    bool IUtf8SpanFormattable.TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider) =>
        TryFormatUtf8Core(utf8Destination, out bytesWritten, format, provider);

    /// <summary>Compares validity and numeric value. Two invalid values are equal.</summary>
    public bool Equals(Bounded<T, TRange> other) =>
        _valid == other._valid && (!_valid || _value == other._value);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Bounded<T, TRange> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _valid ? _value.GetHashCode() : 0;

    /// <summary>Orders invalid values before valid values, then orders by numeric value.</summary>
    public int CompareTo(Bounded<T, TRange> other) =>
        _valid != other._valid ? (_valid ? 1 : -1) : (!_valid ? 0 : _value.CompareTo(other._value));

    /// <summary>Tests value equality.</summary>
    public static bool operator ==(Bounded<T, TRange> left, Bounded<T, TRange> right) => left.Equals(right);

    /// <summary>Tests value inequality.</summary>
    public static bool operator !=(Bounded<T, TRange> left, Bounded<T, TRange> right) => !left.Equals(right);

    /// <summary>Checks whether the left value sorts before the right value.</summary>
    public static bool operator <(Bounded<T, TRange> left, Bounded<T, TRange> right) => left.CompareTo(right) < 0;

    /// <summary>Checks whether the left value sorts after the right value.</summary>
    public static bool operator >(Bounded<T, TRange> left, Bounded<T, TRange> right) => left.CompareTo(right) > 0;

    /// <summary>Checks whether the left value sorts at or before the right value.</summary>
    public static bool operator <=(Bounded<T, TRange> left, Bounded<T, TRange> right) => left.CompareTo(right) <= 0;

    /// <summary>Checks whether the left value sorts at or after the right value.</summary>
    public static bool operator >=(Bounded<T, TRange> left, Bounded<T, TRange> right) => left.CompareTo(right) >= 0;
}
