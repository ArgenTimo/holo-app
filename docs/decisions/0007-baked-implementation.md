# 0007 — Baked avatar implementation choices (S2)

Date: 2026-09-13 · Status: accepted, tier 1 except where marked. The three open items were **answered by
the owner** on 2026-09-15; see "Resolved" below

## Decisions

1. **Poses in Humanoid muscle space.** A `BakedPose` stores `HumanPose` muscle
   values plus body position and rotation, applied with `HumanPoseHandler` every
   frame. One library serves every character mapped to Unity Humanoid, which is
   what `03` §3.5 ("the shared library is filtered by `available_poses[]`")
   requires. Rejected: per-character bone rotations (a library per character) and
   animation clips (an Animator per pose, and IK temptation).
2. **Animator disabled on baked characters.** Poses are applied directly (`03`
   §3.5); an enabled Animator would fight the pose each frame.
3. **Idle is procedural.** Breathing (spine and chest pitch), weight shift (hips
   roll) and occasional head turns are layered on the baked pose each frame, seeded
   by character id so the same character idles the same way. Rejected: authored
   additive clips for these three layers — content cost for motion that reads the
   same.
4. **Materials copied per instance.** Texture variants and blink change the
   instance's own copies; bundle assets are never modified.
5. **Swap masking times.** `Rebuilding` is held at least 0.4 s after a build and
   `ChangingOutfit` at least 0.35 s after a swap, so the glitch always covers the
   change even when the swap itself is instant.
6. **Refuse what cannot be honoured.** The baked source returns
   `ContentUnavailable` for content declaring `material.skin_tint`,
   `cloth.secondary_motion` or `measure.metric`, blink without an authored region,
   `pose.library` without the listed poses, or a catalog outfit missing from the
   definition (rule 2 of `00-index.md`).
7. **Import validation additions.** `TEXTURE_BUDGET` (≤ 2048, from `10` §10.1) is
   checked alongside the §3.8 rules. `SCALE_METRIC` checks feet at y = 0 ± 2 cm,
   height 0.5–2.5 m (catches centimetre exports) and facing +Z via the Humanoid leg
   order. Heights are measured on baked skinned geometry, not `Renderer.bounds`:
   in the editor a skinned renderer's bounds are refreshed only on render, and a
   test showed stale bounds passing a model whose feet were 20 cm above the origin.

## Resolved by the owner on 2026-09-15 (decision 0012 and `03` §3.8)

- **`NO_BAKED_LIGHT`**: the recorded human check stays; no heuristic is to be built.
  A detector belongs to a larger catalog with external authors.
- **`PBR_SEPARATE`**: URP's packed metallic/smoothness map is accepted. The rule is
  reworded in `03` §3.8: the albedo carries no baked lighting and the remaining
  channels are available as data.
- **Micro-gestures**: deferred to S4, and **only** the 4–6 variation clips. The idle
  core stays in S2 and is not negotiable: breathing, texture blink, weight shifts,
  the occasional head turn and gaze at camera.

## Open — needs the owner (not implemented as decided)

- **`NO_BAKED_LIGHT` is not machine-verifiable.** Detecting baked shadow or AO in an
  albedo from pixels is unreliable. The validator currently requires a recorded
  human check (who, date) on the definition, which contradicts "enforced by an
  editor tool, not by review" (`03` §3.8).
- **`PBR_SEPARATE` versus URP.** URP Lit packs smoothness into the metallic map's
  alpha; there is no separate roughness slot. The validator requires albedo, normal
  and metallic/smoothness maps.
- **Micro-gestures (`03` §3.6: 4–6 short clips).** Not implemented: they need clips,
  which are content. The idle system has no clip layer yet.
