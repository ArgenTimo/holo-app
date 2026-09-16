# 0012 — `unlocked_by[]`, refunds, and the 20-hour pull interval

Date: 2026-09-15 · Status: accepted (owner's answers)

## Context

Three questions were open: how catalog items link to SKUs, what a refund does, and
whether the daily pull's calendar-date boundary is exploitable.

## Decision

- **`unlocked_by[]` on the item.** A character and each outfit list the SKUs that
  unlock them. Any one suffices; an empty list means free, so no separate free flag
  exists. The relation is many-to-many by nature: an item is unlocked by its own SKU
  and by bundles, and one SKU unlocks several items.
- **Refunds revoke.** The transaction is removed and ownership recomputed from what
  remains, so an item unlocked by another owned SKU stays unlocked and "used it
  already" needs no special case. Saved photos stay; the character record is kept and
  shown locked; no reproachful notification. Intake of platform refund notifications
  is **not implemented** (needs the server); the local effect and the intake
  interface exist.
- **Pull accrual needs a new local date *and* 20 hours since the last accrual.**

## Alternatives rejected

- **`sku` field on the item (one to one).** Cannot express a bundle and an
  individual purchase unlocking the same character.
- **Naming convention `char_<character_id>`.** Breaks at the first exception, and
  silently.
- **Keeping rights after a refund.** "Buy, use, refund, keep" would be found in the
  first week.
- **24 hours since the last pull** (no calendar date). Drifts later every day and
  reads as a streak to keep up — the pattern `08` §8.5 excludes.

## Consequences

- **The SKU-level `free_tier` flag from decision 0008 is removed.** With
  `unlocked_by[]` on the item, an empty list means free, so the flag was a second
  way to say the same thing — and the two disagreed in the stub data, marking a
  character free in the SKU catalog while the catalog entry sold it. `Owns` is now
  purely grant-based; `OwnsAny(empty)` is what "free" means.
- Ownership is a question about the item, not about a purchase.
- Bad: the 20-hour rule can delay a pull for a user who plays at, say, 23:00 and
  then at 08:00 the next day. They keep the pull; it accrues later that day.
- Excluding duplicates empties the pool as it is collected: **the pool must grow with
  the catalog** (recorded in `08` §8.5).
