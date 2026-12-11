# Authoring Recipes — Models, World, Render

Concrete recipes for building premium game art in Unity 6 with URP: what to model, how to lay the graphics code out, and how to set up the pipeline behind it. API names were checked against Unity 6000.5 and URP 17.5; confirm one that looks unfamiliar in the project's own editor version.

## Contents

- Modeling principles
- Minimum premium asset pass
- Hero vehicle / hero character / obstacle families / rewards / world prop kit
- Procedural geometry techniques
- Graphics architecture and factory contract
- URP asset, camera, lighting, shadows
- Fog, background, post-processing

## Modeling principles

- Silhouette first. A model should be recognizable as a dark shape before materials or glow.
- Combine primitive bases with authored geometry: extrusions, bevels, curves, tubes, lathes, custom meshes, decals, trim, instanced micro-detail.
- Asymmetry and functional parts: hinges, fins, vents, handles, rails, brackets, sensors, cables, panels, bolts.
- Detail goes where the camera looks — player-facing surfaces, not hidden undersides.
- State variants come from material swaps, animated child parts, emissive strips, and VFX sockets.
- Collision proxy stays separate from the detailed visual hierarchy.
- Shared meshes/materials and instancing for repeated bolts, panels, lights, windows, spikes, rocks, rail segments.
- Name important child objects: `CockpitGlass`, `LeftEngine`, `HazardTeeth`, `PickupCore`, `CollisionProxy`.

## Minimum premium asset pass

A game asking for premium/AAA/showcase quality needs a design-derived asset pass:

- Its focal subject at actual camera scale, with the state cues the core loop needs. This may be a player model, a table and cue, or a set of puzzle pieces.
- Distinct forms and telegraphs for gameplay roles that players must distinguish. A wave game may need several enemies; pool does not need enemies at all.
- Authored interactables and feedback for the actions that exist, without inventing pickups or reward systems to satisfy a quota.
- A reusable world kit sized to the level plan, with enough variation to avoid accidental repetition at the playable camera distance.
- A coherent material kit appropriate to the art direction: trim, decals, smoothness variation, or emissive masks where they serve the design.
- Collision proxies where needed and render diagnostics for the integrated scene.

Prove one representative playable scene before expanding the kit. The recipes below are options for their genres, not a required shopping list for every game.

## Hero vehicle

Runners, racers, hovercraft, spaceships, drones, arcade vehicles.

- Core hull: an extruded outline or a custom tapered `Mesh`.
- Nose: wedge, intake, sensor strip, bumper, or blade.
- Cockpit: glass dome from sphere/lathe segments, beveled capsule, or faceted canopy.
- Engines: cylinders/cones/tubes with nozzle rings, inner emissive discs, heat fins, trail sockets.
- Wings/fins: extruded triangular or curved plates with bevel and trim lines.
- Undercarriage: skids, landing pads, rail clamps, suspension arms, thruster pods.
- Decals: panel lines, numeric marks, faction glyph, hazard ticks, bolts.
- State cues: boost flares, shield shell, damage scorch, pickup glow, overheat red.
- Collision proxy: one `CapsuleCollider`/`BoxCollider`/`SphereCollider` set matching the gameplay footprint.

A box with two cylinders and a glow is a placeholder, not a hero.

## Hero character

Arena fighters, brawlers, platformers, stylized third-person.

- Body mass: torso, pelvis, head/helmet, limbs from tapered capsules and cylinders at custom scales.
- Rig illusion: separate shoulders, elbows, knees, wrists, ankles, belt, backpack, armor plates.
- Identity: visor, mask, hair or helmet crest, color-blocked silhouette, weapon or tool.
- Animation-ready pivots: parent limbs under named joint transforms even when animation is procedural.
- Material zones: skin, fabric, armor, metal, glass, emissive accents.
- State cues: hit flash material, shield ring, attack trail socket, stamina/charge glow.
- Collision proxy: a `CapsuleCollider` or `CharacterController` independent of mesh detail.

Stacked spheres with no costume, joints, or silhouette is a placeholder.

## Obstacle and enemy families

Distinct gameplay reads, each with a unique silhouette, a danger material cue, a telegraph visible from distance, an animation or state change, a collision proxy, and low-cost repeated detail:

- Low barrier: ground-hugging slab, spikes, rails, caution panels, animated warning light.
- Gate/arch: overhead frame, side posts, pulsing pass/avoid lane, moving shutters.
- Moving hazard: rotating arm, sweeper beam, drone, crusher, sliding block, orbiting mines.
- Trap/zone: laser grid, electric puddle, collapsing tile, gravity well, proximity mine.
- Enemy: body core, sensor/head, weapon, shield, locomotion or hover base, attack telegraph.

