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
| `hologram` | Semi-transparent, scanlines, rim emission, chromatic separation, susceptible to glitch | **Yes** |
| `solid` | Opaque, standard lit shading, glitch inputs ignored | No |

`solid` exists as a user setting from day one. It must not be presented as
"disabling an effect" but as a presentation choice — the hologram is permanent
product identity, not a temporary stand-in that later gets removed.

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

### Rule against noise

A glitch on every interaction becomes background within one session. Events are
**transient and rare**: 0.2–0.8 s with a sharp attack and a soft release. Only
`idle_flicker` is continuous, and it sits near the perception threshold.

## 4.4 Visual components

All parameters live in a configuration asset, tunable without recompiling.

| Component | Implementation | Driven by |
|---|---|---|
| Transparency | Fresnel-weighted alpha; edges more opaque than the centre | mode |
| Scanlines | Screen-space or object-space horizontal bands, slowly scrolling | mode |
| Rim emission | Fresnel emission in the accent colour | mode |
| Chromatic separation | Per-channel UV offset, amplitude follows intensity | intensity |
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
derived from the avatar's bones. No per-vertex work.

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
| Additional texture samples | ≤ 2 (noise, scanline) |
| Full-screen passes | **0** — all effects are object-space |
| Particle count, mobile | ≤ 400 alive |
| Cost ceiling | ≤ 1.5 ms/frame on the reference device at full intensity |

If the budget is exceeded, degrade by removing components in this order: dropout,
tear bands, vertex displacement, chromatic separation. Never remove transparency,
scanlines or rim — those are the identity.
