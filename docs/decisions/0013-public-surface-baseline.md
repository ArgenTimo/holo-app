# 0013 — The shared packages' public surface is recorded and compared

Date: 2026-09-16 · Status: accepted

## Context

`avatar.core` and `avatar.presentation` are a versioned contract from the first
commit (`02` §2.1): the editor project consumes them, and their CHANGELOGs state the
policy — additions are minor, removals are forbidden (deprecate instead), a change of
meaning is major, and it applies in `0.x` already.

Nothing enforced any of it. Renaming a public member, narrowing a type to `internal`
or adding a parameter compiled cleanly here; the first sign would have been someone
else's broken build, long after the change was cheap to reconsider. The autonomy
rules say a breaking change to those surfaces is mine to *ask* about — but nothing
stopped me making one without noticing I had.

## Decision

The public surface of each shared assembly is recorded in a committed baseline under
`Tools/ContractChecks/surface/`, and the static gate fails on any difference.

- A **removal** fails as the forbidden kind (`SURFACE-REMOVED`).
- An **addition** fails too (`SURFACE-ADDED`), because it must move the version and
  the CHANGELOG. It passes once recorded on purpose with
  `Tools/check-contracts.sh --update-surface`.
- A missing baseline for an assembly that has a surface fails (`SURFACE-MISSING`).

The surface is every public type and every public or protected member, including the
base list, accessor kinds, meaning-bearing modifiers (`static`, `const`, `abstract`,
`virtual`, `override`, `sealed`, `readonly`) and parameter types with defaults.

Recording is a separate gesture from checking: the checks never rewrite the baseline
they compare against, so a surface change is always something a person typed.

## Alternatives rejected

- **A reflection-based check inside Unity.** More accurate — it sees the compiled
  surface, inheritance included — but it needs the editor, so it would not run in the
  fast local gate or before a commit. The syntax-level check runs in seconds.
- **Failing only on removals.** An addition that never reaches the CHANGELOG leaves
  the package version lying about what it contains, which is the same drift one step
  later.
- **Generating the baseline during the check.** A check that rewrites its own
  expectation always passes.
- **Semantic versioning enforced from the diff** (deciding minor vs major
  automatically). A change of *meaning* with an identical signature is invisible to
  any static check; pretending otherwise would teach false confidence.

## Consequences

- The check is **inactive where the baseline directory does not exist**, so a partial
  checkout is quiet rather than wrong. That silence is itself guarded: a self-test
  asserts every configured assembly has a committed baseline in this repository.
- Equivalent spellings must record identically, or the gate cries wolf. An
  expression-bodied property is recorded as get-only, the same as `{ get; }`; a
  self-test pins this.
- Sources are read without preprocessor symbols, and inherited members are not
  listed: a baseline describes what an assembly's own files declare.
- Verified by removing `AvatarReference.CurrentFormatVersion` from the real package
  and watching the gate name it, then reverting.
