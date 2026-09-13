---
doc_id: proposal-avatar-core-contract
status: draft — awaiting approval, no code written against it
targets: com.holostudio.avatar.core, com.holostudio.avatar.core.serialization
depends_on: [architecture, avatar-baked, presentation]
---

# Proposal — `avatar.core` contract, v0

Scope: the public surface of `avatar.core` and its serialisation assembly for S0.
The presentation-side surface (glitch inputs, mixer) belongs to
`avatar.presentation` and will be proposed separately at the start of S1.

Once approved, the normative parts move into `02`/`03` and this file is deleted.

## 1. Assemblies

| Assembly | Package | References |
|---|---|---|
| `Holostudio.Avatar.Core` | `com.holostudio.avatar.core` | none (UnityEngine only) |
| `Holostudio.Avatar.Core.Serialization` | same package, `Serialization/` | `Holostudio.Avatar.Core`, `com.unity.nuget.newtonsoft-json` (pinned) |
| `Holostudio.Avatar.Core.Tests` | same package, `Tests/Editor/` | the two above, NUnit — test-only |

Namespace root: `Holostudio.Avatar.Core`.

## 2. Capabilities

```csharp
// A capability identifier. A struct wrapping a string, deliberately NOT an enum:
// an enum invites `switch`, and C# `case` labels require constants, which this
// type cannot be. Exhaustive matching is therefore awkward by construction and
// forbidden by rule (03 §3.2.1, CI I10).
public readonly struct Capability : IEquatable<Capability>
{
    public string Id { get; }            // e.g. "garment.baked_sets"
    // no public constructor
}

public static class Capabilities
{
    // Declared for baked avatars
    public static readonly Capability GarmentBakedSets;    // "garment.baked_sets"
    public static readonly Capability FaceBlinkTexture;    // "face.blink_texture"
    public static readonly Capability PoseLibrary;         // "pose.library"
    public static readonly Capability MaterialSkinTint;    // "material.skin_tint"
    // Not declared for baked avatars
    public static readonly Capability BodyEdit;            // "body.edit"
    public static readonly Capability FaceEdit;            // "face.edit"
    public static readonly Capability FaceExpressions;     // "face.expressions"
    public static readonly Capability GarmentModular;      // "garment.modular"
    public static readonly Capability HairSlot;            // "hair.slot"
    public static readonly Capability ClothSecondaryMotion;// "cloth.secondary_motion"
    public static readonly Capability PoseManual;          // "pose.manual"
    public static readonly Capability MeasureMetric;       // "measure.metric"
    public static readonly Capability InteractHand;        // "interact.hand"

    // Parses an identifier from data (catalog). Unknown id -> false.
    public static bool TryParse(string id, out Capability capability);

    // Intentionally NO `All` / enumeration. Nothing can iterate the list.
}

public interface ICapabilitySet
{
    bool Has(Capability capability);
    // Intentionally no Count, no enumerator.
}
```

Deprecation (never removal) uses `[Obsolete("…", error: false)]` on the field.

## 3. Avatar instance

```csharp
public interface IAvatarInstance
{
    AvatarReference Reference { get; }
    ICapabilitySet Capabilities { get; }

    Transform Root { get; }                  // feet at origin, facing +Z, metres

    AvatarActivity Activity { get; }         // what the instance is doing now
    event Action<AvatarActivity> ActivityChanged;

    // Valid only while Activity has no Rebuilding flag. Colliders are bone-relative,
    // so they stay valid while the avatar animates.
    DerivedOutputs Outputs { get; }

    // Everything the presentation layer needs to draw this avatar, on any mesh.
    IReadOnlyList<IAvatarSurface> Surfaces { get; }

    // Capability-scoped features. Returns true IFF the governing capability is
    // declared (T-CAP-1: undeclared -> the API path is unreachable).
    bool TryGetFacet<TFacet>(out TFacet facet) where TFacet : class, IAvatarFacet;
}

[Flags]
public enum AvatarActivity
{
    None           = 0,
    Rebuilding     = 1 << 0,   // feeds held input `rebuild`
    ChangingOutfit = 1 << 1,   // feeds held input `outfit_change`
}
```

Why facets instead of members on `IAvatarInstance`: the editor project
**implements** this interface. Adding a member breaks every implementer; adding a
new facet interface does not. New capability → new facet type → minor version.

```csharp
public interface IAvatarFacet { }

// Declares which capability governs a facet. A test asserts every facet type
// carries exactly one, and that TryGetFacet agrees with Capabilities.Has.
[AttributeUsage(AttributeTargets.Interface)]
public sealed class GovernedByAttribute : Attribute
{
    public GovernedByAttribute(string capabilityId);
}

[GovernedBy("pose.library")]
public interface IPoseLibraryFacet : IAvatarFacet
{
    IReadOnlyList<PoseId> AvailablePoses { get; }   // from catalog available_poses[]
    PoseResult ApplyPose(PoseId pose);              // synchronous; baked poses are data
}

[GovernedBy("garment.baked_sets")]
public interface IOutfitVariantsFacet : IAvatarFacet
{
    IReadOnlyList<OutfitId> AvailableOutfits { get; }
    // Asynchronous: Activity gains ChangingOutfit until done.
    void BeginOutfitChange(OutfitId outfit);
}

public enum PoseResult { Applied, NotAvailableForCharacter }
```

