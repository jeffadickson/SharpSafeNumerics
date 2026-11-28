// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using SharpSafeNumerics.Analyzers;
using SharpSafeNumerics.Generator;
using Xunit;

namespace SharpSafeNumerics.AnalyzerUnitTests;

/// <summary>Verifies opt-in SSN1009 detection and automated StrictNumericCodeFixProvider rewrites.</summary>
public sealed class StrictNumericCodeFixTests
{
    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Append(typeof(SafeInteger).Assembly.Location)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(path => MetadataReference.CreateFromFile(path))
        .ToArray();

    [Fact]
    public async Task Ssn1009_is_opt_in_and_reports_checked_arithmetic_division_and_CreateChecked_when_enabled()
    {
        const string code = """
            using System.Numerics;
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static int CheckedAdd(int a, int b) => checked(a + b);
                static int Div(int a, int b) => a / b;
                static int Rem(int a, int b) => a % b;
                static byte CheckedConvert(int x) => byte.CreateChecked(x);
                static T GenericChecked<T>(int x) where T : INumberBase<T> => T.CreateChecked(x);
                static int Safe(int a, int b) => SafeInteger.TryAdd(a, b, out var s) == ArithmeticError.None ? s : 0;
            }
            """;

        // Disabled by default.
        var defaultDiags = await AnalyzeAsync(code, enableSsn1009: false);
        Assert.DoesNotContain(defaultDiags, d => d.Id == "SSN1009");

        // Reports all 5 throwing operations when explicitly enabled.
        var enabledDiags = await AnalyzeAsync(code, enableSsn1009: true);
        var ssn1009 = enabledDiags.Where(d => d.Id == "SSN1009").ToArray();
        Assert.Equal(5, ssn1009.Length);
    }

    [Fact]
    public async Task CodeFix_replaces_SSN1004_Throw_policy_with_Reject()
    {
        const string source = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static NumericResult<int> Run(int a, int b) => SafeInteger.Add(a, b, ArithmeticPolicy.Throw);
            }
            """;

        var fixedCode = await ApplyFixAsync(source, "SSN1004");
        Assert.Contains("SafeInteger.Add(a, b, ArithmeticPolicy.Reject)", fixedCode, StringComparison.Ordinal);
        Assert.Empty(await AnalyzeAsync(fixedCode, enableSsn1009: false));
    }

    [Fact]
    public async Task CodeFix_replaces_SSN1002_unchecked_add_and_negate_with_SafeInteger()
    {
        const string source = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static NumericResult<int> Sum(int a, int b)
                {
                    var result = a + b;
                    return SafeInteger.Add(result, 0);
                }
            }
            """;