Recolored cubes and cones are one variant, not a family.

## Rewards and interactables

Readable and desirable while the player is moving.

- Token: outer ring, inner core, value icon, shimmer cards, collect burst socket.
- Shard: faceted crystal, metal bracket, orbiting chips, emissive seam.
- Capsule: glass shell, suspended item, end caps, rotating label strip.
- Power-up: icon silhouette matched to its effect; color and shape differ from score pickups.
- Objective item: larger scale, unique motion, UI echo, stronger lighting and VFX.

For moving collectibles, useful states are idle (rotation, pulse, bob), attract (when attraction is a real mechanic), and collect (vanish, burst, score trail, HUD update). Other interactables use their own transitions, such as aim/contact/settle for a ball or hover/place/upgrade for a tower.

## World prop kit

Modular, instanceable, recombinable:

- Track/road: lane plates, seams, arrows, side rails, guard segments, repair panels.
- Arena: boundary rings, floor tiles, spawn pads, cover blocks, goal markers.
- City/sci-fi: window strips, antennas, rooftop units, bridge trusses, pylons, billboards.
- Nature: rocks from custom faceted meshes, cliffs, roots, crystals, grass cards.
- Industrial: pipes, vents, cables, tanks, crates, gantries, lights, warning signs.
- Space/air: debris panels, satellites, buoys, asteroid chunks, parallax dust.

Layer it: near props create speed and scale, mid props define the playable corridor, far props create depth without stealing draw calls. Build the world as play / near / mid / far / motion layers, and keep every layer clear of threats and the next decision.

## Procedural geometry techniques

Unity has no extrude, lathe, or tube classes; each is a short `Mesh` builder.

| Technique | Use for | In Unity |
| --- | --- | --- |
| Extrude an outline | panels, fins, wings, badges, glyphs, signs | two triangulated caps plus side quads; duplicate rim vertices so cap and side normals stay split |
| Revolve a profile | capsules, domes, engines, pipes, turret bases | one ring of vertices per profile point (sample below) |
| Sweep a ring along a path | cables, rails, conduits, curved weapons | one ring per path sample, turned to the path tangent; `LineRenderer`/`TrailRenderer` for thin lines and trails |
| Custom `Mesh` | tapered hulls, rocks, shards, wedges, low-poly terrain | `SetVertices`, `SetTriangles`, `RecalculateNormals`, `RecalculateBounds` |
| Flat shape | decals, flat icons, trim strips, hazard markers | a quad or triangulated outline just off the surface, or a URP Decal Projector (needs the Decal renderer feature) |
| Instanced repeats | windows, bolts, lane markers, debris, grass, lights | renderers sharing one mesh and material, or `Graphics.RenderMeshInstanced` |
| LOD | hero/background variants, dense prop reductions | `LODGroup` |

```csharp
using System.Collections.Generic;
using UnityEngine;

public static class ProceduralMeshes
{
    // Revolves a profile (x = radius, y = height, listed bottom to top) around the Y axis.
    public static Mesh Lathe(IReadOnlyList<Vector2> profile, int segments = 24)
    {
        int rings = profile.Count;
        int columns = segments + 1; // repeat the seam column so UVs wrap
        var vertices = new List<Vector3>(rings * columns);
        var uvs = new List<Vector2>(rings * columns);
        var triangles = new List<int>((rings - 1) * segments * 6);

        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < columns; s++)
            {
                float t = (float)s / segments;
                float angle = t * Mathf.PI * 2f;
                vertices.Add(new Vector3(Mathf.Cos(angle) * profile[r].x, profile[r].y, Mathf.Sin(angle) * profile[r].x));
                uvs.Add(new Vector2(t, (float)r / (rings - 1)));
            }
        }

        for (int r = 0; r < rings - 1; r++)
        {
            for (int s = 0; s < segments; s++)
            {
                int a = r * columns + s;
                int b = a + columns;
                triangles.Add(a); triangles.Add(b); triangles.Add(a + 1); // clockwise seen from outside
                triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
            }
        }

        var mesh = new Mesh { name = "Lathe" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
```

Unity's front faces wind clockwise. `RecalculateNormals` smooths across shared vertices only, so duplicate vertices wherever an edge should stay hard. Call `RecalculateTangents` when the material uses a normal map, and set `mesh.indexFormat = IndexFormat.UInt32` before going past 65,535 vertices. Build each mesh once and share it; a mesh built per spawn is a leak unless it is destroyed.