`face.blink_texture` and `material.skin_tint` get no facet in S0: blink is
driven by the avatar itself and exposed through `IAvatarSurface` (§5); tint has no
consumer before S5.

## 4. Derived outputs

```csharp
public sealed class DerivedOutputs
{
    public AvatarDimensions Dimensions { get; }             // always
    public IReadOnlyList<BodyCapsule> Colliders { get; }    // always

    // Capability-governed outputs (physics, compliance, bone_scale_table,
    // measurements). Their types are defined by the editor project and added here
    // as minor versions. Present IFF the governing capability is declared.
    public bool TryGet<TOutput>(out TOutput output) where TOutput : class, IDerivedOutput;
}

public interface IDerivedOutput { }   // carries [GovernedBy] like facets

public readonly struct AvatarDimensions
{
    public float TotalHeightM { get; }
    public float ShoulderWidthM { get; }
}

public readonly struct BodyCapsule
{
    public BodyRegion Region { get; }
    public Transform Bone { get; }        // capsule lives in this bone's local space
    public Vector3 LocalStart { get; }    // metres, bone-local
    public Vector3 LocalEnd { get; }
    public float RadiusM { get; }
}

public enum BodyRegion { Head, Torso, Arms, Legs }   // closed, 03 §3.3.2
```

## 5. Surfaces — how presentation draws any avatar

The presentation layer replaces materials in hologram mode and restores them in
solid mode. It must not depend on the avatar's shader property names, so the
avatar describes its surfaces explicitly:

```csharp
public interface IAvatarSurface
{
    Renderer Renderer { get; }
    int SubmeshIndex { get; }
    Material SourceMaterial { get; }       // restored in `solid`
    Texture Albedo { get; }                // may change at any frame (texture variant)
    Vector4 AlbedoScaleOffset { get; }     // may change at any frame (UV blink)
    Color BaseColor { get; }
}
```

Presentation reads these each frame into a `MaterialPropertyBlock` — no per-frame
allocations, no material instances per avatar.

## 6. Reference types

```csharp
public readonly struct AvatarSourceId : IEquatable<AvatarSourceId> { public string Value { get; } }
public readonly struct CharacterId    : IEquatable<CharacterId>    { public string Value { get; } }
public readonly struct OutfitId       : IEquatable<OutfitId>       { public string Value { get; } }
public readonly struct PoseId         : IEquatable<PoseId>         { public string Value { get; } }

// Raw JSON text, never interpreted by avatar.core. Lets the model carry unknown
// members and the parameter payload without referencing a JSON library.
public readonly struct OpaqueJson { public string Text { get; } }

public sealed class AvatarReference
{
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; }                // ref_version as read
    public bool IsReadOnly => FormatVersion > CurrentFormatVersion;

    public AvatarSourceId Source { get; }
    public CharacterId Character { get; }
    public OutfitId Outfit { get; }
    public PoseId Pose { get; }
    public OpaqueJson? Parameters { get; }           // null in pre-MVP

    public IReadOnlyDictionary<string, OpaqueJson> UnknownMembers { get; }

    // Return a modified copy. On a read-only reference they return false and
    // produce nothing: a newer-format reference is never rewritten by an old client.
    public bool TryWithOutfit(OutfitId outfit, out AvatarReference result);
    public bool TryWithPose(PoseId pose, out AvatarReference result);
}
```

## 7. Serialisation assembly

```csharp
public static class AvatarReferenceJson
{
    public static ParseResult Parse(string json);    // never throws
    public static string Write(AvatarReference reference);
}

public readonly struct ParseResult
{
    public bool IsValid { get; }
    public AvatarReference Value { get; }            // null when invalid
    public ParseError Error { get; }                 // MissingKey, WrongType, BadVersion, MalformedJson
    public string Detail { get; }                    // key path, no values echoed
}
```

Wire format: `03` §3.3.1. Tests: example round-trip, unknown members preserved,
newer version read-only and preserved, each invalid case; plus a property test —
for any valid reference with arbitrary unknown members, `Parse(Write(x))` equals
`x` as JSON values.

## 8. Stub resolution (S0 exit criterion)

A test-only `StubAvatarSource` in `Tests/` builds an `IAvatarInstance` from a
procedural skinned capsule mesh with a declared capability set differing from
baked (e.g. only `pose.library`). S0 exits when a reference parses, resolves
through the stub, and every §3–§5 member returns meaningful values. This is also
the seed of T-CAP-2.

## 9. Versions

Both shared packages start at `0.1.0`. See open question Q4.

## 10. Open questions

- **Q1 — spatial mask scope** (`04` §4.3): multiply the whole intensity, or only
  the `particle_intersection` contribution?
- **Q2 — unknown capability ids in a catalog.** A newer catalog may declare an id
  this client does not know. Proposal: ignore it (nothing can ask for it) and log
  once; `min_app_version` is what prevents rendering content the client cannot
  handle.
- **Q3 — blink by small eye-texture swap** (`03` §3.7 allows it). §5 covers UV
  offset and full-albedo swap only. Proposal: baked blink uses UV offset only;
  a swap of a separate eye texture is not supported by the surface contract.
- **Q4 — pre-1.0 semver.** The capability policy (addition = minor) assumes
  ≥ 1.0. Proposal: `0.x` while only this project consumes the packages, where a
  breaking change bumps minor; `1.0.0` when `holo-kit` first consumes them.
