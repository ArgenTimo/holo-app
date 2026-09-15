# 0011 — Shell composition: source registry, catalog–baked join, presentation analytics

Date: 2026-09-15 · Status: accepted, tier 1; one open item for the owner

## Decision

- **`AvatarSourceRegistry`** in `app.shell` picks the source by
  `AvatarReference.Source`. It is the construction point I1 allows; an unregistered
  source (for example a reference written by a newer client) resolves to
  `SourceMismatch`, never an exception.
- **`CatalogBakedContentProvider`** joins a catalog entry (capabilities, outfits,
  poses, `min_app_version`) with a `BakedDefinitionRegistry`. An entry newer than the
  client or without a definition is not offered. The registry is a development and
  bundled-character stand-in for bundle delivery.
- **`PresentationAnalyticsBridge`** sends `presentation_mode_changed` on every mode
  change, `solid_mode_enabled` on entering solid (H4), and `glitch_triggered` at most
  once per input per 60 s. Reason: the event answers *which* glitch sources users
  meet (`09` §9.1); rain produces bursts several times a second, which would flood
  the queue and the backend without adding an answer.

## Alternatives rejected

- **`glitch_triggered` for every burst.** Hundreds of events per rainy minute,
  bounded-queue drops of more important events.
- **Source selection by avatar type in each consumer.** Forbidden by I1.

## Open — needs the owner

- **Character ↔ SKU link.** The catalog entry (`03` §3.9) has no SKU and the SKU
  catalog (`07`) has no character id. The collection screen and ownership filtering
  need the link. Options: an `sku` field on each catalog entry and outfit (additive to
  manifest v1), or a naming convention (`char_<character_id>`). Not built until
  decided.
