---
doc_id: budgets-tests
depends_on: [all]
provides: [budgets, invariants, acceptance]
---

# 10 — Budgets, Invariants and Acceptance

## 10.1 Runtime budgets

Reference device: a mid-tier phone roughly three years old. **Not a flagship** —
budgets are about sustained load, and a flagship will not reveal the problem.

| Metric | `mid` tier | Notes |
|---|---|---|
| Frame rate | 30 FPS sustained | Measured at minute 15, not minute 1 |
| Triangles, avatar | ≤ 30k, top LOD | Baked mesh, welded clothing |
| LOD levels | ≥ 2 | |
| Texture set per character | ≤ 2048, PBR separated | |
| Draw calls, avatar + presentation | ≤ 5 | |
| Particles alive | ≤ 200 (`mid`), ≤ 400 (`high`) | |
| Presentation cost | ≤ 1.5 ms/frame at full intensity | |
| Build size | ≤ 200 MB with two bundled characters | Direct factor in install conversion |
| Character bundle | ≤ 25 MB | Downloaded on demand |
| Launch to first placement | ≤ 60 s including onboarding | |
| Memory, single avatar in scene | ≤ 220 MB total | |

## 10.2 Thermal policy

The reference case is a **15-minute continuous session with the camera running.**
A configuration holding 30 FPS for 60 seconds and then throttling has failed.

Measure at minute 1, 5 and 15. Report the minute-15 figure as the result.

Degradation order, fixed: particle count → tear bands and dropout → LOD 1 →
occlusion off → particles off. Never degrade by removing transparency, scanlines
or rim emission — those are the product identity.

## 10.3 Invariants

| # | Invariant | Verified by |
|---|---|---|
| I1 | No consumer branches on avatar type outside `app.shell` construction | CI static check |
| I2 | Shared assemblies reference only their allowed set (`02` §2.3): `avatar.core` nothing, `avatar.presentation` only `avatar.core` | CI assembly check, fails by name |
| I3 | A declared capability works fully; no silent degradation | T-CAP-1 |
| I4 | Adding a character requires no store release | T-CAT-1 |
| I5 | Entitlements resolve identically regardless of purchase channel | T-ENT-1 |
| I6 | Purchases survive reinstall and device change | T-ENT-2 |
| I7 | Analytics failure never affects behaviour | T-ANA-1 |
| I8 | Every character passes import validation before entering the catalog | build gate |
| I9 | Contact shadow is present in every presentation mode | T-AR-1 |
| I10 | Capabilities are queried, never exhaustively matched (`03` §3.2.1) | CI static check |

**Static checks mechanism.** I1, I2 and I10 are verified by `Tools/ContractChecks`,
a .NET console tool that reads asmdef files and C# syntax without Unity, so it
runs in seconds with the editor open and in CI without a Unity licence. Entry
point: `Tools/check-contracts.sh`; the rules it enforces are data in
`Tools/ContractChecks/rules.json`. It is the fast local gate. Behavioural tests
(serialisation round-trip, stub avatar, T-PRE) are Unity EditMode tests, run in
batchmode only with the editor closed — Unity refuses to open a project another
editor instance holds — or from the Test Runner inside the open editor.

Known limits of the static checks: they are syntactic, not semantic. They see
type names, not resolved symbols, so an alias (`using X = BakedAvatar;`) or
reflection by string defeats them. Conditional-compilation blocks are checked
with no symbols and with all symbols defined.

### A check is accepted only with the failure it catches

A check that has never been seen failing is not verified — it is a guess that
currently prints green. Passing on the first run says as much about the check as
about the code, and a check that cannot fail is worse than none: it spends
attention and returns false assurance.

So a new check — a test, a static rule, a gate — is accepted only together with a
demonstration of what makes it fail, and the demonstration is stated where the
check is introduced:

- **A real defect it caught.** The strongest kind: the check went red on the
  repository as it stood, and the fix came after.
- **A deliberate mutation, reverted.** Break the thing the check exists to
  protect, record what it reported, put it back. The commit says which member,
  event or value was broken and what the check said.

This applies to the check's *own* correctness too. Equivalent inputs must not
produce different verdicts: a gate that reports a change where the contract did
not change teaches people to ignore it, which costs more than the drift it was
built to catch.

**Content**
- T-CHR-1 Every character, every outfit, every pose in its `available_poses[]`:
  visual check for weld artefacts, shoulder slumping and clipping.
- T-CHR-2 No albedo contains baked lighting (`06` §6.4).