        var fixedCode = await ApplyFixAsync(source, "SSN1002");
        Assert.Contains("SafeInteger.Add(a, b)", fixedCode, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CodeFix_replaces_SSN1009_division_with_SafeInteger_Divide()
    {
        const string source = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static NumericResult<int> Run(int a, int b)
                {
                    var q = a / b;
                    return SafeInteger.Add(q, 0);
                }
            }
            """;

        var fixedCode = await ApplyFixAsync(source, "SSN1009", enableSsn1009: true);
        Assert.Contains("SafeInteger.Divide(a, b)", fixedCode, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CodeFix_replaces_SSN1001_narrowing_local_cast_with_TryConvert()
    {
        const string source = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static byte Run(int x)
                {
                    byte b = (byte)x;
                    return b;
                }
            }
            """;

        var fixedCode = await ApplyFixAsync(source, "SSN1001");
        Assert.Contains("var bStatus = SafeInteger.TryConvert(x, out byte b);", fixedCode, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CodeFix_replaces_SSN1006_throwing_Value_read_with_TryGetValue()
    {
        const string source = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static int Run(NumericResult<int> result)
                {
                    int v = result.Value;
                    return v;
                }
            }
            """;

        var fixedCode = await ApplyFixAsync(source, "SSN1006");
        Assert.Contains("bool vOk = result.TryGetValue(out int v);", fixedCode, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CodeFix_replaces_SSN1008_invalid_default_with_TryCreate()
    {
        const string source = """
            using SharpSafeNumerics;

            [BoundedInteger(typeof(int), "1", "10")]
            public readonly partial struct Port;

            [StrictNumeric]
            class Consumer
            {
                static Port Run()
                {
                    Port p = default;
                    return p;
                }
            }
            """;

        var fixedCode = await ApplyFixAsync(source, "SSN1008", runGenerator: true);
        Assert.Contains("var pStatus = Port.TryCreate(Port.Minimum, out Port p);", fixedCode, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BoundedFixed_invalid_default_and_RawValue_are_diagnosed()
    {
        const string source = """
            using SharpSafeNumerics;

            [BoundedFixed(16, 1, 65536)]
            public readonly partial struct PositiveQ16;

            [StrictNumeric]
            class Consumer
            {
                static long Run()
                {
                    PositiveQ16 q = default;
                    return q.RawValue;
                }
            }
            """;

        var diags = await AnalyzeAsync(source, enableSsn1009: false, runGenerator: true);
        Assert.Contains(diags, d => d.Id == "SSN1008");
        Assert.Contains(diags, d => d.Id == "SSN1006");
    }

    [Fact]
    public async Task Ssn1010_reports_floating_point_to_integer_casts_in_strict_scope()
    {
        const string code = """
            using System;
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static int FromDouble(double x) => (int)x;
                static long FromFloat(float x) => (long)x;
                static byte FromDecimal(decimal x) => (byte)x;
                static int FromHalf(Half x) => (int)x;
            }
            """;

        var diags = await AnalyzeAsync(code, enableSsn1009: false);
        Assert.Equal(4, diags.Count(d => d.Id == "SSN1010"));
    }

    [Fact]
    public async Task Ssn1011_reports_unchecked_shifts_and_allows_safe_constant_shifts()
    {
        const string code = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static int VarLeft(int x, int n) => x << n;
                static int VarRight(int x, int n) => x >> n;
                static int OutOfRange(int x) => x << 32;
                static int NegShift(int x) => x << -1;
                static int SafeConst(int x) => (x << 3) | (x >> 31);
                static long SafeLongConst(long x) => x << 63;
                static long BadLongConst(long x) => x << 64;
            }
            """;

        var diags = await AnalyzeAsync(code, enableSsn1009: false);
        Assert.Equal(5, diags.Count(d => d.Id == "SSN1011"));
    }

    [Fact]
    public async Task CodeFix_captures_SSN1003_ignored_result()
    {
        const string source = """
            using SharpSafeNumerics;

            class Consumer
            {
                static void Run(int a, int b)
                {
                    SafeInteger.Add(a, b);
                }
            }
            """;

        var fixedCode = await ApplyFixAsync(source, "SSN1003");
        Assert.Contains("var result = SafeInteger.Add(a, b);", fixedCode, StringComparison.Ordinal);
        Assert.Empty(await AnalyzeAsync(fixedCode, enableSsn1009: false));
    }

    [Fact]
    public async Task CodeFix_replaces_SSN1005_CreateTruncating_with_TryConvert()
    {
        const string source = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static byte Convert(int x)
                {
                    byte b = byte.CreateTruncating(x);
                    return b;
                }
            }
            """;

        var fixedCode = await ApplyFixAsync(source, "SSN1005");
        Assert.Contains("var bStatus = SafeInteger.TryConvert(x, out byte b);", fixedCode, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CodeFix_replaces_SSN1002_compound_assignment_with_SafeInteger()
    {
        const string source = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static int Accumulate(int total, int delta)
                {
                    total += delta;
                    return total;
                }
            }
            """;

        var fixedCode = await ApplyFixAsync(source, "SSN1002");
        Assert.Contains("var totalResult = SafeInteger.Add(total, delta);", fixedCode, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CodeFix_replaces_SSN1011_unchecked_shift_with_TryShiftLeft()
    {
        const string source = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static int Shift(int x, int n)
                {
                    int shifted = x << n;
                    return shifted;
                }
            }
            """;

        var fixedCode = await ApplyFixAsync(source, "SSN1011");
        Assert.Contains("var shiftedStatus = SafeInteger.TryShiftLeft(x, n, out int shifted);", fixedCode, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rational_default_and_raw_components_trigger_SSN1008_and_SSN1006()
    {
        const string source = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static long Run(Rational64 valid, Rational128 wide, Rational<int> narrow)
                {
                    Rational64 a = default;
                    var b = new Rational128();
                    Rational<int> c = default(Rational<int>);
                    long n = valid.Numerator;
                    long d = valid.Denominator;
                    var wn = wide.Numerator;
                    var nd = narrow.Denominator;
                    return a.IsValid && b.IsValid && c.IsValid && wn == 0 && nd == 0 ? n : d;
                }
            }
            """;

        var diags = await AnalyzeAsync(source, enableSsn1009: false);
        Assert.Equal(3, diags.Count(d => d.Id == "SSN1008"));
        Assert.Equal(4, diags.Count(d => d.Id == "SSN1006"));
    }

