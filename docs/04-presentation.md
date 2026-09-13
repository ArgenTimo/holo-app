---
doc_id: presentation
depends_on: [architecture, avatar-baked]
provides: [presentation_modes, glitch_inputs, shader_spec, particles]
---

# 04 — Presentation: Hologram and Glitch

**This is the product's differentiator and the first thing built.** It is
developed on desktop against any rigged humanoid, before AR exists.

## 4.1 Design rule

The presentation layer works on **any skinned mesh from any source**. It receives
an `IAvatarInstance` and a set of intensity inputs. It contains no
character-specific code, no knowledge of avatar type, and no content references.

This is what allows the editor project's avatars to arrive later and look
identical.

## 4.2 Presentation modes

| Mode | Description | Default |
|---|---|---|
| `hologram` | Tinted albedo, semi-transparent, scanlines, rim emission, chromatic separation, susceptible to glitch | **Yes** |
| `solid` | Opaque, standard lit shading, glitch inputs ignored | No |

`solid` exists as a user setting from day one. It must not be presented as
"disabling an effect" but as a presentation choice — the hologram is permanent
product identity, not a temporary stand-in that later gets removed.

### 4.2.1 The hologram shows the character's albedo

In `hologram` mode the avatar's albedo is visible, **desaturated toward the
accent colour** by a configurable amount (default 0.5–0.65). Rim, scanlines and
emission are layered on top.

Reason — a product decision, not a stylistic one: the catalog sells characters
and outfits that must look different. A pure Fresnel silhouette in the accent
colour makes all characters indistinguishable, and an outfit variant — a separate
SKU — invisible. The albedo carries the face and the outfit.

Consequence: texture blink (`03` §3.7) works normally in hologram mode. Folding
blink into the flicker is an optional configuration, not a requirement.

## 4.3 Glitch inputs

A single effect driven by several named sources. Each produces an intensity in
`[0,1]` independently; the effect combines them.

| Input | Source | Purpose |
|---|---|---|
| `touch_proximity` | Screen touch near the avatar's projected silhouette | Answers "why can't I touch her" — the interaction fiction |
| `outfit_change` | Mesh or texture variant swap in progress | **Masks the swap pause.** Engineering function, not decoration |
| `rebuild` | Any avatar rebuild or load | Same, for character switching |
| `thermal` | Device thermal state rising / frame time degrading | **Presents degradation as instability rather than as jank** |
| `particle_intersection` | Own weather particles intersecting the avatar volume | The signature visual, see §4.6 |
| `idle_flicker` | Low-amplitude continuous baseline | Keeps the hologram alive when nothing is happening |
| `scene_intersection` | Real geometry passing through the avatar | **Not in pre-MVP.** Interface reserved, see §4.7 |

### Combination

```
base      = idle_flicker                                  // always small
events    = max(touch_proximity, outfit_change, rebuild, particle_intersection)
sustained = thermal                                        // slow, additive
intensity = clamp01(base + events * w_event + sustained * w_sustained)
```

`max` over events, not sum: simultaneous events must not compound into a seizure.
Weights are configuration, not constants.

### Input classes

Inputs belong to one of two classes. The class decides what the producer reports.

| Class | Inputs | Producer reports |
|---|---|---|
| **Instant** | `touch_proximity`, `particle_intersection` | An impulse (with strength in `[0,1]`) |
| **Held** | `outfit_change`, `rebuild`, `thermal` | A level in `[0,1]` held for as long as the condition is true, and released when it ends |

`idle_flicker` is neither: it is a configured baseline, not produced by an event.
`scene_intersection` (reserved, §4.7) is not yet classified.

**The mixer owns every envelope, never the producer.** Producers report raw
impulses and levels; attack, release, plateau and peak shapes live in one
configuration asset. Reason: envelope tuning spread across five producers drifts
apart and cannot be tuned as one effect.

Envelope shapes:

- **Instant:** sharp attack, soft release, total 0.2–0.8 s.
- **Held event (`outfit_change`, `rebuild`):** a peak at start, a **low plateau**
  for the whole duration, and a second peak at the end. The plateau covers a
  long swap without fatigue; the final peak reads as "done".
- **`thermal`:** slow follow of the level, no peaks; it feeds the `sustained`
  term, not `events`.

### Rule against noise

A glitch on every interaction becomes background within one session. Instant
events are **transient and rare**: 0.2–0.8 s with a sharp attack and a soft
release. Held events stay low between their start and end peaks. Only
`idle_flicker` is continuous, and it sits near the perception threshold.

### Spatial localisation

A single scalar intensity is not enough: an intersection must glitch the part of
the body it hits.

- The intersection producer reports **up to four points in object space**, each
  with a radius (metres).
