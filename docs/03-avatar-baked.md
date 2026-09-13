---
doc_id: avatar-baked
depends_on: [architecture]
provides: [character_record, capabilities, posing, idle, blink, outfits]
---

# 03 — Baked Avatars

## 3.1 What a baked avatar is

One skinned mesh, one skeleton, clothing welded into the geometry, fixed
appearance. Produced by the pipeline in `06-content-pipeline.md`.

It is not a degraded parametric avatar. It is a different kind of object with a
narrower, honestly declared capability set.

## 3.2 Declared capabilities

```
garment.baked_sets      outfit variants exist as separate meshes or texture sets
face.blink_texture      blink via UV/texture, mutually exclusive with expressions
pose.library            accepts poses from the shared library
material.skin_tint      only if the character was authored with a tint mask
```

**Not declared:** `body.edit`, `face.edit`, `face.expressions`, `garment.modular`,
`hair.slot`, `cloth.secondary_motion`, `pose.manual`, `measure.metric`,
`interact.hand`.

A capability absent here is absent in the interface. Declaring one that half-works
is the failure this model exists to prevent.

## 3.3 Character record

What the user owns and configured. Small, serialisable, forward-compatible.

```jsonc
{
  "record_version": 1,
  "character_id": "hc_012",
  "outfit_id": "hc_012_casual",
  "pose_id": "pose_stand_03",
  "presentation": { "mode": "hologram", "tint": 0.0 },
  "placement": { "scale": 0.62, "yaw": 1.04 }
}
```

Design note: this record is deliberately shaped like a reduced version of the
editor's character vector. When the two sources coexist, the shell handles one
record type with an optional parameter payload, not two unrelated formats.

## 3.4 Outfit variants

No modular slots. Two implementations, declared per character:

| Kind | How | When to use |
|---|---|---|
| **Mesh variant** | A separate baked mesh sharing the skeleton | Silhouette differs — dress vs trousers |
| **Texture variant** | Same mesh, different albedo set | Colourway or pattern change only |

Texture variants are near-free and should carry most of the catalog volume. Mesh
variants are a second generation-and-cleanup cycle and are priced accordingly.

Switching a mesh variant triggers a swap with a visible pause. The glitch covers
it (`04-presentation.md` §4.3, input `outfit_change`).

## 3.5 Posing

Poses are **baked, not solved**. A pose is a stored set of bone rotations applied
directly. No runtime IK, no ground adaptation, no scene awareness.

Reasons: auto-rigged skeletons have unreliable hip and pelvis pivots, sometimes
offset by several centimetres, which makes foot IK unreliable and produces
sliding. Baked poses sidestep this entirely — and the defects that auto-rigging
does produce (shoulder slumping under raised arms, over-smoothed chest weights)
are avoidable by simply not shipping the poses where they show.

Pose selection is therefore also **curation**: each pose is validated per
character, and a pose that looks wrong on a given character is excluded from that
character's set rather than fixed.

Store per character: `available_poses[]`. The shared library is filtered by it.

## 3.6 Idle animation

Mandatory. A static figure reads as a mannequin and destroys the AR effect within
seconds.

| Layer | Implementation | Notes |
|---|---|---|
| Breathing | Subtle additive clip on spine and chest | Tolerant of imperfect weights — works even on auto-rigged meshes |
| Weight shift | Slow additive hip and ankle motion | |
| Head turn | Occasional, low amplitude | |
| Micro-gestures | 4–6 short clips, randomly interleaved | Prevents the loop from reading as a loop |
| **Blink** | Texture, see §3.7 | |
| Gaze at camera | Head and eye aim constraint toward the AR camera | Highest perceived-presence payoff per unit of cost in the product |

## 3.7 Blink without a face rig

Auto-rigging produces no facial joints. Blink is therefore **texture-driven**:
either a UV offset into a closed-eye region of the albedo, or a swap of a small
eye texture.

On a stylised character this is indistinguishable from geometric blinking. In
hologram mode it can additionally be folded into the flicker, which removes the
question entirely.

Authoring cost: once per character, part of the pipeline checklist.

## 3.8 Import validation

A character enters the catalog only if all of these pass. Enforced by an editor
tool, not by review.

| Rule | Check |
|---|---|
| `SKELETON_HUMANOID` | Rig maps to Unity Humanoid without manual per-character remapping |
| `TRI_BUDGET` | Within the budget in `10-budgets-tests.md` |
| `LOD_CHAIN` | At least two LODs present |
| `NO_BAKED_LIGHT` | Albedo carries no baked shadow or AO — see `06` §6.4 |
| `PBR_SEPARATE` | Albedo, normal, roughness, metallic present as separate maps |
| `SCALE_METRIC` | Height in metres, feet at origin, facing +Z |
| `BLINK_PRESENT` | Blink region authored |
| `POSE_VALIDATED` | Every pose in `available_poses[]` visually checked on this character |
| `LICENCE_DECLARED` | Source and rights declaration recorded — see `06` §6.6 |
