// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using SharpSafeNumerics;

// Export real package outcomes as decimal strings: JavaScript Numbers cannot
// preserve every Int64/Int128 value. These fixtures qualify the browser model,
// not arbitrary .NET execution inside a browser.
var cases = new List<object>();
Add<byte>("byte"); Add<sbyte>("sbyte"); Add<short>("short"); Add<ushort>("ushort");
Add<int>("int"); Add<uint>("uint"); Add<long>("long"); Add<ulong>("ulong");
Add<Int128>("Int128"); Add<UInt128>("UInt128"); Add<nint>("nint"); Add<nuint>("nuint");
Span<byte> bytes = stackalloc byte[2];
foreach (int current in new[] { 0, 1, 62, 63 })
foreach (int delta in new[] { -64, -1, 0, 1, 2, int.MaxValue })
{
    _ = DemoDepth.TryCreate(current, out var depth);
    var error = depth.TryAdd(delta, out var next);
    var saturated = depth.Add(delta);
    if (!depth.TryWrite(bytes, out int written) || written != 2) throw new InvalidOperationException("Codec fixture failed.");
    cases.Add(new { kind = "domain", current, delta, status = error.ToString(),
        value = next.TryGetValue(out int primitive) ? primitive : 0,
        saturated = saturated.Value.Value, hex = Convert.ToHexString(bytes) });
}

// WrapWithinDomain compass fixtures ([0..359] in ushort).
foreach (ushort angle in new ushort[] { 0, 10, 180, 350, 359 })
foreach (ushort step in new ushort[] { 0, 1, 20, 360, 725 })
{
    _ = DemoHeading.TryCreate(angle, out var h);
    var added = h.Add(step).Value.Value;
    var subbed = h.Subtract(step).Value.Value;
    string jsonOut = JsonSerializer.Serialize(h);
    cases.Add(new { kind = "wrapDomain", angle, step, added, subbed, json = jsonOut });
}

// Fixed64 / SafeFixed fixtures: FromRatio, Sqrt, exact decimal formatting, and BigEndian wire bytes.
Span<byte> fixedWire = stackalloc byte[8];
foreach (var (num, den) in new (long, long)[] { (1, 2), (1, 3), (-5, 4), (1, 1L << 32), (1, 1L << 33), (3, 1L << 33), (1, 0), (1L << 31, 1) })
foreach (FixedRounding mode in Enum.GetValues<FixedRounding>())
{
    var r = SafeFixed.FromRatio(num, den, mode);
    string text = "";
    string hex = "";
    if (r.TryGetValue(out var fv))
    {
        text = fv.ToString();
        fv.TryWrite(fixedWire, IntegerEndianness.BigEndian, out _);
        hex = Convert.ToHexString(fixedWire);
    }
    cases.Add(new { kind = "fixedRatio", num = num.ToString(CultureInfo.InvariantCulture), den = den.ToString(CultureInfo.InvariantCulture),
        mode = mode.ToString(), status = r.Error.ToString(),
        raw = r.IsSuccess ? r.Value.RawValue.ToString(CultureInfo.InvariantCulture) : "0", text, hex });
}
foreach (long rawIn in new long[] { -1, 0, 1L << 30, 1L << 32, 2L << 32, 4L << 32, long.MaxValue })
foreach (FixedRounding mode in Enum.GetValues<FixedRounding>())
{
    var r = SafeFixed.Sqrt(Fixed64.FromRaw(rawIn), mode);
    cases.Add(new { kind = "fixedSqrt", input = rawIn.ToString(CultureInfo.InvariantCulture),
        mode = mode.ToString(), status = r.Error.ToString(),
        raw = r.IsSuccess ? r.Value.RawValue.ToString(CultureInfo.InvariantCulture) : "0",
        text = r.IsSuccess ? r.Value.ToString() : "" });
}

// IEEE 754 Decimal fixtures: Add, Divide, RoundToIntegralExact, Format, and UInt128 BID bits.
AddIeee<Decimal32>("Decimal32", 8);
AddIeee<Decimal64>("Decimal64", 16);
AddIeee<Decimal128>("Decimal128", 32);

string json = JsonSerializer.Serialize(new { nativeBits = IntPtr.Size * 8, cases });
if (args.Length == 0) Console.WriteLine(json);
else if (args is ["--verify", var document])
{
    if (!File.Exists(document)) throw new FileNotFoundException("Deep-dive document missing.", document);
    var match = Regex.Match(File.ReadAllText(document), "<script id=\"fixtures\" type=\"application/json\">(.*?)</script>", RegexOptions.Singleline);
    if (!match.Success || !JsonElement.DeepEquals(JsonDocument.Parse(json).RootElement,
        JsonDocument.Parse(match.Groups[1].Value).RootElement))
        throw new InvalidOperationException("Embedded deep-dive fixtures disagree with the current package.");
    Console.WriteLine($"Verified {cases.Count} embedded fixtures against the current package.");
}
else throw new ArgumentException("Usage: DeepDiveEvidence [--verify <html-document>]");

