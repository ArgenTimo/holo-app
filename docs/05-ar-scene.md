---
doc_id: ar-scene
depends_on: [architecture, avatar-baked]
provides: [placement, scale, shadow, lighting, device_tiers]
---

# 05 — AR Scene

## 5.1 Scope

Placement of a single avatar on a detected floor plane, with correct scale,
contact shadow and scene-matched lighting. One avatar at a time. No persistence
between sessions, no scene semantics, no object recognition.

## 5.2 The three things that separate "wow" from "cheap"

Stated first because they are cheap and routinely omitted.

1. **Scale anchored to the floor plane**, not to an arbitrary hit point. Anchoring
   to a hit point makes the figure appear to float regardless of everything else.
2. **Contact shadow.** A soft shadow under the feet. Without it the avatar does
   not visually touch the floor and the placement illusion fails completely. It
   remains opaque in hologram mode — see `04-presentation.md` §4.4.
3. **Scene light estimation.** Direction, intensity and colour of the dominant
   light, applied to the avatar so it is not brighter than the room.

The first two provide most of the perceived quality and cost almost nothing.

## 5.3 Placement flow

1. Plane detection with a visible hint while searching.
2. First detected floor plane auto-places the avatar — no tap required for the
   first placement. Time from launch to first placed avatar is a tracked metric
   and targets under 60 seconds including onboarding.
3. Thereafter: tap to move, drag to reposition, two-finger rotate, pinch to scale.
4. Scale range from figurine (~15 cm) to life size (~1.7 m), snapping softly to
   both ends.
5. Tracking loss shows a recovery hint and freezes the avatar rather than letting
   it drift.

## 5.4 Lighting

Both mobile AR frameworks expose scene lighting estimation: a dominant
directional light with intensity and colour, ambient spherical harmonics, and an
environment cubemap. Consume whatever the platform provides through the AR
abstraction layer, and fall back to a neutral studio setup where estimation is
unavailable.

In hologram mode lighting matters less than in solid mode — emission dominates —
but exposure matching still determines whether the avatar reads as present in the
room or as pasted over it.

## 5.5 Occlusion

Object occlusion where the platform supports it. Person occlusion is
platform-dependent and enters as a capability, not as an assumption.

**Person occlusion and body tracking are a declared device tier, never a silent
degradation** (`02` §2.1). They are absent or markedly worse on most Android
devices. The store listing and the in-app device check state what the device
supports; the user learns it from the description, not from their own experience.
The tier is recorded in analytics with every event.

Occlusion in hologram mode is a design question, not only a technical one: a
hologram half-hidden behind a real chair is convincing, while one that ignores
the chair is not. Enable it wherever available.

## 5.6 Device tiers

Declared in configuration, detected at launch, recorded in analytics.

| Tier | Detection | Behaviour |
|---|---|---|
| `high` | Depth sensing available, recent SoC | Full effects, occlusion, 400 particles |
| `mid` | Standard AR support | Full effects, occlusion where available, 200 particles |
| *(orthogonal)* `person_occlusion`, `body_tracking` | Platform reports support | Declared per device and stated in the listing; never assumed |
| `low` | Minimum AR support, older SoC | LOD 1, reduced particles, tear bands and dropout disabled |
| `unsupported` | No AR support | Application states this clearly at launch and does not pretend to work |

The `unsupported` tier must be handled explicitly. A store listing that installs
onto a device where the core feature cannot run generates the worst category of
review, and those reviews are inherited by the full product later.

## 5.7 Out of scope for pre-MVP

Persistent anchors between sessions · multi-room memory · scene semantics ·
props · two avatars · hand tracking · scene-depth glitch (`04` §4.7).
