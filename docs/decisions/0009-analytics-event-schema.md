# 0009 — Analytics event schema and isolation

Date: 2026-09-15 · Status: accepted, tier 1 within `app.analytics`; doc change flagged

## Context

`09` §9.1 lists events and some parameters; §9.3 requires device tier, app
version and catalog version on every event, no personal data beyond an account
identifier, and that analytics failure never affects behaviour (I7). Several
parameters have no name, type or unit.

## Decision

- **An explicit schema** (`AnalyticsSchema`): every event and each property with a
  type. Undeclared events and properties are dropped on the device and reported
  once without their values. This is the mechanism behind "no personal data": a
  property cannot be sent unless the schema names it.
- **Context on every event**: device tier, app version, catalog version, device
  model, optional account id.
- **Names and units the spec left open**:
  - `session_end` and `ar_session_duration`: `duration_s`, seconds, number.
  - `fps_sample(percentiles, device_model, tier)`: `frame_ms_p50`, `frame_ms_p90`,
    `frame_ms_p99` (milliseconds) and `minute` (session minute, for the minute
    1/5/15 report in `10` §10.2). `device_model` and `tier` come from the context.
  - `asset_download_failed`: `reason` (string).
- **Isolation**: `Track` and `Flush` never throw; the queue is bounded (500, oldest
  dropped); a failed batch is discarded, not retried in a loop.

## Alternatives rejected

- **Free-form property dictionaries passed to the SDK.** Personal data and naming
  drift both become possible at every call site.
- **Retry failed batches indefinitely.** A backend outage would grow memory and
  battery use — analytics affecting behaviour.

## Consequences

- Adding an event or property is a code change to the schema, intentionally.
- Bad: events lost during a backend outage are gone. Accepted for pre-MVP; a
  persisted queue can be added behind the same interface.
- The SDK adapter (`IAnalyticsSink`) is an external integration and not built.
