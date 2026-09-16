---
doc_id: analytics
depends_on: [product-scope]
provides: [event_model, reports]
---

# 09 — Analytics

Without this, the pre-MVP answers none of its hypotheses and is merely a small
application. Events ship in the first build.

## 9.1 Event model

| Group | Events |
|---|---|
| **Entry funnel** | `app_open` · `onboarding_step`(index) · `camera_permission`(result) · `ar_plane_found`(ms_since_launch) · `first_placement`(ms_since_launch) · `first_photo` · `account_created` |
| **Engagement** | `session_start` / `session_end`(duration) · `ar_session_duration` · `character_switched` · `outfit_switched` · `pose_switched` · `weather_applied`(preset) · `presentation_mode_changed`(mode) |
| **Presentation** | `glitch_triggered`(input) — tells you which glitch source users actually encounter · `solid_mode_enabled` — **direct signal for hypothesis H4** |
| **Commerce** | `store_opened`(entry_point) · `item_previewed`(sku) · `purchase_started`(sku) · `purchase_completed`(sku, channel) · `purchase_failed`(sku, reason) · `restore_purchases` |
| **Collection** | `collection_opened` · `locked_item_tapped`(sku) — direct demand signal per item · `daily_pull`(result, rarity) · `pulls_accumulated`(count) |
| **Virality** | `share_initiated`(type) · `photo_exported`(watermarked: bool) · `watermark_limit_hit` |
| **Technical** | `fps_sample`(percentiles, device_model, tier) · `thermal_state` · `ar_tracking_lost` · `asset_download_failed` · `crash` |

## 9.2 Required reports from week one

| Report | Answers |
|---|---|
| Cohort retention by day, split by acquisition source | H1 |
| Funnel: install → first placement → first photo → store open → purchase | H3 |
| Frame time and thermal state at minute 1, 5 and 15, by device tier | H2 |
| Share rate per session, and photo exports per active user | acquisition health |
| `solid_mode_enabled` rate, and review sentiment on presentation | H4 |
| `locked_item_tapped` ranked by SKU | what to produce next |

The last one is the most actionable report in the product: it tells you which
item to make next, from data rather than taste.

## 9.3 Rules

- No personal data beyond an account identifier.
- Device model recorded; nothing that identifies a person.
- Every event carries device tier, app version and catalog version — without
  catalog version, content-related regressions cannot be attributed.
- Analytics failure never affects application behaviour.

Mechanism (decision 0009, `Assets/App/Analytics`): an explicit schema lists every
event and property with its type; anything else is dropped on the device. Open
parameter names are fixed there — `duration_s` (seconds) for durations;
`frame_ms_p50`, `frame_ms_p90`, `frame_ms_p99` and `minute` for `fps_sample`;
`reason` for `asset_download_failed`. `Track` and `Flush` never throw, the queue
is bounded, and a failed batch is discarded. The SDK adapter is not built.
