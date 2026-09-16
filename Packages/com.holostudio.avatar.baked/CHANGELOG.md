# Changelog

`com.holostudio.avatar.baked` — not shared with the editor project; versioned for
consistency with the shared packages. Format: Keep a Changelog.

## [0.1.0] — 2026-09-13

### Added

- `BakedCharacterDefinition`: prefab, texture and mesh outfit variants, default
  pose, blink, idle and gaze settings, licence declaration, validated poses.
- `BakedPose` (Humanoid muscle space) and the shared `BakedPoseLibrary`.
- `BakedAvatarSource` with `IBakedContentProvider`: refuses content declaring a
  capability the baked implementation cannot honour fully.
- `BakedAvatarInstance` (internal) and `BakedAvatarDriver`: per-instance
  materials, outfit swaps masked by `ChangingOutfit`, rebuild masked by
  `Rebuilding`, baked pose applied directly, procedural idle (breathing, weight
  shift, head turn), gaze at camera, texture blink through the albedo offset.
- Editor: import validation tool implementing `docs/03-avatar-baked.md` §3.8, plus
  `TEXTURE_BUDGET` from `docs/10-budgets-tests.md` §10.1. `SCALE_METRIC` measures
  baked skinned geometry rather than renderer bounds, which are stale in the editor
  and passed a model whose feet were above the origin.
