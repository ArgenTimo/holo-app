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

The capabilities a character has are **declared in its catalog entry** (§3.9),
never derived from the avatar's type or source.

### 3.2.1 Capabilities are queried, never matched

The only way to consume capabilities is a membership query:
`capabilities.Has(capability)`. The set is a set, not a discriminator.

FORBIDDEN: a `switch` over capabilities, iterating the full list to choose
behaviour, or any code that must be edited when a capability is added.

Reason: exhaustive matching turns every addition into a breaking change for both
projects. With queries only, a consumer that does not know a new capability
simply never asks for it. Verified by a CI static check (`10` I10).

### 3.2.2 Versioning the capability list

The list of capability identifiers is closed and lives in `avatar.core`. It
currently contains the thirteen identifiers named above (four declared for baked
avatars, nine not declared).

| Change | Version impact | Allowed |
|---|---|---|
| Add a capability | minor, non-breaking | Yes |
| Remove a capability | — | **No.** Mark it deprecated; it stays in the list |
| Change the meaning of an existing capability | major | Only as a recorded decision; treat as a design error |

Mechanism: an identifier is a `Capability` value (a struct wrapping a string, not
an enum — `case` labels require constants, so a `switch` over it does not compile
naturally). `Capabilities` exposes one static field per identifier and **no
enumeration of the list**. Deprecation is `[Obsolete]` on the field.

Package versions: the shared packages stay at `0.x` while only this project
consumes them and move to `1.0.0` when the editor project first consumes them.
**The table above applies in `0.x` already**, although semver would permit
breaking minors there. Reason: the habit must exist before it is binding.

### 3.2.3 Capability kinds — the registry

Every capability has a **kind**, declared in the registry (the `Capabilities`
declaration in `avatar.core`) as data, never decided at the call site.

| Kind | Meaning | Facet |
|---|---|---|
| `behavioral` | The consumer invokes something | **Required, exactly one** |
| `descriptive` | The consumer learns a fact and adapts its own behaviour | **Never** |
| `reserved` | Identifier reserved for the editor project; kind and facet not yet assigned | None. **Cannot be declared** by any avatar or catalog entry until assigned |

Assigning a kind to a `reserved` capability is a minor, non-breaking addition.

| Capability | Kind | Facet / governed output |
|---|---|---|
| `garment.baked_sets` | descriptive | — |
| `face.blink_texture` | descriptive | — (mechanics through `IAvatarSurface`; presentation may align blink with flicker) |
| `pose.library` | descriptive | — (the pose is a field of the avatar reference, changed with `Apply`, §3.3.3) |
| `material.skin_tint` | behavioral | `IMaterialSkinTintFacet` |
| `cloth.secondary_motion` | descriptive | output `physics` |
| `measure.metric` | descriptive | output `measurements` |
| `body.edit` | reserved | output `bone_scale_table` |
| `interact.hand` | reserved | output `compliance` |
| `face.edit`, `face.expressions`, `garment.modular`, `hair.slot`, `pose.manual` | reserved | — |

A catalog entry declaring a `reserved` capability is treated like an unknown
identifier (§3.2.6): ignored and logged once.

### 3.2.4 Facets

Behaviour that depends on a capability is reached only through a **facet**:
`instance.TryGetFacet<TFacet>(out facet)` returns `true` if and only if the
governing capability is declared. Each facet interface names its capability with
`[GovernedBy("<id>")]`.

Rules:

1. **One to one.** Every facet is governed by exactly one `behavioral`
   capability; every `behavioral` capability has exactly one facet. A facet
   governed by a `descriptive` or `reserved` capability is a defect. Verified by
   an EditMode test over the registry.
2. Facets are versioned exactly like capabilities (§3.2.2): adding is minor,
   removing is forbidden (deprecate), changing meaning is major.
3. An undeclared capability makes its API path unreachable **structurally** — the
   facet is not returned — not by a check someone has to remember (T-CAP-1).

Reason for facets rather than members on `IAvatarInstance`: the editor project
implements that interface, and adding a member breaks every implementer; adding a
facet type does not.

### 3.2.5 Outputs are data, facets are behaviour

Derived outputs (§3.3.2) and facets are two mechanisms on two different axes, and
must not grow back together:

1. **An output type is a plain serialisable structure of values.** No methods, no
   callbacks, no lazy evaluation. A method on an output means it has become a
   facet in disguise. Verified by an EditMode test over output types.
2. **Outputs and facets share one gate: the capability registry.** A governed
   output is present if and only if its capability is declared — the same rule as
   facets, looked up in the same place.

### 3.2.6 Unknown capability identifiers

A catalog may declare an identifier this client does not know (a newer catalog).

