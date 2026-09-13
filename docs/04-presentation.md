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

The formula above is the non-spatial view. The normative combination splits
inputs by their `spatial` property — see *Spatial localisation* below.

### Input classes

Every input declares two properties in data (the input definition in the
configuration asset), never as knowledge inside the mixer code.

| Input | Class | `spatial` | `sustained` |
|---|---|---|---|
| `touch_proximity` | instant | **true** | false |
| `particle_intersection` | instant | **true** | false |
| `scene_intersection` | reserved | **true** | false |
| `outfit_change` | held | false | false |
| `rebuild` | held | false | false |
| `thermal` | held | false | **true** |
| `idle_flicker` | baseline | false | false |

`reserved` means defined but not produced: the mixer refuses pulses on it until a
producer and a class are assigned (§4.7). `sustained` marks a held input that feeds
the `sustained` term with a slow follow and no peaks.

| Class | Producer reports |
|---|---|
| **Instant** | An impulse with strength in `[0,1]`; spatial inputs add object-space points |
| **Held** | A level in `[0,1]` held for as long as the condition is true, released when it ends |
| **Baseline** | Nothing; a configured continuous level |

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

A single scalar intensity is not enough: a touch or an intersection must glitch
the part of the body it hits. A glitch where the finger landed reads as a
reaction; the whole body glitching from one tap reads as a bug.

- Spatial producers report **up to four points in object space** in total, each
  with a radius (metres).
- The shader computes a falloff by distance from those points: the spatial mask.
- Works on any mesh with no extra vertex data (§4.1).

The combination in §4.3 is therefore split by the `spatial` property:

```
global  = clamp01(idle_flicker
                  + max(outfit_change, rebuild) * w_event
                  + thermal * w_sustained)                          // whole model

// each active spatial pulse i: strength s_i, envelope e_i, point c_i, radius r_i
spatial(p) = max_i( s_i * e_i * w_event * falloff(|p - c_i|, r_i) )  // at most 4 strongest pulses
falloff(d, r) = saturate(1 - d / r)^2
intensity(p) = clamp01(global + spatial(p))                          // p = position on the avatar
```

`max` within each group still holds: simultaneous events never compound. The max
is taken per point rather than `max(inputs) * mask`, so a strong touch at the head
does not lend its strength to a faint particle hit at the feet (decision 0004).
The C# `SpatialMask.Evaluate` and the shader's `SpatialTerm` implement the same
function and must change together.

Envelope details, all configuration: instant attack is linear, release is
quadratic (soft); a held event's level is `max(plateau, start peak shape)` while
active and the end peak shape after release; the sustained follow is first order
with separate rise and fall times. Bursts for sound and analytics are rate-limited
per input (`burstCooldown`).

**Dropout** occurs only while peak intensity is at or above a threshold, with a
configured rate, a random duration within bounds and a cooldown between dropouts.

Region labels (`head`, `torso`, `arms`, `legs`; `03` §3.3.2) are for reporting,
tests and analytics. The visual uses points only.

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
