# 0015 — The launch-to-placement metric leaves the device as one number

Date: 2026-09-16 · Status: accepted

## Context

`05` §5.3 and `08` §8.7 set the same target: **under 60 seconds from launch to the
first placed avatar**. It is the headline number of the entry funnel.

Two measurements of it existed, and neither was the metric.

`OnboardingFlow.SecondsToPlacement` measured it exactly, with the flow's own clock,
and went nowhere — only a development panel read it.

On the analytics side only `ar_plane_found` carried a duration, and that is the
*plane*, not the placement. `first_placement` carried no properties at all, so the
target could only be reconstructed downstream by subtracting an `app_open` timestamp
from it — and `app_open` fires on every return from the background while
`first_placement` fires once per install. Which launch to subtract would have been a
guess, in the report that matters most.

## Decision

- **`first_placement` carries `ms_since_launch`**, measured from the same anchor as
  `ar_plane_found`. Both go through one private helper, so the funnel's two
  durations cannot disagree about when the app started.
- **The name and unit follow decision 0009**: a "since launch" duration is
  `ms_since_launch`, an integer count of milliseconds. Seconds (`duration_s`) stay
  what 0009 made them — session lengths.
- **`OnboardingFlow.SecondsToPlacement` stays, as the in-app value** a panel or a
  screen may show, and says so in its own documentation. One number leaves the
  device, so a report and a screen cannot disagree about it.

## Alternatives rejected

- **Deriving it downstream from event timestamps.** Ambiguous, as above — and the
  device already knows the answer exactly.
- **A new event** (`placement_time`). The funnel event exists; adding an event where
  a property suffices inflates the model `09` §9.1 keeps deliberately small.
- **`seconds_since_launch`.** A second unit for the same kind of fact, in a schema
  that had already fixed one. Unit confusion is a bug that reads as a plausible
  number.
- **Reporting the onboarding flow's value through its bridge.** The metric would
  then exist only while onboarding does, and a placement is reported for returning
  users too, who never see onboarding.

## Consequences

- A non-breaking schema addition, tier 2 and flagged. The conformance test added in
  `e8f77db` now requires every emitted `first_placement` to carry the property, so it
  cannot quietly go missing.
- The target is answerable from week one without a warehouse join.
- `first_placement` is once per install, so this measures the **install-time**
  question, which is what `09` §9.2 asks of the funnel. A returning user's placement
  is deliberately not reported.
- Verified as `10` §10.3 requires: the property was dropped on purpose, and two tests
  went red.
