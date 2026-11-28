// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

// Mathematical specification of normalized rational canonicalization,
// overflow-free cross-multiplication ordering, Knuth/Boost GCD pre-reduction
// identities, and the 32-bit -> 64-bit SIMD widening safety bound.
// This is a formal specification of the mathematical identities, not a C# refinement proof.

module RationalSpec {
  datatype Rat = Rat(n: int, d: int)

  predicate Valid(r: Rat) {
    r.d > 0
  }

  predicate ValueEqual(a: Rat, b: Rat)
    requires Valid(a) && Valid(b)
  {
    a.n * b.d == b.n * a.d
  }

  function Abs(x: int): nat {
    if x < 0 then -x else x
  }

  function Gcd(a: nat, b: nat): nat
    ensures (a > 0 || b > 0) ==> Gcd(a, b) > 0
    decreases b
  {
    if b == 0 then a else Gcd(b, a % b)
  }

  lemma DivMultipleModZero(k: int, g: int)
    requires k >= 0 && g > 0
    ensures (k * g) % g == 0
  {
    var x := k * g;
    var q := x / g;
    var r := x % g;
    assert x == q * g + r && 0 <= r < g;
    assert (q - k) * g == -r;
    if q > k {
      var d := q - k;
      assert d >= 1 && (d - 1) * g >= 0;
      assert d * g == (d - 1) * g + g >= g;
      assert false;
    } else if q < k {
      var d := k - q;
      assert d >= 1 && (d - 1) * g >= 0;
      assert d * g == (d - 1) * g + g >= g;
      assert false;
    }
    assert q == k && r == 0;
  }

  lemma GcdDivides(a: nat, b: nat)
    requires a > 0 || b > 0
    ensures var g := Gcd(a, b); g > 0 && a % g == 0 && b % g == 0
    decreases b
  {
    if b == 0 {
      var g := Gcd(a, 0);
      assert g == a > 0;
      DivMultipleModZero(1, a);
      DivMultipleModZero(0, a);
    } else {
      var r := a % b;
      var q := a / b;
      assert a == q * b + r;
      GcdDivides(b, r);
      var g := Gcd(b, r);
      assert Gcd(a, b) == g && g > 0;
      var kb := b / g;
      var kr := r / g;
      assert b == kb * g && r == kr * g;
      calc {
        a;
        == q * b + r;
        == q * (kb * g) + kr * g;
        == (q * kb) * g + kr * g;
        == (q * kb + kr) * g;
      }
      assert q * kb + kr >= 0;
      DivMultipleModZero(q * kb + kr, g);
    }
  }

  lemma ExactDivMul(a: int, g: int)
    requires g > 0 && Abs(a) % g == 0
    ensures (if a >= 0 then (a / g) else -(Abs(a) / g)) * g == a
  {
    if a >= 0 {
      assert a == (a / g) * g + a % g;
    } else {
      var m := -a;
      assert m == (m / g) * g + m % g;
    }
  }

  function SignedDivExact(a: int, g: nat): int
    requires g > 0
  {
    if a >= 0 then a / g else -(Abs(a) / g)
  }

  function Normalize(n: int, d: int): Rat
    requires d != 0
  {
    if n == 0 then
      Rat(0, 1)
    else
      var sn := if d < 0 then -n else n;
      var sd: nat := Abs(d);
      var g := Gcd(Abs(sn), sd);
      Rat(SignedDivExact(sn, g), sd / g)
  }

  lemma NormalizePreservesValueAndInvariants(n: int, d: int)
    requires d != 0
    ensures var r := Normalize(n, d);
            Valid(r) &&
            (r.n == 0 ==> r.d == 1) &&
            r.n * d == n * r.d
  {
    if n == 0 {
      assert Normalize(0, d) == Rat(0, 1);
    } else {
      var sn := if d < 0 then -n else n;
      var sd: nat := Abs(d);
      assert sd > 0;
      GcdDivides(Abs(sn), sd);
      var g := Gcd(Abs(sn), sd);
      assert g > 0 && Abs(sn) % g == 0 && sd % g == 0;
      var rn := SignedDivExact(sn, g);
      var rd := sd / g;
      ExactDivMul(sn, g);
      assert rn * g == sn;
      assert rd * g == sd;
      assert rd > 0;
      assert rn != 0;
      calc {
        rn * sd * g;
        == (rn * g) * sd;
        == sn * (rd * g);
        == (sn * rd) * g;
      }
      assert rn * sd == sn * rd;
      if d > 0 {
        assert sn == n && sd == d;
        assert rn * d == n * rd;
      } else {
        assert sn == -n && sd == -d;
        assert rn * (-d) == (-n) * rd;
        assert rn * d == n * rd;
      }
    }
  }

  function CrossLess(a: Rat, b: Rat): bool
    requires Valid(a) && Valid(b)
  {
    a.n * b.d < b.n * a.d
  }

