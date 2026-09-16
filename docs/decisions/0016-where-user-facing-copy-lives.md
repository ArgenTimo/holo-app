# 0016 — Modules return states, the shell holds the words

Date: 2026-09-16 · Status: accepted (copy and thresholds from the owner)

## Context

The owner supplied the exact wording and thresholds for three surfaces: the three
states of the floor search, the unsupported-device screen, and the camera refusal.
Until then the codebase contained **no user-facing text at all** — not one string a
user would read. So this decides where the first of it lives, before there is enough
of it for the answer to be expensive.

The owner also gave a rule that outlives these three screens: the application never
blames the user and never promises what it does not control.

## Decision

- **A module returns a state, never a sentence.** `PlaneSearchHint` is an enum in
  `app.ar`, which references only `avatar.core` and does not grow a dependency on
  words. The same state can be phrased differently on different screens without the
  AR layer knowing.
- **Every text lives in one place**, `UiCopy` in the shell. Tone drifts when copy is
  written where it is used; one file is what makes the rule in `08` §8.8 checkable
  at all.
- **Thresholds live with the state they select** (`PlaneSearchHints`), measured from
  entering AR rather than from launching the app — the wait a user feels starts when
  the camera opens.
- **The unsupported device is decided before onboarding** (`LaunchGate`), not after
  it, and there is no reduced mode behind it (`05` §5.6).
- **The rule is enforced over every text, not the three that prompted it.** A guard
  test reads all copy and fails on a blaming word or a promise, so a message added
  next month is checked on the day it is written.
- **The wording is pinned by a test as well**, the way the shared packages' public
  surface is: copy is reviewed, not edited in passing.

## Alternatives rejected

- **Strings in the module that produces the state.** `app.ar` would carry product
  copy, and every screen wanting different words would need a second enum.
- **A localisation table now.** No rule has been written for a second language;
  inventing a format before the requirement exists is the kind of guess `00` §1
  forbids. When it arrives, `UiCopy` is the single place it replaces.
- **Guarding only the three given messages.** The rule is about all future text; a
  check that knows only today's strings expires immediately.
- **Pinning exact strings and nothing else.** An exact-string test says nothing
  about the next message added.
- **A progress indicator while searching.** Explicitly forbidden by the owner, and
  enforced here by there being nowhere to put such a number: a test fails on any
  member or message that counts.

## Consequences

- One question this does **not** settle: whether the hint restarts when tracking is
  lost and the session searches again. Today it is a pure function of the current
  search, so a recovered session starts from "наведите камеру на пол". That reads as
  a fresh search; it could equally be argued that a user already told to change
  rooms should not be sent back to the first message. Left as it is, and flagged.
- `08` §8.7 gains the three search states and §8.8 the copy rule.
- Verified as `10` §10.3 requires: the threshold, a blaming word and the launch gate
  were each broken on purpose, and six tests went red.
