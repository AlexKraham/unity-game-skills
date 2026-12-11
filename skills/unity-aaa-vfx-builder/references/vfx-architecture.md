# AAA VFX Architecture — Choreography, Topologies, and the URP HDR Pipeline

Design reference for real-time VFX in Unity 6 (6000.x) on URP 17, built code-first with the kit in `<this-skill-dir>/assets/vfx-kit/` (namespace `GameSkills.Vfx`, copied into a game at `Assets/GameSkills/Vfx/`).

## 1. The 5-Beat Timing Grammar

Great game VFX is music in 3D space. Flat constant-intensity effects feel amateur even with expensive shaders; deliberate contrast between **stillness**, **compression**, and **release** makes simple geometry feel explosive.

| Beat | Typical share | Visual & Motion Purpose | Key Techniques |
| --- | --- | --- | --- |
| **1. Anticipation** | 15–25% | Signals who is acting and builds energy before release. | Bone/socket plasma core, inward suction sparks, hand/muzzle SDF sigil, rising pitch SFX. |
| **2. Telegraph** | 10–20% | Communicates *where* and *what shape* the effect covers so players can react. | Ground disc/lane/corridor outline, converging target reticle, crisp edge rim with low interior alpha. |
| **3. Pre-Impact Hold + Climax** | 5–12% | **The AAA secret**: a 50–110ms implosion dip / silence beat immediately followed by a 1–3 frame visual peak. | Intensity curve drops toward `0` briefly, then spikes to `2.5–3.0x` HDR + 1–3 frame bespoke impact frame + radial optical shockwave + hitstop (`unity-gameplay-systems`). |
| **4. Sustained Payload** | 30–45% | Carries the signature 3D silhouette and gameplay read (damage zone, shield, beam, swarm). | Multi-layered authored 3D geometry + 2-phase curl flowmap erosion + depth-softened contact rims + dynamic trails/lightning. |
| **5. Cooling Aftermath** | 15–25% | Grounds the event back into the world without popping out. | Eroding alpha dissolve (hot glowing edge → dark soot), charred ground scorch, drifting ember/ash glints, smooth light decay to `0`. |

`VfxTimeline` holds the five beat lengths (`VfxTimeline.FromShares(duration, ...)` builds one from the shares above) and answers `BeatAt`, `Progress`, `Entered`, `Punched` and `EvaluateAt`.

### Intensity Curve Design
Drive every major effect from an analytical curve (or piecewise ease table) so lighting, bloom intensity, camera punch, and audio stay locked together:
- **Fast attack, expressive settle**: use `VfxEase.OutExpo` / `VfxEase.OutBack` for bursts and `VfxEase.InCubic` for implosion pull-ins.
- **Avoid symmetric sine fades** for impacts — impacts snap open in `30–70ms` and decay asymmetrically over `400–1200ms`.
- **Scrubbable evaluation**: prefer pure functions of effect age `t` (`VfxTimeline.EvaluateAt(t)`) over fragile frame-integrated Euler drift wherever possible. Even pooled projectile/particle bursts can evaluate parametrically (`pos(t) = p0 + v0*t + 0.5*g*t^2`), making pause, hitstop, slow-mo, and `unity_project.py capture` baselines deterministic.
- **One clock per effect**: advance a `VfxClock` with a delta the game hands in and read `Time` and `Previous` from it. Nothing reads `Time.time` or `Time.deltaTime` inside an effect. World-space layers take the gameplay delta, so they crawl with the world during hitstop; `ImpactPost` takes the feedback delta (real time, `0` while paused), so a 1–3 frame impact frame lasts 1–3 frames. The two deltas are defined in `unity-gameplay-systems/references/game-feel.md`.

---

## 2. Anti-"Spinning Circle" Topology Diversity Matrix

Models default to horizontal glowing rings and spherical particle clouds. Enforce structural silhouette diversity across an ability kit or enemy roster by assigning each effect a distinct geometric family from this matrix:

