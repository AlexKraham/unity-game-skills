# AAA VFX Shaders, Procedural Texture Atlas, and Optical Post-Pass

Battle-tested HLSL for URP and startup-baked `Texture2D` recipes. Implementations of every pattern below live in `<this-skill-dir>/assets/vfx-kit/` (`ProceduralVfxTextures.cs`, `VfxMaterials.cs`, `ImpactPostFeature.cs`, and `Shaders/`).

---

## 1. HDR NaN-Safety Rules (Mandatory for All Custom Shaders)

In an HDR colour buffer with URP Bloom, **a single `NaN` or `Inf` fragment spreads through the bloom mip chain and blacks out a large part of the screen**. Enforce these four rules in every VFX shader; `Shaders/VfxCommon.hlsl` has a helper for each:

1. **Guard every `pow()` (including `pow(x, 2.0)`):** `pow(x, y)` is undefined whenever `x < 0.0` (or `x == 0.0 && y <= 0.0`), and platforms differ on what they return. Use `x * x` for squares and `VfxSafePow(x, y)` (`pow(max(1e-4, x), y)`) for every other exponent, e.g. `VfxSafePow(1.0 - ndotv, 2.2)`.
2. **Guard every `normalize()`:** a vector that can collapse to zero goes through `VfxSafeNormalize(v)`, which returns zero instead of `NaN`. Guard `atan2(0, 0)` the same way (`VfxAngle`).
3. **Guard every division and `smoothstep(e0, e1, x)`:** never divide by a property or radius without `VfxSafeRcp(denom)` (`1 / max(denom, 1e-4)`); keep `e0 < e1` in `smoothstep`, or use `VfxSmoothBand`.
4. **Clamp HDR output ceilings:** keep peak emissive multipliers bounded (`<= 4.0–6.0`) so bloom halos stay crisp instead of blowing out into solid white rectangles. End every fragment shader with `VfxFinalColor(col)`, which clamps to `[0, VFX_HDR_CEILING]`.

The camera's Stop NaNs option replaces bad pixels before Bloom, at the cost of a full-screen pass. Turn it on for desktop as a net; it does not excuse an unguarded shader, and mobile tiers usually run without it.

### Shader Skeleton

Every kit shader follows this shape. Copy it for a new effect:

```hlsl
Shader "Game/Vfx/MyEffect"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("Noise Atlas", 2D) = "gray" {}
        [HDR] _ColorHot ("Hot Colour", Color) = (1, 1, 1, 1)
        _HdrBoost ("HDR Boost", Range(0, 6)) = 2
        _Opacity ("Opacity", Range(0, 1)) = 1
        _EffectTime ("Effect Time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }
            Blend SrcAlpha One, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex VfxVert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Assets/GameSkills/Vfx/Shaders/VfxCommon.hlsl"

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            // Every property in one CBUFFER keeps the shader SRP Batcher compatible.
            CBUFFER_START(UnityPerMaterial)
                float4 _ColorHot;
                float _HdrBoost;
                float _Opacity;
                float _EffectTime;
            CBUFFER_END

            half4 Frag(VfxVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float energy = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, input.uv + float2(_EffectTime, 0.0)).r;
                float3 col = _ColorHot.rgb * _HdrBoost * energy;
                return half4(VfxFinalColor(col), saturate(energy * _Opacity));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
```

- `VfxVert` fills `VfxVaryings`: `uv`, `normalWS`, `viewDirWS`, `eyeDepth`, vertex `color`.
- Time comes from `_EffectTime`, set from a `VfxClock`. Never read `_Time` in a VFX shader: it keeps running through pause and hitstop.
- Per-material properties set with `Material.SetFloat` keep the SRP Batcher path. A `MaterialPropertyBlock` on a renderer drops that renderer out of the batcher, so give each live effect instance its own material instance, or share one material where instances animate together.
- Choose variants with `#pragma multi_compile_local_fragment` rather than `shader_feature` when materials are made in code: the build strips `shader_feature` variants that no material asset uses.
- Materials made in code are not referenced by any asset. Keep their shaders in the build with a serialized `Shader` field passed to the `VfxMaterials` factories, or by adding them to Always Included Shaders.

---

## 2. Shared Startup-Baked Procedural Texture Atlas (Zero Import Cost)

Bake four compact, seamless textures **once** at startup with `ProceduralVfxTextures.Bake(seed)` and share them across every ability/effect (`4` textures total, `< 1.5 MB` GPU memory). The returned `VfxTextureSet` owns them; `Dispose()` it on teardown.

