---
name: unity-aaa-vfx-builder
description: "Author AAA real-time game VFX in Unity 6 with URP, code-first in C# and HLSL: combat abilities, spells, weapon fire, melee slashes, explosions, shields, portals, boosts, and environmental FX. Covers 5-beat choreography, anti-circle 3D topology diversity, depth-softened particles and contact rims from the URP depth texture, procedural noise and curl-flowmap textures, NaN-safe HDR shaders for selective Bloom, dynamic trails and fractal lightning, bone-anchored cast and muzzle anticipation, and a RenderGraph renderer feature for shockwave, heat-haze, lensing, and impact-frame post effects. Use when building or upgrading game VFX; not for base hero or world modeling (unity-aaa-graphics-builder) or core gameplay and hitstop mechanics (unity-gameplay-systems)."
---

# Unity AAA VFX Builder

Build real-time Unity VFX that read like crafted studio effects (Riot / Blizzard / UE5 Niagara craft): bold shapes, disciplined timing, depth-softened scene integration, zero-allocation updates, and selective HDR bloom. Target Unity 6 (6000.x) with URP 17, in C# and HLSL.

Resolve `<this-skill-dir>` from the actual loaded skill file; resolve sibling skills beside it before runner-discovered alternatives.

## References and Starter Kit

Load only what the current VFX task needs:

| Resource | Read / copy when |
| --- | --- |
| `references/vfx-architecture.md` | designing effect choreography, selecting non-circular 3D silhouettes, choosing between the kit, a `ParticleSystem`, and VFX Graph, setting up URP HDR + depth texture + Bloom + the optical post feature, or setting mobile/QA budgets |
| `references/vfx-shaders-and-textures.md` | baking the shared procedural noise/flowmap/smoke/glint textures, writing NaN-safe URP HLSL (depth fade and contact rims, 2-phase flowmap advection, color-ramp erosion, SDF sigils/reticles), or driving `ImpactPost` |
| `references/vfx-geometry-and-motion.md` | building parametric ribbons/domes/beams/cones/shards, dynamic camera-facing lightning or weapon/hand trails, instanced burst/suction sparks, bone-anchored anticipation VFX, pooled lights, character rim/cloth wind coupling, or audio-VFX sync |
| `<this-skill-dir>/assets/vfx-kit/` | drop-in C# and shader kit, namespace `GameSkills.Vfx`: `VfxTimeline.cs`, `ProceduralVfxTextures.cs`, `VfxGeometry.cs`, `VfxMaterials.cs`, `ImpactPostFeature.cs`, `GameSkills.Vfx.asmdef`, and `Shaders/` (`VfxCommon.hlsl`, seven mesh shaders, `ImpactPost.shader`). Copy the folder to `Assets/GameSkills/Vfx/` and adapt |

The kit is the code-first route for authored silhouettes and shaders that must scrub, pause, and replay exactly. Use a `ParticleSystem` (CPU, runs on every target) for ambient and secondary layers that need collision or sub-emitters, and VFX Graph (GPU) only for very large counts on targets with compute shader support. `references/vfx-architecture.md` has the comparison.

## Six Non-Negotiable Laws

1. **Shape and value before bloom.** Every effect must read as a crisp dark-to-bright silhouette with the Bloom override disabled. Render to URP's HDR colour buffer and use a selective Bloom volume (`threshold >= 1.05`, tight `scatter` `0.5–0.6`, restrained `intensity` `0.25–0.45`) so only hot cores, impact edges, and flares bloom.
2. **5-beat timing grammar.** Signature VFX are never flat loops or instant pop-ins: *Anticipation* (socket buildup / inward suction) → *Telegraph* (readable threat/lane shape) → *Hold + Impact Climax* (brief 50–110ms stillness/implosion dip before a 1–3 frame visual punch + optical shockwave) → *Sustained Payload* → *Cooling Aftermath* (scorch, embers, settling smoke).
3. **Anti-"spinning circle" topology diversity.** Distinct abilities, weapons, or hazards must use distinct 3D geometric silhouettes (linear rails, 60° cones, 90° orthogonal cages, spline-growth tendrils, catenary chains, cresting fluid waves, flocking swarms, sculpted summons, vertical architectural drops, curved barriers, fault-line ruptures) — never recolored spinning toruses.
4. **Depth-softened scene integration.** Smoke puffs, shields, beams, and energy domes must sample URP's opaque depth texture (Depth Texture on; `VfxMaterials.SyncSceneDepth` tells the shaders, and they fall back to no fade on tiers without it) to fade hard intersections and paint luminous contact rims where VFX touch floors, walls, and characters. URP copies depth before transparents draw, so there is no pre-pass to write.
5. **Zero-alloc, NaN-safe, deterministic.** Build every `Mesh`, `Material`, texture, instance matrix array, and strip vertex buffer at init; update paths allocate nothing. Guard every fractional HLSL power with `VfxSafePow`, every normalize with `VfxSafeNormalize`, and end fragments with `VfxFinalColor` — a single `NaN` fragment spreads through the HDR Bloom mip chain. Drive effects from accumulated effect time (`VfxClock`, `_EffectTime`) + a seeded `VfxRandom`, never `UnityEngine.Random`, `Time.time`, or shader `_Time`, so `SetState`, `SetPausedForScreenshot`, and `SetReducedMotion` stay deterministic.
6. **Character, camera, and audio coupling.** Anchor anticipation VFX to real bones/sockets (hands, weapon muzzle, blade tip, thruster) read in `LateUpdate`, drive reactive character Fresnel rim and secondary motion/cloth wind gusts, trigger gameplay hitstop/shake/FOV via `unity-gameplay-systems`, and align phase-specific SFX via `unity-audio-generator`.

