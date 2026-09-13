# Changelog

All notable changes to `com.holostudio.avatar.core`. Format: Keep a Changelog.
Versioning policy: `docs/03-avatar-baked.md` §3.2.2 — additions are minor, removals
are forbidden (deprecate), meaning changes are major. Applies in `0.x` already.

## [0.1.0] — 2026-09-13

### Added

- Capability registry (`Capabilities`) with kinds `Reserved`, `Descriptive`,
  `Behavioral`; `Capability`, `ICapabilitySet`, `CapabilitySet`.
- Facets: `IAvatarFacet`, `GovernedByAttribute`, `IMaterialSkinTintFacet`.
- Derived outputs: `DerivedOutputs`, `AvatarDimensions`, `BodyCapsule`,
  `BodyRegion`, `IDerivedOutput`.
- `IAvatarInstance`, `IAvatarSurface`, `IAvatarSource`, `AvatarActivity`,
  `AvatarFault`, `ApplyResult`, `ResolveResult`, `ResolveStatus`.
- Reference types: `AvatarSourceId`, `CharacterId`, `OutfitId`, `PoseId`,
  `OpaqueJson`, `UnknownMember`, `AvatarReference`.
- `Holostudio.Avatar.Core.Serialization`: strict JSON scanner (`JsonScanner`,
  `JsonLimits`, `JsonWriter`) and `AvatarReferenceJson` implementing wire format
  v1 (`docs/03-avatar-baked.md` §3.3.1, §3.3.1a).