| Texture | Resolution | Channel Packing | Primary Uses |
| --- | --- | --- | --- |
| **4-Channel VFX Noise Atlas** `Noise` (`TextureWrapMode.Repeat`) | `320×320` (desktop) / `256×256` (mobile) | **R**: domain-warped organic FBM<br>**G**: 4:1 anisotropic painterly streaks<br>**B**: 8:1 crisp calligraphy shreds<br>**A**: seamless Voronoi caustic ridges | Ground vortices, slash ribbons, domes, plasma dissolution, ice/magma cracks, shield energy. |
| **2D Curl-Noise Flowmap** `Flowmap` (`Repeat`) | `256×256` | **RG**: divergence-free velocity `(dPsi/dy, -dPsi/dx)` mapped to `[0..1]`<br>**B**: curl magnitude<br>**A**: fine eddy scalar | 2-phase ping-pong UV advection — organic swirling fluid/smoke/fire motion with **zero rigid scrolling or loop pop**. |
| **Stylized Smoke Puff** `SmokePuff` (`Clamp`) | `256×256` | **R**: directional top-lit shading<br>**G**: coarse billow FBM<br>**B**: fine erosion mask<br>**A**: soft silhouette shape | Cel-shaded dust bursts, explosions, steam, shockwave clouds. |
| **4-Point Star Glint** `StarGlint` (`Clamp`) | `128×128` | **RGBA**: incandescent core + concave 4-point cross needles + radial fade | Sparks, embers, frost motes, hit sparkles, nebula dust — no square sprite edges. |

All four are `TextureFormat.RGBA32`, linear (they are data, not colour), mipmapped and trilinear, written through `GetPixelData<Color32>` and uploaded once with `Apply(true, true)`, which also frees the CPU copy. The bake uses its own seeded hash, never `UnityEngine.Random`, so the same seed gives the same texels on every platform.

### Seamless Periodic Noise Guarantee
Standard value noise leaves visible UV seams on polar rings, cylinders, and hemispherical domes. Always wrap lattice coordinates modulo period `(px, py)` at every octave (`((fx % px) + px) % px`, doubling `px, py` per octave) so every texture tiles invisibly across `U ∈ [0, 1]` and `V ∈ [0, 1]`. When a shader scrolls or repeats a seamless texture around a closed shape, keep the repeat count along the closed axis an integer.

---

## 3. Core HLSL Building Blocks

All of these are in `Shaders/VfxCommon.hlsl`.

### A. Depth-Softened Particles & Glowing Scene-Intersection Contact Rims

URP's opaque depth texture is bound as `_CameraDepthTexture` before transparents draw (`DeclareDepthTexture.hlsl`). Sample it to both **soften hard plane intersections** (smoke/beams meeting floors) and **paint luminous contact rims** (shields/domes/beams cutting through terrain or characters):

```hlsl
// 1 when the camera has a depth texture. Global, set by VfxMaterials.SetSceneDepthAvailable / SyncSceneDepth.
float _VfxHasDepth;

// World-unit distance between this fragment and the opaque scene behind it.
float VfxSceneDepthDiff(float4 positionCS, float eyeDepth)
{
    if (_VfxHasDepth < 0.5)
        return 99.0; // graceful fallback when the depth texture is off

    float2 screenUV = GetNormalizedScreenSpaceUV(positionCS);
    float rawDepth = SampleSceneDepth(screenUV);
    float sceneEyeDepth = IsPerspectiveProjection()
        ? LinearEyeDepth(rawDepth, _ZBufferParams)
        : LinearDepthToEyeDepth(rawDepth);
    return max(0.0, sceneEyeDepth - eyeDepth);
}

// Usage 1 — soft smoke / billboard fade near solid surfaces:
// float diff = VfxSceneDepthDiff(input.positionCS, input.eyeDepth);
// alpha *= VfxDepthFade(diff, _SoftRange);

// Usage 2 — glowing intersection rim on shields / domes / forcefields:
// float rim = VfxContactRim(diff, _ContactWidth);
// col += _ColorHot.rgb * rim * 2.2;
```

`eyeDepth` is the fragment's view-space distance, computed in `VfxVert` as `-TransformWorldToView(positionWS).z`. Both helpers work in world units, so `_SoftRange` and `_ContactWidth` are distances a designer can reason about. The reversed-Z and orthographic cases are handled by the URP functions; do not linearise depth by hand.

