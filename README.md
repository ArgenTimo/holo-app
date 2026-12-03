# holo-app

A mobile AR app that puts a 3D character into the user's room and renders it as a hologram. The characters are
fixed and curated (no appearance editor): the user picks one, an outfit variant and a pose, places it on the floor
and takes photos. This repository is the pre-MVP: the hologram rendering, the avatar contract, the baked-character
module and the product logic are written and tested, but the native AR layer is not wired in yet.

The hologram look is a technical choice as much as a visual one. A semi-transparent, glitching surface hides the
defects of generated meshes, makes it acceptable that a hand passes through the character, and covers the pause
while an outfit or mesh is rebuilt. `docs/01-product-scope.md` explains the reasoning.

## Features

- **Hologram shader** (`Holostudio/Hologram`): hand-written HLSL for URP, one transparent pass, procedural scanlines
  and noise, fresnel rim, chromatic offset, vertex displacement and tearing behind shader keywords. It works on any
  skinned mesh and has no character-specific code.
- **Glitch mixer**: named glitch inputs (baseline, instant, held) combined into one per-frame state. Producers
  exist for thermal state and touch proximity, and a spatial mask limits a glitch to part of the body. The C# and
  HLSL versions of the spatial term are kept identical.
- **Weather particles** (rain, snow, dust, steam) that react where they intersect the character's capsules.
- **Baked characters** (`avatar.baked`): outfit variants, baked Humanoid poses, a deterministic procedural idle
  (breathing, weight shift, occasional head turn), gaze at the camera and texture blink. There are no animation
  clips yet; micro-gesture clips were deferred to the content stage (decision 0007).
- **Import validator** for new characters: Humanoid skeleton, at most 30k triangles, at most 2048 px textures,
  an LOD chain, no baked lighting, metric scale, blink present, poses validated and a declared licence.
- **AR placement** written against an `IArSession` interface: floor planes only, the avatar anchored to the plane
  surface, real-world scale, and a freeze when tracking is lost. Every device failure (unsupported hardware, no
  plane, lost tracking, no light estimate, no occlusion) is part of the interface. `FakeArSession` implements it
  for tests and the desktop sandbox.
- **Product logic**: data-driven catalog with manifest versioning, entitlements with refunds and `unlocked_by`,
  promo codes, daily free pull, photo capture with watermark and limits, collection screen model, onboarding flow,
  store shelves with contextual paywalls and preview, and an analytics event schema with a producer for each
  event.

## Layout

```
Packages/
  com.holostudio.avatar.core/          contract only: IAvatarInstance, capabilities, pose references,
                                       plus a dependency-free JSON serialiser in its own assembly
  com.holostudio.avatar.presentation/  hologram shader, glitch mixer, producers, weather
  com.holostudio.avatar.baked/         baked characters, procedural idle, gaze, import validator
Assets/App/
  AR/  Catalog/  Commerce/  Capture/  Engagement/  Analytics/  Onboarding/  Store/
  Shell/        composition: the only place that constructs baked avatars
  Dev/          desktop presentation sandbox (scene, setup menu, dev avatar)
Tools/
  check-contracts.sh       static architecture checks (Roslyn, runs without Unity)
  run-editmode-tests.sh    Unity EditMode tests in batchmode
  ContractChecks/          the checker, its rules.json, its xUnit tests and the public API baselines
docs/
  00-index.md … 11-implementation-plan.md, decisions/ (ADRs 0001–0016)
```

The two `avatar.core` and `avatar.presentation` packages are meant to be shared later with a separate character
editor project, so their public surface is versioned (each has a `package.json` and a `CHANGELOG.md`) and their
references are restricted. Nothing outside `app.shell` may branch on the avatar type: code asks the capability set
instead. `docs/02-architecture.md` has the full dependency rules.

## Running it

You need Unity **6000.3.24f1** (Unity 6.3) with URP 17.3, which is pinned in `Packages/manifest.json`. Targets are
iOS and Android; the desktop editor is only for development.

1. Open the project folder in Unity Hub with that editor version.
2. Run the menu item **Holostudio → Dev → Create Presentation Sandbox**. It creates the URP assets, the
   presentation config, the weather presets and `Assets/App/Dev/PresentationSandbox.unity`.
3. The repository ships no character model. Put any rigged Humanoid model (a free test character is enough) into
   `Assets/App/Dev/TestCharacter/` before step 2, or assign one to the sandbox object afterwards.
4. Open the sandbox scene and press Play. The on-screen panel triggers each glitch input, outfit change and
   rebuild, weather, the daily pull, photo capture, promo codes, the collection, the store and the onboarding flow.

## Tests and contract checks

Unity EditMode tests (NUnit): 479 test cases across the three packages and the app modules. Run them from the
Test Runner window, or in batchmode with the editor closed:

```
Tools/run-editmode-tests.sh                                  # all tests
Tools/run-editmode-tests.sh "Holostudio.Avatar.Core.Tests"   # one assembly
```

The script looks for the editor under the default Unity Hub path; set `UNITY_EDITOR` if yours is elsewhere.

The contract checker is a small .NET 8 tool built on Roslyn. It reads the asmdef files and the C# sources and fails
by name when a rule is broken: a shared package references something it may not, code outside the shell branches
on the avatar type or source, capabilities are matched exhaustively or written as string literals, or the public
API of a shared package changed without its baseline being updated.

```
Tools/check-contracts.sh          # run the checks
Tools/check-contracts.sh --self   # run the checker's own xUnit tests first
```

## Tech stack

Unity 6.3, C#, URP 17.3, hand-written HLSL, NUnit (Unity Test Framework 1.6), .NET 8 with Roslyn and xUnit for the
checker. Newtonsoft.Json is used only in tests, as a reference parser for the project's own JSON scanner.

## Status and limitations

This is a pre-MVP and has not run on a phone.

- No AR runtime. `IArSession` has only the fake implementation; AR Foundation, plane detection on a device, light
  estimation and occlusion are still to do.
- No real characters. Everything runs in the desktop sandbox with a test model, and no content has been produced.
- No animation clips: posing is baked Humanoid poses plus the procedural idle.
- Billing, accounts, the entitlement server, network catalog delivery and the analytics SDK are not connected. The
  modules run against local stub data, and the sandbox panels drive them in place of a real UI.
- Performance budgets in `docs/10-budgets-tests.md` (frame rate, thermal behaviour) are not measured, since that
  needs a device.

`docs/11-implementation-plan.md` lists the stages and what each one still lacks.

## How it was built

The specs and architecture decisions are mine. The code was written with Claude Code working as a coding
agent against those specs, with the tests and the contract checker as the gate for each change. The `.claude/`
folder holds the agent configuration used for that.
