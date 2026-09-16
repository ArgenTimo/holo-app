# 0004 — Spatial glitch: max per point, not max of inputs times one mask

Date: 2026-09-13 · Status: accepted, tier 2 (refines the documented formula). Reported to the owner on
2026-09-13 and not contested; `04` §4.3 carries the formula and T-PRE-4 tests it

## Context

`04` §4.3 as first written: `spatial = max(touch, particle) * w_event`, then
`intensity(p) = clamp01(global + spatial * mask(p))`, where the mask comes from all
active points. Implementing it showed a defect: the strength of the strongest input
is applied at every point. A full-strength touch on the head plus a faint dust mote
at the feet makes the feet glitch at touch strength.

## Decision

Each spatial pulse carries its own weight (strength × envelope × `w_event`) and
point. `spatial(p) = max_i(weight_i * falloff_i(p))` over the four strongest pulses.
The shader receives four points and four weights.

## Alternatives rejected

- **The formula as written.** Localises position but not strength; produces the
  defect above.
- **Sum over points.** Compounds simultaneous hits, violating the `max` rule
  (T-PRE-2).
- **More than four points.** Costs a larger uniform array and loop per vertex and
  pixel for no visible gain; the strongest four dominate.

## Consequences

- A single-pulse case is identical to the original formula.
- Bad: with more than four simultaneous hits (heavy rain), weaker ones are dropped
  for that frame. Accepted; they are the least visible.