### B. 2-Phase Curl-Flowmap Advection (Zero Looping Pop)

Advects noise UVs continuously along the curl velocity field while crossfading two half-cycle phases so the distortion never stretches to infinity or snaps on reset:

```hlsl
float2 flowVec = VfxDecodeFlow(SAMPLE_TEXTURE2D(_FlowTex, sampler_FlowTex, flowUV), _FlowStrength);
float4 advected = VfxSampleFlowAdvected(TEXTURE2D_ARGS(_NoiseTex, sampler_NoiseTex), baseUV, flowVec, _EffectTime * 0.65);

// Inside VfxSampleFlowAdvected:
// float phase0 = frac(flowTime);
// float phase1 = frac(flowTime + 0.5);
// float crossfade = abs(phase0 * 2.0 - 1.0); // triangle wave: the phase about to reset has no weight
// return lerp(sample(baseUV + flowVec * phase0), sample(baseUV + flowVec * phase1), crossfade);
```

### C. 4-Stop Stylized Color Ramp + Hot Dissolve Erosion

Avoid single-color monochrome glow. Map normalized energy (`0 → 1`) through **dark backing → saturated mid → bright inner → incandescent HDR core**, and push a crisp glowing edge right along the `_Dissolve` erosion threshold:

```hlsl
float3 hot = _ColorHot.rgb * _HdrBoost;

// Soft-to-sharp stylized erosion
float mask = VfxErodeMask(energy, _Dissolve, 0.14);
float erodeEdge = VfxErodeEdge(energy, _Dissolve);

float3 col = VfxRamp4(energy, _ColorOuter.rgb, _ColorMid.rgb, _ColorInner.rgb, hot);
col += hot * erodeEdge * 0.9; // hot burning edge as the effect dissolves
return half4(VfxFinalColor(col), saturate(mask * _Opacity));
```

`VfxRamp3` is the three-stop version for ribbons and beams. Raise `_Dissolve` from `0` to `1` through the aftermath beat instead of fading `_Opacity` alone: the effect burns away along its own noise rather than turning into a ghost.

### D. Procedural SDF Emitter Sigils & Targeting Reticles (Zero Textures)

Render razor-sharp geometric circles, hex rings, clockwork dials, runes, waveforms, dark-core void coronas, or 90° cyber reticles on a single camera-facing or ground-aligned quad using signed distance functions:

```hlsl
float VfxSdPolygon(float2 p, float r, float n)
{
    float angle = VfxAngle(p);
    float segment = 6.2831853 / n;
    return cos(floor(0.5 + angle / segment) * segment - angle) * length(p) - r;
}

// Sharp anti-aliased glowing line from any SDF distance d:
float VfxGlowLine(float d, float sharpness)
{
    float x = d * sharpness;
    return exp(-(x * x));
}
```
Notice `x * x` instead of `pow(abs(d), 2.0)` — faster and immune to `pow(0.0, ...)` NaNs. `line`, `point`, and `sample` are reserved words in HLSL; name locals something else. `Shaders/VfxSdfSigil.shader` ships six styles (`VfxSigilStyle`: `HexRing`, `Astrolabe`, `ArcaneStar`, `Waveform`, `VoidCorona`, `CyberReticle`).

### Shipped Shaders

| Shader | Factory | Draws |
| --- | --- | --- |
| `GameSkills/Vfx/SoftParticle` | `VfxMaterials.SoftParticle(smokePuff)` | Two-tone top-lit smoke with depth fade and dissolve; vertex colour tints and fades. |
| `GameSkills/Vfx/Glint` | `VfxMaterials.Glint(starGlint)` | Additive HDR star sprite for sparks, embers, motes. |
| `GameSkills/Vfx/EnergyShell` | `VfxMaterials.EnergyShell(noise)` | Dome or wall: Fresnel rim, scrolling caustics, depth contact rim, dissolve. |
| `GameSkills/Vfx/EnergyRibbon` | `VfxMaterials.EnergyRibbon(noise)` | Slash, trail, lightning, helix: scrolling streaks, head/tail fade, 3-stop ramp. |
| `GameSkills/Vfx/Beam` | `VfxMaterials.Beam(noise)` | Beam core: view-facing hot line, scrolling energy, contact rim at the hit point. |
| `GameSkills/Vfx/GroundVortex` | `VfxMaterials.GroundVortex(noise, flowmap)` | Polar disc: swirl, flowmap advection (`_VFX_FLOWMAP`), 4-stop ramp, serrated rim, dissolve. |
| `GameSkills/Vfx/SdfSigil` | `VfxMaterials.SdfSigil(style)` | Texture-free sigil or reticle on a quad. |

