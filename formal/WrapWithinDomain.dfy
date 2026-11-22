// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

// Mathematical specification of Euclidean domain-modulo wrap (WrapWithinDomain)
// and 4-limb unsigned carry/borrow arithmetic. This is a formal specification
// of the underlying mathematical identities, not a C# refinement proof.

module WrapWithinDomain {
  function WrapModel(raw: int, minVal: int, maxVal: int): int
    requires minVal <= maxVal
  {
    var width := maxVal - minVal + 1;
    var offset := raw - minVal;
    if offset >= 0 then
      minVal + (offset % width)
    else
      var absOffset := -offset;
      var m := absOffset % width;
      minVal + (if m == 0 then 0 else width - m)
  }

  lemma WrapAlwaysInRange(raw: int, minVal: int, maxVal: int)
    requires minVal <= maxVal
    ensures minVal <= WrapModel(raw, minVal, maxVal) <= maxVal
  {
    var width := maxVal - minVal + 1;
    assert width >= 1;
    var offset := raw - minVal;
    if offset >= 0 {
      assert 0 <= offset % width < width;
    } else {
      var m := (-offset) % width;
      assert 0 <= m < width;
    }
  }

  lemma WrapIsIdentityInRange(raw: int, minVal: int, maxVal: int)
    requires minVal <= raw <= maxVal
    ensures WrapModel(raw, minVal, maxVal) == raw
  {
    var width := maxVal - minVal + 1;
    var offset := raw - minVal;
    assert 0 <= offset < width;
    assert offset % width == offset;
  }

  lemma ModAddWidth(a: int, w: int)
    requires a >= 0 && w >= 1
    ensures (a + w) % w == a % w
  {
    var q := a / w;
    var r := a % w;
    var q2 := (a + w) / w;
    var r2 := (a + w) % w;
    assert a == q * w + r && 0 <= r < w;
    assert a + w == q2 * w + r2 && 0 <= r2 < w;
    assert (q2 - (q + 1)) * w == r - r2;
    if q2 > q + 1 {
      var k := q2 - (q + 1);
      assert k >= 1 && (k - 1) * w >= 0;
      assert k * w == (k - 1) * w + w >= w;
    } else if q2 < q + 1 {
      var k := (q + 1) - q2;
      assert k >= 1 && (k - 1) * w >= 0;
      assert k * w == (k - 1) * w + w >= w;
    }
    assert q2 == q + 1;
    assert r2 == r;
  }

  lemma WrapIsPeriodic(raw: int, minVal: int, maxVal: int)
    requires minVal <= maxVal
    ensures WrapModel(raw + (maxVal - minVal + 1), minVal, maxVal) == WrapModel(raw, minVal, maxVal)
  {
    var width := maxVal - minVal + 1;
    var offset := raw - minVal;
    var offsetPlus := offset + width;
    if offset >= 0 {
      ModAddWidth(offset, width);
      assert offsetPlus % width == offset % width;
    } else if offsetPlus >= 0 {
      var absOffset := -offset;
      assert 0 < absOffset <= width;
      if absOffset == width {
        assert offsetPlus == 0;
        assert absOffset == 1 * width + 0;
        assert absOffset % width == 0;
      } else {
        assert 0 < absOffset < width;
        assert absOffset == 0 * width + absOffset;
        assert absOffset % width == absOffset;
        assert offsetPlus == width - absOffset;
        assert 0 < offsetPlus < width;
        assert offsetPlus == 0 * width + offsetPlus;
        assert offsetPlus % width == width - absOffset;
      }
    } else {
      var abs1 := -offset;
      var abs2 := -offsetPlus;
      assert abs1 == abs2 + width;
      ModAddWidth(abs2, width);
      assert abs1 % width == abs2 % width;
    }
  }
}

module UInt256ArithmeticSpec {
  const Base: int := 18446744073709551616 // 2^64

  function Value4(u0: int, u1: int, u2: int, u3: int): int {
    u0 + u1 * Base + u2 * Base * Base + u3 * Base * Base * Base
  }

  lemma Add4PreservesValueModBase4(
    a0: int, a1: int, a2: int, a3: int,
    b0: int, b1: int, b2: int, b3: int
  )
    requires 0 <= a0 < Base && 0 <= a1 < Base && 0 <= a2 < Base && 0 <= a3 < Base
    requires 0 <= b0 < Base && 0 <= b1 < Base && 0 <= b2 < Base && 0 <= b3 < Base
    requires Value4(a0, a1, a2, a3) + Value4(b0, b1, b2, b3) < Base * Base * Base * Base
    ensures
      var s0 := a0 + b0;
      var r0 := if s0 >= Base then s0 - Base else s0;
      var c0 := if s0 >= Base then 1 else 0;
      var s1 := a1 + b1 + c0;
      var r1 := if s1 >= Base then s1 - Base else s1;
      var c1 := if s1 >= Base then 1 else 0;
      var s2 := a2 + b2 + c1;
      var r2 := if s2 >= Base then s2 - Base else s2;
      var c2 := if s2 >= Base then 1 else 0;
      var r3 := a3 + b3 + c2;
      0 <= r0 < Base && 0 <= r1 < Base && 0 <= r2 < Base && 0 <= r3 < Base &&
      Value4(r0, r1, r2, r3) == Value4(a0, a1, a2, a3) + Value4(b0, b1, b2, b3)
  {
    var s0 := a0 + b0;
    var r0 := if s0 >= Base then s0 - Base else s0;
    var c0 := if s0 >= Base then 1 else 0;
    assert r0 + c0 * Base == s0;

    var s1 := a1 + b1 + c0;
    var r1 := if s1 >= Base then s1 - Base else s1;
    var c1 := if s1 >= Base then 1 else 0;
    assert r1 + c1 * Base == s1;

    var s2 := a2 + b2 + c1;
    var r2 := if s2 >= Base then s2 - Base else s2;
    var c2 := if s2 >= Base then 1 else 0;
    assert r2 + c2 * Base == s2;

    var r3 := a3 + b3 + c2;
    assert Value4(r0, r1, r2, r3) == Value4(a0, a1, a2, a3) + Value4(b0, b1, b2, b3);
  }
}