    [Fact]
    public async Task CodeFix_replaces_Rational_SSN1008_with_Zero_and_SSN1006_with_TryGetComponents()
    {
        const string defaultSource = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static Rational64 Run()
                {
                    Rational64 r = default;
                    return r;
                }
            }
            """;

        var fixedDefault = await ApplyFixAsync(defaultSource, "SSN1008");
        Assert.Contains("Rational64 r = Rational64.Zero;", fixedDefault, StringComparison.Ordinal);

        const string componentSource = """
            using SharpSafeNumerics;

            [StrictNumeric]
            class Consumer
            {
                static long Run(Rational64 r)
                {
                    long n = r.Numerator;
                    return n;
                }
            }
            """;

        var fixedComp = await ApplyFixAsync(componentSource, "SSN1006");
        Assert.Contains("bool nOk = r.TryGetComponents(out long n, out _);", fixedComp, StringComparison.Ordinal);
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(
        string source, bool enableSsn1009, bool runGenerator = false)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp15);
        var specificOptions = enableSsn1009
            ? ImmutableDictionary<string, ReportDiagnostic>.Empty.Add("SSN1009", ReportDiagnostic.Warn)
            : ImmutableDictionary<string, ReportDiagnostic>.Empty;
        Compilation compilation = CSharpCompilation.Create(
            "CodeFixConsumer",
            [CSharpSyntaxTree.ParseText(source, parseOptions)],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, specificDiagnosticOptions: specificOptions));

        if (runGenerator)
        {
            GeneratorDriver driver = CSharpGeneratorDriver.Create(
                [new BoundedIntegerGenerator().AsSourceGenerator(), new BoundedFixedGenerator().AsSourceGenerator()],
                parseOptions: parseOptions);
            driver.RunGeneratorsAndUpdateCompilation(compilation, out compilation, out _);
        }

        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        return await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new StrictNumericAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }

    private static async Task<string> ApplyFixAsync(
        string source, string diagnosticId, bool enableSsn1009 = false, bool runGenerator = false)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp15);
        var specificOptions = enableSsn1009
            ? ImmutableDictionary<string, ReportDiagnostic>.Empty.Add("SSN1009", ReportDiagnostic.Warn)
            : ImmutableDictionary<string, ReportDiagnostic>.Empty;

        using var workspace = new AdhocWorkspace();
        var projectId = ProjectId.CreateNewId();
        var documentId = DocumentId.CreateNewId(projectId);
        var solution = workspace.CurrentSolution
            .AddProject(projectId, "CodeFixProject", "CodeFixProject", LanguageNames.CSharp)
            .WithProjectCompilationOptions(projectId, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, specificDiagnosticOptions: specificOptions))
            .WithProjectParseOptions(projectId, parseOptions)
            .AddMetadataReferences(projectId, References)
            .AddDocument(documentId, "Consumer.cs", SourceText.From(source));

        if (runGenerator)
        {
            var preComp = await solution.GetProject(projectId)!.GetCompilationAsync();
            GeneratorDriver driver = CSharpGeneratorDriver.Create(
                [new BoundedIntegerGenerator().AsSourceGenerator(), new BoundedFixedGenerator().AsSourceGenerator()],
                parseOptions: parseOptions);
            driver = driver.RunGenerators(preComp!);
            foreach (var tree in driver.GetRunResult().GeneratedTrees)
            {
                solution = solution.AddDocument(DocumentId.CreateNewId(projectId), Path.GetFileName(tree.FilePath), tree.GetText());
            }
        }

        var document = solution.GetDocument(documentId)!;
        var compilation = await document.Project.GetCompilationAsync();
        Assert.NotNull(compilation);
        var diagnostics = await compilation!
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new StrictNumericAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
        var target = Assert.Single(diagnostics, d => d.Id == diagnosticId);

        var actions = new List<CodeAction>();
        var provider = new StrictNumericCodeFixProvider();
        Assert.NotNull(provider.GetFixAllProvider());
        await provider.RegisterCodeFixesAsync(new CodeFixContext(
            document,
            target,
            (action, _) => actions.Add(action),
            CancellationToken.None));

        var codeAction = Assert.Single(actions);
        var operations = await codeAction.GetOperationsAsync(CancellationToken.None);
        var applyOp = Assert.Single(operations.OfType<ApplyChangesOperation>());
        var fixedDoc = applyOp.ChangedSolution.GetDocument(documentId)!;
        return (await fixedDoc.GetTextAsync()).ToString();
    }
}
