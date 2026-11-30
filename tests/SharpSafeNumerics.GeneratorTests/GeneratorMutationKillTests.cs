// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharpSafeNumerics.Generator;
using Xunit;

namespace SharpSafeNumerics.GeneratorTests;

public sealed class GeneratorMutationKillTests
{
    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.CSharp15, DocumentationMode.Diagnose);
    private static readonly PortableExecutableReference[] References = LoadReferences();

    [Fact]
    public void BoundedInteger_IncrementalModels_EqualsAndGetHashCode_CoverEveryProperty()
    {
        var o1 = new BoundedIntegerGenerator.Options
        {
            OverflowPolicy = "Reject", DefaultPolicy = "Invalid", TextPolicy = "InvariantDecimal",
            Endianness = "LittleEndian", SerializationWidth = 4, WrapWithinDomain = false,
            GenerateJsonConverter = false, Unit = "ms"
        };
        var oSame = new BoundedIntegerGenerator.Options
        {
            OverflowPolicy = "Reject", DefaultPolicy = "Invalid", TextPolicy = "InvariantDecimal",
            Endianness = "LittleEndian", SerializationWidth = 4, WrapWithinDomain = false,
            GenerateJsonConverter = false, Unit = "ms"
        };
        Assert.True(o1.Equals(oSame));
        Assert.True(o1.Equals((object)oSame));
        Assert.False(o1.Equals((object?)"x"));
        Assert.False(o1.Equals(null));
        Assert.Equal(o1.GetHashCode(), oSame.GetHashCode());

        BoundedIntegerGenerator.Options[] oDiffs =
        [
            new() { OverflowPolicy = "Wrap", DefaultPolicy = "Invalid", TextPolicy = "InvariantDecimal", Endianness = "LittleEndian", SerializationWidth = 4, Unit = "ms" },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "ZeroValid", TextPolicy = "InvariantDecimal", Endianness = "LittleEndian", SerializationWidth = 4, Unit = "ms" },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "Invalid", TextPolicy = "InvariantHexadecimal", Endianness = "LittleEndian", SerializationWidth = 4, Unit = "ms" },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "Invalid", TextPolicy = "InvariantDecimal", Endianness = "BigEndian", SerializationWidth = 4, Unit = "ms" },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "Invalid", TextPolicy = "InvariantDecimal", Endianness = "LittleEndian", SerializationWidth = 8, Unit = "ms" },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "Invalid", TextPolicy = "InvariantDecimal", Endianness = "LittleEndian", SerializationWidth = 4, WrapWithinDomain = true, Unit = "ms" },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "Invalid", TextPolicy = "InvariantDecimal", Endianness = "LittleEndian", SerializationWidth = 4, GenerateJsonConverter = true, Unit = "ms" },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "Invalid", TextPolicy = "InvariantDecimal", Endianness = "LittleEndian", SerializationWidth = 4, Unit = null },
        ];
        foreach (var d in oDiffs)
        {
            Assert.False(o1.Equals(d));
            Assert.NotEqual(o1.GetHashCode(), d.GetHashCode());
        }

        var s1 = new BoundedIntegerGenerator.Storage("int", 4, true, false);
        var sSame = new BoundedIntegerGenerator.Storage("int", 4, true, false);
        Assert.True(s1.Equals(sSame));
        Assert.True(s1.Equals((object)sSame));
        Assert.False(s1.Equals((object?)"x"));
        Assert.False(s1.Equals(null));
        Assert.Equal(s1.GetHashCode(), sSame.GetHashCode());
        foreach (var ds in new[]
        {
            new BoundedIntegerGenerator.Storage("long", 4, true, false),
            new BoundedIntegerGenerator.Storage("int", 8, true, false),
            new BoundedIntegerGenerator.Storage("int", 4, false, false),
            new BoundedIntegerGenerator.Storage("int", 4, true, true),
        })
        {
            Assert.False(s1.Equals(ds));
            Assert.NotEqual(s1.GetHashCode(), ds.GetHashCode());
        }

        var m1 = new BoundedIntegerGenerator.DomainModel("Ns", "D", "Ns.D.g.cs", true, true, s1, "0", "10", o1, 4);
        var mSame = new BoundedIntegerGenerator.DomainModel("Ns", "D", "Ns.D.g.cs", true, true, sSame, "0", "10", oSame, 4);
        Assert.True(m1.Equals(mSame));
        Assert.True(m1.Equals((object)mSame));
        Assert.False(m1.Equals((object?)"x"));
        Assert.False(m1.Equals(null));
        Assert.Equal(m1.GetHashCode(), mSame.GetHashCode());

        foreach (var dm in new[]
        {
            new BoundedIntegerGenerator.DomainModel("Ns2", "D", "Ns.D.g.cs", true, true, s1, "0", "10", o1, 4),
            new BoundedIntegerGenerator.DomainModel("Ns", "D2", "Ns.D.g.cs", true, true, s1, "0", "10", o1, 4),
            new BoundedIntegerGenerator.DomainModel("Ns", "D", "Ns.D2.g.cs", true, true, s1, "0", "10", o1, 4),
            new BoundedIntegerGenerator.DomainModel("Ns", "D", "Ns.D.g.cs", false, true, s1, "0", "10", o1, 4),
            new BoundedIntegerGenerator.DomainModel("Ns", "D", "Ns.D.g.cs", true, false, s1, "0", "10", o1, 4),
            new BoundedIntegerGenerator.DomainModel("Ns", "D", "Ns.D.g.cs", true, true, new BoundedIntegerGenerator.Storage("long", 8, true), "0", "10", o1, 4),
            new BoundedIntegerGenerator.DomainModel("Ns", "D", "Ns.D.g.cs", true, true, s1, "1", "10", o1, 4),
            new BoundedIntegerGenerator.DomainModel("Ns", "D", "Ns.D.g.cs", true, true, s1, "0", "11", o1, 4),
            new BoundedIntegerGenerator.DomainModel("Ns", "D", "Ns.D.g.cs", true, true, s1, "0", "10", oDiffs[0], 4),
            new BoundedIntegerGenerator.DomainModel("Ns", "D", "Ns.D.g.cs", true, true, s1, "0", "10", o1, 8),
        })
        {
            Assert.False(m1.Equals(dm));
            Assert.NotEqual(m1.GetHashCode(), dm.GetHashCode());
        }

        var diag = Diagnostic.Create(new DiagnosticDescriptor("T1", "t", "m", "c", DiagnosticSeverity.Error, true), Location.None);
        var gr1 = new BoundedIntegerGenerator.GenerationResult(m1, null);
        var grSame = new BoundedIntegerGenerator.GenerationResult(mSame, null);
        var grDiag = new BoundedIntegerGenerator.GenerationResult(null, diag);
        Assert.True(gr1.Equals(grSame));
        Assert.True(gr1.Equals((object)grSame));
        Assert.False(gr1.Equals((object?)"x"));
        Assert.False(gr1.Equals(null));
        Assert.False(gr1.Equals(grDiag));
        Assert.Equal(gr1.GetHashCode(), grSame.GetHashCode());
        Assert.NotEqual(gr1.GetHashCode(), grDiag.GetHashCode());
    }

    [Fact]
    public void BoundedFixed_IncrementalModels_EqualsAndGetHashCode_CoverEveryProperty()
    {
        var o1 = new BoundedFixedGenerator.FixedOptions
        {
            OverflowPolicy = "Reject", DefaultPolicy = "Invalid", Endianness = "LittleEndian",
            Unit = "m", WrapWithinDomain = false, GenerateJsonConverter = false
        };
        var oSame = new BoundedFixedGenerator.FixedOptions
        {
            OverflowPolicy = "Reject", DefaultPolicy = "Invalid", Endianness = "LittleEndian",
            Unit = "m", WrapWithinDomain = false, GenerateJsonConverter = false
        };
        Assert.True(o1.Equals(oSame));
        Assert.True(o1.Equals((object)oSame));
        Assert.False(o1.Equals((object?)"x"));
        Assert.False(o1.Equals(null));
        Assert.Equal(o1.GetHashCode(), oSame.GetHashCode());

        BoundedFixedGenerator.FixedOptions[] oDiffs =
        [
            new() { OverflowPolicy = "Saturate", DefaultPolicy = "Invalid", Endianness = "LittleEndian", Unit = "m" },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "ZeroValid", Endianness = "LittleEndian", Unit = "m" },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "Invalid", Endianness = "BigEndian", Unit = "m" },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "Invalid", Endianness = "LittleEndian", Unit = null },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "Invalid", Endianness = "LittleEndian", Unit = "m", WrapWithinDomain = true },
            new() { OverflowPolicy = "Reject", DefaultPolicy = "Invalid", Endianness = "LittleEndian", Unit = "m", GenerateJsonConverter = true },
        ];
        foreach (var d in oDiffs)
        {
            Assert.False(o1.Equals(d));
            Assert.NotEqual(o1.GetHashCode(), d.GetHashCode());
        }

        var m1 = new BoundedFixedGenerator.FixedDomainModel("Ns", "F", "Ns.F.g.cs", true, true, 16, -100, 100, o1);
        var mSame = new BoundedFixedGenerator.FixedDomainModel("Ns", "F", "Ns.F.g.cs", true, true, 16, -100, 100, oSame);
        Assert.True(m1.Equals(mSame));
        Assert.True(m1.Equals((object)mSame));
        Assert.False(m1.Equals((object?)"x"));
        Assert.False(m1.Equals(null));
        Assert.Equal(m1.GetHashCode(), mSame.GetHashCode());

        foreach (var dm in new[]
        {
            new BoundedFixedGenerator.FixedDomainModel("Ns2", "F", "Ns.F.g.cs", true, true, 16, -100, 100, o1),
            new BoundedFixedGenerator.FixedDomainModel("Ns", "F2", "Ns.F.g.cs", true, true, 16, -100, 100, o1),
            new BoundedFixedGenerator.FixedDomainModel("Ns", "F", "Ns.F2.g.cs", true, true, 16, -100, 100, o1),
            new BoundedFixedGenerator.FixedDomainModel("Ns", "F", "Ns.F.g.cs", false, true, 16, -100, 100, o1),
            new BoundedFixedGenerator.FixedDomainModel("Ns", "F", "Ns.F.g.cs", true, false, 16, -100, 100, o1),
            new BoundedFixedGenerator.FixedDomainModel("Ns", "F", "Ns.F.g.cs", true, true, 32, -100, 100, o1),
            new BoundedFixedGenerator.FixedDomainModel("Ns", "F", "Ns.F.g.cs", true, true, 16, -200, 100, o1),
            new BoundedFixedGenerator.FixedDomainModel("Ns", "F", "Ns.F.g.cs", true, true, 16, -100, 200, o1),
            new BoundedFixedGenerator.FixedDomainModel("Ns", "F", "Ns.F.g.cs", true, true, 16, -100, 100, oDiffs[0]),
        })
        {
            Assert.False(m1.Equals(dm));
            Assert.NotEqual(m1.GetHashCode(), dm.GetHashCode());
        }

        var diag = Diagnostic.Create(new DiagnosticDescriptor("T2", "t", "m", "c", DiagnosticSeverity.Error, true), Location.None);
        var gr1 = new BoundedFixedGenerator.GenerationResult(m1, null);
        var grSame = new BoundedFixedGenerator.GenerationResult(mSame, null);
        var grDiag = new BoundedFixedGenerator.GenerationResult(null, diag);
        Assert.True(gr1.Equals(grSame));
        Assert.True(gr1.Equals((object)grSame));
        Assert.False(gr1.Equals((object?)"x"));
        Assert.False(gr1.Equals(null));
        Assert.False(gr1.Equals(grDiag));
        Assert.Equal(gr1.GetHashCode(), grSame.GetHashCode());
        Assert.NotEqual(gr1.GetHashCode(), grDiag.GetHashCode());
    }

    [Theory]
    [InlineData("SSNF001", "[BoundedFixed(16, 0, 100)] struct F;")]
    [InlineData("SSNF002", "[BoundedFixed(0, 0, 100)] partial struct F;")]
    [InlineData("SSNF002", "[BoundedFixed(63, 0, 100)] partial struct F;")]
    [InlineData("SSNF003", "[BoundedFixed(16, 100, 0)] partial struct F;")]
    [InlineData("SSNF004", "[BoundedFixed(16, 0, 100)] partial struct F<T>;")]
    [InlineData("SSNF004", "partial class Outer { [BoundedFixed(16, 0, 100)] partial struct F; }")]
    [InlineData("SSNF004", "[BoundedFixed(16, 0, 100)] partial record struct F;")]
    [InlineData("SSNF004", "[BoundedFixed(16, 0, 100)] file partial struct F;")]
    [InlineData("SSNF004", "[BoundedFixed(16, 0, 100)] ref partial struct F;")]
    [InlineData("SSNF004", "[BoundedFixed(16, 0, 100)] partial struct F(long raw);")]
    [InlineData("SSNF004", "[BoundedFixed(16, 0, 100)] partial struct F { public int Extra; }")]
    [InlineData("SSNF004", "[BoundedFixed(16, 0, 100)] partial struct F { public event System.Action? Extra; }")]
    [InlineData("SSNF004", "[BoundedFixed(16, 0, 100)] partial struct F { public F(long raw) { } }")]
    [InlineData("SSNF004", "[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)] [BoundedFixed(16, 0, 100)] partial struct F;")]
    [InlineData("SSNF004", "[System.Runtime.InteropServices.StructLayout((short)2)] [BoundedFixed(16, 0, 100)] partial struct F;")]
    [InlineData("SSNF004", "[System.Runtime.CompilerServices.InlineArray(2)] [BoundedFixed(16, 0, 100, DefaultPolicy = DefaultValuePolicy.ZeroValid)] partial struct F;")]
    [InlineData("SSNF005", "[BoundedFixed(16, 0, 100)] partial struct F { public int Scale => 1; }")]
    [InlineData("SSNF005", "[BoundedFixed(16, 0, 100)] partial struct F { public int FractionalBits => 1; }")]
    [InlineData("SSNF005", "[BoundedFixed(16, 0, 100)] partial struct F { public int MinimumRaw => 0; }")]
    [InlineData("SSNF005", "[BoundedFixed(16, 0, 100)] partial struct F { public int MaximumRaw => 0; }")]
    [InlineData("SSNF005", "[BoundedFixed(16, 0, 100)] partial struct F { public int RawValue => 0; }")]
    [InlineData("SSNF005", "[BoundedFixed(16, 0, 100)] partial struct F { public int Add() => 0; }")]
    [InlineData("SSNF005", "[BoundedFixed(16, 0, 100)] partial struct F { public int TryWrite() => 0; }")]
    [InlineData("SSNF006", "[BoundedFixed(16, 0, 100, OverflowPolicy = (ArithmeticPolicy)255)] partial struct F;")]
    [InlineData("SSNF006", "[BoundedFixed(16, 0, 100, DefaultPolicy = (DefaultValuePolicy)255)] partial struct F;")]
    [InlineData("SSNF006", "[BoundedFixed(16, 0, 100, Endianness = (IntegerEndianness)255)] partial struct F;")]
    [InlineData("SSNF007", "[BoundedFixed(16, 10, 100, DefaultPolicy = DefaultValuePolicy.ZeroValid)] partial struct F;")]
    [InlineData("SSNF007", "[BoundedFixed(16, -100, -10, DefaultPolicy = DefaultValuePolicy.ZeroValid)] partial struct F;")]
    public void BoundedFixed_Diagnostics_CoverAllRulesAndMessages(string expectedId, string declaration)
    {
        var (_, result) = GenerateFixed("using SharpSafeNumerics;\n" + declaration);
        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal(expectedId, diag.Id);
        Assert.False(string.IsNullOrWhiteSpace(diag.Descriptor.Title.ToString()));
        Assert.False(string.IsNullOrWhiteSpace(diag.GetMessage()));
        Assert.Empty(result.GeneratedTrees);
    }

    [Fact]
    public void BoundedFixed_And_BoundedInteger_RenderAllPoliciesJsonAndNamespaces()
    {
        const string fixedSource = """
            using SharpSafeNumerics;
            [BoundedFixed(8, -1024, 1024, OverflowPolicy = ArithmeticPolicy.Reject, DefaultPolicy = DefaultValuePolicy.Invalid, Endianness = IntegerEndianness.LittleEndian, GenerateJsonConverter = true, Unit = "m")]
            public readonly partial struct GlobalFixedReject;

            namespace @class.FixedNs
            {
                [BoundedFixed(16, -65536, 65536, OverflowPolicy = ArithmeticPolicy.Saturate, DefaultPolicy = DefaultValuePolicy.ZeroValid, Endianness = IntegerEndianness.BigEndian, GenerateJsonConverter = true)]
                internal partial struct @event;

                [BoundedFixed(12, 0, 4095, OverflowPolicy = ArithmeticPolicy.Wrap, WrapWithinDomain = true, DefaultPolicy = DefaultValuePolicy.ZeroValid)]
                public readonly partial struct WrapFixed;

                [BoundedFixed(12, -1000, 1000, OverflowPolicy = ArithmeticPolicy.Wrap, WrapWithinDomain = false)]
                public readonly partial struct RawWrapFixed;

                [BoundedFixed(12, -1000, 1000, OverflowPolicy = ArithmeticPolicy.Throw)]
                public readonly partial struct ThrowFixed;
            }
            """;
        var (fixedOut, fixedRes) = GenerateFixed(fixedSource);
        Assert.Empty(fixedRes.Diagnostics);
        Assert.Equal(5, fixedRes.GeneratedTrees.Length);
        AssertCompiles(fixedOut);

        const string intSource = """
            using SharpSafeNumerics;
            namespace IntParityNs
            {
                [BoundedInteger(typeof(int), "10", "20", OverflowPolicy = ArithmeticPolicy.Wrap, WrapWithinDomain = true, GenerateJsonConverter = true, Unit = "deg")]
                public readonly partial struct WrapJsonInt;

                [BoundedInteger(typeof(byte), "0", "200", OverflowPolicy = ArithmeticPolicy.Saturate, DefaultPolicy = DefaultValuePolicy.ZeroValid, GenerateJsonConverter = true)]
                public readonly partial struct ZeroValidJsonByte;

                [BoundedInteger(typeof(short), "-50", "50", OverflowPolicy = ArithmeticPolicy.Throw, Endianness = IntegerEndianness.BigEndian, GenerateJsonConverter = true)]
                internal partial struct ThrowJsonShort;
            }
            """;
        var (intOut, intRes) = GenerateInt(intSource);
        Assert.Empty(intRes.Diagnostics);
        Assert.Equal(3, intRes.GeneratedTrees.Length);
        AssertCompiles(intOut);
    }

    private static (Compilation Output, GeneratorDriverRunResult Result) GenerateFixed(string source) =>
        RunGenerator(source, new BoundedFixedGenerator());

    private static (Compilation Output, GeneratorDriverRunResult Result) GenerateInt(string source) =>
        RunGenerator(source, new BoundedIntegerGenerator());

    private static (Compilation Output, GeneratorDriverRunResult Result) RunGenerator(string source, IIncrementalGenerator generator)
    {
        var compilation = CSharpCompilation.Create("GenMutationTests",
            [CSharpSyntaxTree.ParseText(source, ParseOptions)],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: ParseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        return (output, driver.GetRunResult());
    }

    private static void AssertCompiles(Compilation compilation)
    {
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.Empty(errors);
    }

    private static PortableExecutableReference[] LoadReferences() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Append(typeof(SafeInteger).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => MetadataReference.CreateFromFile(p))
            .ToArray();
}
