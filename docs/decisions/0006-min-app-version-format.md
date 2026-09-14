# 0006 — `min_app_version` format and catalog stub degradation

Date: 2026-09-13 · Status: accepted, tier 1 (reversible inside `app.catalog`); doc change flagged

## Context

`03` §3.9 left the `min_app_version` string format undefined. The catalog stub
cannot gate entries without comparing versions.

## Decision

- `min_app_version` is `MAJOR.MINOR.PATCH`: three non-negative decimal integers,
  no leading zeros, no prefix or suffix, compared numerically component by
  component.
- An entry whose `min_app_version` does not match the format is invalid and skipped
  (the rest of the catalog loads).
- Document-level failures (malformed JSON, unsupported `manifest_version`, missing
  `catalog_version` or `characters`) make the catalog *content unavailable*.
- Entry-level failures (missing or wrongly typed field, unknown outfit kind, empty
  outfits) skip that entry with a diagnostic. A duplicate `character_id` keeps the
  first entry.

## Alternatives rejected

- **Full semver with pre-release tags.** No store build carries pre-release labels
  the client needs to compare; tags add ordering rules for no benefit now. Can be
  added as a minor extension later.
- **Integer build number.** Diverges from the store-visible version string and
  from the shared packages' semver habit.
- **Rejecting the whole catalog on one bad entry.** One broken drop would take every
  character offline, the opposite of "degrade, never crash".

## Consequences

- Bad: a pre-release client version (e.g. `1.0.0-beta`) must be mapped to three
  numbers before comparison. Not needed before S6.
