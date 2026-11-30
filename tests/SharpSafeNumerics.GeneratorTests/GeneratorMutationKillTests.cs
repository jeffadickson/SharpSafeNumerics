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

                [BoundedInteger(typeof(uint), "10", "20", OverflowPolicy = ArithmeticPolicy.Wrap, WrapWithinDomain = true, GenerateJsonConverter = true)]
                public readonly partial struct WrapJsonUInt;

                [BoundedInteger(typeof(byte), "0", "200", OverflowPolicy = ArithmeticPolicy.Saturate, DefaultPolicy = DefaultValuePolicy.ZeroValid, GenerateJsonConverter = true)]
                public readonly partial struct ZeroValidJsonByte;

                [BoundedInteger(typeof(sbyte), "-50", "50", GenerateJsonConverter = true)]
                public readonly partial struct JsonSByte;

                [BoundedInteger(typeof(short), "-50", "50", OverflowPolicy = ArithmeticPolicy.Throw, Endianness = IntegerEndianness.BigEndian, GenerateJsonConverter = true)]
                internal partial struct ThrowJsonShort;

                [BoundedInteger(typeof(ushort), "0", "500", GenerateJsonConverter = true)]
                public readonly partial struct JsonUShort;

                [BoundedInteger(typeof(long), "-1000", "1000", GenerateJsonConverter = true)]
                public readonly partial struct JsonLong;

                [BoundedInteger(typeof(ulong), "0", "1000", GenerateJsonConverter = true)]
                public readonly partial struct JsonULong;

                [BoundedInteger(typeof(System.Int128), "-1000", "1000", GenerateJsonConverter = true)]
                public readonly partial struct JsonInt128;

                [BoundedInteger(typeof(nint), "-100", "100", GenerateJsonConverter = true)]
                public readonly partial struct JsonNInt;

                [BoundedInteger(typeof(int), "0", "255", TextPolicy = IntegerTextPolicy.InvariantHexadecimal, GenerateJsonConverter = true)]
                public readonly partial struct JsonHexInt;
            }
            """;
        var (intOut, intRes) = GenerateInt(intSource);
        Assert.Empty(intRes.Diagnostics);
        Assert.Equal(11, intRes.GeneratedTrees.Length);
        AssertCompiles(intOut);
        string allIntGen = string.Join("\n", intRes.GeneratedTrees.Select(t => t.ToString()));
        Assert.Contains("TryGetSByte", allIntGen);
        Assert.Contains("TryGetUInt16", allIntGen);
        Assert.Contains("TryGetUInt32", allIntGen);
        Assert.Contains("TryGetInt64", allIntGen);
        Assert.Contains("TryGetUInt64", allIntGen);
        Assert.Contains("(int)value.Value", allIntGen);
        Assert.Contains("(uint)value.Value", allIntGen);
        Assert.Contains("unchecked((uint)finalOrd)", allIntGen);
    }

    [Fact]
    public void Exact_GetHashCode_And_BoundedFixed_MinMax_Unit_WrapOptions()
    {
        // Exact hash checks kill * -> / and ^ -> ~^ mutants on all 7 incremental model classes
        var io = new BoundedIntegerGenerator.Options
        {
            OverflowPolicy = "Wrap", DefaultPolicy = "ZeroValid", TextPolicy = "InvariantHexadecimal",
            Endianness = "BigEndian", SerializationWidth = 8, WrapWithinDomain = true,
            GenerateJsonConverter = true, Unit = "Hz"
        };
        int expectedIo = unchecked((((((((io.OverflowPolicy.GetHashCode() * 397 ^ io.DefaultPolicy.GetHashCode()) * 397 ^ io.TextPolicy.GetHashCode()) * 397 ^ io.Endianness.GetHashCode()) * 397 ^ io.SerializationWidth) * 397 ^ 1) * 397 ^ 1) * 397 ^ "Hz".GetHashCode()));
        Assert.Equal(expectedIo, io.GetHashCode());

        var st = new BoundedIntegerGenerator.Storage("long", 8, true, true);
        int expectedSt = unchecked((((st.Type.GetHashCode() * 397 ^ 8) * 397 ^ 1) * 397 ^ 1));
        Assert.Equal(expectedSt, st.GetHashCode());

        var dm = new BoundedIntegerGenerator.DomainModel("N", "T", "H", true, true, st, "0", "9", io, 8);
        int expectedDm = unchecked((((((((((("N".GetHashCode() * 397 ^ "T".GetHashCode()) * 397 ^ "H".GetHashCode()) * 397 ^ 1) * 397 ^ 1) * 397 ^ st.GetHashCode()) * 397 ^ "0".GetHashCode()) * 397 ^ "9".GetHashCode()) * 397 ^ io.GetHashCode()) * 397 ^ 8)));
        Assert.Equal(expectedDm, dm.GetHashCode());

        var diag = Diagnostic.Create(new DiagnosticDescriptor("T", "t", "m", "c", DiagnosticSeverity.Error, true), Location.None);
        var gr = new BoundedIntegerGenerator.GenerationResult(dm, diag);
        Assert.Equal(unchecked((dm.GetHashCode() * 397) ^ diag.GetHashCode()), gr.GetHashCode());

        var fo = new BoundedFixedGenerator.FixedOptions
        {
            OverflowPolicy = "Wrap", DefaultPolicy = "ZeroValid", Endianness = "BigEndian",
            Unit = "m", WrapWithinDomain = true, GenerateJsonConverter = true
        };
        int expectedFo = unchecked((((((fo.OverflowPolicy.GetHashCode() * 397 ^ fo.DefaultPolicy.GetHashCode()) * 397 ^ fo.Endianness.GetHashCode()) * 397 ^ "m".GetHashCode()) * 397 ^ 1) * 397 ^ 1));
        Assert.Equal(expectedFo, fo.GetHashCode());

        var fm = new BoundedFixedGenerator.FixedDomainModel("N", "F", "H", true, true, 16, -5L, 5L, fo);
        int expectedFm = unchecked(((((((((("N".GetHashCode() * 397 ^ "F".GetHashCode()) * 397 ^ "H".GetHashCode()) * 397 ^ 1) * 397 ^ 1) * 397 ^ 16) * 397 ^ (-5L).GetHashCode()) * 397 ^ 5L.GetHashCode()) * 397 ^ fo.GetHashCode())));
        Assert.Equal(expectedFm, fm.GetHashCode());

        var fgr = new BoundedFixedGenerator.GenerationResult(fm, diag);
        Assert.Equal(unchecked((fm.GetHashCode() * 397) ^ diag.GetHashCode()), fgr.GetHashCode());

        // BoundedFixed long.MinValue / long.MaxValue bounds + Unit=null + WrapWithinDomain/Unit diagnostics
        const string extremeFixed = """
            using SharpSafeNumerics;
            [BoundedFixed(16, long.MinValue, long.MaxValue, Unit = null)]
            public readonly partial struct FullRangeFixed;
            """;
        var (extOut, extRes) = GenerateFixed(extremeFixed);
        Assert.Empty(extRes.Diagnostics);
        AssertCompiles(extOut);
        string extText = extRes.GeneratedTrees[0].ToString();
        Assert.Contains("long.MinValue", extText);
        Assert.Contains("long.MaxValue", extText);

        var (_, badWrap) = GenerateFixed("using SharpSafeNumerics;\n[BoundedFixed(16, 0, 100, OverflowPolicy = ArithmeticPolicy.Reject, WrapWithinDomain = true)] partial struct F;");
        var badWrapDiag = Assert.Single(badWrap.Diagnostics);
        Assert.Equal("SSNF006", badWrapDiag.Id);
        Assert.Contains("WrapWithinDomain", badWrapDiag.GetMessage());
        var (_, badUnit1) = GenerateFixed("using SharpSafeNumerics;\n[BoundedFixed(16, 0, 100, Unit = \"  \")] partial struct F;");
        Assert.Equal("SSNF006", Assert.Single(badUnit1.Diagnostics).Id);
        var (_, badUnit2) = GenerateFixed("using SharpSafeNumerics;\n[BoundedFixed(16, 0, 100, Unit = \"a\\tb\")] partial struct F;");
        Assert.Equal("SSNF006", Assert.Single(badUnit2.Diagnostics).Id);

        // Exact boundaries: fractionalBits == 1, fractionalBits == 62, min == max, max == 0 with ZeroValid
        const string boundaryFixed = """
            using SharpSafeNumerics;
            [BoundedFixed(1, 5, 5, GenerateJsonConverter = true)]
            public readonly partial struct MinFracSingleVal;

            [BoundedFixed(62, -10, 0, DefaultPolicy = DefaultValuePolicy.ZeroValid)]
            internal partial struct MaxFracZeroMax;
            """;
        var (bOut, bRes) = GenerateFixed(boundaryFixed);
        Assert.Empty(bRes.Diagnostics);
        AssertCompiles(bOut);
        string tPubRo = bRes.GeneratedTrees.Single(t => t.ToString().Contains("struct MinFracSingleVal")).ToString();
        Assert.Contains("public readonly partial struct MinFracSingleVal", tPubRo);
        Assert.Contains("__ssnValid = true;", tPubRo);
        Assert.Contains("public bool IsValid => __ssnValid;", tPubRo);
        Assert.Contains("JsonConverter(typeof(global::MinFracSingleVal.__ssnJsonConverter))", tPubRo);

        string tIntMut = bRes.GeneratedTrees.Single(t => t.ToString().Contains("struct MaxFracZeroMax")).ToString();
        Assert.Contains("internal partial struct MaxFracZeroMax", tIntMut);
        Assert.Contains("public readonly bool IsValid => true;", tIntMut);
        Assert.DoesNotContain("__ssnValid", tIntMut);
        Assert.DoesNotContain("__ssnJsonConverter", tIntMut);

        // BoundedInteger rendering text assertions (access, readonly, ZeroValid, JsonConverter, signed vs unsigned WrapWithinDomain)
        const string intRenderCheck = """
            using SharpSafeNumerics;
            [BoundedInteger(typeof(int), "10", "20", OverflowPolicy = ArithmeticPolicy.Wrap, WrapWithinDomain = true, GenerateJsonConverter = true)]
            public readonly partial struct PubRoWrapSigned;

            [BoundedInteger(typeof(uint), "10", "20", OverflowPolicy = ArithmeticPolicy.Wrap, WrapWithinDomain = true)]
            internal partial struct IntMutWrapUnsigned;

            [BoundedInteger(typeof(byte), "0", "20", DefaultPolicy = DefaultValuePolicy.ZeroValid)]
            public readonly partial struct ZeroValidByteNoJson;
            """;
        var (irOut, irRes) = GenerateInt(intRenderCheck);
        Assert.Empty(irRes.Diagnostics);
        AssertCompiles(irOut);
        string sSigned = irRes.GeneratedTrees.Single(t => t.ToString().Contains("struct PubRoWrapSigned")).ToString();
        Assert.Contains("public readonly partial struct PubRoWrapSigned", sSigned);
        Assert.Contains("JsonConverter(typeof(global::PubRoWrapSigned.__ssnJsonConverter))", sSigned);
        Assert.Contains("finalOrd ^", sSigned);
        Assert.Contains("__ssnValid", sSigned);

        string sUnsigned = irRes.GeneratedTrees.Single(t => t.ToString().Contains("struct IntMutWrapUnsigned")).ToString();
        Assert.Contains("internal partial struct IntMutWrapUnsigned", sUnsigned);
        Assert.Contains("public readonly bool IsValid", sUnsigned);
        Assert.DoesNotContain("__ssnJsonConverter", sUnsigned);
        Assert.DoesNotContain("finalOrd ^", sUnsigned);

        string sZv = irRes.GeneratedTrees.Single(t => t.ToString().Contains("struct ZeroValidByteNoJson")).ToString();
        Assert.Contains("public byte Value => __ssnValue;", sZv);
        Assert.DoesNotContain("__ssnValid", sZv);
    }

    [Theory]
    [InlineData("__ssnRaw")] [InlineData("__ssnValid")] [InlineData("__ssnQuantize")] [InlineData("__ssnFinish")] [InlineData("__ssnJsonConverter")]
    [InlineData("OverflowPolicy")] [InlineData("DefaultPolicy")] [InlineData("SerializationWidth")] [InlineData("SerializationEndianness")] [InlineData("Unit")]
    [InlineData("IsValid")] [InlineData("TryGetRawValue")] [InlineData("TryCreateFromRaw")] [InlineData("get_IsValid")] [InlineData("get_RawValue")]
    [InlineData("FromInt64")] [InlineData("FromRatio")] [InlineData("ToInt64")] [InlineData("ToDouble")]
    [InlineData("Subtract")] [InlineData("Multiply")] [InlineData("Divide")] [InlineData("Negate")] [InlineData("Abs")] [InlineData("Sqrt")] [InlineData("Min")] [InlineData("Max")]
    [InlineData("TryFormat")] [InlineData("TryParse")] [InlineData("Parse")] [InlineData("TryRead")]
    [InlineData("ToString")] [InlineData("Equals")] [InlineData("GetHashCode")] [InlineData("CompareTo")]
    [InlineData("op_Explicit")] [InlineData("op_Equality")] [InlineData("op_Inequality")] [InlineData("op_LessThan")] [InlineData("op_GreaterThan")] [InlineData("op_LessThanOrEqual")] [InlineData("op_GreaterThanOrEqual")]
    public void BoundedFixed_ReservedNames_TriggerSSNF005(string reserved)
    {
        var (_, res) = GenerateFixed($"using SharpSafeNumerics;\n[BoundedFixed(16, 0, 100)] partial struct F {{ public static int {reserved}() => 0; }}");
        Assert.Equal("SSNF005", Assert.Single(res.Diagnostics).Id);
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