| Topology Family | Structural Silhouette | Best Game Uses | Signature Layer Stack |
| --- | --- | --- | --- |
| **Linear Rail / Corridor** | Long ground lane + collimated lance + chevron accelerator gates | Railguns, sniper beams, dash lanes, piercers | `VfxGeometry.Beam` core + `BeamHelix` wrap + `MuzzleRing` crescents + scorched lane strip |
| **Angular Cone / Wedge (45°–75°)** | Sweeping volumetric fan anchored at emitter | Flamethrowers, dragon breath, shotgun blasts, shock cones | `ConeShell` + layered crescent fire/plasma ribbons + depth-softened smoke puffs + drifting ember glints |
| **90° Orthogonal Cage / Grid** | Hard-edged rectilinear pillars, scan planes, wireframe prisms | Sci-fi traps, cyber hacks, stasis cells, shield walls | Sharp box/frame meshes drawn with `Graphics.RenderMeshInstanced` + scrolling scanline shader + `ScanGlitch` impact frame |
| **Spline-Growth Organic Tendrils** | Rising/snaking tapered tubes with thorns or leaves | Roots, corruption, lightning-vines, tentacle snares | Tapered tube mesh revealed along `U` (shader cutoff, or a growing `SubMeshDescriptor.indexCount`) + instanced petal/thorn burst + ground crack |
| **Catenary Chains / Tethers** | Sagging physical links binding caster/anchor to target | Grappling hooks, soul shackles, energy tethers, tow beams | Instanced chain links sampled along a sagging catenary curve + tension flash at lock |
| **Cresting Fluid Wave & Crown** | Sweeping asymmetric curl crest + upward splash crown | Water/lava/acid surges, tsunami slams, slime bursts | Custom bent-wave mesh + 2-phase flowmap foam + radial splash crown + foam rings |
| **Flocking / Murmuration Swarm** | 40–180 coherent instanced bodies orbiting or diving in streams | Homing missiles, insect/bird flocks, blade storms, nanites | One `Graphics.RenderMeshInstanced` batch (folded origami/darts/blades) + curled Boid/spline paths + ribbon wisps |
| **Sculpted Architectural Drop** | Monolithic geometric form descending vertically onto target | Meteor/anvil slams, guillotine blades, orbital strikes, turrets | High-contrast hero VFX mesh + vertical descent trail + radial dust/debris ring + fracture cracks |
| **Curved Refractive Wall / Dome** | Asymmetric faceted shield or cupped hemisphere with glowing base seam | Forcefields, time bubbles, ward barriers, cloak fields | `EnergyDome` / curved panel mesh + `VfxContactRim` floor seam + Fresnel rim + `ImpactPost.SetBubble` lens warp |
| **Gravitational Singularity** | Dark absorbing center + warped accretion disc + infalling debris | Black holes, void rifts, emp implosions, vortex pulls | Pitch-black core + bright photon ring + orbiting instanced `DebrisChunk`s + `ImpactPost.SetBlackHole` lensing |
| **Zigzag Fault-Line Rupture** | Jagged segmented ground fissure + erupting magma/shard slabs | Earthquakes, tectonic slams, mine chains, ice spikes | Multi-segment jagged path + raised beveled basalt/crystal slabs + `ImpactPost.SetHeatHaze` shimmer |
| **Stepped Fractal Arcs** | 24fps crisp camera-facing lightning bolts jumping between nodes | Chain lightning, tesla coils, plasma overloads, short-circuits | `VfxLightningStrip` per arc + node sparks + stepped chromatic pulse |

### Which Tool Builds Each Layer

| Tool | Use it for | Avoid it for |
| --- | --- | --- |
| **Kit meshes + kit shaders** (code-first) | Authored silhouettes that must scrub, pause and replay exactly: ribbons, shells, beams, ground discs, sigils, lightning, trails, and parametric bursts drawn with `Graphics.RenderMeshInstanced`. | Thousands of independent particles with collisions or per-particle physics. |
| **`ParticleSystem`** (CPU, runs on every target including low-end mobile) | Ambient and secondary layers where exact per-frame reproducibility matters less: embers, dust, sparks with collision, sub-emitters, looping environment FX. Give it the kit's `SoftParticle` or `Glint` material in Billboard render mode. | Hero silhouettes; anything a visual baseline must match exactly unless it is seeded and stepped by hand (section 5). |
| **VFX Graph** (GPU) | Tens of thousands of particles on targets with compute shader support (desktop, console, high-end mobile). | WebGL and low-end mobile, which lack compute support; small bursts that a mesh and a shader already carry. |

Start with the kit for the 3–5 layers that carry the read. Add a `ParticleSystem` for a secondary layer when its modules save real work. Reach for VFX Graph only when the count needs the GPU and every target supports it.