- The identifier is ignored: nothing in this client can ask for it.
- It is logged **once per unique identifier per session**, not per entry.
- The entry is **not** rejected; its known capabilities work normally.
- `min_app_version` (§3.9) remains the guard against content the client cannot
  render.

## 3.3 Character record

What the user owns and configured. Small, serialisable, forward-compatible.

The record is split by owner (`02-architecture.md` §2.7). This section specifies
the part owned by `avatar.core`: the **avatar reference**. Placement (`app.ar`)
and presentation choice (`app.shell`) are specified by those modules when built
(S3 and S5); **their wire format is not yet defined.**

Design note: the avatar reference is deliberately shaped like a reduced version
of the editor's character vector. When the two sources coexist, the shell handles
one reference type with an optional parameter payload, not two unrelated formats.

### 3.3.1 Avatar reference — wire format

```jsonc
{
  "ref_version": 1,
  "source": "baked",
  "character_id": "hc_012",
  "outfit_id": "hc_012_casual",
  "pose_id": "pose_stand_03",
  "parameters": null
}
```

| Key | Type | Required | Meaning |
|---|---|---|---|
| `ref_version` | integer ≥ 1 | yes | Format version of this object. Current: `1` |
| `source` | string | yes | Avatar source identifier. Read only by `app.shell` construction |
| `character_id` | string, non-empty | yes | Catalog character identifier |
| `outfit_id` | string, non-empty | yes | Outfit identifier within the character |
| `pose_id` | string, non-empty | yes | Pose identifier, resolved by the implementation |
| `parameters` | any JSON value or `null` | no | Opaque parameter payload. Unused in pre-MVP; reserved for the editor source. Never interpreted by `avatar.core` |

Rules:

1. Encoding: UTF-8 JSON object, `snake_case` keys. Known members are written in
   the order of the table above. Member order on read is not significant.
2. **Unknown members are preserved** on round-trip. The value of every unknown
   member and of `parameters` is carried as opaque JSON text and written back
   **byte for byte** — member order inside it, whitespace and number spelling
   included. Unknown members are written after the known ones, in the order they
   were read. `avatar.core` never parses opaque JSON; it only carries it.
   - **Names** of unknown members are preserved exactly as read, escapes included.
   - Unknown objects and arrays are kept whole as raw text; the reader does not
     recurse into them beyond validating them.
   - **Numbers are never re-parsed.** The raw text of every number is kept (`1.10`
     stays `1.10`, `1e2` stays `1e2`). `ref_version` is the only number the reader
     interprets, and it is written in canonical integer form.
   - **Duplicate keys** in the reference object are rejected (the reference is
     invalid), never resolved by taking the first or last.

   **Guarantee, as tested:** the first write may differ from the input because
   known members are canonicalised. After that the format is a fixed point:
   `write(read(f1)) == f1` byte for byte, where `f1 = write(read(f0))`.
3. **`ref_version` newer than supported:** the reference loads, is marked
   *read-only*, every member (known and unknown) is preserved on write, and the
   shell shows an update hint. It is never silently dropped or downgraded. The
   v1 required keys and their types still apply; a newer document that lacks
   them is *invalid* (reported, not silently accepted).
4. Missing required key, wrong type, or `ref_version` < 1: the reference is
   *invalid*. Loading reports an error value; it never throws to the caller and
   never crashes.
5. The serialiser is an implementation detail (`02` §2.3 rule 1). This table is
   the contract; a serialiser change that alters it is a defect.

### 3.3.1a JSON conformance

`avatar.core.serialization` contains its own strict JSON scanner (no library;
decision record `docs/decisions/0001-own-json-scanner.md`). It is used for the
avatar reference and for the catalog manifest (§3.9), which arrives over the
network and is **untrusted input**. The following are decisions, not accidents
of the implementation:

