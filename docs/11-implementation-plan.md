---
doc_id: implementation-plan
depends_on: [all]
provides: [sequencing, parallel_tracks, risks]
---

# 11 — Implementation Plan

## 11.1 Sequencing

| Stage | Duration | Scope | Exit criterion |
|---|---|---|---|
| **S0 — Foundation** | 1 week | Project, packages, assembly definitions. `avatar.core`: `IAvatarInstance`, capability set, derived outputs. Character record and serialisation. Catalog as data, stubbed. | Contract compiles; a stub avatar resolves through it. No visuals. |
| **S1 — Presentation** | 2 weeks | **Hologram shader, all glitch inputs, presentation modes, configuration asset.** Developed on desktop against a free rigged humanoid. No AR, no content spend. | All inputs fire independently and combine correctly. T-PRE-* green. |
| **S2 — Baked avatar** | 2 weeks | `avatar.baked`: mesh, rig, outfit variants, baked poses, idle set, texture blink, gaze at camera. Import validation tool. | One character passes full import validation and animates. |
| **S3 — AR** | 2 weeks | Plane detection, placement, scale, contact shadow, light estimation, occlusion, device tiers. Team's existing AR work lands here. | T-AR-* green on the reference device. |
| **S4 — Content** | 3 weeks<br>(parallel from S2) | Reference character first, then seven more. Generation, remesh, rig, cleanup, validation, bundling. | Eight characters in the catalog, coherent in style. |
| **S5 — Product** | 3 weeks | Catalog delivery, entitlements, billing, store, collection, daily pull, capture, sharing, onboarding, analytics. | Full funnel instrumented; T-ENT-*, T-CAT-1 green. |
| **S6 — Soft launch** | 3 weeks | Two or three regions. Listing assets, ASO, iteration on paywall placement and pricing. | Definition of done met; data accumulating. |

**Total 13–16 weeks**, with S4 overlapping S2 and S3.

### Current state — 2026-09-16

What the repository actually contains, so the plan can be read against it.

| Stage | State | What is missing for its exit criterion |
|---|---|---|
| S0 | **Done.** `avatar.core` 0.1.0 with the contract, the dependency-free serialiser, the stub avatar source, and the catalog as data behind `ICatalogSource` | — |
| S1 | **Done in code.** Hologram shader, mixer with every input, both modes, configuration asset, weather and particle intersection; T-PRE-1…4 green | How it *looks* (needs a character in the sandbox) and its frame cost (needs a device) |
| S2 | **Done in code.** `avatar.baked` 0.1.0: outfits, baked poses, procedural idle, gaze, texture blink, import validation | A real character: the exit criterion is one character passing validation and animating. Micro-gesture clips deferred to S4 (decision 0007) |
| S3 | **Prepared, not begun.** The abstraction the AR work will land behind: `IArSession`, device tiers, placement rules, and a fake session that can lose tracking, recover and fail. Placement is tested against the fake | The implementation behind the abstraction, and the device. The exit criterion is T-AR-* green on the reference device, and nothing here has run on one |
| S4 | **Not started.** No generation spend yet, deliberately | Everything |
| S5 | **Partly done, local only.** Entitlements with `unlocked_by[]` and refunds, promo codes, daily pulls, capture with watermark and limit, collection, the onboarding flow, the store with its shelves, contextual paywalls and preview, analytics schema with every producer, shell composition. The loop is walkable end to end in the desktop sandbox | Billing, accounts, the entitlement server, catalog delivery over the network, the analytics SDK adapter — all external services. The screens are sandbox panels driving real modules, not the shipping UI |
| S6 | **Not started** | Everything |

Everything above runs on the desktop sandbox (`Assets/App/Dev`) with a procedural
mesh; no content has been generated and no money has been spent.

## 11.2 Parallel tracks

This project runs alongside the editor project. They share `avatar.core` and
`avatar.presentation` and nothing else.

| Track | Deliverable | Converges |
|---|---|---|
| This project | Shipping application, baked avatars | — |
| Editor project | Parametric avatars as a second source | When the editor is mature; arrives as content, not as a rewrite |

Split by people, not by attention. The convergence is guaranteed by the capability
model and by test T-CAP-2, not by coordination.

## 11.3 What to do on day one, before AR work arrives

Three tasks, none requiring AR:

1. **The hologram shader and presentation subsystem.** Highest value per unit of
   cost in the entire product, and it is developed in an ordinary desktop scene.
2. **The contract and project skeleton.** Dull, mandatory, and the most expensive
   thing to retrofit.
3. **A test character at zero cost.** Do not generate anything yet. Take a free
   rigged humanoid from an animation library — it arrives with a skeleton and
   clips and covers shader, pose and idle testing completely. Spend the
   generation budget on shippable content, not on tests.

## 11.4 Risk-ordered rules

1. **The three expensive-to-reverse decisions** (`01` §1.6) are settled in S0:
   catalog as data, channel-independent entitlements, no type branching. Nothing
   else in this project is costly to change.
2. **Presentation before content.** The shader determines what quality of mesh is
   acceptable. Generating characters first means generating them to an unknown
   standard.
3. **Reference character before the other seven.** Style coherence is what
   collectible products are paid for, and it cannot be recovered afterwards.
4. **Small and polished, not broad and rough.** Store reviews are permanent and
   are inherited by the full product. Nothing half-finished ships.
5. **The commercial name is decided before S6.** The listing, with its rating and
   review history, carries forward into the full product.
