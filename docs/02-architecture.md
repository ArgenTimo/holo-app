---
doc_id: architecture
depends_on: [product-scope]
provides: [modules, dependency_rules, package_layout, stack]
---

# 02 — Architecture

## 2.1 Stack

**Unity 6.3+**, C#, URP. Targets: iOS and Android. Desktop is a development target
only.

The engine choice is driven by one requirement: the editor project delivers Unity
packages, and its avatars must enter *this* application later without a rewrite.
A natively written pre-MVP would make stage three a rewrite rather than a content
change, and the hologram shader — the product's visual signature — would exist in
two implementations that diverge within months.

If existing AR work from the team is native rather than Unity, that is a genuine
trade-off: native ships faster with better AR quality and pays for it with a
three-month rewrite later. Record the decision explicitly; do not let it happen
by default.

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
2. `avatar.presentation` references `avatar.core` only. It must not reference
   `avatar.baked`, AR, catalog or commerce. It receives an `IAvatarInstance` and
   a set of glitch inputs and knows nothing else.
3. `avatar.baked` references `avatar.core` only.
4. `app.*` may reference `avatar.core` and `avatar.presentation`. Only
   `app.shell` may reference `avatar.baked`, and only to construct instances.
5. **No module outside `app.commerce` knows what an entitlement is.** The catalog
   returns everything; filtering by ownership happens at the shell.

### FORBIDDEN

- `if (avatar is BakedAvatar)` anywhere outside `app.shell` construction.
- Character-specific code in `avatar.presentation`.
- Any compiled-in content list. See §2.5.
- Entitlement checks inside `avatar.*`.

## 2.4 Package layout

```
Packages/
  com.<org>.avatar.core/          Runtime/  (interfaces, capability set, value types)
  com.<org>.avatar.presentation/  Runtime/  Shaders/  Config/
  com.<org>.avatar.baked/         Runtime/  Editor/
Assets/
  App/  AR/ Catalog/ Commerce/ Capture/ Engagement/ Analytics/ Shell/
```

`avatar.core` and `avatar.presentation` are shared with the editor project and
must be consumable from a repository reference. Treat their public surface as
versioned from day one.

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
