// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using Xunit;

namespace SharpSafeNumerics.UnitTests;

/// <summary>Receiver/out aliases must observe the original bounded value before publishing output.</summary>
public sealed class InPlaceBoundedTests
{
    [Fact]
    public void In_place_add_and_subtract_preserve_the_original_receiver()
    {
        Assert.Equal(ArithmeticError.None, Bounded<int, Range>.TryCreate(41, out var value));
        Assert.Equal(ArithmeticError.None, value.TryAdd(1, out value)); Assert.Equal(42, value.Value);
        Assert.Equal(ArithmeticError.None, value.TrySubtract(1, out value)); Assert.Equal(41, value.Value);
        Assert.Equal(ArithmeticError.OutOfRange, value.TryAdd(100, out value)); Assert.False(value.IsValid);
        Assert.Equal(ArithmeticError.Uninitialized, value.TrySubtract(1, out value)); Assert.False(value.IsValid);
        Assert.Equal(ArithmeticError.None, Bounded<int, Range>.TryCreate(0, out value));
        Assert.Equal(ArithmeticError.OutOfRange, value.TrySubtract(1, out value)); Assert.False(value.IsValid);
    }

    [Fact]
    public void Bounded_equality_ordering_and_formatting_avoid_reflection_and_handle_invalid_values()
    {
        Bounded<int, Range> invalid = default;
        ulong dirtyBits = 7UL;
        var dirtyInvalid = Unsafe.As<ulong, Bounded<int, Range>>(ref dirtyBits);
        Assert.False(dirtyInvalid.IsValid);
        Assert.Equal(ArithmeticError.None, Bounded<int, Range>.TryCreate(0, out var zero));
        Assert.Equal(ArithmeticError.None, Bounded<int, Range>.TryCreate(42, out var fortyTwo));
        Assert.Equal(ArithmeticError.None, Bounded<int, Range>.TryCreate(42, out var fortyTwoCopy));

        Assert.True(invalid == dirtyInvalid && invalid.Equals(dirtyInvalid) && invalid.CompareTo(dirtyInvalid) == 0);
        Assert.Equal(0, invalid.GetHashCode());
        Assert.Equal("<invalid>", invalid.ToString());
        Assert.Equal("42", fortyTwo.ToString());
        Assert.True(invalid < zero && zero < fortyTwo && fortyTwo == fortyTwoCopy && zero != fortyTwo);
        Assert.True(fortyTwo > zero && zero > invalid && fortyTwo <= fortyTwoCopy && fortyTwo >= fortyTwoCopy);
        Assert.False(fortyTwo < zero || zero < invalid || invalid == zero || fortyTwo != fortyTwoCopy);
        Assert.True(fortyTwo.Equals((object)fortyTwoCopy));
        Assert.False(fortyTwo.Equals(null));
        Assert.Equal(42.GetHashCode(), fortyTwo.GetHashCode());

        // Warmed generic EqualityComparer<Bounded<T, TRange>> must not allocate or fall back to reflection.
        var comparer = EqualityComparer<Bounded<int, Range>>.Default;
        int acc = 0;
        for (int i = 0; i < 1000; i++) acc ^= comparer.Equals(fortyTwo, fortyTwoCopy) ? comparer.GetHashCode(fortyTwo) : 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) acc ^= comparer.Equals(fortyTwo, fortyTwoCopy) ? comparer.GetHashCode(fortyTwo) : 0;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(acc);
        Assert.Equal(0, allocated);
    }

    private readonly struct Range : IStaticIntegerRange<int>
    {
        public static int Minimum => 0;
        public static int Maximum => 63;
    }
}
