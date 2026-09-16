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

### While the app is looking for a floor

Three states, timed from entering AR rather than from launching the app.

| Elapsed | What is shown |
|---|---|
| 0–4 s | «Наведите камеру на пол» |
| 4–12 s | «Медленно поводите телефоном из стороны в сторону» |
| 12 s onward | «Нужно больше света и деталей на полу. Попробуйте другое место» |

A typical detection lands inside the first window, so most users read one message
and never see it change. The second gives something to do instead of repeating the
first. The third appears once patience has stopped being the problem and asks for
different conditions.

The change between them is gradual, never a jump — an abrupt swap reads as an error.
No progress indicator and no percentage: there is no progress to report, and a false
one irritates more than its absence. After the third message nothing changes again
and nothing is offered to press: the application does not give up on the user's
behalf.

### 8.8 What the application may say

**The application never blames the user, and never promises what it does not
control.** Not "you did it wrong", not "we will let you know", not "coming soon".

This holds for every text in the product, not only the ones written down here. Two
consequences worth stating, because they are where the rule is usually broken:

- A state the user cannot fix is described as a condition, not as a failure. The
  words "ошибка", "не удалось" and "проблема" do not appear in a message caused by a
  room being dark or a device being old.
- An unsupported device is told **at launch**, before onboarding, with no technical
  reason and no promise. "Пока не поддерживается" — the word "пока" stays, because
  the list of devices does grow; but nothing is offered that we may fail to deliver,
  including a notification when it does.