| Topic | Rule |
|---|---|
| Grammar | RFC 8259, strictly. Anything else is rejected with an error value, never repaired |
| Trailing commas | Rejected |
| Comments | Rejected |
| Byte order mark | Rejected (a leading U+FEFF is an error) |
| Encoding | Input bytes must be valid UTF-8; decoding is strict at the I/O boundary |
| Unescaped control characters in strings (U+0000–U+001F) | Rejected |
| Escapes | Only `\" \\ \/ \b \f \n \r \t \uXXXX` (hex case-insensitive); any other is rejected |
| `\uXXXX` surrogates | A high surrogate must be immediately followed by an escaped low surrogate; a lone or reversed surrogate is rejected |
| Numbers | RFC grammar only: no leading `+`, no leading zeros, no `NaN`/`Infinity`, no hex. Kept as raw text |
| Literals | `true`, `false`, `null`, case-sensitive |
| Duplicate keys | Rejected in objects the reader interprets; inside opaque values they are carried untouched |
| Nesting depth | ≤ 32 (arrays and objects combined) |
| Document size | ≤ 4 MB (4 194 304 UTF-16 code units of the decoded text) |
| String length | ≤ 65 536 UTF-16 code units per string, after unescaping |
| Writing strings | `"` and `\` escaped; U+0000–U+001F written as `\b \f \n \r \t` or `\u00XX` (lowercase hex); everything else, including `/` and non-ASCII, written literally |

Verified by: example tests per row, a property test of the fixed-point guarantee,
and differential tests against a reference parser (Newtonsoft.Json, **test
assembly only**) on generated valid JSON.

### 3.3.2 Derived outputs

What an avatar instance reports about itself after it is built. Consumed by the
presentation layer (colliders) and later by AR (dimensions). All quantities are
in metres.

| Field | Present when | Baked avatar |
|---|---|---|
| `dimensions` | always | `total_height_m`, `shoulder_width_m` |
| `colliders` | always | capsules on bones, each **labelled with a body region** |
| `physics` | `cloth.secondary_motion` | absent |
| `compliance` | `interact.hand` | absent |
| `bone_scale_table` | `body.edit` | absent |
| `measurements` | `measure.metric` | absent |

A field governed by a capability is present **if and only if** the capability is
declared. Consumers check the capability, never the field's nullness alone.
Output types are plain value structures (§3.2.5).

Body regions — a closed set of four: `head`, `torso`, `arms`, `legs`. Every
capsule carries exactly one. The label exists for reporting, testing and analytics
(which region an intersection hit); the visual effect is driven by intersection
points, not by labels (`04-presentation.md` §4.6).

The internal shape of `physics`, `compliance`, `bone_scale_table` and
`measurements` is defined by the editor project and **is not specified here.**

### 3.3.3 Instance contract

`IAvatarInstance` (`avatar.core`) exposes:

| Member | Rule |
|---|---|
| `Reference` | The avatar reference it was built from |
| `Capabilities` | `Has(capability)` only; no count, no enumeration |
| `Root` | Feet at origin, facing +Z, metres |
| `Activity` + change event | Flags `Rebuilding`, `ChangingOutfit`; the producers of held inputs `rebuild` and `outfit_change` (`04` §4.3) |
| `Outputs` | §3.3.2; valid while not `Rebuilding` |
| `Surfaces` | What the presentation layer needs to draw a frame, see below |
| `Apply(reference)` | Converge to another reference **of the same source and character**: outfit, pose, parameters. Returns a result value; never throws. Same reference → `Unchanged`. A different character or source → `RequiresNewInstance` (the shell builds a new one). A pose outside the character's `available_poses[]`, any pose change without `pose.library`, or a read-only reference → `Rejected` |
| `Fault` | `None`, `ContentUnavailable` or `BuildFailed`. Asynchronous failures surface here; they degrade, never crash (`02` §2.5) |
| `StateChanged` event | Raised on the main thread when `Activity`, `Fault` or `Reference` changes |
| `TryGetFacet<T>` | §3.2.4 |
| `Dispose()` | Releases everything the instance created |

**Sources.** `IAvatarSource.Resolve(reference)` validates a reference and returns
either an instance (possibly still `Rebuilding`) or a failure status
(`SourceMismatch`, `UnknownCharacter`, `UnknownOutfit`, `PoseRejected`,
`ContentUnavailable`). It never throws. Only shell construction chooses a source
by its id (I1).

Why `Apply` rather than facets for outfit and pose: they are fields of the
reference every avatar has, and their capabilities are `descriptive` (§3.2.3).
The reference is the desired state; the instance converges to it and reports
`ChangingOutfit` while it does. The editor's parameter payload converges the same
way, so the second source needs no new mechanism.

**Surfaces.** A surface is renderer, submesh index, source material (restored in
`solid`), albedo texture, albedo UV scale/offset, base colour. The presentation
layer reads them into a property block and never depends on the avatar's shader
property names.

A member enters `IAvatarSurface` **only if `avatar.presentation` cannot draw a
frame without it.** No render-pipeline type (URP or other) appears in
`avatar.core` — only engine-level abstractions (`Renderer`, `Material`,
`Texture`). Reason: every consumer wants one more field, and an interface that
accepts them becomes the place all coupling goes.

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

Mechanism: a pose is stored as Humanoid muscle values plus body position and
rotation (`BakedPose`) and applied with `HumanPoseHandler` each frame; the model's
Animator is disabled. Muscle space is what lets one library apply to every
character mapped to Unity Humanoid (decision 0007).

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

Implementation status: breathing, weight shift and head turn are procedural layers
on the baked pose, seeded per character. Gaze aims neck, head and eyes with clamped
yaw (±55°) and pitch (±25°) and releases when the camera is behind the character.
**Micro-gestures are not implemented** — they need clips (content); open item in
decision 0007.

## 3.7 Blink without a face rig

Auto-rigging produces no facial joints. Blink is therefore **texture-driven**: a
UV offset into a closed-eye region of the albedo, exposed through the surface's
albedo UV scale/offset (§3.3.3).

A swap of a separate eye texture is **not supported**: the surface contract does
not carry a second texture, and the document must not permit what the contract
does not cover.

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
| `PBR_SEPARATE` | The albedo carries no baked lighting and the remaining channels are available as data. Standard URP packing (smoothness in the metallic map's alpha) satisfies this; four separate files are not required |
| `SCALE_METRIC` | Height in metres, feet at origin, facing +Z |
| `BLINK_PRESENT` | Blink region authored |
| `POSE_VALIDATED` | Every pose in `available_poses[]` visually checked on this character |
| `LICENCE_DECLARED` | Source and rights declaration recorded — see `06` §6.6 |

Tool: `Holostudio > Baked > Validate Selected Character`
(`BakedImportValidator`, package `com.holostudio.avatar.baked`). It also checks
`TEXTURE_BUDGET` (every texture ≤ 2048, `10` §10.1).

| Rule | How the tool checks it |
|---|---|
| `SKELETON_HUMANOID` | Valid Humanoid avatar on the prefab |
| `TRI_BUDGET` | Triangles in LOD 0 of the base mesh and of every mesh outfit ≤ 30 000 |
| `LOD_CHAIN` | `LODGroup` with ≥ 2 levels that have renderers |
| `NO_BAKED_LIGHT` | **Recorded human check** (who, date) — not machine-verifiable; open item, decision 0007 |
| `PBR_SEPARATE` | Albedo, normal and metallic/smoothness maps present on every material (URP packing accepted) |
| `SCALE_METRIC` | Feet at y = 0 ± 2 cm, height 0.5–2.5 m, facing +Z (Humanoid leg order) |
| `BLINK_PRESENT` | Blink authored, closed offset non-zero, eye albedo used by a material |
| `POSE_VALIDATED` | Every `available_poses[]` entry listed as visually validated on the definition |
| `LICENCE_DECLARED` | Source, plan, date and rights summary non-empty |

The baked source additionally refuses to build content that declares a capability
it cannot honour (`material.skin_tint`, `cloth.secondary_motion`,
`measure.metric`), blink without an authored region, `pose.library` without the
listed poses, or a catalog outfit missing from the definition. The character is
`ContentUnavailable`, never half-working.

## 3.9 Catalog entry

The catalog is data (`02` §2.5). This section lists what a manifest must carry
for a character. Delivery and hosting are specified in S5.

Manifest level:

| Field | Meaning |
|---|---|
| `manifest_version` | Format version of the manifest itself. Independent of `catalog_version` |
| `catalog_version` | Content revision. Recorded on every analytics event (`09` §9.3) |
| `characters[]` | Entries below |

Per character:

| Field | Meaning |
|---|---|
| `character_id` | Stable identifier, matches the avatar reference |
| `capabilities[]` | Declared capability identifiers (§3.2). **The source of truth** for what this character can do |
| `min_app_version` | Oldest client able to render this entry. An older client shows the entry as unavailable and never loads it |
| `outfits[]` | Each: `outfit_id`, `kind` = `mesh` \| `texture` (§3.4) |
| `available_poses[]` | Pose identifiers validated for this character (§3.5) |
| `bundle_ref` | Location of the asset bundle |
| `content_hash` | Hash of the bundle; cache key and integrity check |
| `unlocked_by[]` | SKUs that unlock this character. **Any one of them is enough**; an empty or absent list means free. The same item is normally unlocked by its own SKU and by a bundle |

Each outfit carries its own `unlocked_by[]` with the same meaning. Ownership is
therefore a question about the item, not about the purchase: it survives refunds of
one SKU while another still unlocks it (`07` §7.1, decision 0012).

Rules:

- An unknown `manifest_version` degrades to "content unavailable", never to a
  crash (`02` §2.5).
- The catalog returns every entry regardless of ownership; filtering happens in
  the shell (`02` §2.3 rule 5).

- `min_app_version` is `MAJOR.MINOR.PATCH` (three decimal integers, no leading
  zeros), compared numerically. An entry with a malformed value is skipped
  (decision 0006).
- A malformed manifest, an unsupported `manifest_version`, or a missing
  `catalog_version` or `characters` makes the catalog content unavailable. A
  malformed entry is skipped with a diagnostic and the rest loads; a duplicate
  `character_id` keeps the first entry.

**Not yet defined:** hash algorithm and encoding, and whether a `mesh` outfit has
its own bundle and hash. The stub (`Assets/App/Catalog`, local JSON behind
`ICatalogSource`) treats `bundle_ref` and `content_hash` as opaque strings.