  lemma CrossLessTransitive(a: Rat, b: Rat, c: Rat)
    requires Valid(a) && Valid(b) && Valid(c)
    requires CrossLess(a, b) && CrossLess(b, c)
    ensures CrossLess(a, c)
  {
    assert a.n * b.d < b.n * a.d;
    assert b.n * c.d < c.n * b.d;
    assert (a.n * b.d) * c.d < (b.n * a.d) * c.d;
    assert (b.n * c.d) * a.d < (c.n * b.d) * a.d;
    assert a.n * c.d * b.d < c.n * a.d * b.d;
    assert b.d > 0;
  }

  lemma KnuthPreReducedAddIdentity(
    n1: int, d1: int, n2: int, d2: int,
    g1: int, a1: int, b1: int,
    g2: int, numReduced: int, d2Reduced: int)
    requires d1 > 0 && d2 > 0 && g1 > 0 && g2 > 0
    requires d1 == a1 * g1 && d2 == b1 * g1
    requires n1 * b1 + n2 * a1 == numReduced * g2
    requires d2 == d2Reduced * g2
    ensures a1 * d2Reduced > 0
    ensures numReduced * (d1 * d2) == (n1 * d2 + n2 * d1) * (a1 * d2Reduced)
  {
    assert a1 > 0 && b1 > 0 && d2Reduced > 0;
    calc {
      numReduced * (d1 * d2);
      == numReduced * ((a1 * g1) * (d2Reduced * g2));
      == (numReduced * g2) * (a1 * d2Reduced) * g1;
      == (n1 * b1 + n2 * a1) * g1 * (a1 * d2Reduced);
      == (n1 * (b1 * g1) + n2 * (a1 * g1)) * (a1 * d2Reduced);
      == (n1 * d2 + n2 * d1) * (a1 * d2Reduced);
    }
  }

  lemma CrossReducedMultiplyIdentity(
    n1: int, d1: int, n2: int, d2: int,
    g1: int, g2: int,
    n1r: int, d2r: int, n2r: int, d1r: int)
    requires d1 > 0 && d2 > 0 && g1 > 0 && g2 > 0
    requires n1 == n1r * g1 && d2 == d2r * g1
    requires n2 == n2r * g2 && d1 == d1r * g2
    ensures d1r * d2r > 0
    ensures (n1r * n2r) * (d1 * d2) == (n1 * n2) * (d1r * d2r)
  {
    assert d1r > 0 && d2r > 0;
    calc {
      (n1r * n2r) * (d1 * d2);
      == (n1r * n2r) * ((d1r * g2) * (d2r * g1));
      == ((n1r * g1) * (n2r * g2)) * (d1r * d2r);
      == (n1 * n2) * (d1r * d2r);
    }
  }

  lemma SignedProductBound(x: int, y: int, boundX: nat, boundY: nat)
    requires Abs(x) <= boundX && Abs(y) <= boundY
    ensures -(boundX * boundY) <= x * y <= boundX * boundY
  {
    var ax: nat := Abs(x);
    var ay: nat := Abs(y);
    assert (boundX - ax) * ay >= 0;
    assert boundX * (boundY - ay) >= 0;
    assert ax * ay <= boundX * ay <= boundX * boundY;
    if x >= 0 && y >= 0 {
      assert x * y == ax * ay;
    } else if x >= 0 && y < 0 {
      assert x * y == -(ax * ay);
    } else if x < 0 && y >= 0 {
      assert x * y == -(ax * ay);
    } else {
      assert x * y == ax * ay;
    }
  }

  // Proves that widening 32-bit rational cross-products and sums/differences
  // never overflow signed 64-bit SIMD lanes (Vector256<long> / Vector128<long>).
  lemma Int32WideningToInt64NeverOverflows(n1: int, d1: int, n2: int, d2: int)
    requires -2147483648 <= n1 <= 2147483647
    requires -2147483648 <= n2 <= 2147483647
    requires 1 <= d1 <= 2147483647
    requires 1 <= d2 <= 2147483647
    ensures -9223372036854775808 <= n1 * d2 + n2 * d1 <= 9223372036854775807
    ensures -9223372036854775808 <= n1 * d2 - n2 * d1 <= 9223372036854775807
    ensures 1 <= d1 * d2 <= 9223372036854775807
    ensures -9223372036854775808 <= n1 * n2 <= 9223372036854775807
  {
    SignedProductBound(n1, d2, 2147483648, 2147483647);
    SignedProductBound(n2, d1, 2147483648, 2147483647);
    SignedProductBound(d1, d2, 2147483647, 2147483647);
    SignedProductBound(n1, n2, 2147483648, 2147483648);
    var k1: nat := d1 - 1;
    var k2: nat := d2;
    assert k1 * k2 >= 0;
    assert d1 * d2 == k1 * k2 + d2 >= 1;
  }
}
