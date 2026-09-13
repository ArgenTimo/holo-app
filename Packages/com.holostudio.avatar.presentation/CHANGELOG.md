# Changelog

All notable changes to `com.holostudio.avatar.presentation`. Format: Keep a Changelog.
Versioning policy as for `com.holostudio.avatar.core` (`docs/03-avatar-baked.md`
§3.2.2): additions minor, removals forbidden, meaning changes major — in `0.x` too.

## [0.1.0] — 2026-09-13

### Added

- `PresentationConfig` asset: modes, glitch input definitions (class, spatial,
  sustained), weights, envelopes, dropout, hologram look, degradable components,
  particle budget.
- `GlitchMixer`: combination per `docs/04-presentation.md` §4.3 with the mixer
  owning every envelope; spatial points; solid mode ignores every input; burst and
  dropout events.
- `SpatialMask`, `CapsuleMath`, `ParticleIntersectionDetector`.
- `HologramPresenter`: binds any `IAvatarInstance`, swaps materials per surface,
  pushes glitch state; sound hooks `GlitchBurst`, `ModeChanged`, `DropoutStarted`.
- `Holostudio/Hologram` URP shader: tinted albedo, Fresnel alpha, procedural
  scanlines, rim, chromatic separation of procedural layers, vertex displacement,
  tear bands, thermal colour shift, flicker, dropout.
- Producers: `TouchProximityProducer`, `ThermalProducer` (`IThermalSignal`,
  `FrameTimeThermalSignal`).
- Weather: `WeatherPreset` (rain, snow, steam, dust defaults), `WeatherSystem`.
