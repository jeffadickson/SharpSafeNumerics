// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SharpSafeNumerics.Generator;

/// <summary>Validates bounded fixed-point declarations and emits their typed domain APIs.</summary>
[Generator]
public sealed class BoundedFixedGenerator : IIncrementalGenerator
{
    private const string AnnotationName = "SharpSafeNumerics.BoundedFixedAttribute";
    private const string ArithmeticError = "global::SharpSafeNumerics.ArithmeticError";
    private const string FixedRounding = "global::SharpSafeNumerics.FixedRounding";
    private const string InvariantCulture = "global::System.Globalization.CultureInfo.InvariantCulture";
    private const string GeneratedMember = """[global::System.CodeDom.Compiler.GeneratedCode("SharpSafeNumerics.Generator", "1.0")]""";

    private static readonly DiagnosticDescriptor MustBePartial = Rule(
        "SSNF001", "Bounded fixed-point type must be partial",
        "Type '{0}' must be declared partial to use BoundedFixedAttribute");

    private static readonly DiagnosticDescriptor InvalidFractionalBits = Rule(
        "SSNF002", "Invalid bounded fixed-point fractional bits",
        "FractionalBits {0} on '{1}' must lie in [1, 62]");

    private static readonly DiagnosticDescriptor InvalidBounds = Rule(
        "SSNF003", "Invalid bounded fixed-point range",
        "Raw bounds '{0}'..'{1}' are invalid for bounded fixed-point type '{2}'");

    private static readonly DiagnosticDescriptor UnsupportedShape = Rule(
        "SSNF004", "Unsupported bounded fixed-point declaration",
        "Type '{0}' must be an ordinary top-level, non-generic, non-file-local, non-ref struct without instance state, user constructors, explicit layout or inline-array layout");

    private static readonly DiagnosticDescriptor MemberCollision = Rule(
        "SSNF005", "Bounded fixed-point member collision",
        "Type '{0}' already declares or uses the generated member name '{1}'");

    private static readonly DiagnosticDescriptor InvalidOption = Rule(
        "SSNF006", "Invalid bounded fixed-point option",
        "Option '{0}' has an invalid value on bounded fixed-point type '{1}'");

    private static readonly DiagnosticDescriptor InvalidZeroDefault = Rule(
        "SSNF007", "Zero default is outside the fixed-point range",
        "Type '{0}' requires a raw range containing zero when DefaultPolicy is ZeroValid");

    private static readonly string[] ReservedNames =
    [
        "__ssnRaw", "__ssnValid", "__ssnQuantize", "__ssnFinish", "__ssnJsonConverter",
        "FractionalBits", "Scale", "MinimumRaw", "MaximumRaw", "OverflowPolicy", "DefaultPolicy",
        "SerializationWidth", "SerializationEndianness", "Unit",
        "IsValid", "RawValue", "TryGetRawValue", "TryCreateFromRaw",
        "get_IsValid", "get_RawValue",
        "FromInt64", "FromRatio", "ToInt64", "ToDouble",
        "Add", "Subtract", "Multiply", "Divide", "Negate", "Abs", "Sqrt", "Min", "Max",
        "TryFormat", "TryParse", "Parse",
        "TryRead", "TryWrite",
        "ToString", "Equals", "GetHashCode", "CompareTo",
        "op_Explicit", "op_Equality", "op_Inequality", "op_LessThan", "op_GreaterThan", "op_LessThanOrEqual", "op_GreaterThanOrEqual"
    ];

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var declarations = context.SyntaxProvider.ForAttributeWithMetadataName(
            AnnotationName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (ctx, cancellationToken) => CreateModel(ctx, cancellationToken));

        var models = declarations
            .Where(static result => result.Model is not null)
            .Select(static (result, _) => result.Model!)
            .WithTrackingName("BoundedFixedModels");

        var diagnostics = declarations
            .Where(static result => result.Diagnostic is not null)
            .Select(static (result, _) => result.Diagnostic!);

        context.RegisterSourceOutput(models, static (spc, model) =>
            spc.AddSource(model.HintName, SourceText.From(Render(model), Encoding.UTF8)));

