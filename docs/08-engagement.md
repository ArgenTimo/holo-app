---
doc_id: engagement
depends_on: [avatar-baked, presentation]
provides: [capture, sharing, collection, daily_pull, viral_loop]
---

# 08 — Engagement and Acquisition

## 8.1 Why this document is not optional

Lifetime value per install in the wider product model is around $5, while the
average cost of a mobile game install in the US reached roughly $4.90 and has
risen sharply over two years. Paid acquisition does not pay back within a usable
horizon.

**The product grows organically or it does not grow.** Everything here is
therefore an acquisition mechanism, not a retention nicety.

## 8.2 Capture

| Feature | Rule |
|---|---|
| Photo | One tap hides all UI, second tap captures, instant preview |
| Watermark | Free tier only. Discreet, in a corner. Must be legible but must never make people stop posting — this balance matters more than it appears |
| Limit | Five per day free, unlimited with photo unlock |
| Share | Straight to the system share sheet, no intermediate screen |
| Framing presets | Close, full body, floor level. Cheap, improves output quality |
| Shot coaching | Optional overlay: camera too high, light behind subject, drop to eye level. Uses camera pose and light estimation already available. Costs nothing new and directly improves what gets posted |

Video is out of scope for pre-MVP.

## 8.3 The hologram is the share driver

Weather presets plus glitch produce the single most recognisable frame the
product can generate. That is the acquisition engine, not a cosmetic feature.

Content that is inherently shareable beats content that is merely attractive.
Prioritise accordingly when choosing what to produce next.

## 8.4 Collection

A screen listing every existing item — characters, outfits, poses, weather —
with **unowned items shown as silhouettes** and a label stating how to get them.

The cheapest retention mechanic available: it requires no new assets and visible
incompleteness is the primary return driver in collectible products. It also
prepares users for a larger catalog later.

## 8.5 Daily pull

One free pull per day. **Accumulates up to five and never expires.**

| Rule | Reason |
|---|---|
| Pool: poses, weather presets, outfit texture variants | Cheap items only |
| Characters and mesh variants are **not** in the pool | Otherwise direct sales collapse within a month |
| Probabilities shown openly | Required by platform policy regardless of jurisdiction, and it is a trust feature |
| Accumulates, never expires | Produces return without punishing absence |
| No streaks that reset | A reset streak is the manipulative pattern the category is currently being regulated over. Accumulation delivers the same return with none of the exposure |
| Reveal 2–3 s, skippable | |

No paid pulls in pre-MVP. Paid random outcomes change the payment-processing
profile and the regulatory surface, and belong in a separate contour entirely.

Mechanics (decision 0010, confirmed by the owner; `Assets/App/Engagement`):

- A pull accrues on a **new local calendar date and at least 20 hours after the
  last accrual**. The date alone reads better to a user ("new day, new pull"); the
  20 hours close the trivial clock-forward exploit and never affect real use.
- First launch has one pull. Moving the clock backwards accrues nothing.
- Items already held are excluded from the draw, and the displayed odds are the odds
  used. If nothing is left to win, the pull is **not consumed** and the screen says
  so plainly ("you have everything in the daily pool") — never a silent deduction.
- The pool is data (`pull_pool.json`) and rejects characters and mesh variants.
- The five-a-day capture limit rolls over on the same day boundary.

**Consequence to plan for:** excluding duplicates means the pool empties as a user
collects it, and with it the reason to come back. **The pool must grow with the
catalog.** Not a problem for pre-MVP; a problem at release.

## 8.6 Notifications

New content available, and pulls accumulated. That is the complete list.

Nothing that references absence, expresses disappointment, or implies the
character was waiting. This is both an ethical line and a concrete legal one:
active litigation in the companion category centres on exactly these patterns.

## 8.7 Onboarding

The AR moment must precede account creation. Requesting sign-up before the user
has seen a character standing in their room costs a large share of the funnel.

```
welcome (1 screen)  ->  pick 1 of 2 characters  ->  camera permission
  ->  auto-place on first detected plane  ->  first frame: breathing, looking at camera
  ->  prompt to take a photo  ->  account only on save or second launch
```

Target: **under 60 seconds from launch to first placed avatar.**
