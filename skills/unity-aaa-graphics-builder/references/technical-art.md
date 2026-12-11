# Technical Art For Unity Games

Readable authored detail that survives active gameplay, mobile viewports, and URP budgets — not maximum detail.

## Render budget starting points

Starting contracts, not universal limits. Measure on the target game; document every deliberate overrun as a tradeoff. The project tool's `capture` command reports one frame's `drawCalls`, `batches`, `setPassCalls`, `triangles`, and `vertices` in the report's `renderCounters` block, and compares the first three budget rows below with the tier's limits (`desktop`, `mobile`) in its `renderBudget` block.

| Metric (worst active-play view) | Desktop | Mobile |
| --- | --- | --- |
| Draw calls (`drawCalls`) | <= 300 | <= 150 |
| SetPass calls (`setPassCalls`) | <= 100 | <= 50 |
| Triangles (`triangles`) | <= 750k | <= 300k |
| Batches (`batches`) | report it: it counts static, dynamic, and instanced batches only, so it is 0 while the SRP Batcher draws everything and rises when instancing or static batching takes draws over | same |
| Texture memory (est., from the profiler) | <= 256 MB | <= 128 MB |
| Shadow-casting lights | <= 2 | 1 |
| Main light shadow resolution | <= 2048 | <= 1024 |
| Shadow cascades | <= 4 | 1-2 |
| Render scale | 1.0 | 0.75-1.0 |
| Volume overrides beyond tone mapping | <= 2 | 0-1 |

Where to spend: SetPass calls rise with every distinct shader variant and render state, so a kit built on one or two shaders is cheap even with many materials; draw calls go to instanced or mesh-merged repeats; triangles go to silhouettes near the camera, with LOD or impostors behind; real shadows go to hero objects and grounding anchors, with blob/contact meshes for small repeated props (cheap contact-shadow recipe in `shader-cookbook.md`). Shadow casters are drawn again for every cascade, so they count against draw calls and triangles.

Report actual diagnostics after a graphics pass: draw calls, SetPass calls, batches, triangles, texture memory, Volume overrides, shadow settings, render scale, and the bottleneck. Frame time and memory profiling belong to `unity-debug-profiler`.

## Material kit

Named shared roles, reused across every mesh that plays the same part — not one-off colors:

`bodyPrimary` (dominant shell) · `bodySecondary` (panel contrast) · `trim` (rails, bevels, edge highlights) · `hazard` (danger, damage, warning stripes) · `reward` (collectibles) · `shieldBoost` (shield/boost/status) · `glass` (cockpit, lens, visor) · `emissiveSignal` (authored glow strips, status lights) · `groundContact` (dark matte, shadow receivers) · `decalDark` / `decalLight` (panel lines, scratches, numbers).

UI signal colors and world signal colors come from the same set.

URP Lit for most surfaces; Simple Lit for far props and the mobile tier where PBR reflections do not read; Complex Lit selectively for clear coat on hero details. One shader across a kit keeps SetPass calls flat.

Custom shader work earns its place through state readability (shield ripple, heat, cloak, damage pulse), surface identity (water, forcefield, hologram, energy core), cheap procedural variation replacing textures, or separating player/threat/reward from background. Use the proven values and HLSL patterns in `shader-cookbook.md` rather than improvising.

## VFX

Event-driven, tied to gameplay state, pooled, with meshes and materials reused. For multi-phase combat/ability/spell/weapon/explosion VFX, depth-softened particles, flowmap shaders, dynamic trails/lightning, and optical impact post-passes, load `unity-aaa-vfx-builder` (which also defines peak transparent-overdraw and dynamic-light VFX budgets).

Baseline gameplay state cues:

- Pickup: ring contraction, shard burst, score trail, brief HUD echo.
- Hit/fail: impact ring, debris, damage flash, hit pause, camera impulse.
- Boost/speed: engine trail, lane streaks, FOV ease, side streaks, audio pitch.
- Near miss/combo: side spark, line snap, badge pulse, streak counter.
- Shield: refractive shell, rim pulse, absorbed-impact ripple, material swap.
- Spawn/despawn: anticipation pulse, telegraph, dissolve or scale snap.

Each effect should point at the player, a threat, a reward, or an impact, and clear the collision volume, the HUD, and the next decision. Heavy shake, strobing impact frames, and flashes need a reduced-motion fallback.

Threats read differently from rewards by shape and motion, not only hue; interactables separate from background by silhouette, value, and material. Anything conveyed by color alone needs a shape, icon, or motion backup.

## Batching, instancing, LOD, culling

Unity has four ways to draw repeats cheaply. Pick per case and confirm with the capture counts.

- **SRP Batcher** (`SRP Batcher` on the URP asset, on by default). Draws renderers that share a shader variant with one pass setup, even across different materials. It needs a shader that keeps its material properties in a `UnityPerMaterial` buffer (URP Lit, Simple Lit, Unlit, and the cookbook skeletons do) and a renderer without a `MaterialPropertyBlock`. This is the default path for kits made of ordinary renderers.
- **GPU instancing.** For a renderer the SRP Batcher can draw, the batcher wins and the material's `Enable GPU Instancing` box changes nothing. Use instancing on purpose, for dense repeats that need no GameObject each (grass cards, debris, lane markers, city lights, stars, crowd cards): `Graphics.RenderMeshInstanced` with a material whose `enableInstancing` is true.
- **GPU Resident Drawer** (`GPU Resident Drawer` on the URP asset set to Instanced Drawing). Instances ordinary mesh renderers for you. It needs the Forward+ or Deferred+ rendering path and `BatchRendererGroup Variants` set to Keep All in the Graphics settings. A desktop-tier option for scenes with thousands of renderers.
- **Mesh merging and static batching.** For static pieces that share a material, merge them once with `Mesh.CombineMeshes`, or call `StaticBatchingUtility.Combine(root)` after a code-built level is placed. Both fix the pieces in place and need readable meshes; static batching stores a copy of every piece. Keep either only when `drawCalls` falls in the capture.

