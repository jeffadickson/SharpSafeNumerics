# 0.1.0-rc.1 release notes

Candidate packages: SharpSafeNumerics.Core, SharpSafeNumerics.Generator,
SharpSafeNumerics.Analyzers, SharpSafeNumerics.Unions and the optional
SharpSafeNumerics.Decimal. Target: .NET 11 / C# 15.
This document prepares the release; it does not indicate a published NuGet version.

## Implemented

- Exact arithmetic and conversion for all 12 built-in integer types, including
  Int128/UInt128 and native-sized integers, with independent BigInteger oracles.
- Explicit Reject/Saturate/Wrap/Throw arithmetic policies; undefined policy bytes
  reject before both successful and failing arithmetic.
- Generated bounded domains consume arithmetic/default/text/binary annotations,
  provide span parsing/formatting, fixed-width endian codecs, exact conversions,
  equality/order and unit metadata, without runtime reflection.
- SSN1001–SSN1008 enforce documented statically detectable contracts.
- Owned signed Q32.32 fixed-point arithmetic, Int128 intermediates, explicit
  exact/nearest-even/directed rounding and cleared typed failures.
- Safe finite BCL Decimal32/64/128 arithmetic and cross-format conversions:
  exact by default, explicit nearest-even acceptance with inexactness reporting.
  Optional decimal exactness checks allocate; integer/fixed hot paths stay separate.
- Explicit IEEE decimal API with five rounding directions, status flags/traps,
  raw BID/DPD and payload operations, exact-source integer/binary conversions,
  elementary functions, extrema, exact reductions and scaled products. Immutable
  environment snapshots retain modes/sticky flags without ambient state.
- SSN1003 recognizes decimal results; SSN1007 warns for known allocating decimal
  arithmetic/conversion helpers in strict scopes, excluding nonallocating negation.
- Int32 batch addition detects SIMD256/SIMD128 and retains scalar fallback/tails,
  per-lane error direction and cleared failures. Buffer-contract errors preserve
  destinations; execution metadata returns by value with an invalid default.
- In-place bounded arithmetic and overlapping parser/decoder input/result storage
  are supported. Write/format destination and count output storage must be distinct.
- Package-only consumer checks, Windows/Linux x64 and Linux ARM64 Native AOT,
  and one explicitly gated macOS ARM64 qualification run.

Build-time public API lists track five shipping projects, including nullable
signatures, enum values and optional defaults. Targeted generic metadata tests
guard current contracts; general released-package binary compatibility remains
separate qualification work.

## Candidate API correction

The development-only five-argument TryAddBatch overload with an out execution
width was replaced by AddBatch returning BatchArithmeticResult. This prevents
metadata output from aliasing and corrupting numeric buffers. Four-argument
TryAddBatch and existing BatchArithmeticError numeric values are retained.

## Evidence and remaining limits

See [RC qualification](verification/2026-11-17-rc1.md) for exact source revisions,
commands, seeds, counts, coverage, mutation scores and CI run IDs. Expanded RC1
fixed/decimal evidence is recorded [separately](verification/2026-11-17-fixed-decimal.md).
The expanded local suite passed437 cases; Core/decimal/analyzer mutation gates
passed at93.30%/92.31%/91.80%, with retained survivors and separately reported timeouts.
The earlier 384-case integer snapshot passed a final 15-minute
SIMD256 soak plus shorter SIMD128/scalar replays. Default-hardware Core mutation
CI passed the unchanged 90% gate. Full Standard generator/analyzer mutation campaigns passed their 90% gates at
90.71% / 92.29%; survivors, uncovered paths and timeouts remain documented.

Portable Native AOT images executed SIMD128 in the observed platform runs;
managed x64 execution also exercised SIMD256. SIMD support covers Int32 batch
addition, and does not vectorize all generic operations or policies.

Analyzers have explicit dataflow/indirect-allocation limits. Custom generic-math
providers, 32-bit runtime execution, application WCET and safety certification
are not qualified by these finite campaigns. Dafny proves mathematical models,
not C# implementation refinement. Fixed package timestamps now produce byte-identical archives across repeated
builds in the same checkout/configuration; cross-path/platform identity is not claimed. The optional union adapter boxes value-type cases.

macOS qualification is gated off again; normal platform CI retains Windows and
Linux. No release tag or NuGet publication is implied by this candidate's checks.

## IEEE expansion qualification checkpoint (2026-11-18)

The earlier 437-case/mutation results above describe the earlier finite-only
snapshot. The IEEE expansion passed 1,928 solution tests and measured 99.4% line/
97.1% branch coverage in the Decimal assembly. Windows x64 Native AOT and current
Linux x64/ARM64 CI execution passed. Full-package mutation acceptance and the
managed-x86 signaling-NaN fixture correction await final CI; this is not
a declaration that the expanded candidate is ready to publish. See the
[IEEE evidence report](verification/2026-11-18-ieee-decimal.md) for exact scopes,
independent references, formal-model limits and final dispositions.

## RC-1 mutation-hardening and feature checkpoint (2026-11-30)

The candidate now covers all five shipping packages including zero-allocation
normalized rationals (`Rational<T>`, `Rational64`, `Rational128`, `SafeRational`
SIMD batches), `UInt256` `Decimal128` fast paths, `BoundedFixed` generation,
expanded integer SIMD batches, `SSN1001`–`SSN1011`, and all five Dafny
mathematical models verified in CI (`Core CI` run `46422589529`,
`Platform Qualification` run `46408093152`).

Local Release verification on `.NET 11.0.100` passed 2,222 xUnit tests,
693,195 deterministic harness assertions, and the CsCheck/Hedgehog property
suites (seeds `00000002OIk1` and `731921`). All four Stryker.NET 5.1.0 suites
are now wired into `.github/workflows/mutation.yml` and passed the unchanged
90% gate: Core 91.00% (AVX-512 host), Decimal 90.15%, Generator 92.19%, and
Analyzers 92.76%. See [the 2026-11-30 RC-1 verification summary](verification/2026-11-30-rc1.md)
for exact counts, CI run IDs, AVX-512 runner variance, and open items.

