# Decision records

Short records of decisions taken during implementation. One file per decision,
numbered. Each states the decision, why, and the alternatives rejected.

Normative rules that follow from a decision live in the spec set (`docs/00`–`11`);
the record keeps the reasoning so the rule is not deleted later as an accident.

| # | Decision | Tier |
|---|---|---|
| 0001 | [Own strict JSON scanner in `avatar.core.serialization`](0001-own-json-scanner.md) | approved by owner |
| 0002 | [Capability kinds; reference fields change through `Apply`](0002-capability-kinds-and-apply.md) | 2 — contract addition, flagged |
| 0003 | [What test assemblies in shared packages may reference](0003-test-assembly-references.md) | 1 |
| 0004 | [Spatial glitch: max per point](0004-spatial-max-per-point.md) | 2 — formula refinement, flagged |
| 0005 | [Source implementations may name their own source id](0005-source-id-allowed-in-source-implementations.md) | 1 |
| 0006 | [`min_app_version` format and catalog stub degradation](0006-min-app-version-format.md) | 1 — doc change flagged |
| 0007 | [Baked avatar implementation choices](0007-baked-implementation.md) | 1, with three open items for the owner |
| 0008 | [Entitlement model: SKU-only ownership, channel as data](0008-entitlement-model.md) | 1, touches irreversible decision 2 — flagged; three open items |
| 0009 | [Analytics event schema and isolation](0009-analytics-event-schema.md) | 1 — doc change flagged |
| 0010 | [Daily pull and capture limit: day boundary, held items, clock changes](0010-daily-pull-and-capture-day.md) | 2 — user-visible, provisional, flagged |
| 0011 | [Shell composition: source registry, catalog–baked join, presentation analytics](0011-shell-composition.md) | 1, one open item (character ↔ SKU) — resolved by 0012 |
| 0012 | [`unlocked_by[]`, refunds, and the 20-hour pull interval](0012-unlocked-by-and-refunds.md) | owner's answers |
| 0013 | [The shared packages' public surface is recorded and compared](0013-public-surface-baseline.md) | 1 — a check, recorded |
| 0014 | [Plane revisions and the length of the search belong to the AR interface](0014-plane-updates-and-search-duration.md) | 2 — interface additions, flagged |
| 0015 | [The launch-to-placement metric leaves the device as one number](0015-placement-metric-on-the-event.md) | 2 — schema addition, flagged |
| 0016 | [Modules return states, the shell holds the words](0016-where-user-facing-copy-lives.md) | 1 — copy and thresholds given by the owner |