Composing primitives: `GameObject.CreatePrimitive` adds a collider to every part. Destroy it on visual parts, or create each primitive once, keep its `sharedMesh`, and build parts as `MeshFilter` + `MeshRenderer` children. ProBuilder is an option when a person will edit a blockout in the editor; do not add the package just to build meshes from code. Imported and generated models go through the importer as `unity-3d-generator/references/unity-integration.md` describes and are wrapped in a prefab the game owns.

When real bevel geometry is too expensive, fake it: duplicate thin trim meshes, edge strips, or slightly offset darker panels.

Use smoothness/metallic contrast rather than hue contrast alone; emissive for authored signals rather than whole objects; glass and clear coat sparingly on hero details; a darker contact material under important objects; decals to imply scale and function; UI icon shapes reused as world decals for cohesion.

## Graphics architecture

Keep these concepts separate even when a small project puts several in one file: materials, authored geometry, repeated props, effects, render settings, diagnostics. The starter ships `GameMaterials`, `ProceduralMeshes`, and `Arena` (camera, light, volume, floor) in this layout; one placement to grow into as the art does:

```text
Assets/Game/Core/        MaterialLibrary.cs  ProceduralMeshes.cs  ProceduralTextures.cs
Assets/Game/Entities/    HeroFactory.cs  ObstacleFactory.cs  RewardFactory.cs  WorldPropKit.cs
Assets/Game/Systems/     LightingRig.cs  RenderSetup.cs  VfxSystem.cs  QualityDiagnostics.cs
Assets/Art/Materials/    template materials (.mat), shaders, the volume profile
Assets/Art/Models/<asset>/   imported model, extracted textures, prefab
Assets/Art/Textures/     trim sheets, decals, noise
```

Factories return the hierarchy plus metadata:

```csharp
using UnityEngine;

public sealed class ModelParts
{
    public GameObject Root;       // visual hierarchy with named children and sockets
    public Collider Collision;    // primitive proxy, never the visual mesh
    public LODGroup Lod;          // null when the model has one level
    public Bounds LocalBounds;
    public int Meshes, Materials, Triangles;
}
```

Imported GLB/FBX models are wrapped in a prefab that exposes the same parts plus its `Animator`. Generation API calls never appear in game runtime code.

Kits: in a scene built from code, a kit piece is a factory method, or one inactive template object cloned with `Object.Instantiate`. When a person will place pieces in the editor, bake the factories to prefab assets from an editor script (`PrefabUtility.SaveAsPrefabAsset`), saving each procedural mesh as an asset first (`AssetDatabase.CreateAsset`); a prefab cannot keep a mesh that exists only in memory.

Material library, as assets or from code:

- Keep one template material asset per shader setup (opaque Lit, emissive Lit, transparent Lit, each custom shader) under `Assets/Art/Materials/`, referenced by a serialized field so it ships in the build, and make role variants with `new Material(template)` plus `SetColor`/`SetFloat`.
- `Shader.Find("Universal Render Pipeline/Lit")` plus `EnableKeyword` works in the editor and can fail in a build: Unity only ships shaders and keyword variants that some asset in the build uses. A material that renders in Play mode and turns pink or loses its emission in a player has hit this.
- Transparent Lit is not one property. The material inspector writes the surface type, blend factors, depth write, a keyword, and the render queue together; author transparent templates in the editor and clone them.
- Per-object variation: prefer a few shared materials per role. `renderer.sharedMaterial` assigns without copying; `renderer.material` clones the material for that renderer, and the clone must be destroyed with the object. Both stay SRP Batcher compatible, because the batcher groups by shader variant, not by material.
- A `MaterialPropertyBlock` on a renderer takes it out of the SRP Batcher. Use one for a short-lived state on a few objects (hit flash, dissolve), or with a shader that declares instanced properties and is drawn with GPU instancing; not as the way to tint a whole kit.

Procedural texture and decal kit — `Texture2D` built in code (`SetPixels32`, then `Apply`), generated images, or thin offset meshes for panel lines and hatches, trim sheets and edge bands, window strips and city light grids, hazard stripes and arrows and lane glyphs, scratches and wear and scorch. Set filter mode, mipmaps, wrap mode, sRGB versus linear data, and anisotropic level deliberately; avoid unique full-size textures for tiny repeated marks.

## URP asset and camera

