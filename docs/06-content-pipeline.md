---
doc_id: content-pipeline
depends_on: [avatar-baked]
provides: [generation_spec, cleanup_steps, real_cost, licensing]
---

# 06 — Content Pipeline

How a generated mesh becomes a shippable character.

## 6.1 Real cost — plan from this number

Generation is roughly $0.25 per model. Auto-rigging through a service API is
around $0.20 per request plus about $0.12 per animation clip.

**The real cost is cleanup labour: one to three hours per character.** In
practice a shippable character costs **$50–150** in time, not cents.

Eight characters for the pre-MVP: **$400–1,200 and two to three weeks.** Still an
order of magnitude below an authored character at $3–8k, which is what makes this
approach viable. Plan from the correct figure.

## 6.2 Generation specification

These constraints are set at generation time. Getting them wrong makes cleanup
longer than generating again.

| Requirement | Why |
|---|---|
| **A-pose** | Auto-riggers need it; an A-pose gives more natural shoulder skinning than a T-pose. A dynamic pose with arms against the body fuses the mesh at the armpits and breaks rigging outright |
| Limbs clearly separated | Same reason |
| Symmetric | Asymmetry degrades automatic bone placement |
| **Fitted clothing only** | Loose garments — skirts, dresses, coats — are welded to the legs and deform like paint on the body. Only tight clothing survives |
| Simple hair silhouette | Hair is welded; no secondary motion is possible |
| Feet flat and grounded | Rigging quality depends on grounding |
| PBR output requested | Separate albedo, normal, roughness, metallic. See §6.4 |
| Single character, no props | Props cannot be rigged and complicate the mesh |

## 6.3 Order of operations

**Remesh before rig.** This is stated by the tooling itself: clean topology gives
accurate bone binding and weight assignment. Rigging a raw marching-cubes mesh
produces weights that fail at every joint.

```
generate (A-pose, PBR)
  -> remesh / decimate to budget
  -> rig (service API)
  -> apply animation clips
  -> manual cleanup  (§6.5)
  -> import validation (03 §3.8)
  -> bundle
```

Auto-rigging accepts uploaded GLB from any generator, so the generation source
and the rigging service need not be the same vendor.

## 6.4 Baked lighting — the one defect that must not ship

Generated albedo frequently contains baked shadow and ambient occlusion. Under AR
scene lighting this reads as dirt that does not move with the light, and it is the
fastest way to make a character look pasted into the room.

Check every albedo before rigging. If baked lighting is present, either regenerate
with PBR separation or flatten it manually. **Do not proceed with a baked-light
albedo** — it defeats the entire lighting work in `05-ar-scene.md`.

## 6.5 Known defects and required cleanup

From comparative testing of current auto-rigging tools:

| Defect | Impact here | Action |
|---|---|---|
| Hip and pelvis pivot offset by several centimetres | Breaks foot IK and causes sliding | **Ignore.** No locomotion in pre-MVP; baked poses do not use IK |
| Over-smoothed shoulder and chest weights; mesh slumps when arms raise | Visible in raised-arm poses | Exclude those poses for that character, or repaint shoulder weights |
| Noisy jaw weights | Bad for close-up speech | **Ignore.** No speech |
| Non-standard bone names | Retargeting friction | Map once to Unity Humanoid in import settings — minutes, not rework |
| Pinching at elbows and knees | Visible on matte skin | Largely concealed by hologram presentation; repaint if it survives |
| No facial joints | No geometric blink | Texture blink, `03-avatar-baked.md` §3.7 |

**Manual cleanup checklist per character:** shoulder and hip weight repair,
baked-light check, scale and orientation normalisation, blink region authoring,
material setup, pose validation pass, LOD generation.

## 6.6 Licensing — required before any character ships

Rights to a generated model depend on the plan it was produced under. Free tiers
commonly attach attribution requirements or restrict use to non-commercial
purposes; commercial rights come with paid plans. Separately, reselling the model
**as an asset** is often prohibited even where commercial use in your own product
is allowed.

Rules:

1. Read the terms of the specific plan in full before the first sale. This is the
   case where discovering the answer afterwards is expensive.
2. Generate under your own paid account wherever possible. Provenance is then
   known rather than asserted.
3. **Do not buy finished models from third parties.** The seller usually cannot
   transfer rights they do not hold, and you cannot verify the account tier they
   used. More importantly you cannot know the input: a large share of attractive
   character models are generated from an image, and that image is frequently a
   character from an existing game or series, another artist's work, or a
   photograph of a real person. The mesh does not record it and the seller has no
   reason to mention it.
4. If commissioning from external authors, do it **to specification** rather than
   buying finished work, and include a clause in which the author confirms that
   no real person's likeness and no protected character was used as source
   material. It is not full protection, but it establishes good faith and a
   procedure.
5. Record `LICENCE_DECLARED` per character: source, plan, date, rights summary.

## 6.7 Test assets

A character used only for development and tests is held to different rules from
shippable content, but not to none. It must satisfy all of:

- CC0 or an equivalent licence that permits committing the files to this repository;
- A-pose, limbs clearly separated;
- skeleton maps to Unity Humanoid with no manual per-bone fixing;
- at most 30 000 triangles;
- albedo without baked lighting;
- no proprietary asset requiring an account login.

Until such a character is committed, the procedural skinned mesh built by the
presentation tests covers shader, pose and idle work completely (`11` §11.3).

## 6.8 Style coherence

Eight characters from uncontrolled generation produce eight styles. A catalog
must read as one product; visual incoherence reads as a dump regardless of
individual quality.

Author **one reference character first**, fix its style, palette, proportions and
texture resolution, and generate the rest against it. Coherence is what
collectible products are paid for.
