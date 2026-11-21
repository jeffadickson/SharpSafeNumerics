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
        "__ssnRaw", "__ssnValid", "__ssnQuantize", "__ssnFinish",
        "FractionalBits", "Scale", "MinimumRaw", "MaximumRaw", "DefaultPolicy",
        "SerializationWidth", "SerializationEndianness", "Unit",
        "IsValid", "RawValue", "TryGetRawValue", "TryCreateFromRaw",
        "get_IsValid", "get_RawValue",
        "FromInt64", "FromRatio", "ToInt64",
        "Add", "Subtract", "Multiply", "Divide", "Negate", "Min", "Max",
        "TryRead", "TryWrite",
        "ToString", "Equals", "GetHashCode", "CompareTo",
        "op_Equality", "op_Inequality", "op_LessThan", "op_GreaterThan", "op_LessThanOrEqual", "op_GreaterThanOrEqual"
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

        return $$"""
// <auto-generated/>
#nullable enable
{{ns}}/// <summary>A signed fixed-point value with {{model.FractionalBits}} fractional bits constrained to its declared inclusive raw range.</summary>
[global::System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
{{access}} {{readOnly}}partial struct {{model.Name}} : global::System.IEquatable<{{self}}>, global::System.IComparable<{{self}}>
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
    public static {{result}} FromInt64(long value) => __ssnFinish((global::System.Int128)value * Scale);

    /// <summary>Quantizes an exact signed ratio into the domain under the chosen rounding policy.</summary>
    public static {{result}} FromRatio(long numerator, long denominator, {{FixedRounding}} rounding = {{FixedRounding}}.Exact) =>
        __ssnQuantize((global::System.Int128)numerator * Scale, denominator, rounding);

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

    /// <summary>Adds two domain values without wrapping or saturation.</summary>
    public {{memberReadOnly}}{{result}} Add({{self}} other) =>
        IsValid && other.IsValid ? __ssnFinish((global::System.Int128)__ssnRaw + other.__ssnRaw) : default;

    /// <summary>Subtracts two domain values without wrapping or saturation.</summary>
    public {{memberReadOnly}}{{result}} Subtract({{self}} other) =>
        IsValid && other.IsValid ? __ssnFinish((global::System.Int128)__ssnRaw - other.__ssnRaw) : default;

    /// <summary>Multiplies two domain values with an exact wide intermediate before quantizing.</summary>
    public {{memberReadOnly}}{{result}} Multiply({{self}} other, {{FixedRounding}} rounding = {{FixedRounding}}.Exact) =>
        IsValid && other.IsValid ? __ssnQuantize((global::System.Int128)__ssnRaw * other.__ssnRaw, Scale, rounding) : default;

    /// <summary>Divides two domain values with an exact scaled numerator before quantizing.</summary>
    public {{memberReadOnly}}{{result}} Divide({{self}} other, {{FixedRounding}} rounding = {{FixedRounding}}.Exact) =>
        IsValid && other.IsValid ? __ssnQuantize((global::System.Int128)__ssnRaw * Scale, other.__ssnRaw, rounding) : default;

    /// <summary>Negates this value if the negated result belongs to the domain.</summary>
    public {{memberReadOnly}}{{result}} Negate() =>
        IsValid ? __ssnFinish(-(global::System.Int128)__ssnRaw) : default;

    /// <summary>Returns the smaller of two values according to CompareTo ordering.</summary>
    public static {{self}} Min({{self}} left, {{self}} right) => left.CompareTo(right) <= 0 ? left : right;

    /// <summary>Returns the larger of two values according to CompareTo ordering.</summary>
    public static {{self}} Max({{self}} left, {{self}} right) => left.CompareTo(right) >= 0 ? left : right;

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
    private static {{result}} __ssnQuantize(global::System.Int128 numerator, global::System.Int128 denominator, {{FixedRounding}} rounding)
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
        return __ssnFinish(quotient);
    }

    {{GeneratedMember}}
    private static {{result}} __ssnFinish(global::System.Int128 raw)
    {
        if (raw > MaximumRaw) return {{result}}.Fail({{ArithmeticError}}.Overflow);
        if (raw < MinimumRaw) return {{result}}.Fail({{ArithmeticError}}.Underflow);
        return {{result}}.Ok(new {{self}}((long)raw));
    }
}
""";
    }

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
                default:
                    return false;
            }
        }
        invalid = string.Empty;
        return true;
    }

    private enum DefaultOption : byte { Invalid, ZeroValid }
    private enum EndianOption : byte { LittleEndian, BigEndian }

    private sealed class FixedOptions : IEquatable<FixedOptions>
    {
        public string DefaultPolicy { get; set; } = nameof(DefaultOption.Invalid);
        public string Endianness { get; set; } = nameof(EndianOption.LittleEndian);
        public string? Unit { get; set; }

        public bool Equals(FixedOptions? other) =>
            other is not null &&
            DefaultPolicy == other.DefaultPolicy &&
            Endianness == other.Endianness &&
            Unit == other.Unit;

        public override bool Equals(object? obj) => obj is FixedOptions other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = DefaultPolicy.GetHashCode();
                hash = (hash * 397) ^ Endianness.GetHashCode();
                return (hash * 397) ^ (Unit?.GetHashCode() ?? 0);
            }
        }
    }

    private sealed class FixedDomainModel(string @namespace, string name, string hintName, bool isPublic, bool isReadOnly,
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

    private sealed class GenerationResult(FixedDomainModel? model, Diagnostic? diagnostic) : IEquatable<GenerationResult>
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
