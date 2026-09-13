# 0003 — What test assemblies in shared packages may reference

Date: 2026-09-13 · Status: accepted, tier 1

## Context

The first version of `Tools/ContractChecks` allowed a test assembly to reference
only its own package's assemblies. `avatar.presentation` tests necessarily
reference `avatar.core` (another package), and serialisation tests need
Newtonsoft as a reference parser (decision 0001).

## Decision

A test assembly in a shared package may reference: its own package's assemblies,
anything those assemblies are allowed to reference, the Unity test framework, and
the precompiled `nunit.framework.dll` and `Newtonsoft.Json.dll`. It must still set
`overrideReferences` and the `UNITY_INCLUDE_TESTS` constraint.

## Alternatives rejected

- **A shared `Testing` assembly consumed across packages.** A second listed
  assembly per package for helpers, and a cross-package test dependency that
  complicates extraction to `holo-shared`.
- **No restriction on test assemblies.** A test referencing `app.*` would break
  the package on extraction.

## Consequences

- Test helpers (such as the procedural skinned mesh) are duplicated per package
  where both need them, or live in the lower package's test assembly only.
- Newtonsoft being allowed in tests does not allow it at runtime; a test covers
  that distinction.
