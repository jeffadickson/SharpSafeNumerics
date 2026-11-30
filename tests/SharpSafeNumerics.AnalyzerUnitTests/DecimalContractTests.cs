// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using SharpSafeNumerics.Analyzers;
using Xunit;

namespace SharpSafeNumerics.AnalyzerUnitTests;

/// <summary>Checks optional decimal contracts against actual separately compiled metadata.</summary>
public sealed class DecimalContractTests
{
    [Theory]
    [InlineData(true, false, "SSN1003")]
    [InlineData(false, true, "SSN1003")]
    [InlineData(false, false, null)]
    public async Task Result_registration_handles_isolated_optional_references(bool core, bool decimals, string? expected)
    {
        // TPA includes project dependencies in a test host. Remove every library assembly
        // before explicitly choosing references, so optional-assembly absence is real.
        var references = FrameworkReferences().ToList();
        if (core) references.Add(MetadataReference.CreateFromFile(typeof(SafeInteger).Assembly.Location));
        if (decimals) references.Add(MetadataReference.CreateFromFile(typeof(SafeDecimal).Assembly.Location));
        string result = core ? "SharpSafeNumerics.NumericResult<int>" : decimals
            ? "SharpSafeNumerics.DecimalResult<int>" : "int";
        var compilation = CreateCompilation($$"""
            class Consumer
            {
                static {{result}} Result() => default;
                static void Run() { Result(); }
            }
            """, "IsolatedConsumer", references);
        var diagnostics = await AnalyzeCompilation(compilation);
        if (expected is null) Assert.Empty(diagnostics);
        else Assert.Equal(expected, Assert.Single(diagnostics).Id);
    }

