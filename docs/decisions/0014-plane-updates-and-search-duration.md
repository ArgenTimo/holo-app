# 0014 — Plane revisions and the length of the search belong to the AR interface

Date: 2026-09-16 · Status: accepted

## Context

The AR abstraction and its failure-capable fake existed (`11` §11.1, S3 preparation),
but two device behaviours had no place in them.

A device does not report a plane once. It revises what it reported: the surface
settles by a few centimetres as tracking improves, extents grow while the room is
explored, two planes merge into one. Nothing above the interface could hear that, so
an avatar would have kept standing at the height of the first guess — the floating
figure that `05` §5.2 names as the thing that ruins placement.

And a search takes time. `05` §5.3 requires a visible hint while it lasts and tracks
launch to first placement, yet the session had no notion of time at all: a plane that
arrives after fifty seconds could not be reproduced, and a failure path that cannot
be reproduced is not handled.

## Decision

- **`PlaneUpdated` is part of `IArSession`.** The device revises planes; consumers
  hear it as an event, in the same shape as `PlaneFound`.
- **Placement follows the plane it stands on.** `ArPlacement.OnPlaneUpdated` re-anchors
  to the corrected surface without sliding sideways. A revision of any other plane
  changes nothing, and a revision while tracking is lost is refused like every other
  movement (`05` §5.3).
- **`SearchingFor` is part of `IArSession`**, not something the shell times for
  itself: the session knows when it started searching, and every consumer that shows
  a hint or reports the wait would otherwise duplicate that clock and drift from it.
- **The fake takes a clock.** A fifty-second search is reproduced in a test that runs
  in milliseconds.
- **`UpdatePlane` refuses a plane that was never discovered.** A fake that invents
  device behaviour lets a test pass against something that cannot happen.

## Alternatives rejected

- **Polling `Planes` every frame** to notice revisions. Every consumer would carry
  its own comparison, and the one that forgot would be the one on screen.
- **A hint-threshold constant** ("show the patient hint after N seconds"). What the
  user sees and when is a product decision, not mine; the session states the duration
  and the screens decide. No number invented here.
- **Ignoring revisions** as cosmetic. The correction is usually a few centimetres,
  which is exactly the difference between standing on the floor and hovering over it.
- **Timing the search in the shell.** Two clocks for one fact.

## Consequences

- Two additions to `IArSession`, flagged as tier 2. Non-breaking for consumers; the
  AR Foundation implementation that lands in S3 must raise `PlaneUpdated` and report
  `SearchingFor` rather than leaving them inert.
- **Contact shadow (`05` §5.2) is still absent.** It is one of the three things that
  separate convincing placement from cheap, and it is judged by eye on a device, so
  it is not built blind here.
- The searching hint itself is UI and does not exist yet; only the duration behind it
  does.
- Verified as `10` §10.4 requires: ignoring revisions and forgetting the wait were
  introduced deliberately, and five tests went red — three on the placement following
  the floor, two on the length of the search.
