// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Numerics;
using SharpSafeNumerics;
using Xunit;

/// <summary>Independent published constants and exact identities challenge elementary rounding.</summary>
public class IeeeFunctionTests
{
    private static Decimal64 D(string value) => Decimal64.Parse(value, CultureInfo.InvariantCulture);

    [Fact]
    public void Decimal64ElementaryConstantsAndDirectedRounding()
    {
        Assert.Equal(D("0.8414709848078965"), IeeeDecimal<Decimal64>.Sin(D("1")).Value);
        Assert.Equal(D("0.8414709848078966"), IeeeDecimal<Decimal64>.Sin(D("1"), new(IeeeDecimalRounding.TowardPositive)).Value);
        Assert.Equal(D("2.718281828459045"), IeeeDecimal<Decimal64>.Exp(D("1")).Value);
        Assert.Equal(D("2.718281828459046"), IeeeDecimal<Decimal64>.Exp(D("1"), new(IeeeDecimalRounding.TowardPositive)).Value);
        Assert.Equal(D("0.6931471805599453"), IeeeDecimal<Decimal64>.Log(D("2")).Value);
        Assert.Equal(IeeeDecimalFlags.Inexact, IeeeDecimal<Decimal64>.Sin(D("1")).Flags);
    }

    [Fact]
    public void ExactIdentitiesDoNotRaiseInexact()
    {
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal64>.Sin(Decimal64.NegativeZero).Flags);
        Assert.True(Decimal64.IsNegative(IeeeDecimal<Decimal64>.Sin(Decimal64.NegativeZero).Value));
        Assert.Equal(Decimal64.One, IeeeDecimal<Decimal64>.Exp(Decimal64.Zero).Value);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal64>.Log(Decimal64.One).Flags);
        Assert.Equal(D("1024"), IeeeDecimal<Decimal64>.Pow(D("2"), D("10")).Value);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal64>.Pow(D("2"), D("10")).Flags);
    }

    [Fact]
    public void DomainsAndPolesAreIeeeResults()
    {
        Assert.True(Decimal64.IsNaN(IeeeDecimal<Decimal64>.Log(D("-1")).Value));
        Assert.Equal(IeeeDecimalFlags.Invalid, IeeeDecimal<Decimal64>.Log(D("-1")).Flags);
        Assert.True(Decimal64.IsNegativeInfinity(IeeeDecimal<Decimal64>.Log(Decimal64.Zero).Value));
        Assert.Equal(IeeeDecimalFlags.DivisionByZero, IeeeDecimal<Decimal64>.Log(Decimal64.Zero).Flags);
    }

    [Fact]
    public void PiScaledSpecialsAndPowerVariants()
    {
        Assert.False(Decimal64.IsNegative(IeeeDecimal<Decimal64>.SinPi(D("1")).Value));
        Assert.True(Decimal64.IsNegative(IeeeDecimal<Decimal64>.SinPi(D("-1")).Value));
        Assert.True(Decimal64.IsNegative(IeeeDecimal<Decimal64>.TanPi(D("1")).Value));
        Assert.True(Decimal64.IsPositiveInfinity(IeeeDecimal<Decimal64>.TanPi(D("0.5")).Value));
        Assert.Equal(IeeeDecimalFlags.DivisionByZero, IeeeDecimal<Decimal64>.TanPi(D("0.5")).Flags);
        Assert.Equal(D("0.25"), IeeeDecimal<Decimal64>.AtanPi(D("1")).Value);
        Assert.Equal(D("0.5"), IeeeDecimal<Decimal64>.AsinPi(D("1")).Value);
        Assert.Equal(D("-0.75"), IeeeDecimal<Decimal64>.Atan2Pi(D("-1"), D("-1")).Value);
        Assert.Equal(D("2"), IeeeDecimal<Decimal64>.Pow(D("4"), D("0.5")).Value);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal64>.Pow(D("4"), D("0.5")).Flags);
        Assert.Equal(D("8"), IeeeDecimal<Decimal64>.PowN(D("2"), 3).Value);
        Assert.True(Decimal64.IsNaN(IeeeDecimal<Decimal64>.PowR(D("-2"), D("2")).Value));
        Assert.Equal(D("1.21"), IeeeDecimal<Decimal64>.Compound(D("0.1"), 2).Value);
    }

    [Fact]
    public void ExactHypotenuseReciprocalRootAndLogPowers()
    {
        Assert.Equal(D("5"), IeeeDecimal<Decimal64>.Hypot(D("3"), D("4")).Value);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal64>.Hypot(D("3"), D("4")).Flags);
        Assert.Equal(D("0.5"), IeeeDecimal<Decimal64>.ReciprocalSqrt(D("4")).Value);
        Assert.Equal(D("1"), IeeeDecimal<Decimal64>.Log2P1(D("1")).Value);
        Assert.Equal(D("2"), IeeeDecimal<Decimal64>.Log10P1(D("99")).Value);
        Assert.Equal(D("0.25"), IeeeDecimal<Decimal64>.RootN(D("16"), -2).Value);
    }

    [Fact]
    public void ExtremeExponentialMinusOneRetainsTheSubtraction()
    {
        Assert.Equal(D("-1"), IeeeDecimal<Decimal64>.Exp10M1(D("-30000")).Value);
        Assert.Equal(D("-0.9999999999999999"), IeeeDecimal<Decimal64>.Exp10M1(D("-30000"), new(IeeeDecimalRounding.TowardPositive)).Value);
        Assert.Equal(IeeeDecimalFlags.Inexact, IeeeDecimal<Decimal64>.Exp10M1(D("-30000")).Flags);
        Assert.Equal(D("1"), IeeeDecimal<Decimal64>.TanPi(D("0.25")).Value);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal64>.TanPi(D("0.25")).Flags);
    }

    [Fact]
    public void ExactPowerIdentitiesPreservePreferredQuantum()
    {
        Assert.Equal(-4, IeeeDecimal<Decimal64>.Quantum(IeeeDecimal<Decimal64>.Pow(D("1.00"), D("2")).Value).Value);
        Assert.Equal(-4, IeeeDecimal<Decimal64>.Quantum(IeeeDecimal<Decimal64>.PowN(D("-1.00"), 2).Value).Value);
        Assert.Equal(-1, IeeeDecimal<Decimal64>.Quantum(IeeeDecimal<Decimal64>.RootN(D("1.00"), 3).Value).Value);
        Assert.Equal(-4, IeeeDecimal<Decimal64>.Quantum(IeeeDecimal<Decimal64>.Compound(D("0.00"), 2).Value).Value);
        Assert.True(Decimal64.IsNaN(IeeeDecimal<Decimal64>.Compound(D("-2"), 0).Value));
        Assert.False(Decimal64.IsNegative(IeeeDecimal<Decimal64>.RootN(Decimal64.NegativeZero, 2).Value));
        Assert.False(Decimal64.IsNegative(IeeeDecimal<Decimal64>.PowR(Decimal64.NegativeZero, D("-3")).Value));
    }

    [Fact]
    public void CompoundZeroExponentOverridesOnlyQuietNaNs()
    {
        Assert.Equal(Decimal64.One, IeeeDecimal<Decimal64>.Compound(Decimal64.NaN, 0).Value);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal64>.Compound(Decimal64.NaN, 0).Flags);
        var signaling = IeeeDecimal<Decimal64>.CreateNaN(7, true).Value;
        Assert.Equal(IeeeDecimalFlags.Invalid, IeeeDecimal<Decimal64>.Compound(signaling, 0).Flags);
        Assert.True(Decimal64.IsNegativeInfinity(IeeeDecimal<Decimal64>.ReciprocalSqrt(Decimal64.NegativeZero).Value));
    }

    [Fact]
    public void InfiniteNegativePowerOfZeroDoesNotSignalDivisionByZero()
    {
        CheckInfiniteZeroPower<Decimal32>(); CheckInfiniteZeroPower<Decimal64>(); CheckInfiniteZeroPower<Decimal128>();
    }
    private static void CheckInfiniteZeroPower<T>() where T : struct, IFloatingPointIeee754<T>
    {
        foreach (var zero in new[] { T.Zero, T.NegativeZero })
        foreach (var rounding in Enum.GetValues<IeeeDecimalRounding>())
        foreach (var operation in new Func<T,T,IeeeDecimalContext,IeeeDecimalResult<T>>[] { IeeeDecimal<T>.Pow, IeeeDecimal<T>.PowR })
        {
            var result = operation(zero, T.NegativeInfinity, new(rounding, IeeeDecimalFlags.DivisionByZero));
            Assert.True(result.IsSuccess);
            Assert.True(T.IsPositiveInfinity(result.Value));
            Assert.Equal(IeeeDecimalFlags.None, result.Flags);
        }
    }

    [Fact]
    public void PowRPropagatesNaNPayloadEvenWithNegativeBase()
    {
        CheckPowRNaN<Decimal32>();
        CheckPowRNaN<Decimal64>();
        CheckPowRNaN<Decimal128>();
    }

    private static void CheckPowRNaN<T>() where T : struct, IFloatingPointIeee754<T>
    {
        var negTwo = T.Parse("-2", CultureInfo.InvariantCulture);
        var qnan = IeeeDecimal<T>.CreateNaN(42, signaling: false).Value;
        var snan = IeeeDecimal<T>.CreateNaN(42, signaling: true).Value;

        var quietResult = IeeeDecimal<T>.PowR(negTwo, qnan);
        Assert.True(T.IsNaN(quietResult.Value));
        Assert.Equal(IeeeDecimalFlags.None, quietResult.Flags);
        Assert.Equal(new BigInteger(42), IeeeDecimal<T>.GetPayload(quietResult.Value).Value);

        var sigResult = IeeeDecimal<T>.PowR(negTwo, snan);
        Assert.True(T.IsNaN(sigResult.Value));
        Assert.Equal(IeeeDecimalFlags.Invalid, sigResult.Flags);
        Assert.Equal(new BigInteger(42), IeeeDecimal<T>.GetPayload(sigResult.Value).Value);
        Assert.False(IeeeDecimal<T>.IsSignaling(sigResult.Value).Value);
    }

    [Fact]
    public void ExtremeDecimal128ExponentsStayExactAndFast()
    {
        var big = Decimal128.Parse("1E6111", CultureInfo.InvariantCulture);
        var tiny = Decimal128.Parse("1E-6176", CultureInfo.InvariantCulture);
        var zeroLow = Decimal128.Parse("0E-6176", CultureInfo.InvariantCulture);

        // Sticky-digit Add/Subtract/FMA across 12,287-decade gap
        var addUp = IeeeDecimal<Decimal128>.Add(big, tiny, new(IeeeDecimalRounding.TowardPositive));
        Assert.Equal(IeeeDecimalFlags.Inexact, addUp.Flags);
        Assert.Equal(Decimal128.Parse("1.000000000000000000000000000000001E6111", CultureInfo.InvariantCulture), addUp.Value);

        var subDown = IeeeDecimal<Decimal128>.Subtract(big, tiny, new(IeeeDecimalRounding.TowardNegative));
        Assert.Equal(IeeeDecimalFlags.Inexact, subDown.Flags);
        Assert.Equal(Decimal128.Parse("9.999999999999999999999999999999999E6110", CultureInfo.InvariantCulture), subDown.Value);

        var addZero = IeeeDecimal<Decimal128>.Add(zeroLow, big);
        Assert.Equal(IeeeDecimalFlags.None, addZero.Flags);
        Assert.Equal(big, addZero.Value);
        Assert.Equal(6078, IeeeDecimal<Decimal128>.Quantum(addZero.Value).Value);

        var fmaUp = IeeeDecimal<Decimal128>.FusedMultiplyAdd(
            Decimal128.Parse("1E3000", CultureInfo.InvariantCulture),
            Decimal128.Parse("1E3000", CultureInfo.InvariantCulture),
            tiny,
            new(IeeeDecimalRounding.TowardPositive));
        Assert.Equal(IeeeDecimalFlags.Inexact, fmaUp.Flags);
        Assert.Equal(Decimal128.Parse("1.000000000000000000000000000000001E6000", CultureInfo.InvariantCulture), fmaUp.Value);

        // Extreme-exponent Hypot
        var hypotUp = IeeeDecimal<Decimal128>.Hypot(big, tiny, new(IeeeDecimalRounding.TowardPositive));
        Assert.Equal(IeeeDecimalFlags.Inexact, hypotUp.Flags);
        Assert.Equal(Decimal128.Parse("1.000000000000000000000000000000001E6111", CultureInfo.InvariantCulture), hypotUp.Value);

        // Huge-exponent integer Pow / PowN precheck and preferred quantum on exact powers of 10
        var hugePow = IeeeDecimal<Decimal128>.Pow(
            Decimal128.Parse("9.999999999999999999999999999999999", CultureInfo.InvariantCulture),
            Decimal128.Parse("100000", CultureInfo.InvariantCulture));
        Assert.True(Decimal128.IsPositiveInfinity(hugePow.Value));
        Assert.Equal(IeeeDecimalFlags.Overflow | IeeeDecimalFlags.Inexact, hugePow.Flags);

        var tenPow = IeeeDecimal<Decimal128>.PowN(Decimal128.Parse("10.0", CultureInfo.InvariantCulture), 2);
        Assert.Equal(IeeeDecimalFlags.None, tenPow.Flags);
        Assert.Equal(Decimal128.Parse("100.00", CultureInfo.InvariantCulture), tenPow.Value);
        Assert.Equal(-2, IeeeDecimal<Decimal128>.Quantum(tenPow.Value).Value);

        // Extreme-exponent Log and Atan2
        var logTiny = IeeeDecimal<Decimal128>.Log(Decimal128.Parse("1E-6000", CultureInfo.InvariantCulture));
        Assert.Equal(IeeeDecimalFlags.Inexact, logTiny.Flags);
        Assert.True(logTiny.Value < Decimal128.Parse("-13815", CultureInfo.InvariantCulture));
        Assert.True(logTiny.Value > Decimal128.Parse("-13816", CultureInfo.InvariantCulture));

        var angle = IeeeDecimal<Decimal128>.Atan2(
            Decimal128.Parse("2E6000", CultureInfo.InvariantCulture),
            Decimal128.Parse("1E6000", CultureInfo.InvariantCulture));
        var refAngle = IeeeDecimal<Decimal128>.Atan2(
            Decimal128.Parse("2", CultureInfo.InvariantCulture),
            Decimal128.Parse("1", CultureInfo.InvariantCulture));
        Assert.Equal(refAngle.Value, angle.Value);
        Assert.Equal(refAngle.Flags, angle.Flags);

        // Extreme-exponent Minimum/Maximum avoid 12k-digit alignment
        Assert.Equal(tiny, IeeeDecimal<Decimal128>.Minimum(big, tiny).Value);
        Assert.Equal(big, IeeeDecimal<Decimal128>.Maximum(big, tiny).Value);

        // Noncanonical finite BID input with exponent 0 (>= 0): steering=11, biasedExp=101 (unbiased 0), suffix=0x1FFFFF -> coeff 10,485,759 >= 10^7
        var nonCanonical = Decimal32.DecodeBinary(0x60000000u | (101u << 21) | 0x001FFFFFu);
        Assert.False(IeeeDecimal<Decimal32>.IsCanonical(nonCanonical).Value);
        Assert.Equal(0, IeeeDecimal<Decimal32>.Quantum(nonCanonical).Value);
        var rounded = IeeeDecimal<Decimal32>.RoundToIntegral(nonCanonical);
        Assert.True(rounded.IsSuccess);
        Assert.True(IeeeDecimal<Decimal32>.IsCanonical(rounded.Value).Value);
        Assert.Equal(0, IeeeDecimal<Decimal32>.Quantum(rounded.Value).Value);

        // Extreme-exponent Remainder via ModPow and small-dividend short-circuit
        var remBig = IeeeDecimal<Decimal128>.Remainder(big, Decimal128.Parse("3E-6176", CultureInfo.InvariantCulture));
        Assert.Equal(IeeeDecimalFlags.None, remBig.Flags);
        // 10^12287 mod 6 == 4, so nearest-even quotient to 10^12287 / 3 leaves +1 * 10^-6176.
        Assert.Equal(tiny, remBig.Value);

        var remSmall = IeeeDecimal<Decimal128>.Remainder(tiny, Decimal128.Parse("3E6111", CultureInfo.InvariantCulture));
        Assert.Equal(IeeeDecimalFlags.None, remSmall.Flags);
        Assert.Equal(tiny, remSmall.Value);

        // Extreme-exponent ToBinary fast paths
        var toDoubleOver = IeeeDecimal<Decimal128>.ToBinary<double>(big);
        Assert.True(double.IsPositiveInfinity(toDoubleOver.Value));
        Assert.Equal(IeeeDecimalFlags.Overflow | IeeeDecimalFlags.Inexact, toDoubleOver.Flags);
        var toDoubleTrunc = IeeeDecimal<Decimal128>.ToBinary<double>(big, new(IeeeDecimalRounding.TowardZero));
        Assert.Equal(double.MaxValue, toDoubleTrunc.Value);
        Assert.Equal(IeeeDecimalFlags.Overflow | IeeeDecimalFlags.Inexact, toDoubleTrunc.Flags);

        var toDoubleUnder = IeeeDecimal<Decimal128>.ToBinary<double>(tiny);
        Assert.Equal(0.0, toDoubleUnder.Value);
        Assert.Equal(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact, toDoubleUnder.Flags);
        var toDoubleUnderUp = IeeeDecimal<Decimal128>.ToBinary<double>(tiny, new(IeeeDecimalRounding.TowardPositive));
        Assert.Equal(double.Epsilon, toDoubleUnderUp.Value);
        Assert.Equal(IeeeDecimalFlags.Underflow | IeeeDecimalFlags.Inexact, toDoubleUnderUp.Flags);

        // Extreme-exponent ToInteger fast paths
        var toIntOver = IeeeDecimal<Decimal128>.ToInteger<int>(big);
        Assert.Equal(IeeeDecimalFlags.Invalid, toIntOver.Flags);
        var toIntTinyUp = IeeeDecimal<Decimal128>.ToInteger<int>(tiny, new(IeeeDecimalRounding.TowardPositive));
        Assert.Equal(1, toIntTinyUp.Value);
        Assert.Equal(IeeeDecimalFlags.Inexact, toIntTinyUp.Flags);
        var toUIntNegTinyDown = IeeeDecimal<Decimal128>.ToInteger<uint>(-tiny, new(IeeeDecimalRounding.TowardNegative));
        Assert.Equal(IeeeDecimalFlags.Invalid, toUIntNegTinyDown.Flags);

        // Extreme-exponent SinPi/CosPi/TanPi integer lattice fast path
        Assert.Equal(Decimal128.Zero, IeeeDecimal<Decimal128>.SinPi(big).Value);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal128>.SinPi(big).Flags);
        Assert.Equal(Decimal128.One, IeeeDecimal<Decimal128>.CosPi(big).Value);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal128>.CosPi(big).Flags);
        Assert.Equal(Decimal128.Zero, IeeeDecimal<Decimal128>.TanPi(big).Value);
        Assert.Equal(IeeeDecimalFlags.None, IeeeDecimal<Decimal128>.TanPi(big).Flags);

        // Log2P1 / Log10P1 skip shifted BigInteger work for positive tiny x in (0, 1)
        var logP1 = IeeeDecimal<Decimal128>.LogP1(Decimal128.Parse("1E-50", CultureInfo.InvariantCulture));
        Assert.Equal(IeeeDecimalFlags.Inexact, logP1.Flags);
        Assert.Equal(Decimal128.Parse("1E-50", CultureInfo.InvariantCulture), logP1.Value);
    }
}
