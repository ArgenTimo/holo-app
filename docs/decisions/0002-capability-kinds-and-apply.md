# 0002 — Capability kinds; reference fields change through `Apply`

Date: 2026-09-13 · Status: accepted, tier 2 (non-breaking contract addition). Reported to the owner on
2026-09-13 and not contested; `Apply`, `IAvatarSource` and the reserved state are in `avatar.core` 0.1.0

## Context

The owner introduced two capability kinds, `behavioral` (facet required) and
`descriptive` (never a facet), and classified `garment.baked_sets` and
`face.blink_texture` as descriptive, `material.skin_tint` as behavioral.
Two consequences were not covered:

1. With `garment.baked_sets` descriptive there is no facet to change an outfit,
   yet the shell must change outfits.
2. Nine capabilities belong to the editor project; assigning them a kind here
   would be guessing their design.

## Decision

- **Third registry state `reserved`** for editor-owned identifiers: no kind, no
  facet, cannot be declared until the editor project assigns a kind (a minor
  addition). A catalog declaring one treats it as unknown.
- **`IAvatarInstance.Apply(AvatarReference)`** changes the fields every reference
  has — outfit, pose, parameters — for the same source and character. The
  reference is the desired state; the instance converges and reports activity.
- `pose.library` is therefore **descriptive** too: the pose is a reference field.
  The shell hides pose UI without it, and `Apply` rejects pose changes without it.
- `cloth.secondary_motion` and `measure.metric` are descriptive: they gate outputs,
  not calls.

## Alternatives rejected

- **`IOutfitVariantsFacet` with `BeginOutfitChange`** (the v0 draft). Contradicts
  the owner's classification of `garment.baked_sets` as descriptive, and would need
  a parallel facet for the editor's modular garments.
- **`IPoseLibraryFacet.ApplyPose`.** Gives structural unreachability for poses,
  but splits the reference into fields changed by `Apply` and fields changed by
  facets, and `pose_id` would be writable two ways.
- **Assigning kinds to editor-owned capabilities now.** Guessing another team's
  design into a shared contract.

## Consequences

- One mechanism for reference fields, which the editor's parameter payload reuses.
- Bad: for poses, T-CAP-1 unreachability is a returned `Rejected` plus hidden UI
  rather than a missing facet. The EditMode test for T-CAP-1 must cover `Apply`
  explicitly.
