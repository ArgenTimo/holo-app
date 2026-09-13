---
doc_id: index
title: Holo — Pre-MVP Application Documentation Set
version: 1.0
date: 2026-09-10
audience: LLM-primary, human-secondary
---

# Holo — Pre-MVP Application

A shippable AR application built **without a character editor**. Fixed,
non-editable characters placed in the user's room, presented as holograms.

This set documents the pre-MVP application only. The parametric character editor
(`avatar.body`) is a separate project with its own documentation set, developed
in parallel. The two converge later; see `01-product-scope.md` §1.4.

## How to use this set

Each document is self-contained and declares its dependencies. Load only what the
task needs. If a rule is not written here, treat it as **undefined** — ask, do not
invent.

| Doc | Load when | Depends on |
|---|---|---|
| `01-product-scope.md` | What we are building and why; what is deliberately absent | — |
| `02-architecture.md` | Module boundaries, packages, dependency rules | 01 |
| `03-avatar-baked.md` | Character records, capabilities, posing, idle, blink | 02 |
| `04-presentation.md` | **Hologram and glitch — the core differentiator** | 02, 03 |
| `05-ar-scene.md` | Placement, scale, shadow, light estimation, device tiers | 02, 03 |
| `06-content-pipeline.md` | Turning generated meshes into shippable characters | 03 |
| `07-commerce.md` | Entitlements, billing channels, SKUs, pricing | 02 |
| `08-engagement.md` | Capture, sharing, collection, daily pull | 03, 04 |
| `09-analytics.md` | Event model and the hypotheses it must answer | 01 |
| `10-budgets-tests.md` | Performance budgets, validation, acceptance | all |
| `11-implementation-plan.md` | Sequencing | all |

## Canonical terminology

| Term | Definition |
|---|---|
| **Baked avatar** | A self-contained character: one mesh, one rig, welded clothing, fixed appearance. Not editable. |
| **Capability** | A declared, binary property of an avatar. Consumers branch on capabilities, never on avatar type. |
| **Presentation mode** | How an avatar is rendered: `hologram` or `solid`. |
| **Glitch input** | A named source of instability intensity feeding the presentation layer. |
| **Character record** | The stored description of what the user owns and configured: character, outfit variant, pose, presentation. |
| **Catalog** | Data-driven list of purchasable content, delivered over the network, not compiled into the build. |

## Non-negotiable rules

1. **No consumer branches on avatar type.** Everything queries capabilities —
   queries membership, never matches exhaustively (`03` §3.2.1).
   The editor project will deliver a second avatar source later; this rule is what
   makes that a content change rather than a rewrite.
2. **A capability is declared only if it works fully.** There is no partial
   support and no silent degradation.
3. **The catalog is data.** Adding a character must never require a store release.
4. **Entitlements are channel-independent.** The purchase channel is an attribute
   of a transaction, never a separate rights system.
5. **Anything measured on a device is unmeasured until it is measured on a
   device.** An untested budget is not a passed budget.
6. **Presentation is universal.** The hologram layer works on any skinned mesh
   from any source. It never contains character-specific code.

## Cold start reading order

`01` → `02` → `04` → `03`. Presentation before the avatar module is deliberate:
the hologram is the first thing built and the thing everything else is judged
against.
