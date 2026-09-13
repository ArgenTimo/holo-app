---
doc_id: product-scope
depends_on: []
provides: [product_definition, scope, hypotheses, convergence]
---

# 01 — Product and Scope

## 1.1 What this is

An AR application that places a chosen 3D character into the user's real room,
rendered as a hologram. The user picks a character, picks an outfit variant,
picks a pose, places it, and takes photographs.

Characters are **fixed**. There is no appearance editor. The catalog is curated.

## 1.2 Why no editor

The parametric editor is five to six months of work and carries all the technical
risk of the wider product. Removing it removes roughly seventy per cent of the
cost and nearly all of the risk, and leaves a product that can ship in two to
three months.

The nearest market analogue operates on exactly this model — a free application,
figures purchased individually — with licensed characters and no customisation.
This product differs by owning its characters and by the hologram presentation.

## 1.3 Why the hologram presentation is load-bearing

It is a **technical decision that solves three unrelated problems at once**, not a
stylistic one. This is stated here so it does not get "cleaned up" later by
someone who reads it as decoration:

1. **It conceals mesh defects.** Generated meshes carry poor topology, pinching at
   joints, over-smoothed weights and baked lighting. A semi-transparent, glitching
   surface with scanlines and chromatic aberration hides exactly that class of
   artefact. Matte skin would expose all of it.
2. **It explains the absence of interaction.** A solid-looking person the user's
   hand passes through reads as broken. A hologram doing the same reads as
   correct. The fiction matches the technical constraint instead of fighting it.
3. **It masks rebuild latency.** Outfit changes and mesh swaps take time. The
   glitch covers the transition, so the pause becomes an effect rather than a
   stutter.

A fourth follows from these: thermal degradation presents as instability rather
than as jank (`04-presentation.md` §4.3).

Without the hologram, a product with eight characters and no editor reads as
unfinished. With it, the constraint becomes the concept.

## 1.4 Relationship to the editor project

The editor is developed in parallel as a separate project. Convergence happens
when the editor is mature: its avatars enter **this same application** as a second
source, alongside the baked ones.

That is only possible if the rules in `00-index.md` hold. Specifically:

- Baked characters already sold **must keep working indefinitely.** Delivered
  content is not withdrawn. The dual path is permanent by construction.
- Therefore no code above the avatar may assume a single avatar kind.
- The capability model and `IAvatarInstance` contract are shared between the two
  projects and defined once, in `avatar.core`.

Practical consequence: this project is the **first implementation** of that
contract. It proves it before the editor needs it.

## 1.5 Hypotheses this product must answer

| # | Question | Metric | If it fails |
|---|---|---|---|
| H1 | Does AR presence hold attention? | D1 ≥ 35%, D7 ≥ 15%, session ≥ 4 min | The central premise is wrong. Stop, do not build the editor. |
| H2 | Does hardware sustain it? | 30 FPS, no throttling at 15 min, mid-tier device | Reduce frame budget or reconsider the approach |
| H3 | Do people buy content à la carte? | ≥ 4% of installs make a purchase within 60 days | The whole later economy — drops, marketplace — is in doubt |
| H4 | Is the hologram an asset or a limitation? | Share rate, qualitative review sentiment | Reconsider the visual language before scaling content |

H4 is specific to this product and has no equivalent in the editor project.

**Not answered here:** whether people pay for customisation. That requires the
editor. An indirect signal — how often users ask for appearance settings in
reviews — is data for the decision, not proof.

## 1.6 Scope

### In

Character selection · outfit variant selection · pose selection · AR placement ·
hologram presentation with glitch · idle animation · texture blink · gaze at
camera · photo capture with watermark · sharing · collection screen · daily free
pull · à la carte purchases · weather particles · analytics · account and
purchase restore.

### Out — deliberately

Appearance editor · modular clothing · face or body customisation · subscription ·
AI generation of any kind · voice · locomotion · two characters in scene ·
hand interaction · marketplace · user-generated content · web contour ·
adult contour.

### Out — and must not be added under pressure

Anything that makes the catalog require a store release. Anything that makes
entitlements depend on a single purchase channel. Anything that branches on
avatar type. These three are the only decisions here that are expensive to
reverse.

## 1.7 Expectation setting on revenue

At 20–50k installs and 4–6% purchase conversion at roughly $6 average, annual
revenue is **$5–18k**. This is not a business.

The value is elsewhere and is real: H1 answered in three months rather than
seven, a store listing with rating history that the full product inherits, an
install base for the later launch to land on, and a content pipeline proven on
cheap content before revenue depends on it.

Plan accordingly. A pre-MVP judged on revenue will be judged a failure.