---

## 3. URP HDR Colour, Opaque Depth, Selective Bloom, and the Optical Post Pass

URP supplies what a hand-built pipeline has to assemble: an HDR colour buffer, an opaque depth texture that transparent shaders can read, and Bloom through the Volume framework. The kit adds no render targets and no depth pre-pass. It needs four settings to be on, and each one fails quietly when it is off:

1. **HDR off** clamps colour at `1.0` before Bloom runs, so hot cores never clear a threshold above `1` and nothing blooms selectively.
2. **Depth Texture off** leaves `_CameraDepthTexture` unbound: smoke, domes, and beams cut the floor in hard straight lines and contact rims vanish.
3. **Bloom threshold under `1`** blooms every lit surface and washes out the frame.
4. **Tonemapping `None`** clips HDR highlights to flat white instead of rolling them off.

### Required Settings

| Where | Setting | Value |
| --- | --- | --- |
| URP Asset → Quality | HDR (`supportsHDR`) | On. `Camera.allowHDR` stays on. |
| URP Asset → Rendering | Depth Texture (`supportsCameraDepthTexture`) | On, or per camera with `UniversalAdditionalCameraData.requiresDepthTexture`. |
| Universal Renderer Data | Depth Texture Mode (`copyDepthMode`) | `AfterOpaques` or `ForcePrepass`. `AfterTransparents` copies depth too late for transparent VFX to read. |
| URP Asset → Quality | Anti Aliasing (`msaaSampleCount`) | `4` on desktop, off on mobile. |
| Camera | Post Processing (`renderPostProcessing`) | On. |
| Camera | Stop NaNs (`stopNaN`) | On for desktop as a safety net; it does not replace the shader guards. |
| Global Volume → Bloom | `threshold` | `1.05–1.1` (the value is in gamma space). Lit surfaces stay crisp; only HDR cores bloom. |
| Global Volume → Bloom | `intensity` | `0.25–0.45` at rest, up to about `0.55` on a climax peak. |
| Global Volume → Bloom | `scatter` | `0.5–0.6`: a tight halo, not fog. The default `0.7` is already loose. |
| Global Volume → Tonemapping | `mode` | `Neutral` or `ACES`. |
| Universal Renderer Data | Renderer Features | `ImpactPostFeature`, added once. |

The depth texture holds opaque geometry only. Kit shaders are transparent with `ZWrite Off`, so they never appear in it and need no layer split or visibility toggling; opaque debris and shards do write depth, and soft particles fade against them like any other solid.

### Wiring It From Code

```csharp
using GameSkills.Vfx;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed class VfxPipeline : MonoBehaviour
{
    [SerializeField] Camera m_Camera;

    VolumeProfile m_Profile;
    Bloom m_Bloom;

    void Awake()
    {
        UniversalAdditionalCameraData cameraData = m_Camera.GetUniversalAdditionalCameraData();
        cameraData.renderPostProcessing = true;
        cameraData.requiresDepthTexture = true;
        cameraData.stopNaN = true;

        m_Profile = ScriptableObject.CreateInstance<VolumeProfile>();
        m_Bloom = m_Profile.Add<Bloom>();
        m_Bloom.threshold.Override(1.06f);   // above 1: only HDR pixels bloom
        m_Bloom.intensity.Override(0.32f);
        m_Bloom.scatter.Override(0.55f);     // tight halo
        m_Profile.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);

        Volume volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = m_Profile;

        // Tells the kit's shaders whether _CameraDepthTexture exists for this camera.
        VfxMaterials.SyncSceneDepth(m_Camera);
    }

    /// <summary>Call once per frame with the feedback delta (0 while paused) and the climax amount (0 to 1).</summary>
    public void Tick(float feedbackDelta, float climax)
    {
        ImpactPost.Tick(feedbackDelta);
        m_Bloom.intensity.value = Mathf.Lerp(0.32f, 0.55f, climax);
    }

    void OnDestroy()
    {
        ImpactPost.Reset();
        CoreUtils.Destroy(m_Profile);
    }
}
```

HDR is a URP Asset setting, so set it in the asset rather than at runtime. Add `ImpactPostFeature` to the renderer in the Inspector (Add Renderer Feature), or run `Tools/GameSkills/Vfx/Install Impact Post Feature`, which adds it to every renderer of the active URP Asset.