void AddIeee<T>(string formatName, int hexDigits) where T : struct, IFloatingPointIeee754<T>
{
    Span<char> fbuf = stackalloc char[64];
    var pairs = new (string op, string a, string b)[]
    {
        ("Divide", "1", "3"),
        ("Divide", "-1", "3"),
        ("Add", "1.00", "2.5"),
        ("Add", "0.1", "0.2"),
        ("Multiply", "1.50", "2.0"),
        ("Subtract", "1.0", "1.00"),
        ("RoundToIntegralExact", "2.5", "0"),
        ("RoundToIntegralExact", "-2.5", "0")
    };
    foreach (var (op, aText, bText) in pairs)
    foreach (IeeeDecimalRounding mode in Enum.GetValues<IeeeDecimalRounding>())
    {
        var ctx = new IeeeDecimalContext(mode);
        var a = IeeeDecimal<T>.Parse(aText).Value;
        var b = IeeeDecimal<T>.Parse(bText).Value;
        var res = op switch
        {
            "Add" => IeeeDecimal<T>.Add(a, b, ctx),
            "Subtract" => IeeeDecimal<T>.Subtract(a, b, ctx),
            "Multiply" => IeeeDecimal<T>.Multiply(a, b, ctx),
            "Divide" => IeeeDecimal<T>.Divide(a, b, ctx),
            _ => IeeeDecimal<T>.RoundToIntegralExact(a, ctx)
        };
        int len = IeeeDecimal<T>.Format(res.Value, fbuf).Value;
        var bid = IeeeDecimal<T>.EncodeBinaryBits(res.Value).Value;
        var dpd = IeeeDecimal<T>.EncodeDecimalBits(res.Value).Value;
        string bidHex = bid.ToString("X" + hexDigits, CultureInfo.InvariantCulture);
        string dpdHex = dpd.ToString("X" + hexDigits, CultureInfo.InvariantCulture);
        cases.Add(new { kind = "ieee", format = formatName, op, a = aText, b = bText,
            rounding = mode.ToString(), flags = res.Flags.ToString(),
            formatted = new string(fbuf[..len]), bidHex, dpdHex });
    }
}

void Add<T>(string name) where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
{
    T[] points = [T.MinValue, T.MaxValue, T.Zero, T.One];
    foreach (T a in points)
    foreach (T b in points)
    foreach (string op in new[] { "+", "-", "*" })
    foreach (ArithmeticPolicy policy in Enum.GetValues<ArithmeticPolicy>())
    {
        string status; string value = "0";
        try
        {
            var result = op switch { "+" => SafeInteger.Add(a, b, policy), "-" => SafeInteger.Subtract(a, b, policy), _ => SafeInteger.Multiply(a, b, policy) };
            status = result.Error.ToString();
            if (result.TryGetValue(out T output)) value = output.ToString(null, CultureInfo.InvariantCulture);
        }
        catch (OverflowException) { status = "OverflowException"; }
        cases.Add(new { kind = "arithmetic", type = name, a = a.ToString(null, CultureInfo.InvariantCulture),
            b = b.ToString(null, CultureInfo.InvariantCulture), op, policy = policy.ToString(), status, value });
    }
    foreach (Int128 value in new Int128[] { -1, 0, 1, 255, 256, 65535, 65536, Int128.MaxValue })
    {
        var status = SafeInteger.TryConvert<Int128, T>(value, out T output);
        cases.Add(new { kind = "conversion", type = name, input = value.ToString(CultureInfo.InvariantCulture),
            status = status.ToString(), value = output.ToString(null, CultureInfo.InvariantCulture) });
    }
}

/// <summary>Matches the queue example: domain saturation and a two-byte big-endian codec.</summary>
[BoundedInteger(typeof(int), "0", "63", OverflowPolicy = ArithmeticPolicy.Saturate,
    DefaultPolicy = DefaultValuePolicy.ZeroValid, SerializationWidth = 2, Endianness = IntegerEndianness.BigEndian)]
public readonly partial struct DemoDepth;

/// <summary>Matches the compass demo: exact domain-modulo wrapping and generated AOT-safe JSON converter.</summary>
[BoundedInteger(typeof(ushort), "0", "359", OverflowPolicy = ArithmeticPolicy.Wrap,
    WrapWithinDomain = true, DefaultPolicy = DefaultValuePolicy.ZeroValid, GenerateJsonConverter = true)]
public readonly partial struct DemoHeading;