- Linear color space (Player Settings); the HDR emission and bloom values in these recipes assume it.
- On the URP asset: `HDR` on, so emission above 1 survives until post-processing; `Anti Aliasing (MSAA)` 4x on desktop, 2x or off on mobile; `SRP Batcher` on; `Depth Texture` and `Opaque Texture` only when a shader or effect samples them, since each costs a copy per camera.
- On the camera: `camera.allowHDR = true` and `camera.GetUniversalAdditionalCameraData().renderPostProcessing = true`. A camera created from code has post-processing off.
- Tone mapping is a `Tonemapping` override on a global `Volume`, chosen deliberately: ACES suits cinematic stylized scenes; Neutral or none can read better for bright arcade games. URP has no auto-exposure; set `ColorAdjustments` post exposure against active gameplay, not a static title view.
- Resolution: `Render Scale` on the URP asset replaces a pixel-ratio cap. Start at 1.0 on desktop and around 0.8 on phones, then profile.
- Values written to the URP asset from Play-mode code stay on the asset in the editor. Set them on the asset, one asset per quality tier (`technical-art.md`).
- Camera keeps the next decision visible — player, immediate threat or reward, and route — with foreground speed elements, playable midground, and background scale cues. Check mobile framing separately; narrow layouts usually need different offsets.

## Lighting and shadows

A small readable stack: key (defines form), fill (keeps gameplay objects legible), rim/back (separates player and hazards from background), practical/emissive (beacons, engines, pickups, arena markers), and contact shadows or blobs (grounding).

```csharp
using UnityEngine;
using UnityEngine.Rendering;

public static class LightingRig
{
    public static Light Build(Transform parent)
    {
        var key = AddDirectional(parent, "KeyLight", new Vector3(50f, -30f, 0f), new Color(1f, 0.96f, 0.88f), 1.3f);
        key.shadows = LightShadows.Soft;
        RenderSettings.sun = key;

        // Rim: no shadows, aimed back toward the camera side.
        AddDirectional(parent, "RimLight", new Vector3(20f, 150f, 0f), new Color(0.55f, 0.7f, 1f), 0.5f);

        // Fill: ambient colors work without baked lighting data.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.45f, 0.55f, 0.7f);
        RenderSettings.ambientEquatorColor = new Color(0.35f, 0.36f, 0.4f);
        RenderSettings.ambientGroundColor = new Color(0.16f, 0.14f, 0.13f);
        return key;
    }

    static Light AddDirectional(Transform parent, string name, Vector3 euler, Color color, float intensity)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.rotation = Quaternion.Euler(euler);
        var light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = color;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        return light;
    }
}
```

- URP's main light is `RenderSettings.sun` when one is set, otherwise the brightest directional light; every other light is an additional light. In the Forward path an object is lit by at most the asset's `Per Object Limit` of them (maximum 8), and a camera sees at most 256 on desktop, 32 on mobile. Forward+ removes the per-object limit. Prefer baked-looking emissive cues, light cards, and small unlit decals over many unmeasured dynamic lights.
- Reflections: metals and glossy surfaces need something to reflect. Render one reflection probe after the scene is built (`shader-cookbook.md`), and turn on `Probe Blending` and `Box Projection` on the URP asset only when several probes meet inside the play space.
- Baked versus realtime: lightmaps, light probes, and occlusion culling come from an editor bake over a saved scene with static objects. A scene built from code at startup has none of that, so it runs on a realtime key light, ambient colors, and a startup reflection probe. Move a level to a baked scene when it is authored as scene assets and the lighting cost calls for it.
- Real shadows go to hero, major hazards, and large world anchors; set `shadowCastingMode` to `ShadowCastingMode.Off` on small props. On the URP asset, fit `Max Distance` to the playable depth (a shorter distance sharpens the same shadow map), use 1–2 cascades on mobile and up to 4 on desktop, and tune `Depth Bias` and `Normal Bias` against acne and peter-panning. Use cheap contact discs or transparent planes for pickups and hovering objects.

## Fog, background, post

Fog reveals depth and mood; it does not stand in for an empty world. Set it through `RenderSettings` (`fog`, `fogMode`, `fogColor`, and `fogStartDistance`/`fogEndDistance` for linear or `fogDensity` for exponential); URP Lit and the cookbook's shaders apply it. Layer background silhouettes at varied scales and heights, add parallax for motion-heavy games, and keep hazards and rewards readable against fog values. The sky is `RenderSettings.skybox`: a gradient skybox material for stylized scenes, a generated plate for photographic ones.

Post is a finishing pass on one global `Volume`: bloom on authored emissive elements only, subtle vignette, low-intensity film grain, chromatic aberration only for brief event-driven impacts, and geometry trails in preference to motion blur. Compare screenshots with post on and off, and profile the cost — concrete Volume settings are in `shader-cookbook.md`.

When performance drops, cut post and shadow cost first, then cull/LOD/instance, then reduce asset density where it is least visible.