- The shader computes a falloff by distance from those points: the spatial mask.
- The global intensity from the combination above is **multiplied** by the mask.
- Works on any mesh with no extra vertex data (§4.1).

Region labels (`head`, `torso`, `arms`, `legs`; `03` §3.3.2) are for reporting,
tests and analytics. The visual uses points only.

**Not yet defined:** whether the mask multiplies the whole intensity or only the
`particle_intersection` contribution. Multiplying the whole intensity by a mask
that is zero away from the points would also localise `idle_flicker`, `rebuild`
and `touch_proximity`, and would suppress them entirely when no points are
active.

## 4.4 Visual components

All parameters live in a configuration asset, tunable without recompiling.

| Component | Implementation | Driven by |
|---|---|---|
| Tinted albedo | Albedo desaturated toward the accent colour, amount configurable (§4.2.1) | mode |
| Transparency | Fresnel-weighted alpha; edges more opaque than the centre | mode |
| Scanlines | Screen-space or object-space horizontal bands, slowly scrolling | mode |
| Rim emission | Fresnel emission in the accent colour | mode |
| Chromatic separation | Per-channel offset of the **procedural layers only** (Fresnel, rim, scanlines); the albedo is not split. Amplitude follows intensity | intensity |
| Vertex displacement | Position offset along normal inside a moving noise band | intensity |
| Tear bands | Horizontal slices displaced laterally, appearing above a threshold | intensity, high range |
| Colour shift | Hue drift toward the accent under load | `thermal` specifically |
| Dropout | Brief whole-mesh alpha collapse, rare, threshold-gated | intensity, top of range |

Render order note: the avatar is transparent, so it must be composited after
opaque scene content and after the contact shadow. Shadow remains opaque — a
hologram that casts no contact shadow loses its placement in the room, which is
the one thing the AR layer exists to provide.

## 4.5 Sound hooks

The presentation layer emits events, it does not play audio. `app.shell` binds
them.

`OnGlitchBurst(intensity, input)` · `OnModeChanged(mode)` ·
`OnDropout(duration)`

Audio design belongs to a later module. Note the constraint: a significant share
of sessions run muted, so sound may reinforce the effect but may never carry it.

## 4.6 Weather particles

Own particle systems, owned and spawned by the application. **Not driven by scene
depth.**

Rain, snow, steam and dust are too fine, fast and transparent to be resolved by
any available depth sensing. Attempting to drive them from the sensor produces
nothing. Spawning them ourselves produces the intended result and is cheaper:
intersections are known exactly, because we created both sides.

| Preset | Notes |
|---|---|
| `rain` | The signature look. Particles pass visibly through the avatar; glitch fires at intersection |
| `snow` | Slower, larger, lower intersection rate |
| `steam` | Volumetric-ish, close range, suits indoor placement |
| `dust` | Motes in a light shaft, near-static, very cheap |

Each preset is a purchasable item (`07-commerce.md`). Production cost is near
zero, sharing rate is high, and the result is the single most recognisable frame
the product can produce.

Intersection detection: particles test against a small set of capsule colliders
derived from the avatar's bones. No per-vertex work. The capsules come from the
avatar's derived outputs (`03` §3.3.2), each labelled with a body region. A hit
produces an impulse, an object-space point with radius for the spatial mask
(§4.3), and the region label of the capsule hit.

## 4.7 Reserved: scene intersection

Real geometry passing through the avatar is **out of scope for pre-MVP** but the
input is defined now so adding it later is a new producer, not a new architecture.

When implemented: sample the AR depth texture, compare against fragment depth,
and drive intensity where the difference is small — meaning real geometry occupies
the avatar's volume rather than sitting in front of it.

Useful property to record: depth from motion is noisy, low-resolution and lagging,
which normally has to be fought. A glitch effect is tolerant of exactly that noise
— sensor jitter reads as part of the effect. Hysteresis and temporal smoothing are
still required to suppress false triggers in empty space.

## 4.8 Performance

| Constraint | Value |
|---|---|
| Additional draw calls | ≤ 1 (transparent pass) |
| Additional texture samples | ≤ 2 (noise, scanline). Chromatic separation adds **zero** samples because it splits procedural layers only. Splitting the albedo (+2 samples) may be reconsidered only after `high`-tier device measurements |
| Full-screen passes | **0** — all effects are object-space |
| Particle count, mobile | ≤ 400 alive |
| Cost ceiling | ≤ 1.5 ms/frame on the reference device at full intensity |

If the budget is exceeded, degrade by removing components in this order: dropout,
tear bands, vertex displacement, chromatic separation. Never remove transparency,
scanlines or rim — those are the identity.
