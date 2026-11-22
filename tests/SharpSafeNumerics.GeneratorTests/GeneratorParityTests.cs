// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharpSafeNumerics.Generator;
using Xunit;

namespace SharpSafeNumerics.GeneratorTests;

[BoundedInteger(typeof(ushort), "0", "359",
    OverflowPolicy = ArithmeticPolicy.Wrap,
    WrapWithinDomain = true,
    DefaultPolicy = DefaultValuePolicy.ZeroValid,
    GenerateJsonConverter = true)]
public readonly partial struct HeadingKey;

[BoundedFixed(8, 0, 360 * 256 - 1,
    OverflowPolicy = ArithmeticPolicy.Wrap,
    WrapWithinDomain = true,
    DefaultPolicy = DefaultValuePolicy.ZeroValid,
    GenerateJsonConverter = true,
    Unit = "deg")]
public readonly partial struct FixedHeading;

[BoundedFixed(16, -655360, 655360,
    OverflowPolicy = ArithmeticPolicy.Saturate,
    DefaultPolicy = DefaultValuePolicy.ZeroValid,
    GenerateJsonConverter = true)]
public readonly partial struct SaturatedGain;

public sealed class GeneratorParityTests
{
    [Fact]
    public void BoundedInteger_Utf8SpanAndJsonDictionaryKeys_RoundTripZeroAlloc()
    {
        var heading = (HeadingKey)350;
        Span<byte> utf8 = stackalloc byte[16];
        _ = heading.TryFormat(utf8, out _);
        _ = HeadingKey.TryParse("350"u8, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool okFmt = heading.TryFormat(utf8, out int written);
        bool okParse = HeadingKey.TryParse(utf8[..written], out var parsed);
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, alloc);
        Assert.True(okFmt && okParse);
        Assert.Equal(heading, parsed);
        Assert.Equal("350", Encoding.UTF8.GetString(utf8[..written]));

        // Dictionary keys work via generated ReadAsPropertyName / WriteAsPropertyName.
        var dict = new Dictionary<HeadingKey, string> { [(HeadingKey)15] = "NNE", [(HeadingKey)350] = "NNW" };
        string json = JsonSerializer.Serialize(dict);
        var rt = JsonSerializer.Deserialize<Dictionary<HeadingKey, string>>(json);
        Assert.NotNull(rt);
        Assert.Equal("NNE", rt[(HeadingKey)15]);
        Assert.Equal("NNW", rt[(HeadingKey)350]);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<HeadingKey, string>>("{\"360\":\"bad\"}"));
    }

    [Fact]
    public void BoundedFixed_WrapWithinDomain_Json_Utf8_Sqrt_Abs_AndToDouble()
    {
        // Q8.8 heading in [0, 359.99609375] wraps modulo 360.0!
        var a = FixedHeading.Parse("350.5").Value;
        var b = FixedHeading.Parse("20.25").Value;
        var sum = a.Add(b);
        Assert.True(sum.IsSuccess);
        Assert.Equal(10.75d, sum.Value.ToDouble());
        Assert.Equal(10.75d, (double)sum.Value);

        // Negative wrap: 10.75 - 20.25 -> 350.5!
        var back = sum.Value.Subtract(b);
        Assert.True(back.IsSuccess);
        Assert.Equal(a, back.Value);

        // Zero-alloc exact terminating decimal TryFormat & TryParse (char and UTF-8).
        Span<char> cbuf = stackalloc char[32];
        Span<byte> ubuf = stackalloc byte[32];
        _ = a.TryFormat(cbuf, out _);
        _ = a.TryFormat(ubuf, out _);
        _ = FixedHeading.TryParse("350.5"u8, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.True(a.TryFormat(cbuf, out int clen));
        Assert.True(a.TryFormat(ubuf, out int ulen));
        Assert.True(FixedHeading.TryParse(ubuf[..ulen], out var parsed));
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, alloc);
        Assert.Equal("350.5", new string(cbuf[..clen]));
        Assert.Equal("350.5", Encoding.UTF8.GetString(ubuf[..ulen]));
        Assert.Equal(a, parsed);

        // JSON serialization & dictionary keys & out-of-range rejection.
        string json = JsonSerializer.Serialize(a);
        Assert.Equal("\"350.5\"", json);
        Assert.Equal(a, JsonSerializer.Deserialize<FixedHeading>(json));
        Assert.Equal(a, JsonSerializer.Deserialize<FixedHeading>("350.5"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<FixedHeading>("\"360\""));

        var map = new Dictionary<FixedHeading, int> { [a] = 1, [b] = 2 };
        var rtMap = JsonSerializer.Deserialize<Dictionary<FixedHeading, int>>(JsonSerializer.Serialize(map));
        Assert.NotNull(rtMap);
        Assert.Equal(1, rtMap[a]);
        Assert.Equal(2, rtMap[b]);

        // Saturate + Abs + Sqrt on SaturatedGain ([-10, 10] in Q16.16).
        var negFour = SaturatedGain.FromInt64(-4).Value;
        var absFour = negFour.Abs();
        Assert.True(absFour.IsSuccess);
        Assert.Equal(4d, absFour.Value.ToDouble());

        var sqrtFour = absFour.Value.Sqrt(FixedRounding.Exact);
        Assert.True(sqrtFour.IsSuccess);
        Assert.Equal(2d, sqrtFour.Value.ToDouble());

        var sqrtTwo = SaturatedGain.FromInt64(2).Value.Sqrt(FixedRounding.ToEven);
        Assert.True(sqrtTwo.IsSuccess);
        Assert.InRange(sqrtTwo.Value.ToDouble(), 1.4142, 1.4143);

        Assert.Equal(ArithmeticError.OutOfRange, negFour.Sqrt().Error);

        // Saturation clamps to MaximumRaw (10.0).
        var eight = SaturatedGain.FromInt64(8).Value;
        var sat = eight.Add(eight);
        Assert.True(sat.IsSuccess);
        Assert.Equal(10d, sat.Value.ToDouble());
    }

    [Fact]
    public void BoundedFixed_WrapWithinDomainWithoutWrapPolicy_ReportsDiagnostic()
    {
        var tree = CSharpSyntaxTree.ParseText("""
            using SharpSafeNumerics;
            [BoundedFixed(8, 0, 100, WrapWithinDomain = true)]
            public readonly partial struct BadWrap;
            """);
        var refs = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location));
        var compilation = CSharpCompilation.Create("BadFixedTest", [tree], refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create([new BoundedFixedGenerator().AsSourceGenerator()]);
        var result = driver.RunGenerators(compilation).GetRunResult();
        Assert.Contains(result.Diagnostics, d => d.Id == "SSNF006");
    }
}
