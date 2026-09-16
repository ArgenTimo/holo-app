# 0005 — Source implementations may name their own source id

Date: 2026-09-13 · Status: accepted, tier 1

## Context

`SOURCE-BRANCH` flags any use of `AvatarSourceId` outside core, baked and shell.
Two new avatar source implementations tripped it by constructing their own
reference: the development avatar over a Humanoid test character
(`Assets/App/Dev/`) and the presentation tests' procedural avatar
(`Packages/com.holostudio.avatar.presentation/Tests/Editor/Support/`).

## Decision

Add both paths to `typeBranching.sourceAllowedPaths` in `rules.json`, each
listed explicitly. A source implementation naming its own id is construction, not
a consumer branching on the source.

Extended on 2026-09-15 with `Assets/App/AR/Tests/Editor/Support/`, the placeable
avatar stub the AR placement tests build. Each addition is a named folder that
contains avatar implementations only; the list is never widened to a whole module.

## Alternatives rejected

- **Only flag `AvatarSourceId` in comparisons.** Syntax cannot tell a comparison of
  two id variables from any other use; the rule would miss `a == b`.
- **Build test references through the serialiser to avoid the type.** The
  presentation test assembly may not reference `avatar.core.serialization`
  (decision 0003), and hiding the type from the checker is a bypass, not a fix.

## Consequences

- Code in these folders could compare source ids without being flagged. They
  contain source implementations only; any consumer code placed there would be
  a review finding.