Shared property ids are in `VfxProps` (`EffectTime`, `Opacity`, `Dissolve`, `HdrBoost`, the colour stops). `VfxMaterials.SetBlend(material, VfxBlend.Additive | VfxBlend.Alpha)` switches blending on the shaders that expose `_SrcBlend` / `_DstBlend`.

---

## 4. Unified Optical `ImpactPostFeature` (Single Pass, Dormant Fast-Path)

All full-screen event-driven optical VFX share **one** `ScriptableRendererFeature` that runs after URP post-processing, on the tonemapped image. It is written against the Unity 6 RenderGraph API (`RecordRenderGraph`): one blit of the camera colour into a temporary texture, one full-screen draw back with `Shaders/ImpactPost.shader`. While `ImpactPost.IsActive` is false the feature enqueues no pass, so calm gameplay pays nothing.

The game talks to the static `ImpactPost` class; one-shots are pure functions of the effect time advanced by `ImpactPost.Tick(feedbackDelta)` (real time, `0` while paused):

| Optical Mode | Trigger | Best Game Uses | Math Core |
| --- | --- | --- | --- |
| **Radial Shockwave Refraction** | `ImpactPost.Shockwave(worldPos, strength, duration)` | Explosions, boss slams, ability detonations, sonic booms | Expanding Gaussian ring band (`exp(-((r - waveR)/0.065)^2)`) offsetting `uv` along the radial direction + brief chromatic ring fringe. |
| **Localized Thermal Heat-Haze** | `ImpactPost.SetHeatHaze(worldPos, amount)` (sustained; set `0` to end) | Magma craters, jet exhaust, flamethrowers, burn zones | Radial Gaussian mask (`exp(-r*r*5.2)`) modulating rising sinusoidal UV shimmer. |
| **Spherical Bubble Refraction** | `ImpactPost.SetBubble(worldPos, distort, screenRadius)` (sustained) | Forcefields, stasis domes, water/ice shields | Smooth sine-squared radial lens profile warping background UVs inward at dome edges. |
| **Einstein-Ring Gravitational Lensing** | `ImpactPost.SetBlackHole(worldPos, mass, screenRadius)` (sustained) | Black holes, void implosions, gravity grenades | Inverse-distance deflection outside the Schwarzschild radius + pitch-black event horizon + bright photon-ring rim. |
| **Chromatic Punch, Flash, Colour Wash** | `ImpactPost.ChromaticPunch(amount, duration)`, `Flash(worldPos, amount, duration)`, `ColorWash(colorA, colorB, amount, duration)` | Hit confirms, pickups, damage taken, phase shifts | Radial RGB split that decays on a cubic ease; Gaussian flash around the target; two-colour diagonal tint. |
| **1–3 Frame Bespoke Impact Frame** | `ImpactPost.ImpactFrame(mode, duration, angle)` | Critical hits, ultimates, parries, boss phase transitions | High-contrast duotone luminance inversion + radial speed lines + mode-specific motif (`ClockworkDial`, `SlashCut`, `EclipseCorona`, `CrystalFracture`, `ScanGlitch`). Suppressed while `ImpactPost.ReducedMotion` is set. |

`ImpactPost.SetPalette(colorA, colorB)` sets the two colours the flash, photon ring, and impact frames share. `ImpactPost.Reset()` parks every channel; call it when an effect is cancelled, the run restarts, or the scene unloads, so no distortion is left on screen. `ImpactPostFeature.quality = Lite` compiles out heat haze, bubble, lensing, and impact frames for mid-tier mobile.

### Projecting World Targets to Screen
Triggers take a world position. The feature projects it for each camera it renders, so the refraction tracks the explosion or dome from any angle and in split-screen:

```csharp
Vector3 viewport = camera.WorldToViewportPoint(targetWorld); // (0,0) bottom left, (1,1) top right
if (viewport.z > 0f) targetUV = new Vector2(viewport.x, viewport.y);
```
When `viewport.z <= 0` the target is behind the camera and the projection mirrors, so the feature drops the target-centred channels (shockwave, flash, heat haze, bubble, lensing) for that camera instead of drawing them inverted. For a moving source, call `ImpactPost.SetTarget(worldPos)` each frame while a sustained field is on.