**Presentation**
- T-PRE-1 Glitch fires correctly for each named input, independently.
- T-PRE-2 Simultaneous inputs combine by `max`, never compounding.
- T-PRE-3 `solid` mode ignores every glitch input.
- T-PRE-4 Particle intersection triggers a **localised** glitch on the correct
  body region. Passes when all hold for a particle crossing each of `head`,
  `torso`, `arms`, `legs` in turn:
  1. the detector reports the region label of the capsule actually crossed;
  2. the spatial mask point lies within that capsule;
  3. the mask at the hit point exceeds the mask at a point in a different region.
  Run against the procedural skinned test mesh, no content required.

Where the presentation tests live (`com.holostudio.avatar.presentation`, EditMode):

| Test | Class |
|---|---|
| T-PRE-1 | `GlitchMixerTests` — one test per input asserting only that input is non-zero |
| T-PRE-2 | `GlitchMixerTests.Simultaneous_*` |
| T-PRE-3 | `GlitchMixerTests.Solid_mode_ignores_every_input`, `HologramPresenterTests` mode tests |
| T-PRE-4 | `SpatialLocalisationTests.Particle_crossing_a_region_glitches_that_region` (one case per region) |

Not covered by EditMode tests: how the effect looks, and its frame cost. Both need
the desktop sandbox (`Assets/App/Dev`) for look and a device for cost (rule 5 of
`00-index.md`).

**AR**
- T-AR-1 Scale anchors to the floor plane, not to the hit point; contact shadow
  present at every scale.
- T-AR-2 Tracking loss freezes the avatar and shows a hint; no drift.
- T-AR-3 `unsupported` devices state so at launch and do not proceed.

**Commerce**
- T-ENT-1 Grant via each channel; rights identical.
- T-ENT-2 Reinstall, restore, verify all items.
- T-CAT-1 Add a character server-side; it appears without a client update.

**Capability model**
- T-CAP-1 For each undeclared capability, the corresponding UI is absent and the
  corresponding API path is unreachable.
- T-CAP-2 Introduce a stub second avatar source with a different capability set;
  the application runs unchanged.

T-CAP-2 is the most important test in this document. It is the proof that the
editor project's avatars can arrive later as content rather than as a rewrite.

### Where these tests live — 2026-09-15

A **seed** exercises the mechanism on stub data; the full test needs the server, a
device or real content, and is not written yet.

| Test | Covered by | Kind |
|---|---|---|
| T-CAP-1 | `StubAvatarResolutionTests.Undeclared_capability_makes_its_facet_unreachable`; `BakedAvatarTests.Baked_avatar_exposes_no_facets` | full for the API path; the UI half arrives with the shell screens |
| T-CAP-2 | `StubAvatarResolutionTests.Consumer_code_runs_unchanged_across_different_capability_sets` | seed — a stub second source; the editor's avatars are the real case |
| T-ENT-1 | `EntitlementServiceTests.Every_channel_grants_identical_rights` (six channels, including an unknown future one) | full for the resolution rule; real channels need billing |
| T-ENT-2 | `EntitlementServiceTests.A_new_service_on_the_same_store_restores_every_item` | seed — restore from the local store; reinstall and device change need the server |
| T-CAT-1 | `CatalogManifestParserTests.Adding_a_character_to_the_data_needs_no_code_change` | seed — data changes under the same source; server delivery is S5 |
| T-ANA-1 | `AnalyticsServiceTests.Throwing_sink_never_reaches_the_caller` and `Throwing_diagnostics_callback_is_contained_too` | full |
| T-AR-1 | `ArPlacementTests.The_avatar_stands_on_the_plane_not_at_the_hit_point_height`, `Size_is_a_height_in_metres_within_the_documented_range`, `The_avatar_follows_the_floor_when_the_device_settles_it` | seed — the anchor half on the fake session; the contact shadow half needs a device |
| T-AR-2 | `ArPlacementTests.Tracking_loss_freezes_the_avatar_instead_of_letting_it_drift`; `ArFlowTests.Losing_tracking_mid_session_freezes_the_placement_and_reports_it` | seed — no drift, and the loss is reported; the recovery hint is UI |
| T-AR-3 | `FakeArSessionTests.An_unsupported_device_says_so_and_does_not_pretend_to_work`; `ArFlowTests.The_same_path_on_an_unsupported_device_stops_at_launch` | seed — the state and the refusal to proceed; the launch message is UI |
| T-CHR-1, T-CHR-2 | not written | need content and a device |

## 10.5 Definition of done

1. All invariants verified in CI.
2. Acceptance matrix green on the reference device.
3. Soft launch in two or three regions with the full analytics set reporting.
4. Eight characters in the catalog, one of them added server-side after release
   to prove the drop cadence.
5. Hypothesis H2 answered with real numbers; H1, H3, H4 instrumented and
   accumulating.