```csharp
using UnityEngine;
using UnityEngine.Rendering;

public sealed class InstancedProps : MonoBehaviour
{
    [SerializeField] Mesh mesh;
    [SerializeField] Material material; // Enable GPU Instancing must be on

    Matrix4x4[] matrices = new Matrix4x4[0];
    RenderParams renderParams;

    public void SetInstances(Matrix4x4[] localToWorld, Bounds worldBounds)
    {
        matrices = localToWorld;
        renderParams = new RenderParams(material)
        {
            worldBounds = worldBounds, // culled as one box, not per instance
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = true,
        };
    }

    void Update()
    {
        if (matrices.Length > 0)
            Graphics.RenderMeshInstanced(renderParams, mesh, 0, matrices);
    }
}
```

- Fill the matrix array when the layout changes, not every frame; the draw call itself repeats each frame.
- Split a large field into chunks by area, each with its own tight `worldBounds`, so off-screen chunks are culled.
- URP Lit has no per-instance properties: every instance in a call shares the material's values. Per-instance color needs a shader with instanced properties, or a few materials.
- Different materials or constantly changing transforms erase the win — instancing is not free.
- Collision stays separate from instanced visual detail.

LOD earns its place when an object spans large distance ranges, when the silhouette only matters near camera, or when an imported model is heavier than a background role needs. Use a `LODGroup`: `SetLODs` with one `LOD` per level (screen-relative height threshold plus that level's renderers), then `RecalculateBounds`. Leave gaps between thresholds so transitions do not pop, or set `fadeMode` to `LODFadeMode.CrossFade` with `LOD Cross Fade` on in the URP asset (URP Lit supports it; the cookbook skeleton does not). Scale all thresholds per tier with `QualitySettings.lodBias`. Check transitions under gameplay camera motion rather than static orbit.

Culling: frustum culling is automatic, per renderer. Occlusion culling is baked in the editor over a saved scene with static occluders, so a scene built from code at startup has none; there, bound the view with the camera's far clip plane and `Camera.layerCullDistances` for small props, and let the level layout hide what the camera should not pay for.

## Quality tiers, textures, shader variants

- **Tiers.** Give each tier its own URP asset and assign it to a Quality level (`QualitySettings.renderPipeline`), so `desktop` and `mobile` captures measure what each ships. Mobile starting point: HDR on with `HDR Precision` 32 bits when bloom is used and off otherwise, MSAA 2x or off, one shadow cascade at 1024, a low `Per Object Limit`, soft shadows off, `Depth Texture` and `Opaque Texture` off unless an effect samples them.
- **Texture size.** Set `maxTextureSize` on the importer from how large the texture appears on screen at gameplay distance. A 4K source rarely needs more than 1024 at runtime; trim sheets and small decals need less. Keep mipmaps on for world textures and off for UI.
- **Compression.** Leave `textureCompression` on Compressed: Unity then picks the platform's standard format, ASTC on Android and iOS. Use a per-platform override (`TextureImporterPlatformSettings` with `overridden`, `maxTextureSize`, and an ASTC `format` such as `TextureImporterFormat.ASTC_6x6`) to trade size against quality: 4x4 for normal maps and UI that show blocking, 6x6 as the default, 8x8 for backgrounds.
- **Shader variants.** Every keyword a shader declares multiplies its variants, which costs build time, memory, and first-use hitches. Turn off URP asset features no tier uses (additional light shadows, light cookies, reflection probe blending, mixed lighting): with `Strip Unused Variants` on in the Graphics settings, the variants for disabled features are not built. `Strip Unused Post Processing Variants` strips by the `VolumeProfile` assets in the project, so a profile built only in code needs a matching profile asset before that option is turned on. In custom shaders use `shader_feature` for per-material options and `multi_compile` only for keywords the pipeline sets.

## Imported and generated asset cleanup

Import settings, scale, pivot, rigs, clips, and the intake checklist are in `unity-3d-generator/references/unity-integration.md`; follow it for every imported GLB/FBX hero asset. For the graphics pass, also: confirm the active-play silhouette; simplify excessive materials and textures, since each material on a model is another draw; add a `LODGroup` or a decimated variant when the model is reused many times; and check PBR readability under the game's own lighting rather than the import preview.

API keys and temporary download URLs stay out of game code and out of checked-in files.

## Surface detail

Reusable systems beat one-off geometry: code-generated or painted trim sheets for panel lines, markings, arrows and numbers; thin offset decal meshes for hazard marks, faction symbols, lane glyphs, scuffs; shared small noise/wear textures instead of unique full-size images; procedural UV-independent detail for repeated hard-surface props.

Surface detail reinforces scale, function, faction, route, or state.
