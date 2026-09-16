---
doc_id: architecture
depends_on: [product-scope]
provides: [modules, dependency_rules, package_layout, stack]
---

# 02 — Architecture

## 2.1 Stack

**Unity 6.3+**, C#, URP. Targets: iOS and Android. Desktop is a development target
only.

**The URP version is pinned** in `Packages/manifest.json` and is not upgraded
without a separate recorded decision. Reason: the hologram shader is hand-written
HLSL (not Shader Graph), and hand-written URP shaders break across URP versions.
An upgrade is a task with its own visual regression pass, never a side effect.

The engine choice is driven by one requirement: the editor project delivers Unity
packages, and its avatars must enter *this* application later without a rewrite.
A natively written pre-MVP would make stage three a rewrite rather than a content
change, and the hologram shader — the product's visual signature — would exist in
two implementations that diverge within months.

**Decided (2026-09-15): Unity.** The team now has a Unity developer and an iOS
developer. The iOS competence is not lost: it carries the native bridges for body
tracking and person occlusion, where Unity exposes platform features in a reduced
form, and the store submission. Main development and cross-platform verification
happen on Android; the iOS-specific layer is built and verified by the iOS
developer. Consequence for `05-ar-scene.md`: person occlusion and body tracking are
a **declared device tier**, never a silent degradation.

## 2.2 Module map

```
        avatar.core          <- contract only, no implementation
         /        \
avatar.baked    (avatar.body — separate project, arrives later)
         \        /
      avatar.presentation    <- works on any IAvatarInstance
              |
    app.ar · app.capture · app.catalog · app.commerce · app.engagement
              |
          app.shell
```

| Module | Shared with editor project | Responsibility |
|---|---|---|
| `avatar.core` | **Yes** | `IAvatarInstance`, capability set, derived outputs, pose reference types. Contract only. |
| `avatar.presentation` | **Yes** | Presentation modes, glitch inputs, shader, particles. |
| `avatar.baked` | No | Baked characters: mesh, rig, welded outfits, texture blink. |
| `app.ar` | No | Plane detection, placement, scale, contact shadow, light estimation. |
| `app.catalog` | No | Data-driven content catalog and delivery. |
| `app.commerce` | No | Entitlements and billing channels. |
| `app.capture` | No | Photo capture, watermark, limits, sharing. |
| `app.engagement` | No | Collection screen, daily pull. |
| `app.analytics` | No | Event model. |
| `app.shell` | No | Navigation, screens, composition. |

## 2.3 Dependency rules

Enforced by assembly definitions, not by convention.

1. `avatar.core` references **nothing** but Unity primitives. It contains
   interfaces and value types only, no behaviour.
   - Serialisation of `avatar.core` types lives in a **separate assembly**,
     `avatar.core.serialization`, in the same package, with its own strict JSON
     scanner and **no external reference** (`03` §3.3.1a). Reason: rule 1 stays
     intact, both projects get a dependency-free shared package, and the editor
     project can substitute its own serialiser. The wire format is
     specified in `03-avatar-baked.md` §3.3 and is normative — a serialiser that
     changes the bytes on the wire is a defect, not a refactor.
2. `avatar.presentation` references `avatar.core` only. It must not reference
   `avatar.baked`, AR, catalog or commerce. It receives an `IAvatarInstance` and
   a set of glitch inputs and knows nothing else.
3. `avatar.baked` references `avatar.core` only.
4. `app.*` may reference `avatar.core` and `avatar.presentation`. Only
   `app.shell` may reference `avatar.baked`, and only to construct instances.
5. **No module outside `app.commerce` knows what an entitlement is.** The catalog
   returns everything; filtering by ownership happens at the shell.

### Shared package isolation — explicit check

The compiler enforces rules 1–2 through asmdef references, but an asmdef can be
edited to add a reference and the project still compiles. Therefore a CI check
reads the asmdef files of `avatar.core`, `avatar.core.serialization` and
`avatar.presentation` and **fails by name** if any reference points outside the
allowed set:

| Assembly | Allowed references |
|---|---|
| `avatar.core` | none (Unity engine modules only) |
| `avatar.core.serialization` | `avatar.core` |

Test assemblies inside a shared package may reference their own package's
assemblies, anything those assemblies may reference, the Unity test framework,
and Newtonsoft.Json as a precompiled reference (reference parser for differential
tests). Test assemblies do not ship.
| `avatar.presentation` | `avatar.core`, URP runtime |

### FORBIDDEN

- `if (avatar is BakedAvatar)` anywhere outside `app.shell` construction.
- Exhaustive matching over capabilities (`switch` over the capability set,
  enumerating all capabilities to decide behaviour). Capabilities are
  **queried**, never matched — see `03-avatar-baked.md` §3.2.
- Character-specific code in `avatar.presentation`.
- Any compiled-in content list. See §2.5.
- Entitlement checks inside `avatar.*`.

## 2.4 Package layout

```
Packages/
  com.holostudio.avatar.core/          Runtime/  Serialization/  Tests/
  com.holostudio.avatar.presentation/  Runtime/  Shaders/  Config/  Tests/
  com.holostudio.avatar.baked/         Runtime/  Editor/
Assets/
  App/  AR/ Catalog/ Commerce/ Capture/ Engagement/ Analytics/ Shell/
```

**Package identifier.** The org token is `holostudio`. It is deliberately **not**
the commercial product name: package identifiers are expensive to change and the
product name is expected to change before S6 (`11` §11.4 rule 5). Never derive a
package identifier from the product name.

`avatar.core` and `avatar.presentation` are shared with the editor project and
must be consumable from a repository reference. Treat their public surface as
versioned from day one:

- Each shared package has its own `package.json` version (semver) and its own
  `CHANGELOG.md`, maintained **from the first commit**, not from extraction.
- They live in this repository's `Packages/` until the editor project requests
  them, then move to a separate `holo-shared` repository. With the isolation
  check above and independent versioning, extraction is a folder move. At that
  point each package gains its own `Documentation~/`.

## 2.5 Content is data, never build

The catalog is a remote manifest plus asset bundles delivered on demand. Adding a
character is a manifest entry and a bundle upload.

This is not an optimisation — it is the business model of a pre-MVP whose only
lever is a new character every two weeks. If each drop requires store review, the
cadence is physically impossible.

Consequences that must hold from the first build:
- Build size target under 200 MB with two starter characters bundled.
- Everything else downloads on first use, with visible progress.
- A manifest version mismatch degrades to "content unavailable", never to a crash.

## 2.6 Shared contract, first implementation

`avatar.core` is written here and consumed by the editor project later. Design it
for the second implementation, not just the first:

- Nothing in the interface may assume a morph-driven mesh.
- Nothing may assume welded clothing either.
- Derived outputs are optional per capability, not a fixed structure.
- Pose references are identifiers resolved by the implementation, not transforms.
- All physical quantities in the contract are in **metres**. No alternative unit
  appears anywhere in the contract.

## 2.7 Where the character record lives

The stored description of a user's character is split by responsibility. No
module stores a field it does not own.

| Part | Owner | Contents |
|---|---|---|
| Avatar reference | `avatar.core` | source, character, outfit, pose, optional opaque parameter payload |
| Placement | `app.ar` | scale, yaw |
| Presentation choice | `app.shell` | presentation mode, tint |

Reason: `avatar.core` is shared with the editor project and must not know what
placement in a room is; placement is an AR concept, and presentation mode is a
user setting. The shell composes the three parts into one stored document; each
part is versioned and round-tripped independently. Wire format: `03` §3.3.
