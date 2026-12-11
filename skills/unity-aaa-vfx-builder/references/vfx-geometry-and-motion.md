# AAA VFX Geometry, Dynamic Trails, Character Coupling & Audio Sync

Procedural VFX geometry, zero-allocation dynamic motion strips, bone-anchored anticipation VFX, character reactions, and timeline-synced SFX. Ready-to-use builders live in `<this-skill-dir>/assets/vfx-kit/VfxGeometry.cs`.

---

## 1. Parametric VFX Geometry Primitives

Build VFX meshes with UVs aligned to motion flow (`U` = along length/angle, `V` = across width/radius) so every shader scrolls cleanly without distortion. Each `VfxGeometry` builder returns a `Mesh` the caller owns: build it once at init, share it between instances, destroy it on teardown. Unity is Y-up with `+Z` forward; ground shapes lie in the XZ plane and directional shapes run along `+Z`.

| Builder | UV Layout | Best Uses |
| --- | --- | --- |
| **`PolarRing(inner, outer, ..., cupHeight)`** — polar ring / cupped disc | `U = angle [0..1]` (seamless), `V = radius [0..1]` | Ground telegraphs, swirling vortices, shockwave rings, blast scorches, launch pads. Slight quadratic `cupHeight` lifts edges off uneven terrain. |
| **`ArcRibbon(in ArcRibbonOptions)`** — tapered banking arc ribbon | `U = arc length [0..1]`, `V = width [0..1]` | Melee sword slashes, spiral energy arcs, projectile wakes, drift streaks. Taper width at head/tail (`WidthTaper`) and bank/twist along `U` (`BankAngle`, `BankTwist`) for calligraphic 3D volume. |
| **`MuzzleRing(radius, width, arcAngle)`** — muzzle crescent ring | Perpendicular to `+Z` with conical forward flare | Gun/cannon/staff muzzle blasts, thruster shock diamonds, speed-boost rings. |
| **`EnergyDome(radius)`** — open cupola | `U = azimuth [0..1]`, `V = base→apex [0..1]` | Forcefields, stasis bubbles, barrier domes. Subtle bell-flare at the base creates a strong contact read with `VfxContactRim`. |
| **`Beam(length, radiusStart, radiusEnd)` + `BeamHelix(length, radius, turns, width)`** | `U = along +Z [0..1]` | Lasers, railguns, healing tethers, tractor beams. Pair a hot core cylinder with 1–2 additive twisting helix ribbons so the beam reads 3D from any angle. |
| **`ConeShell(length, angleDegrees)`** — open cone, apex at the origin | `U = along +Z [0..1]`, `V = around [0..1]` | Breath, blast, and shock cones. Keep the full angle between 45° and 75°. |
| **`Shard()` / `DebrisChunk()`** — flat-shaded facets | Unwelded vertices, one normal per face | Ice prisons, shattered shields, rock eruptions, orbiting chunks. Vertices are split per face so facets stay razor-sharp; never smooth them. |
| **`Quad(width, height)`** | `U`, `V` across the quad; faces `-Z` | SDF sigils and reticles, billboards, ground cards. |

`VfxGeometry.CreateRenderer(name, mesh, material, parent)` makes a `MeshRenderer` with shadows, probes, and motion vectors off. The static meshes stay readable, so they also work as a `ParticleSystemRenderer` mesh.

---

## 2. Dynamic Camera-Facing Strips (Zero Allocation)

A static cylinder reads thin from most angles and `LineRenderer` rebuilds its mesh on the CPU with no control over the vertex layout. The kit's strips (`VfxStripMesh`) hold one `NativeArray` of vertices allocated at construction and one `Mesh` marked dynamic (`Mesh.MarkDynamic`); each update writes two vertices per spine point, oriented perpendicular to `(segmentTangent × toCamera)`, and uploads with `Mesh.SetVertexBufferData`. Nothing is allocated per frame. Vertices are in world space, so the strip's GameObject stays at the identity transform, and bounds are recomputed on every update so the strip is never culled against stale ones. `Dispose()` each strip on teardown.