## Workflow

1. **Audit the game context.** Check active camera distance/angle, the URP Asset and renderer (HDR, Depth Texture, MSAA, renderer features), the global Volume, art direction palette, and the gameplay events that need VFX.
2. **Author a VFX brief per effect.** Assign each effect a unique 3D topology, 3-value palette (dark rim, mid body, hot HDR core), duration, 5-beat timing markers, socket anchors, and gameplay-clarity clearance (must never hide hitboxes, telegraphs, or the next player decision).
3. **Stand up shared infrastructure once.** Copy `<this-skill-dir>/assets/vfx-kit/` to `Assets/GameSkills/Vfx/`. Bake one shared `VfxTextureSet` (`Noise`, `Flowmap`, `SmokePuff`, `StarGlint`), turn on HDR and Depth Texture, add the Bloom + Tonemapping volume, call `VfxMaterials.SyncSceneDepth(camera)`, and add `ImpactPostFeature` to the renderer.
4. **Build layered effects, not single meshes.** Combine 3–5 complementary layers per signature effect (e.g., dark contrast backing + carved shader ribbon/shell + instanced debris/glints + socket anticipation + brief pooled `Light` + optical shockwave) sharing meshes/materials and respecting the budget below.
5. **Wire deterministic hooks & disposal.** Give each effect `Trigger(...)`, `Tick(effectDelta, camera)`, `EvaluateAt(t)` (for scrubbable abilities/cutscenes), and `Dispose()` destroying every mesh, material, texture, and strip it made. Connect the game's `IGameTestHooks` (`Seed`, `SetState`, `SetPausedForScreenshot`, `SetReducedMotion`) to the effect clocks and `ImpactPost`, and call `ImpactPost.Reset()` on cancel and restart.
6. **Verify in motion.** Run `unity_project.py compile`, then capture through `unity-qa-release` (`unity_project.py capture --manifest artifacts/evidence.json`) with named states covering anticipation, impact frame/climax, sustain, and cool-off, plus an unpaused motion sequence; inspect with Bloom on/off and compare the `renderBudget` rows (`drawCalls`, `batches`, `setPassCalls`, `triangles`) at peak against idle on desktop and mobile tiers.

## VFX Budget Guardrails

Stay inside the game's render budget (`unity-aaa-graphics-builder/references/technical-art.md`):

| Budget item (peak combat) | Desktop target | Mobile target |
| --- | --- | --- |
| Additional VFX draw calls (`drawCalls` / `batches` over idle; share materials to keep `setPassCalls` down) | `<= 45` | `<= 20` |
| Shared procedural VFX textures | `4` (`<= 384px`, baked once) | `4` (`<= 256px`) |
| Dynamic point `Light`s for VFX | `<= 3` (pooled, disabled at rest, no shadows) | `0–1` (prefer fake floor light cards) |
| Transparent full-screen overdraw layers | `<= 3` stacked | `<= 1–2` stacked |
| URP Depth Texture | On | Optional (`_VfxHasDepth = 0` fallback) |
| Optical post pass (`ImpactPostFeature`) | `Full` (not enqueued when idle) | `Lite`, or inactive on low-end |

## Anti-Patterns

- Spinning glowing toruses + default sphere-burst particle systems standing in for authored VFX.
- HDR off on the URP Asset (clamps colour before Bloom) or a Bloom `threshold` under `0.9` washing out the whole scene.
- Unguarded `pow(x, frac)` or `normalize(float3(0, 0, 0))` in custom shaders causing intermittent full-screen bloom blackouts.
- Hard planar clipping where smoke, domes, or beams intersect the floor.
- Per-frame `new Mesh()`, `new Material(...)`, `new MaterialPropertyBlock()`, `Instantiate`, array, or LINQ allocations inside an effect's update.
- Calling `UnityEngine.Random` or reading `Time.time` / shader `_Time` inside VFX (breaks visual-regression hooks, pause, and scrub reproducibility).
- A custom depth pre-pass, a hand-rolled bloom, or an `Execute`-based compatibility-mode render pass where URP settings and a RenderGraph renderer feature already do the job.
- Blocking player visibility or leaving a pooled `Light` or `ImpactPost` channel non-zero after an effect ends or restarts.

## Report

Return the VFX inventory (topologies, palettes, beat timings), shared pipeline changes (URP Asset settings, Bloom volume, `ImpactPostFeature`, mobile fallback), active-play + motion evidence covering anticipation/impact/aftermath, peak vs idle `renderBudget` rows, and any reduced-motion or budget tradeoffs to the lead for the consolidated verification pass.