        context.RegisterSourceOutput(diagnostics, static (spc, diagnostic) =>
            spc.ReportDiagnostic(diagnostic));
    }

    private static GenerationResult CreateModel(GeneratorAttributeSyntaxContext context,
        System.Threading.CancellationToken cancellationToken)
    {
        var syntax = (TypeDeclarationSyntax)context.TargetNode;
        var symbol = (INamedTypeSymbol)context.TargetSymbol;
        var location = syntax.Identifier.GetLocation();

        GenerationResult Error(DiagnosticDescriptor descriptor, params object[] arguments) =>
            new(null, Diagnostic.Create(descriptor, location, arguments));

        var attributes = symbol.GetAttributes();
        var matchingAttributes = attributes
            .Where(static attr => attr.AttributeClass?.ToDisplayString() == AnnotationName &&
                attr.AttributeClass.ContainingAssembly?.Name == "SharpSafeNumerics.Core")
            .ToArray();
        if (matchingAttributes.Length == 0)
            return new(null, null);

        if (!syntax.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.PartialKeyword)))
            return Error(MustBePartial, symbol.Name);

        var members = symbol.GetMembers();
        if (syntax is not StructDeclarationSyntax || symbol.ContainingType is not null ||
            symbol.Arity != 0 || symbol.IsRefLikeType || symbol.IsFileLocal ||
            symbol.DeclaringSyntaxReferences.Any(reference =>
                reference.GetSyntax(cancellationToken) is StructDeclarationSyntax { ParameterList: not null }) ||
            members.Any(member => HasInstanceState(member, cancellationToken) ||
                member is IMethodSymbol { MethodKind: MethodKind.Constructor, IsImplicitlyDeclared: false }) ||
            attributes.Any(HasUnsupportedLayout))
        {
            return Error(UnsupportedShape, symbol.Name);
        }

        var collision = ReservedNames.FirstOrDefault(name => name == symbol.Name ||
            members.Any(member => name == member.Name ||
                (member is IMethodSymbol method && method.ExplicitInterfaceImplementations.Any(
                    implementation => name == implementation.Name))));
        if (collision is not null)
            return Error(MemberCollision, symbol.Name, collision);

        if (matchingAttributes.Length != 1)
            return Error(InvalidOption, "BoundedFixedAttribute", symbol.Name);

        var attribute = matchingAttributes[0];
        if (attribute.ConstructorArguments.Length != 3 ||
            attribute.ConstructorArguments[0].Value is not int fractionalBits ||
            attribute.ConstructorArguments[1].Value is not long minimumRaw ||
            attribute.ConstructorArguments[2].Value is not long maximumRaw)
        {
            return Error(InvalidOption, "BoundedFixedAttribute", symbol.Name);
        }

        if (fractionalBits < 1 || fractionalBits > 62)
            return Error(InvalidFractionalBits, fractionalBits, symbol.Name);

        if (minimumRaw > maximumRaw)
            return Error(InvalidBounds, minimumRaw, maximumRaw, symbol.Name);

        if (!TryGetOptions(attribute, out var options, out var invalidOption))
            return Error(InvalidOption, invalidOption, symbol.Name);

        if (options.WrapWithinDomain && options.OverflowPolicy != nameof(PolicyOption.Wrap))
            return Error(InvalidOption, "WrapWithinDomain", symbol.Name);

        if (options.DefaultPolicy == nameof(DefaultOption.ZeroValid) && (minimumRaw > 0 || maximumRaw < 0))
            return Error(InvalidZeroDefault, symbol.Name);

        var name = Identifier(symbol.Name);
        var ns = NamespaceName(symbol.ContainingNamespace);
        return new(new FixedDomainModel(ns, name, HintName(symbol), symbol.DeclaredAccessibility == Accessibility.Public,
            symbol.IsReadOnly, fractionalBits, minimumRaw, maximumRaw, options), null);
    }

    private static string Render(FixedDomainModel model)
    {
        string ns = model.Namespace.Length == 0 ? string.Empty : "namespace " + model.Namespace + ";\n\n";
        string self = "global::" + (model.Namespace.Length == 0 ? "" : model.Namespace + ".") + model.Name;
        string access = model.IsPublic ? "public" : "internal";
        string readOnly = model.IsReadOnly ? "readonly " : string.Empty;
        string memberReadOnly = model.IsReadOnly ? string.Empty : "readonly ";
        string result = $"global::SharpSafeNumerics.NumericResult<{self}>";
        bool zeroValid = model.Options.DefaultPolicy == nameof(DefaultOption.ZeroValid);
        string validityField = zeroValid ? string.Empty : "\n    " + GeneratedMember + "\n    private readonly bool __ssnValid;";
        string initializeValidity = zeroValid ? string.Empty : "\n        __ssnValid = true;";
        string validExpression = zeroValid ? "true" : "__ssnValid";
        string rawExpression = zeroValid ? "__ssnRaw" :
            """IsValid ? __ssnRaw : throw new global::System.InvalidOperationException("Uninitialized bounded fixed-point value.")""";
        string unit = model.Options.Unit is { } label ? SymbolDisplay.FormatLiteral(label, quote: true) : "null";
        string minLiteral = model.MinimumRaw == long.MinValue ? "long.MinValue" : model.MinimumRaw.ToString(CultureInfo.InvariantCulture) + "L";
        string maxLiteral = model.MaximumRaw == long.MaxValue ? "long.MaxValue" : model.MaximumRaw.ToString(CultureInfo.InvariantCulture) + "L";
        string order = model.Options.Endianness;
        string jsonAttribute = model.Options.GenerateJsonConverter
            ? $"\n[global::System.Text.Json.Serialization.JsonConverter(typeof({self}.__ssnJsonConverter))]"
            : string.Empty;
        string jsonConverter = model.Options.GenerateJsonConverter ? RenderJsonConverter(self) : string.Empty;

        return $$"""
// <auto-generated/>
#nullable enable
{{ns}}/// <summary>A signed fixed-point value with {{model.FractionalBits}} fractional bits constrained to its declared inclusive raw range.</summary>
[global::System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]{{jsonAttribute}}
{{access}} {{readOnly}}partial struct {{model.Name}} : global::System.IEquatable<{{self}}>, global::System.IComparable<{{self}}>, global::System.ISpanFormattable, global::System.ISpanParsable<{{self}}>, global::System.IUtf8SpanFormattable, global::System.IUtf8SpanParsable<{{self}}>
{
    {{GeneratedMember}}
    private readonly long __ssnRaw;{{validityField}}

    {{GeneratedMember}}
    private {{model.Name}}(long rawValue)
    {
        __ssnRaw = rawValue;{{initializeValidity}}
    }

    /// <summary>Number of binary fractional bits.</summary>
    public const int FractionalBits = {{model.FractionalBits}};

    /// <summary>Fixed-point scale factor (2^FractionalBits).</summary>
    public const long Scale = 1L << {{model.FractionalBits}};

    /// <summary>Inclusive lower bound in raw scaled units.</summary>
    public const long MinimumRaw = {{minLiteral}};

    /// <summary>Inclusive upper bound in raw scaled units.</summary>
    public const long MaximumRaw = {{maxLiteral}};

    /// <summary>The declared arithmetic overflow policy.</summary>
    public const global::SharpSafeNumerics.ArithmeticPolicy OverflowPolicy =
        global::SharpSafeNumerics.ArithmeticPolicy.{{model.Options.OverflowPolicy}};

    /// <summary>The declared default-value policy.</summary>
    public const global::SharpSafeNumerics.DefaultValuePolicy DefaultPolicy =
        global::SharpSafeNumerics.DefaultValuePolicy.{{model.Options.DefaultPolicy}};

    /// <summary>Exact width in bytes of a serialized value.</summary>
    public const int SerializationWidth = sizeof(long);

    /// <summary>Byte order used by the fixed-width binary codec.</summary>
    public const global::SharpSafeNumerics.IntegerEndianness SerializationEndianness =
        global::SharpSafeNumerics.IntegerEndianness.{{order}};

    /// <summary>Optional unit label. It is metadata and is never appended to numeric text.</summary>
    public const string? Unit = {{unit}};

    /// <summary>Whether this value belongs to the domain.</summary>
    public {{memberReadOnly}}bool IsValid => {{validExpression}};

    /// <summary>The underlying signed scaled raw integer.</summary>
    /// <exception cref="global::System.InvalidOperationException">This value is invalid.</exception>
    {{GeneratedMember}}
    public {{memberReadOnly}}long RawValue => {{rawExpression}};

    /// <summary>Reads a valid raw value. On failure the caller receives zero.</summary>
    public {{memberReadOnly}}bool TryGetRawValue(out long rawValue)
    {
        bool receiverIsValid = IsValid;
        rawValue = receiverIsValid ? __ssnRaw : 0L;
        return receiverIsValid;
    }

    /// <summary>Creates a value when the raw scaled integer lies within [MinimumRaw, MaximumRaw].</summary>
    public static {{ArithmeticError}} TryCreateFromRaw(long rawValue, out {{self}} value)
    {
        value = default;
        if (rawValue < MinimumRaw || rawValue > MaximumRaw)
            return {{ArithmeticError}}.OutOfRange;

        value = new {{self}}(rawValue);
        return {{ArithmeticError}}.None;
    }

    /// <summary>Admits an exact signed integer into the domain.</summary>
    public static {{result}} FromInt64(long value) => __ssnAdmit((global::System.Int128)value * Scale);

    /// <summary>Quantizes an exact signed ratio into the domain under the chosen rounding policy.</summary>
    public static {{result}} FromRatio(long numerator, long denominator, {{FixedRounding}} rounding = {{FixedRounding}}.Exact) =>
        __ssnQuantize((global::System.Int128)numerator * Scale, denominator, rounding, applyPolicy: false);

    /// <summary>Parses invariant decimal text into the domain under the chosen rounding policy without heap allocation.</summary>
    public static {{result}} Parse(global::System.ReadOnlySpan<char> text, {{FixedRounding}} rounding = {{FixedRounding}}.Exact)
    {
        if ((byte)rounding > (byte){{FixedRounding}}.AwayFromZero)
            return {{result}}.Fail({{ArithmeticError}}.OutOfRange);
        if (text.IsEmpty)
            return {{result}}.Fail({{ArithmeticError}}.OutOfRange);

        int pos = 0;
        bool negative = false;
        if (text[0] == '-') { negative = true; pos = 1; }
        else if (text[0] == '+') { pos = 1; }
        if (pos == text.Length)
            return {{result}}.Fail({{ArithmeticError}}.OutOfRange);

        global::System.UInt128 intPart = 0;
        bool hasDigit = false;
        bool intOverflow = false;
        while (pos < text.Length && text[pos] != '.')
        {
            char c = text[pos++];
            if (c < '0' || c > '9') return {{result}}.Fail({{ArithmeticError}}.OutOfRange);
            hasDigit = true;
            uint d = (uint)(c - '0');
            if (intPart > (global::System.UInt128.MaxValue - d) / 10) intOverflow = true;
            else intPart = intPart * 10 + d;
        }

        global::System.UInt128 fracNum = 0;
        global::System.UInt128 fracDen = 1;
        bool fracTruncated = false;
        if (pos < text.Length && text[pos] == '.')
        {
            pos++;
            int fracDigits = 0;
            while (pos < text.Length)
            {
                char c = text[pos++];
                if (c < '0' || c > '9') return {{result}}.Fail({{ArithmeticError}}.OutOfRange);
                hasDigit = true;
                uint d = (uint)(c - '0');
                if (fracDigits < 36)
                {
                    fracNum = fracNum * 10 + d;
                    fracDen *= 10;
                    fracDigits++;
                }
                else if (d != 0)
                {
                    fracTruncated = true;
                }
            }
        }
        if (!hasDigit) return {{result}}.Fail({{ArithmeticError}}.OutOfRange);

        if (intOverflow || intPart > ((global::System.UInt128)1 << (63 - FractionalBits)) + 1)
        {
            if (rounding == {{FixedRounding}}.Exact && (fracTruncated || (((fracNum << FractionalBits) % fracDen) != 0)))
                return {{result}}.Fail({{ArithmeticError}}.Inexact);
            return __ssnAdmit(negative ? (global::System.Int128)long.MinValue - 1 : (global::System.Int128)long.MaxValue + 1);
        }

        // Compute exact fractional scaled bits: floor((fracNum * 2^F) / fracDen) with remainder.
        global::System.UInt128 qFrac = 0;
        global::System.UInt128 r = fracNum;
        for (int b = 0; b < FractionalBits; b++)
        {
            r <<= 1;
            qFrac <<= 1;
            if (r >= fracDen)
            {
                r -= fracDen;
                qFrac |= 1;
            }
        }
        bool hasRemainder = r != 0 || fracTruncated;
        if (hasRemainder && rounding == {{FixedRounding}}.Exact)
            return {{result}}.Fail({{ArithmeticError}}.Inexact);

        global::System.UInt128 rawMag = (intPart << FractionalBits) + qFrac;
        if (hasRemainder)
        {
            global::System.UInt128 doubled = r << 1;
            int cmpHalf = doubled.CompareTo(fracDen);
            if (cmpHalf == 0 && fracTruncated) cmpHalf = 1;
            bool increment = rounding switch
            {
                {{FixedRounding}}.AwayFromZero => true,
                {{FixedRounding}}.Floor => negative,
                {{FixedRounding}}.Ceiling => !negative,
                {{FixedRounding}}.ToEven => cmpHalf > 0 || (cmpHalf == 0 && (rawMag & 1) != 0),
                _ => false
            };
            if (increment) rawMag++;
        }

        global::System.Int128 signedRaw = negative ? -(global::System.Int128)rawMag : (global::System.Int128)rawMag;
        return __ssnAdmit(signedRaw);
    }

    /// <summary>Converts a valid value to a signed 64-bit integer under the chosen rounding policy.</summary>
    public {{memberReadOnly}}global::SharpSafeNumerics.NumericResult<long> ToInt64({{FixedRounding}} rounding = {{FixedRounding}}.Exact)
    {
        if (!IsValid) return default;
        if ((byte)rounding > (byte){{FixedRounding}}.AwayFromZero)
            return global::SharpSafeNumerics.NumericResult<long>.Fail({{ArithmeticError}}.OutOfRange);

        long raw = __ssnRaw;
        long quotient = raw / Scale;
        long remainder = raw % Scale;
        if (remainder != 0)
        {
            if (rounding == {{FixedRounding}}.Exact)
                return global::SharpSafeNumerics.NumericResult<long>.Fail({{ArithmeticError}}.Inexact);

            long magnitude = remainder < 0 ? -remainder : remainder;
            bool increment = rounding switch
            {
                {{FixedRounding}}.AwayFromZero => true,
                {{FixedRounding}}.Floor => raw < 0,
                {{FixedRounding}}.Ceiling => raw > 0,
                {{FixedRounding}}.ToEven => magnitude * 2 > Scale || (magnitude * 2 == Scale && (quotient & 1) != 0),
                _ => false
            };
            if (increment) quotient += raw < 0 ? -1 : 1;
        }
        return global::SharpSafeNumerics.NumericResult<long>.Ok(quotient);
    }

    /// <summary>Converts a valid value to a <see cref="double"/> (throws on uninitialized invalid default).</summary>
    public {{memberReadOnly}}double ToDouble() => RawValue / (double)Scale;

    /// <summary>Explicitly converts a valid bounded fixed-point value to a <see cref="double"/>.</summary>
    public static explicit operator double({{self}} value) => value.ToDouble();

    /// <summary>Adds two domain values under the declared overflow policy.</summary>
    public {{memberReadOnly}}{{result}} Add({{self}} other) =>
        IsValid && other.IsValid ? __ssnFinish((global::System.Int128)__ssnRaw + other.__ssnRaw) : default;

    /// <summary>Subtracts two domain values under the declared overflow policy.</summary>
    public {{memberReadOnly}}{{result}} Subtract({{self}} other) =>
        IsValid && other.IsValid ? __ssnFinish((global::System.Int128)__ssnRaw - other.__ssnRaw) : default;

    /// <summary>Multiplies two domain values with an exact wide intermediate before quantizing.</summary>
    public {{memberReadOnly}}{{result}} Multiply({{self}} other, {{FixedRounding}} rounding = {{FixedRounding}}.Exact) =>
        IsValid && other.IsValid ? __ssnQuantize((global::System.Int128)__ssnRaw * other.__ssnRaw, Scale, rounding) : default;

    /// <summary>Divides two domain values with an exact scaled numerator before quantizing.</summary>
    public {{memberReadOnly}}{{result}} Divide({{self}} other, {{FixedRounding}} rounding = {{FixedRounding}}.Exact) =>
        IsValid && other.IsValid ? __ssnQuantize((global::System.Int128)__ssnRaw * Scale, other.__ssnRaw, rounding) : default;

    /// <summary>Negates this value under the declared overflow policy.</summary>
    public {{memberReadOnly}}{{result}} Negate() =>
        IsValid ? __ssnFinish(-(global::System.Int128)__ssnRaw) : default;

    /// <summary>Returns the absolute value under the declared overflow policy.</summary>
    public {{memberReadOnly}}{{result}} Abs() =>
        !IsValid ? default : __ssnRaw < 0 ? __ssnFinish(-(global::System.Int128)__ssnRaw) : __ssnFinish(__ssnRaw);

    /// <summary>Computes the exact square root of a nonnegative value under the chosen rounding policy.</summary>
    public {{memberReadOnly}}{{result}} Sqrt({{FixedRounding}} rounding = {{FixedRounding}}.Exact)
    {
        if (!IsValid) return default;
        if ((byte)rounding > (byte){{FixedRounding}}.AwayFromZero)
            return {{result}}.Fail({{ArithmeticError}}.OutOfRange);
        if (__ssnRaw < 0)
            return {{result}}.Fail({{ArithmeticError}}.OutOfRange);
        if (__ssnRaw == 0)
            return __ssnFinish(0);

        global::System.UInt128 n = (global::System.UInt128)(ulong)__ssnRaw << FractionalBits;
        global::System.UInt128 r = 0;
        global::System.UInt128 bit = global::System.UInt128.One << 126;
        while (bit > n) bit >>= 2;
        global::System.UInt128 rem = n;
        while (bit != 0)
        {
            if (rem >= r + bit)
            {
                rem -= r + bit;
                r = (r >> 1) + bit;
            }
            else
            {
                r >>= 1;
            }
            bit >>= 2;
        }

        if (rem != 0)
        {
            if (rounding == {{FixedRounding}}.Exact)
                return {{result}}.Fail({{ArithmeticError}}.Inexact);
            bool increment = rounding switch
            {
                {{FixedRounding}}.Ceiling or {{FixedRounding}}.AwayFromZero => true,
                {{FixedRounding}}.ToEven => rem > r,
                _ => false
            };
            if (increment) r++;
        }

        return __ssnFinish((global::System.Int128)r);
    }

    /// <summary>Returns the smaller of two values according to CompareTo ordering.</summary>
    public static {{self}} Min({{self}} left, {{self}} right) => left.CompareTo(right) <= 0 ? left : right;

    /// <summary>Returns the larger of two values according to CompareTo ordering.</summary>
    public static {{self}} Max({{self}} left, {{self}} right) => left.CompareTo(right) >= 0 ? left : right;

    /// <summary>Formats a valid value as an exact terminating invariant decimal into the destination span without allocation.</summary>
    public {{memberReadOnly}}bool TryFormat(global::System.Span<char> destination, out int charsWritten)
    {
        if (!IsValid)
        {
            charsWritten = 0;
            return false;
        }

        long raw = __ssnRaw;
        if (raw == 0)
        {
            if (destination.Length < 1) { charsWritten = 0; return false; }
            destination[0] = '0';
            charsWritten = 1;
            return true;
        }

        bool negative = raw < 0;
        ulong magnitude = negative ? unchecked((ulong)(-raw)) : (ulong)raw;
        ulong intPart = magnitude >> FractionalBits;
        ulong fracMask = (1UL << FractionalBits) - 1UL;
        ulong fracPart = magnitude & fracMask;

        global::System.Span<char> scratch = stackalloc char[96];
        int pos = 0;
        if (negative) scratch[pos++] = '-';
        intPart.TryFormat(scratch[pos..], out int intChars, default, {{InvariantCulture}});
        pos += intChars;

        if (fracPart != 0)
        {
            scratch[pos++] = '.';
            global::System.UInt128 rem = fracPart;
            global::System.UInt128 mask = fracMask;
            while (rem != 0)
            {
                rem *= 10;
                int digit = (int)(rem >> FractionalBits);
                scratch[pos++] = (char)('0' + digit);
                rem &= mask;
            }
        }

        if (!scratch[..pos].TryCopyTo(destination))
        {
            charsWritten = 0;
            return false;
        }

        charsWritten = pos;
        return true;
    }

    /// <summary>Formats a valid value as an exact terminating invariant UTF-8 decimal without allocation.</summary>
    public {{memberReadOnly}}bool TryFormat(global::System.Span<byte> utf8Destination, out int bytesWritten)
    {
        global::System.Span<char> chars = stackalloc char[96];
        if (!TryFormat(chars, out int count) || utf8Destination.Length < count)
        {
            bytesWritten = 0;
            return false;
        }
        for (int i = 0; i < count; i++) utf8Destination[i] = (byte)chars[i];
        bytesWritten = count;
        return true;
    }

    /// <summary>Parses exact invariant decimal text into a domain value without rounding or allocation.</summary>
    public static bool TryParse(global::System.ReadOnlySpan<char> s, out {{self}} value)
    {
        var parsed = Parse(s, {{FixedRounding}}.Exact);
        return parsed.TryGetValue(out value);
    }

    /// <summary>Parses exact invariant UTF-8 decimal text into a domain value without rounding or allocation.</summary>
    public static bool TryParse(global::System.ReadOnlySpan<byte> utf8Text, out {{self}} value)
    {
        if (utf8Text.IsEmpty || utf8Text.Length > 128)
        {
            value = default;
            return false;
        }
        global::System.Span<char> chars = stackalloc char[utf8Text.Length];
        for (int i = 0; i < utf8Text.Length; i++)
        {
            byte b = utf8Text[i];
            if (b >= 0x80) { value = default; return false; }
            chars[i] = (char)b;
        }
        return TryParse(chars, out value);
    }

    {{GeneratedMember}}
    {{memberReadOnly}}bool global::System.ISpanFormattable.TryFormat(global::System.Span<char> destination, out int charsWritten,
        global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider)
    {
        if (IsValid) return TryFormat(destination, out charsWritten);
        var sentinel = global::System.MemoryExtensions.AsSpan("<invalid>");
        if (sentinel.TryCopyTo(destination)) { charsWritten = sentinel.Length; return true; }
        charsWritten = 0;
        return false;
    }

    {{GeneratedMember}}
    {{memberReadOnly}}string global::System.IFormattable.ToString(string? format, global::System.IFormatProvider? formatProvider) => ToString();

    {{GeneratedMember}}
    {{memberReadOnly}}bool global::System.IUtf8SpanFormattable.TryFormat(global::System.Span<byte> utf8Destination, out int bytesWritten,
        global::System.ReadOnlySpan<char> format, global::System.IFormatProvider? provider)
    {
        if (IsValid) return TryFormat(utf8Destination, out bytesWritten);
        global::System.ReadOnlySpan<byte> sentinel = "<invalid>"u8;
        if (sentinel.TryCopyTo(utf8Destination)) { bytesWritten = sentinel.Length; return true; }
        bytesWritten = 0;
        return false;
    }

    {{GeneratedMember}}
    static {{self}} global::System.ISpanParsable<{{self}}>.Parse(global::System.ReadOnlySpan<char> s, global::System.IFormatProvider? provider) =>
        TryParse(s, out var result) ? result : throw new global::System.FormatException("Input is not a valid bounded fixed-point value.");

    {{GeneratedMember}}
    static bool global::System.ISpanParsable<{{self}}>.TryParse(global::System.ReadOnlySpan<char> s, global::System.IFormatProvider? provider, out {{self}} result) =>
        TryParse(s, out result);

    {{GeneratedMember}}
    static {{self}} global::System.IParsable<{{self}}>.Parse(string s, global::System.IFormatProvider? provider)
    {
        global::System.ArgumentNullException.ThrowIfNull(s);
        return TryParse(global::System.MemoryExtensions.AsSpan(s), out var result)
            ? result
            : throw new global::System.FormatException("Input is not a valid bounded fixed-point value.");
    }

    {{GeneratedMember}}
    static bool global::System.IParsable<{{self}}>.TryParse(string? s, global::System.IFormatProvider? provider, out {{self}} result)
    {
        if (s is null) { result = default; return false; }
        return TryParse(global::System.MemoryExtensions.AsSpan(s), out result);
    }

    {{GeneratedMember}}
    static {{self}} global::System.IUtf8SpanParsable<{{self}}>.Parse(global::System.ReadOnlySpan<byte> utf8Text, global::System.IFormatProvider? provider) =>
        TryParse(utf8Text, out var result) ? result : throw new global::System.FormatException("Input is not a valid bounded fixed-point value.");

    {{GeneratedMember}}
    static bool global::System.IUtf8SpanParsable<{{self}}>.TryParse(global::System.ReadOnlySpan<byte> utf8Text, global::System.IFormatProvider? provider, out {{self}} result) =>
        TryParse(utf8Text, out result);

    /// <summary>Decodes an exact 8-byte value and verifies its domain membership.</summary>
    public static bool TryRead(global::System.ReadOnlySpan<byte> source, out {{self}} value)
    {
        if (source.Length == SerializationWidth)
        {
            long decoded = global::System.Buffers.Binary.BinaryPrimitives.ReadInt64{{order}}(source);
            return TryCreateFromRaw(decoded, out value) == {{ArithmeticError}}.None;
        }
        value = default;
        return false;
    }

    /// <summary>Writes a valid value into the first 8 bytes of the destination.</summary>
    public {{memberReadOnly}}bool TryWrite(global::System.Span<byte> destination, out int bytesWritten)
    {
        if (!IsValid || destination.Length < SerializationWidth)
        {
            bytesWritten = 0;
            return false;
        }
        global::System.Buffers.Binary.BinaryPrimitives.WriteInt64{{order}}(destination, __ssnRaw);
        bytesWritten = SerializationWidth;
        return true;
    }

    /// <summary>Formats a valid value as an exact integer or dyadic rational, or "&lt;invalid&gt;" if uninitialized.</summary>
    public {{memberReadOnly}}override string ToString()
    {
        if (!IsValid) return "<invalid>";
        if (__ssnRaw % Scale == 0) return (__ssnRaw / Scale).ToString("D", {{InvariantCulture}});
        return __ssnRaw.ToString("D", {{InvariantCulture}}) + "/2^" + FractionalBits.ToString("D", {{InvariantCulture}});
    }

    /// <summary>Compares validity and raw scaled value. Two invalid values are equal.</summary>
    public {{memberReadOnly}}bool Equals({{self}} other) => IsValid == other.IsValid && (!IsValid || __ssnRaw == other.__ssnRaw);

    /// <inheritdoc/>
    public {{memberReadOnly}}override bool Equals(object? obj) => obj is {{self}} other && Equals(other);

    /// <inheritdoc/>
    public {{memberReadOnly}}override int GetHashCode() => IsValid ? __ssnRaw.GetHashCode() : 0;

    /// <summary>Orders invalid values before valid values, then orders by raw scaled value.</summary>
    public {{memberReadOnly}}int CompareTo({{self}} other) =>
        IsValid != other.IsValid ? (IsValid ? 1 : -1) : (!IsValid ? 0 : __ssnRaw.CompareTo(other.__ssnRaw));

    /// <summary>Tests value equality.</summary>
    public static bool operator ==({{self}} left, {{self}} right) => left.Equals(right);

    /// <summary>Tests value inequality.</summary>
    public static bool operator !=({{self}} left, {{self}} right) => !left.Equals(right);

    /// <summary>Checks whether the left value sorts after the right value.</summary>
    public static bool operator >({{self}} left, {{self}} right) => left.CompareTo(right) > 0;

    /// <summary>Checks whether the left value sorts before the right value.</summary>
    public static bool operator <({{self}} left, {{self}} right) => left.CompareTo(right) < 0;

    /// <summary>Checks whether the left value sorts at or after the right value.</summary>
    public static bool operator >=({{self}} left, {{self}} right) => left.CompareTo(right) >= 0;

    /// <summary>Checks whether the left value sorts at or before the right value.</summary>
    public static bool operator <=({{self}} left, {{self}} right) => left.CompareTo(right) <= 0;

    {{GeneratedMember}}
    private static {{result}} __ssnQuantize(global::System.Int128 numerator, global::System.Int128 denominator, {{FixedRounding}} rounding, bool applyPolicy = true)
    {
        if ((byte)rounding > (byte){{FixedRounding}}.AwayFromZero)
            return {{result}}.Fail({{ArithmeticError}}.OutOfRange);
        if (denominator == 0)
            return {{result}}.Fail({{ArithmeticError}}.DivideByZero);
        if (denominator < 0) { numerator = -numerator; denominator = -denominator; }
        global::System.Int128 quotient = numerator / denominator;
        global::System.Int128 remainder = numerator % denominator;
        if (remainder != 0)
        {
            if (rounding == {{FixedRounding}}.Exact)
                return {{result}}.Fail({{ArithmeticError}}.Inexact);
            global::System.Int128 magnitude = remainder < 0 ? -remainder : remainder;
            bool increment = rounding switch
            {
                {{FixedRounding}}.AwayFromZero => true,
                {{FixedRounding}}.Floor => numerator < 0,
                {{FixedRounding}}.Ceiling => numerator > 0,
                {{FixedRounding}}.ToEven => magnitude * 2 > denominator || (magnitude * 2 == denominator && (quotient & 1) != 0),
                _ => false
            };
            if (increment) quotient += numerator < 0 ? -1 : 1;
        }
        return applyPolicy ? __ssnFinish(quotient) : __ssnAdmit(quotient);
    }

    {{GeneratedMember}}
    private static {{result}} __ssnAdmit(global::System.Int128 raw)
    {
        if (raw > MaximumRaw) return {{result}}.Fail({{ArithmeticError}}.Overflow);
        if (raw < MinimumRaw) return {{result}}.Fail({{ArithmeticError}}.Underflow);
        return {{result}}.Ok(new {{self}}((long)raw));
    }

    {{GeneratedMember}}
    private static {{result}} __ssnFinish(global::System.Int128 raw)
    {
{{RenderFinishBody(model, self, result)}}
    }{{jsonConverter}}
}
""";
    }

    private static string RenderFinishBody(FixedDomainModel model, string self, string result)
    {
        if (model.Options.OverflowPolicy == nameof(PolicyOption.Saturate))
        {
            return $$"""
        if (raw > MaximumRaw) return {{result}}.Ok(new {{self}}(MaximumRaw));
        if (raw < MinimumRaw) return {{result}}.Ok(new {{self}}(MinimumRaw));
        return {{result}}.Ok(new {{self}}((long)raw));
""";
        }

        if (model.Options.OverflowPolicy == nameof(PolicyOption.Wrap))
        {
            if (model.Options.WrapWithinDomain)
            {
                return $$"""
        global::System.UInt128 width = (global::System.UInt128)((global::System.Int128)MaximumRaw - MinimumRaw) + 1;
        global::System.Int128 offset = raw - MinimumRaw;
        global::System.UInt128 rem;
        if (offset >= 0)
        {
            rem = (global::System.UInt128)offset % width;
        }
        else
        {
            global::System.UInt128 absOffset = (global::System.UInt128)(-offset);
            global::System.UInt128 mod = absOffset % width;
            rem = mod == 0 ? 0 : width - mod;
        }
        long wrapped = (long)((global::System.Int128)MinimumRaw + (global::System.Int128)rem);
        return {{result}}.Ok(new {{self}}(wrapped));
""";
            }

            return $$"""
        long wrapped = unchecked((long)raw);
        if (wrapped < MinimumRaw || wrapped > MaximumRaw)
            return {{result}}.Fail({{ArithmeticError}}.OutOfRange);
        return {{result}}.Ok(new {{self}}(wrapped));
""";
        }

        if (model.Options.OverflowPolicy == nameof(PolicyOption.Throw))
        {
            return $$"""
        if (raw > MaximumRaw || raw < MinimumRaw)
            throw new global::System.OverflowException("Fixed-point value is outside the declared domain range.");
        return {{result}}.Ok(new {{self}}((long)raw));
""";
        }

        return $$"""
        if (raw > MaximumRaw) return {{result}}.Fail({{ArithmeticError}}.Overflow);
        if (raw < MinimumRaw) return {{result}}.Fail({{ArithmeticError}}.Underflow);
        return {{result}}.Ok(new {{self}}((long)raw));
""";
    }

    private static string RenderJsonConverter(string self) => $$"""


    {{GeneratedMember}}
    private sealed class __ssnJsonConverter : global::System.Text.Json.Serialization.JsonConverter<{{self}}>
    {
        public override {{self}} Read(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Type typeToConvert, global::System.Text.Json.JsonSerializerOptions options)
        {
            if (reader.TokenType is global::System.Text.Json.JsonTokenType.String or global::System.Text.Json.JsonTokenType.Number)
            {
                if (!reader.HasValueSequence && {{self}}.TryParse(reader.ValueSpan, out var fastValue))
                    return fastValue;
                if (reader.TokenType == global::System.Text.Json.JsonTokenType.String &&
                    reader.GetString() is { } text &&
                    {{self}}.TryParse(global::System.MemoryExtensions.AsSpan(text), out var value))
                    return value;
            }

            throw new global::System.Text.Json.JsonException("JSON value is not a valid bounded fixed-point value.");
        }

        public override void Write(global::System.Text.Json.Utf8JsonWriter writer, {{self}} value, global::System.Text.Json.JsonSerializerOptions options)
        {
            if (!value.IsValid)
                throw new global::System.Text.Json.JsonException("Cannot serialize an uninitialized bounded fixed-point value.");

            global::System.Span<byte> buffer = stackalloc byte[96];
            if (!value.TryFormat(buffer, out int written))
                throw new global::System.Text.Json.JsonException("Failed to format bounded fixed-point value.");

            writer.WriteStringValue(buffer[..written]);
        }

        public override {{self}} ReadAsPropertyName(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Type typeToConvert, global::System.Text.Json.JsonSerializerOptions options)
        {
            if (!reader.HasValueSequence && {{self}}.TryParse(reader.ValueSpan, out var fastValue))
                return fastValue;
            if (reader.GetString() is { } text && {{self}}.TryParse(global::System.MemoryExtensions.AsSpan(text), out var value))
                return value;

            throw new global::System.Text.Json.JsonException("JSON property name is not a valid bounded fixed-point value.");
        }

        public override void WriteAsPropertyName(global::System.Text.Json.Utf8JsonWriter writer, {{self}} value, global::System.Text.Json.JsonSerializerOptions options)
        {
            if (!value.IsValid)
                throw new global::System.Text.Json.JsonException("Cannot serialize an uninitialized bounded fixed-point value.");

            global::System.Span<byte> buffer = stackalloc byte[96];
            if (!value.TryFormat(buffer, out int written))
                throw new global::System.Text.Json.JsonException("Failed to format bounded fixed-point value.");

            writer.WritePropertyName(buffer[..written]);
        }
    }
""";

    private static DiagnosticDescriptor Rule(string id, string title, string message) =>
        new(id, title, message, "SharpSafeNumerics.Generator", DiagnosticSeverity.Error, true);

    private static bool HasInstanceState(ISymbol member, System.Threading.CancellationToken cancellationToken) =>
        member is IFieldSymbol { IsStatic: false } ||
        member is IEventSymbol { IsStatic: false } &&
        member.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax(cancellationToken)
            .AncestorsAndSelf().Any(static node => node is EventFieldDeclarationSyntax));

    private static bool HasUnsupportedLayout(AttributeData attribute)
    {
        string? name = attribute.AttributeClass?.ToDisplayString();
        if (name == "System.Runtime.CompilerServices.InlineArrayAttribute")
            return true;
        if (name != "System.Runtime.InteropServices.StructLayoutAttribute" ||
            attribute.ConstructorArguments.Length != 1)
            return false;
        return attribute.ConstructorArguments[0].Value is (int)LayoutKind.Explicit or (short)LayoutKind.Explicit;
    }

    private static string NamespaceName(INamespaceSymbol symbol)
    {
        if (symbol.IsGlobalNamespace) return string.Empty;
        var prefix = NamespaceName(symbol.ContainingNamespace);
        return prefix.Length == 0 ? Identifier(symbol.Name) : prefix + "." + Identifier(symbol.Name);
    }

    private static string Identifier(string name) =>
        SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None
            ? "@" + name
            : name;

    private static string HintName(INamedTypeSymbol symbol)
    {
        using var sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes("Fixed:" + symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
        return BitConverter.ToString(hash).Replace("-", string.Empty) + ".SharpSafeNumerics.Fixed.g.cs";
    }

    private static bool TryGetOptions(AttributeData attribute, out FixedOptions options, out string invalid)
    {
        options = new FixedOptions();
        foreach (var argument in attribute.NamedArguments)
        {
            invalid = argument.Key;
            switch (argument.Key)
            {
                case "OverflowPolicy" when argument.Value.Value is byte policy && policy <= (byte)PolicyOption.Throw:
                    options.OverflowPolicy = ((PolicyOption)policy).ToString();
                    break;
                case "DefaultPolicy" when argument.Value.Value is byte defaultPolicy && defaultPolicy <= (byte)DefaultOption.ZeroValid:
                    options.DefaultPolicy = ((DefaultOption)defaultPolicy).ToString();
                    break;
                case "Endianness" when argument.Value.Value is byte endian && endian <= (byte)EndianOption.BigEndian:
                    options.Endianness = ((EndianOption)endian).ToString();
                    break;
                case "Unit" when argument.Value.IsNull:
                    break;
                case "Unit" when argument.Value.Value is string unit &&
                    !string.IsNullOrWhiteSpace(unit) && !unit.Any(char.IsControl):
                    options.Unit = unit;
                    break;
                case "WrapWithinDomain" when argument.Value.Value is bool wrapWithinDomain:
                    options.WrapWithinDomain = wrapWithinDomain;
                    break;
                case "GenerateJsonConverter" when argument.Value.Value is bool generateJson:
                    options.GenerateJsonConverter = generateJson;
                    break;
                default:
                    return false;
            }
        }
        invalid = string.Empty;
        return true;
    }

    private enum PolicyOption : byte { Reject, Saturate, Wrap, Throw }
    private enum DefaultOption : byte { Invalid, ZeroValid }
    private enum EndianOption : byte { LittleEndian, BigEndian }

    internal sealed class FixedOptions : IEquatable<FixedOptions>
    {
        public string OverflowPolicy { get; set; } = nameof(PolicyOption.Reject);
        public string DefaultPolicy { get; set; } = nameof(DefaultOption.Invalid);
        public string Endianness { get; set; } = nameof(EndianOption.LittleEndian);
        public string? Unit { get; set; }
        public bool WrapWithinDomain { get; set; }
        public bool GenerateJsonConverter { get; set; }

        public bool Equals(FixedOptions? other) =>
            other is not null &&
            OverflowPolicy == other.OverflowPolicy &&
            DefaultPolicy == other.DefaultPolicy &&
            Endianness == other.Endianness &&
            Unit == other.Unit &&
            WrapWithinDomain == other.WrapWithinDomain &&
            GenerateJsonConverter == other.GenerateJsonConverter;

        public override bool Equals(object? obj) => obj is FixedOptions other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = OverflowPolicy.GetHashCode();
                hash = (hash * 397) ^ DefaultPolicy.GetHashCode();
                hash = (hash * 397) ^ Endianness.GetHashCode();
                hash = (hash * 397) ^ (Unit?.GetHashCode() ?? 0);
                hash = (hash * 397) ^ (WrapWithinDomain ? 1 : 0);
                return (hash * 397) ^ (GenerateJsonConverter ? 1 : 0);
            }
        }
    }

    internal sealed class FixedDomainModel(string @namespace, string name, string hintName, bool isPublic, bool isReadOnly,
        int fractionalBits, long minimumRaw, long maximumRaw, FixedOptions options) : IEquatable<FixedDomainModel>
    {
        public string Namespace { get; } = @namespace;
        public string Name { get; } = name;
        public string HintName { get; } = hintName;
        public bool IsPublic { get; } = isPublic;
        public bool IsReadOnly { get; } = isReadOnly;
        public int FractionalBits { get; } = fractionalBits;
        public long MinimumRaw { get; } = minimumRaw;
        public long MaximumRaw { get; } = maximumRaw;
        public FixedOptions Options { get; } = options;

        public bool Equals(FixedDomainModel? other) =>
            other is not null &&
            Namespace == other.Namespace &&
            Name == other.Name &&
            HintName == other.HintName &&
            IsPublic == other.IsPublic &&
            IsReadOnly == other.IsReadOnly &&
            FractionalBits == other.FractionalBits &&
            MinimumRaw == other.MinimumRaw &&
            MaximumRaw == other.MaximumRaw &&
            Options.Equals(other.Options);

        public override bool Equals(object? obj) => obj is FixedDomainModel other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Namespace.GetHashCode();
                hash = (hash * 397) ^ Name.GetHashCode();
                hash = (hash * 397) ^ HintName.GetHashCode();
                hash = (hash * 397) ^ (IsPublic ? 1 : 0);
                hash = (hash * 397) ^ (IsReadOnly ? 1 : 0);
                hash = (hash * 397) ^ FractionalBits;
                hash = (hash * 397) ^ MinimumRaw.GetHashCode();
                hash = (hash * 397) ^ MaximumRaw.GetHashCode();
                return (hash * 397) ^ Options.GetHashCode();
            }
        }
    }

    internal sealed class GenerationResult(FixedDomainModel? model, Diagnostic? diagnostic) : IEquatable<GenerationResult>
    {
        public FixedDomainModel? Model { get; } = model;
        public Diagnostic? Diagnostic { get; } = diagnostic;

        public bool Equals(GenerationResult? other) =>
            other is not null &&
            Equals(Model, other.Model) &&
            Equals(Diagnostic, other.Diagnostic);

        public override bool Equals(object? obj) => obj is GenerationResult other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((Model?.GetHashCode() ?? 0) * 397) ^ (Diagnostic?.GetHashCode() ?? 0);
            }
        }
    }
}