    [Theory]
    [InlineData("SharpSafeNumerics.Core", "NumericResult")]
    [InlineData("SharpSafeNumerics.Decimal", "DecimalResult")]
    [InlineData("SharpSafeNumerics.Decimal", "IeeeDecimalResult")]
    public async Task Library_source_compilations_resolve_their_own_result_contract(string assemblyName, string result)
    {
        // An analyzer also runs while building its contract assembly. These minimal source
        // contracts isolate that supported resolution path from external library metadata.
        var compilation = CreateCompilation($$"""
            namespace SharpSafeNumerics
            {
                public readonly struct {{result}}<T> where T : struct { }
                class Consumer
                {
                    static {{result}}<int> Result() => default;
                    static void Run() { Result(); }
                }
            }
            """, assemblyName, FrameworkReferences());
        Assert.Equal("SSN1003", Assert.Single(await AnalyzeCompilation(compilation)).Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Decimal_results_are_checked_with_global_and_alias_only_metadata(bool aliasOnly)
    {
        var diagnostics = await Analyze("""
            class Consumer
            {
                static DecimalResult<Decimal32> Result() => default;
                static void Run() { Result(); _ = Result(); }
            }
            """, aliasOnly);
        Assert.Equal(new[] { "SSN1003", "SSN1003" }, diagnostics.Select(d => d.Id));
    }

    [Theory]
    [InlineData("TryAdd", "value, value")]
    [InlineData("TrySubtract", "value, value")]
    [InlineData("TryMultiply", "value, value")]
    [InlineData("TryDivide", "value, value")]
    [InlineData("TryConvert<Decimal32, Decimal64>", "value")]
    public async Task Allocating_decimal_helpers_warn_only_inside_strict_scope(string method, string arguments)
    {
        string call = $"SafeDecimal.{method}({arguments})";
        var diagnostics = await Analyze($$"""
            class Consumer
            {
                [StrictNumeric] static void Strict(Decimal32 value) { var result = {{call}}; }
                static void Loose(Decimal32 value) { var result = {{call}}; }
            }
            """);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("SSN1007", diagnostic.Id);
        Assert.Equal(call, diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan));
        Assert.Contains("decimal exactness", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
    }

    [Fact]
    public async Task Negation_and_observed_results_do_not_warn()
    {
        Assert.Empty(await Analyze("""
            [StrictNumeric] class Consumer
            {
                static DecimalResult<Decimal32> Run(Decimal32 value) => SafeDecimal.TryNegate(value);
            }
            """));
    }

    [Fact]
    public async Task Nullable_and_out_decimal_results_cannot_be_discarded()
    {
        var diagnostics = await Analyze("""
            class Consumer
            {
                static DecimalResult<Decimal32>? Result() => default;
                static void Write(out DecimalResult<Decimal32> value) { value = default; }
                static void Run() { _ = Result(); Write(out _); }
            }
            """);
        Assert.Equal(new[] { "SSN1003", "SSN1003" }, diagnostics.Select(d => d.Id));
    }

    [Fact]
    public async Task Alias_only_decimal_helpers_preserve_both_contracts()
    {
        var diagnostics = await Analyze("""
            [StrictNumeric] class Consumer
            {
                static void Run(Decimal32 value) { Optional.SafeDecimal.TryAdd(value, value); }
            }
            """, aliasOnly: true);
        Assert.Equal(new[] { "SSN1003", "SSN1007" }, diagnostics.Select(d => d.Id).Order());
    }

    [Fact]
    public async Task Lookalike_contracts_from_an_unrelated_assembly_do_not_match()
    {
        var fake = CreateCompilation("""
            namespace SharpSafeNumerics
            {
                public struct DecimalResult<T>;
                public static class SafeDecimal
                {
                    public static DecimalResult<T> TryAdd<T>(T a, T b) => default;
                }
            }
            """, "Unrelated.Decimal", References());
        using var stream = new MemoryStream();
        Assert.True(fake.Emit(stream).Success);
        var reference = MetadataReference.CreateFromImage(stream.ToArray()).WithAliases(["fake"]);
        Assert.Empty(await Analyze("""
            [StrictNumeric] class Consumer
            {
                static void Run(int value) { fake::SharpSafeNumerics.SafeDecimal.TryAdd(value, value); }
            }
            """, additional: reference));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ieee_results_include_nullable_out_and_alias_only_discards(bool aliasOnly)
    {
        // Losing any of these results loses IEEE flags and possible trap/API errors.
        var diagnostics = await Analyze("""
            class Consumer
            {
                static IeeeDecimalResult<Decimal32> Result() => default;
                static IeeeDecimalResult<Decimal32>? OptionalResult() => default;
                static void Write(out IeeeDecimalResult<Decimal32> value) { value = default; }
                static void Run() { Result(); _ = Result(); _ = OptionalResult(); Write(out _); }
                static IeeeDecimalResult<Decimal32> Observed() => Result();
            }
            """, aliasOnly);
        Assert.Equal(Enumerable.Repeat("SSN1003", 4), diagnostics.Select(d => d.Id));
    }

    [Fact]
    public async Task Ieee_result_without_core_reference_still_registers_discard_analysis()
    {
        var references = FrameworkReferences().Append(MetadataReference.CreateFromFile(typeof(SafeDecimal).Assembly.Location));
        var compilation = CreateCompilation("""
            class Consumer
            {
                static SharpSafeNumerics.IeeeDecimalResult<int> Result() => default;
                static void Run() { Result(); }
            }
            """, "IeeeOnlyConsumer", references);
        Assert.Equal("SSN1003", Assert.Single(await AnalyzeCompilation(compilation)).Id);
    }

    [Theory]
    [InlineData("Add(value, value)")]
    [InlineData("FromInteger(123)")]
    [InlineData("ToBinary<double>(value)")]
    [InlineData("EncodeBinary(value)")]
    [InlineData("Sin(value)")]
    [InlineData("Parse(\"1.25\")")]
    public async Task Ieee_allocating_operations_warn_at_authentic_generic_helper_calls(string operation)
    {
        string call = "IeeeDecimal<Decimal32>." + operation;
        var diagnostics = await Analyze($$"""
            class Consumer
            {
                [StrictNumeric] static void Strict(Decimal32 value) { var result = {{call}}; }
                static void Loose(Decimal32 value) { var result = {{call}}; }
            }
            """);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("SSN1007", diagnostic.Id);
        Assert.Equal(call, diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan));
    }

    [Theory]
    [InlineData("Copy(value)")]
    [InlineData("Negate(value)")]
    [InlineData("Abs(value)")]
    [InlineData("CopySign(value, value)")]
    [InlineData("IsSignMinus(value)")]
    [InlineData("Radix()")]
    [InlineData("IsFinite(value)")]
    [InlineData("IsCanonical(value)")]
    [InlineData("TotalOrder(value, value)")]
    [InlineData("RoundToIntegral(value)")]
    [InlineData("EncodeBinaryBits(value)")]
    [InlineData("GetPayloadBits(value)")]
    [InlineData("CreateNaNBits(7)")]
    [InlineData("Minimum(value, value)")]
    [InlineData("QuietLessEqual(value, value)")]
    [InlineData("LogB(value)")]
    [InlineData("GetQuantum(value)")]
    public async Task Proven_nonallocating_ieee_helpers_do_not_warn(string operation)
    {
        Assert.Empty(await Analyze($$"""
            class Consumer
            {
                [StrictNumeric] static void Run(Decimal32 value) { var result = IeeeDecimal<Decimal32>.{{operation}}; }
            }
            """));
    }

    [Fact]
    public async Task Decimal_result_throwing_Value_reads_are_rejected_in_strict_scope()
    {
        var diagnostics = await Analyze("""
            [StrictNumeric] class Consumer
            {
                static Decimal32 ReadSafe(DecimalResult<Decimal32> result) => result.Value;
                static Decimal32 ReadIeee(IeeeDecimalResult<Decimal32> result) => result.Value;
                static bool Safe(DecimalResult<Decimal32> result, out Decimal32 value) => result.TryGetValue(out value);
                static bool SafeIeee(IeeeDecimalResult<Decimal32> result, out Decimal32 value) => result.TryGetValue(out value);
                static string Name(DecimalResult<Decimal32> result) => nameof(result.Value);
            }
            """);
        Assert.Equal(new[] { "SSN1006", "SSN1006" }, diagnostics.Select(d => d.Id));
    }

    [Fact]
    public async Task Ieee_alias_only_calls_preserve_both_diagnostics()
    {
        var diagnostics = await Analyze("""
            [StrictNumeric] class Consumer
            {
                static void Run(Decimal32 value) { Optional.IeeeDecimal<Decimal32>.Add(value, value); }
            }
            """, aliasOnly: true);
        Assert.Equal(new[] { "SSN1003", "SSN1007" }, diagnostics.Select(d => d.Id).Order());
    }

    [Fact]
    public async Task Unrelated_ieee_lookalikes_do_not_match_authentic_optional_contracts()
    {
        var fake = CreateCompilation("""
            namespace SharpSafeNumerics
            {
                public struct IeeeDecimalResult<T>;
                public static class IeeeDecimal<T>
                {
                    public static IeeeDecimalResult<T> Add(T a, T b) => default;
                }
            }
            """, "Unrelated.IeeeDecimal", References());
        using var stream = new MemoryStream();
        Assert.True(fake.Emit(stream).Success);
        var reference = MetadataReference.CreateFromImage(stream.ToArray()).WithAliases(["fake"]);
        Assert.Empty(await Analyze("""
            [StrictNumeric] class Consumer
            {
                static void Run(int value) { fake::SharpSafeNumerics.IeeeDecimal<int>.Add(value, value); }
            }
            """, additional: reference));
    }

    [Fact]
    public async Task All_non_allocating_ieee_decimal_methods_do_not_warn_SSN1007()
    {
        var diagnostics = await Analyze("""
            class Consumer
            {
                [StrictNumeric]
                static void Strict(Decimal64 a, Decimal64 b, Span<char> chars, Span<byte> bytes)
                {
                    var r01 = IeeeDecimal<Decimal64>.Copy(a);
                    var r02 = IeeeDecimal<Decimal64>.Negate(a);
                    var r03 = IeeeDecimal<Decimal64>.Abs(a);
                    var r04 = IeeeDecimal<Decimal64>.CopySign(a, b);
                    var r05 = IeeeDecimal<Decimal64>.IsSignMinus(a);
                    var r06 = IeeeDecimal<Decimal64>.Radix();
                    var r07 = IeeeDecimal<Decimal64>.Format(a, chars);
                    var r08 = IeeeDecimal<Decimal64>.FormatUtf8(a, bytes);
                    var r09 = IeeeDecimal<Decimal64>.IsCanonical(a);
                    var r10 = IeeeDecimal<Decimal64>.IsSignaling(a);
                    var r11 = IeeeDecimal<Decimal64>.Class(a);
                    var r12 = IeeeDecimal<Decimal64>.CompareQuiet(a, b);
                    var r13 = IeeeDecimal<Decimal64>.CompareSignaling(a, b);
                    var r14 = IeeeDecimal<Decimal64>.TotalOrder(a, b);
                    var r15 = IeeeDecimal<Decimal64>.TotalOrderMag(a, b);
                    var r16 = IeeeDecimal<Decimal64>.SameQuantum(a, b);
                    var r17 = IeeeDecimal<Decimal64>.Quantum(a);
                    var r18 = IeeeDecimal<Decimal64>.NextUp(a);
                    var r19 = IeeeDecimal<Decimal64>.NextDown(a);
                    var r20 = IeeeDecimal<Decimal64>.Quantize(a, b);
                    var r21 = IeeeDecimal<Decimal64>.FromDecimal(1m);
                    var r22 = IeeeDecimal<Decimal64>.ToDecimal(a);
                    var r23 = IeeeDecimal<Decimal64>.RoundToIntegral(a);
                    var r24 = IeeeDecimal<Decimal64>.RoundToIntegralExact(a);
                    var r25 = IeeeDecimal<Decimal64>.EncodeBinaryBits(a);
                    var r26 = IeeeDecimal<Decimal64>.EncodeDecimalBits(a);
                    var r27 = IeeeDecimal<Decimal64>.DecodeBinaryBits(0UL);
                    var r28 = IeeeDecimal<Decimal64>.DecodeDecimalBits(0UL);
                    var r29 = IeeeDecimal<Decimal64>.GetPayloadBits(a);
                    var r30 = IeeeDecimal<Decimal64>.CreateNaNBits(0UL);
                    var r31 = IeeeDecimal<Decimal64>.SetPayload(a);
                    var r32 = IeeeDecimal<Decimal64>.SetPayloadSignaling(a);
                    var r33 = IeeeDecimal<Decimal64>.IsFinite(a);
                    var r34 = IeeeDecimal<Decimal64>.IsInfinite(a);
                    var r35 = IeeeDecimal<Decimal64>.IsNaN(a);
                    var r36 = IeeeDecimal<Decimal64>.IsZero(a);
                    var r37 = IeeeDecimal<Decimal64>.IsNormal(a);
                    var r38 = IeeeDecimal<Decimal64>.IsSubnormal(a);
                    var r39 = IeeeDecimal<Decimal64>.LogB(a);
                    var r40 = IeeeDecimal<Decimal64>.QuietEqual(a, b);
                    var r41 = IeeeDecimal<Decimal64>.SignalingEqual(a, b);
                    var r42 = IeeeDecimal<Decimal64>.QuietNotEqual(a, b);
                    var r43 = IeeeDecimal<Decimal64>.SignalingNotEqual(a, b);
                    var r44 = IeeeDecimal<Decimal64>.QuietGreater(a, b);
                    var r45 = IeeeDecimal<Decimal64>.SignalingGreater(a, b);
                    var r46 = IeeeDecimal<Decimal64>.QuietGreaterEqual(a, b);
                    var r47 = IeeeDecimal<Decimal64>.SignalingGreaterEqual(a, b);
                    var r48 = IeeeDecimal<Decimal64>.QuietLess(a, b);
                    var r49 = IeeeDecimal<Decimal64>.SignalingLess(a, b);
                    var r50 = IeeeDecimal<Decimal64>.QuietLessEqual(a, b);
                    var r51 = IeeeDecimal<Decimal64>.SignalingLessEqual(a, b);
                    var r52 = IeeeDecimal<Decimal64>.QuietUnordered(a, b);
                    var r53 = IeeeDecimal<Decimal64>.QuietNotGreater(a, b);
                    var r54 = IeeeDecimal<Decimal64>.SignalingNotGreater(a, b);
                    var r55 = IeeeDecimal<Decimal64>.QuietLessUnordered(a, b);
                    var r56 = IeeeDecimal<Decimal64>.SignalingLessUnordered(a, b);
                    var r57 = IeeeDecimal<Decimal64>.QuietNotLess(a, b);
                    var r58 = IeeeDecimal<Decimal64>.SignalingNotLess(a, b);
                    var r59 = IeeeDecimal<Decimal64>.QuietGreaterUnordered(a, b);
                    var r60 = IeeeDecimal<Decimal64>.SignalingGreaterUnordered(a, b);
                    var r61 = IeeeDecimal<Decimal64>.QuietOrdered(a, b);
                    var r62 = IeeeDecimal<Decimal64>.Minimum(a, b);
                    var r63 = IeeeDecimal<Decimal64>.Maximum(a, b);
                    var r64 = IeeeDecimal<Decimal64>.MinimumNumber(a, b);
                    var r65 = IeeeDecimal<Decimal64>.MaximumNumber(a, b);
                    var r66 = IeeeDecimal<Decimal64>.MinimumMagnitude(a, b);
                    var r67 = IeeeDecimal<Decimal64>.MaximumMagnitude(a, b);
                    var r68 = IeeeDecimal<Decimal64>.MinimumMagnitudeNumber(a, b);
                    var r69 = IeeeDecimal<Decimal64>.MaximumMagnitudeNumber(a, b);
                }
            }
            """);
        Assert.Empty(diagnostics);
    }

    private static MetadataReference[] References() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Append(typeof(SafeInteger).Assembly.Location)
        .Where(path => !string.Equals(path, typeof(SafeDecimal).Assembly.Location, StringComparison.OrdinalIgnoreCase))
        .Distinct(StringComparer.OrdinalIgnoreCase).Select(path => MetadataReference.CreateFromFile(path)).ToArray();

    private static IEnumerable<MetadataReference> FrameworkReferences() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Where(path => !Path.GetFileName(path).StartsWith("SharpSafeNumerics.", StringComparison.OrdinalIgnoreCase))
        .Distinct(StringComparer.OrdinalIgnoreCase).Select(path => MetadataReference.CreateFromFile(path));

    private static CSharpCompilation CreateCompilation(string code, string name, IEnumerable<MetadataReference> references) =>
        CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.CSharp15))],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    private static async Task<Diagnostic[]> Analyze(string source, bool aliasOnly = false, MetadataReference? additional = null)
    {
        var decimalReference = MetadataReference.CreateFromFile(typeof(SafeDecimal).Assembly.Location);
        string preamble = (additional is null ? "" : "extern alias fake; ") +
            "using System; using System.Numerics; using SharpSafeNumerics;\n";
        if (aliasOnly)
        {
            decimalReference = decimalReference.WithAliases(["optional"]);
            preamble = "extern alias optional; using System; using System.Numerics; using SharpSafeNumerics; " +
                "using Optional = optional::SharpSafeNumerics;\n";
        }
        if (aliasOnly) source = System.Text.RegularExpressions.Regex.Replace(source, @"\b(?:IeeeDecimalResult|DecimalResult)<", "Optional.$0");
        var references = References().Append(decimalReference);
        if (additional is not null) references = references.Append(additional);
        var compilation = CreateCompilation(preamble + source, "DecimalConsumer", references);
        return await AnalyzeCompilation(compilation);
    }

    private static async Task<Diagnostic[]> AnalyzeCompilation(CSharpCompilation compilation)
    {
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new StrictNumericAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
        return diagnostics.OrderBy(d => d.Location.SourceSpan.Start).ToArray();
    }
}


