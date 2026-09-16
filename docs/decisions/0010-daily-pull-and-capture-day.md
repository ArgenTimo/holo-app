# 0010 — Daily pull and capture limit: day boundary, held items, clock changes

Date: 2026-09-15 · Status: **confirmed by the owner** on 2026-09-15, with one addition — accrual also
requires 20 hours since the last one (decision 0012)

## Context

`08` §8.5 fixes the rules (one pull a day, accumulates to five, never expires, cheap
items only, odds shown, no streaks) and §8.2 the capture limit (five a day free).
It does not define when a day starts, what happens when the pull lands on an item
the user already has, or how a changed device clock behaves.

## Decision

- **A day is the device's local calendar date.** Pulls and the capture counter roll
  at local midnight.
- **First launch has one pull.** Each new day adds one, capped at five.
- **Held items are excluded from the draw**, and the odds shown are computed over the
  remaining items — the shown odds are the odds used. If nothing is left to win, the
  pull is not consumed.
- **Clock moved backwards accrues nothing and does not rewind** the accrual day, so
  moving the clock back and forward again gains nothing. Moving it forward does
  accrue; offline devices cannot be protected against that, and the cheap-items-only
  pool bounds the damage.
- **Engagement knows nothing about entitlements.** The shell passes which items are
  held and grants the result through commerce (`02` §2.3 rule 5).

## Alternatives rejected

- **UTC day.** For most users the reset would land mid-afternoon or at night,
  unpredictably by region.
- **24 hours since the last pull.** Drifts later every day and reads as a streak to
  keep up — the pattern `08` §8.5 excludes.
- **Allowing duplicates with a consolation.** Needs a currency or conversion, which
  `07` §7.6 rules out.

## Consequences

- Bad: travellers across time zones may gain or lose a pull on the travel day.
- Bad: forward clock changes grant pulls early; bounded to five and to cheap items.
- The server-side check on pulls, if one is ever wanted, is not built.