### A. 24fps Stepped Fractal Lightning Strip — `VfxLightningStrip`
- `LightningOptions.SteppedSeed(baseSeed, effectTime, 24)` quantizes effect time into the RNG seed — authentic crunchy animation snap without jittering at 120Hz, and the same bolt on every replay.
- `Update(start, end, cameraPosition, options)` displaces interior spine points perpendicular to the `(start → end)` basis under a sine envelope `sin(u * PI)`, so endpoints stay locked onto sockets/targets, and tapers `WidthStart → WidthEnd`.
- It returns `false` with the strip collapsed when the ends coincide; disable the renderer then to save the draw call.

### B. Ring-Buffer Weapon / Hand / Thruster Ribbon Trail — `VfxRibbonTrail`
- A fixed circular buffer of `N` (typically `16–32`) world-space positions, sampled every `SampleInterval` seconds of effect time. Trail length is a duration, not a frame count, so it looks the same at 30 and 144 fps and shortens by itself when the anchor stops.
- `Push(headPosition, cameraPosition, effectDelta, headWidth)` each frame. A delta of `0` (pause, screenshot) keeps the trail frozen and still turns it to the camera.
- `Reset(origin)` on spawn, teleport, respawn, and whenever `VfxClock.Jumped` is set, so trails never stretch across the arena.
- Width tapers from head to tail in the mesh; fade alpha along `uv.x` in the shader (`_HeadFade` / `_TailFade` on `GameSkills/Vfx/EnergyRibbon`).

---

## 3. Instanced Burst & Inward Suction Particles

Draw each particle family (camera-facing star-glint quads or faceted shards) with one `Graphics.RenderMeshInstanced` call instead of hundreds of GameObjects:

- **Pre-allocate** a `Matrix4x4[]` (or `NativeArray<Matrix4x4>`) and the per-particle deterministic parameters (`seedAngle`, `radius`, `speed`, `phaseOffset`, `scale`, `spin`) once, from a `VfxRandom` seeded per effect.
- **Inward Suction (Anticipation Beat)**: map local cycle `p = frac(t * rate + phaseOffset)` so particles spiral *inward* from outer radius `R` toward the emitter socket by `(1 - p)^1.6`, scaling up as they converge and vanishing cleanly at the core.
- **Outward Burst (Impact Beat)**: evaluate ballistic arcs parametrically (`pos = origin + dir * speed * age + 0.5 * gravity * age * age`) with ground bounce clamping (`y = max(0.05, y)`) and squash-stretch along velocity.
- **Billboards**: build each matrix with `Matrix4x4.TRS(position, camera.transform.rotation * spin, scale)`. Write live particles to the front of the array and pass the live count as `instanceCount`; a zero-scale matrix hides a slot that must stay in place.
- Build the `RenderParams` once (`new RenderParams(material)` with shadows off), set `worldBounds` to cover the burst, and keep `Material.enableInstancing` on (the `Glint` and `SoftParticle` factories set it). Instances of a family share one material, so fade the family with `_Opacity` and vary instances through scale and rotation.

A `ParticleSystem` is the better tool when a layer needs collision, sub-emitters, or more variety than a parametric formula gives. Hand it the kit's `SoftParticle` or `Glint` material in Billboard render mode (for Mesh render mode, turn off the renderer's `enableGPUInstancing`; the kit shaders do not implement particle instancing). To keep it deterministic, turn off `useAutoRandomSeed`, set `randomSeed`, and either let it run on scaled time or step it yourself with `Simulate`.

---

## 4. Character & Socket Coupling (Bone-Anchored Anticipation)

Standalone world VFX floating in front of a rigid character feels disconnected. Couple effects directly to the actor:

### Multi-Layer Socket Anticipation Pattern (Hands / Muzzles / Thrusters / Blades)
Sockets are `Transform`s: a humanoid bone from `Animator.GetBoneTransform(HumanBodyBones.RightHand)`, or a named child placed at the muzzle or blade tip in the prefab. Read their positions in `LateUpdate`, after the `Animator` has posed the skeleton; a position read in `Update` is one frame old and the effect trails the hand. For casting hands, charging cannons, or primed melee weapons, combine up to 6 lightweight layers:

1. **Displaced Fresnel Plasma Core** (a small sphere or `DebrisChunk` per socket with vertex ripple + Fresnel/void shader).
2. **Rotating Procedural SDF Sigil / Reticle** (`VfxMaterials.SdfSigil` on a `Quad`, billboarded or laid on the palm/muzzle plane, matched to the ability's style).
3. **Sweeping Socket Trails** (`VfxRibbonTrail` following hand/blade/wingtip motion during wind-up).
4. **Inter-Socket Arc** (for dual-hand/twin-emitter casts: one `VfxLightningStrip` or `BeamHelix` bridging the left and right sockets while they are within charge range).
5. **Inward Suction Motes** (32–64 instanced star glints spiraling into the socket).
6. **Release Star-Flare + Pooled Socket `Light`** (snaps bright on the release frame, decays smoothly to `0`).

### Pooled Lights
Create the VFX point lights once (`LightType.Point`, `LightShadows.None`), keep them in a pool, and drive `Light.intensity` from the effect's intensity curve. Disable the `Light` component when its intensity reaches `0`, so a resting light costs nothing and cannot leak into idle states. Every lit object takes at most `maxAdditionalLightsCount` additional lights (URP Asset), which is why the pool stays at three or fewer. On mobile, replace the light with an additive floor card.

### Reactive Character Lighting & Secondary Motion
- **Reactive Fresnel Rim**: set a rim colour and strength property on caster and target materials, synced to the active ability's primary HDR colour — it seats characters into bright VFX illumination without adding lights. Return it to `0` in the aftermath.
- **Secondary Motion / Cloth Wind Gust**: expose a simple scalar/vector `windImpulse` from active VFX (`anticipation` = gentle inward pull, `climax` = sharp radial blast wave) to drive cape/hair/antenna springs, or `Cloth.externalAcceleration` on a `Cloth` component.
- **Hit Reaction Alignment**: keep target recoil/knockback/stasis tilt aligned with the impact vector. Bone axes differ between rigs, so anchor to a socket `Transform` whose axes you control rather than assuming a bone's forward (see `unity-3d-generator/references/unity-integration.md` for rig and avatar import).

---

## 5. VFX ↔ Audio Synchronization

Pair with `unity-audio-generator` using explicit timeline cue markers instead of guessing delays with coroutine waits or `Invoke`:

```csharp
[Serializable]
public struct VfxCue
{
    public string Id;
    public float At;          // seconds from effect start
    public float Volume;
    public float PitchJitter;
}

// Once per frame, after clock.Advance(dt). m_Crossed is a List<VfxCue> the effect keeps.
int count = VfxCues.CollectCrossed(m_Cues, clock.Previous, clock.Time, m_Crossed);
for (int i = 0; i < count; i++) audio.Play(m_Crossed[i]);
```
- A cue fires when `prevTime < cue.At && currTime >= cue.At` (one-shot crossing test). `VfxTimeline.Entered(beat, prev, curr)` and `Punched(prev, curr)` are the same test for beat boundaries and the climax frame.
- `CollectCrossed` returns nothing when time stood still, ran backwards, or jumped more than `0.25s`, so pause and scrubbing never fire or stack cues. When `VfxClock.Jumped` is set, also stop the effect's active one-shots.
- Play through the game's pooled `AudioSource`s (`PlayOneShot`, with `pitch` varied by `PitchJitter` from the seeded RNG), and match `unity-gameplay-systems/references/game-feel.md` for ducking and pitch during hitstop or slow-motion beats.