### Frame Order

1. Opaque geometry, then URP copies depth into `_CameraDepthTexture`.
2. Transparent queue: every kit shader. Order layers within an effect with `Material.renderQueue` offsets or `Renderer.sortingOrder`: dark backing first, additive cores last.
3. URP post-processing: Bloom on the HDR buffer, then tonemapping.
4. `ImpactPostFeature` at `RenderPassEvent.AfterRenderingPostProcessing`, on the tonemapped image: one copy of the camera colour, one full-screen draw. While `ImpactPost.IsActive` is false it enqueues nothing.
5. Final blit and Screen Space - Overlay UI, which stays undistorted. A Screen Space - Camera canvas is part of the image and is distorted with it.

URP owns target allocation, so there is no resize code: the feature reads the camera's scaled size every frame, and render scale and window changes need no handling. In a camera stack only the last camera applies the pass.

---

## 4. Mobile & Low-End Tiering

Degrade gracefully without rewriting shaders. Give each quality level its own URP Asset (`QualitySettings.renderPipeline`) and call `VfxMaterials.SyncSceneDepth(camera)` after switching:

| Quality Tier | Render Scale | Depth Texture | MSAA | Bloom | `ImpactPostFeature` |
| --- | --- | --- | --- | --- | --- |
| **Desktop / High** | `1.0` | On (`_VfxHasDepth = 1`) | `4` | On (`threshold 1.06`, High Quality Filtering on) | `quality = Full` (shockwave, heat haze, lensing, impact frames) |
| **Mobile / Mid** | `0.8–0.9` | Off (`_VfxHasDepth = 0`: no fade, no rim) | Off | On (`downscale` Quarter, fewer `maxIterations`) | `quality = Lite` (shockwave, chromatic punch, wash, flash) |
| **Low-End Fallback** | `0.7–0.8` | Off | Off | Off, with HDR off | `SetActive(false)`; a brief UI flash for heavy impacts |

Also cut on lower tiers: layer count per effect (drop glints and secondary ribbons first), instance counts, pooled lights (section 4 of `vfx-geometry-and-motion.md`), and the size of the baked textures (`ProceduralVfxTextures.Bake(seed, mobile: true)`).

---

## 5. Deterministic Testing & Reduced-Motion Contract

Every VFX system in a game verified with `unity-qa-release` honours the `IGameTestHooks` the game registers through `GameSkills.Evidence.GameTestHooks.Register(...)`:
- **`Seed(int)`**: derive every VFX generator from the seed (`new VfxRandom(VfxRandom.Combine(seed, effectId))` for trajectories, lightning, and shard layouts). Never `UnityEngine.Random`; gameplay randomness stays on `Game.Core.SeededRandom`. For a `ParticleSystem`, turn off `useAutoRandomSeed` and set `randomSeed` before it plays.
- **`SetPausedForScreenshot(true)`**: set `VfxClock.Paused` and stop calling `ImpactPost.Tick`; effect age freezes at once while rendering continues, so a paused capture is a crisp mid-climax frame. `Pause()` any `ParticleSystem`.
- **`SetReducedMotion(true)`**: set `ImpactPost.ReducedMotion`, which removes impact frames and chromatic aberration and softens the flash and the shockwave. Cut heavy camera shake in the game. Keep readable 3D shapes, telegraphs, and colour washes.
- **`SetState(name)`**: expose representative combat states (for example `vfx-anticipation`, `vfx-climax`, `vfx-aftermath`). The coroutine seeds, triggers the effect, calls `VfxClock.Scrub(t)` and `ImpactPost.SetTime(t)`, updates once, and finishes when the frame is ready, so baselines assert both silhouettes and post-pass integration.
- **`GetDiagnostics()`**: report active effects, lit pooled lights, and `ImpactPost.IsActive`, so a test can assert that nothing is left running after an effect ends.

`python3 <unity-qa-release-skill-dir>/scripts/unity_project.py capture --project . --manifest artifacts/evidence.json` writes the screenshots, the frame's `renderCounters` (`drawCalls`, `batches`, `setPassCalls`, `triangles`, `vertices`), and the `renderBudget` rows that compare them with the tier's limits; compare a peak-combat state against idle to hold the budget. A capture draws Screen Space - Overlay canvases through the camera, so the optical post pass also bends the HUD in the picture; in the game an overlay canvas is drawn after it.
