# Shader And Material Cookbook

Concrete material, shader, and post-processing recipes. Use with `technical-art.md` (budgets, when shader work is justified) and `authoring-recipes.md` (URP asset, lighting, fog, post).

Targets Unity 6 with URP 17; shader includes come from `Packages/com.unity.render-pipelines.universal/ShaderLibrary/`. Names were checked against URP 17.5 source. Every entry lists **When**, **Cost** (draw calls / fill rate / variants), and **Read** (the rule: effects clarify gameplay, never hide missing geometry). For multi-phase combat/ability VFX, depth-softened particles, flowmap atlases, and optical impact post-passes, use `unity-aaa-vfx-builder`.

> **HDR NaN-safety rule:** With HDR on and a `Bloom` override active, one `NaN` pixel spreads through the bloom downsample chain into a large black or flickering block. In HLSL, `pow(x, y)` is undefined whenever `x < 0`, even for `pow(x, 2.0)`. Use `x * x` for squares, `pow(max(0.0001, x), p)` for fractional powers, and `SafeNormalize(v)` on vectors that can collapse to zero. The camera's `Stop NaNs` option (`UniversalAdditionalCameraData.stopNaN`) hides the symptom at the cost of a full-screen pass; fix the shader instead.

## Prerequisite: HDR And Environment Reflections

Metals and glossy dielectrics read as flat gray without an environment to reflect, and emission cannot exceed 1 without an HDR target. Set both up once before PBR materials: `HDR` on in the URP asset, `camera.allowHDR = true`, and one reflection probe rendered from the finished scene.

```csharp
using UnityEngine;
using UnityEngine.Rendering;

public static class EnvironmentReflection
{
    // Call after the large forms of the scene exist. Call probe.RenderProbe() again after a major layout change.
    public static ReflectionProbe Build(Vector3 center, Vector3 size)
    {
        var probe = new GameObject("EnvironmentProbe").AddComponent<ReflectionProbe>();
        probe.transform.position = center;
        probe.size = size; // cover the play space
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
        probe.resolution = 128;
        probe.hdr = true;
        probe.RenderProbe();
        return probe;
    }
}
```

Needed by any scene with metal, ceramic, glass, or clear coat. Cost is one cubemap render of the scene at startup, near-zero per frame; it lights support surfaces so hero emissive/trim still wins attention. Realtime probes render only when `Realtime Reflection Probes` is on for the active Quality level. A baked scene uses baked probes instead. Scale all reflections with `RenderSettings.reflectionIntensity`, or one probe's with `ReflectionProbe.intensity`.

## PBR Material Recipes

Copy the values; tune `_BaseColor` to the palette. URP Lit takes `_Smoothness`, which is `1 - roughness`. Use `Universal Render Pipeline/Lit` unless a feature only `Universal Render Pipeline/Complex Lit` has (clear coat) is visible during play. URP has no sheen or transmission lobes and no per-material reflection strength.

| Role | Shader | `_Metallic` | `_Smoothness` | Notes |
| --- | --- | --- | --- | --- |
| Painted metal (car body, ship hull panel) | Complex Lit | 0.0 | 0.5 | clear coat on, `_ClearCoatMask` 0.9, `_ClearCoatSmoothness` 0.85: paint under a glossy coat |
| Bare brushed metal (raw steel, gun frame) | Lit | 1.0 | 0.6 | needs the reflection probe to look metallic |
| Rubber / tire | Lit | 0.0 | 0.08 | near-black base; turn `Environment Reflections` off on the material |
| Matte plastic (housings, crates) | Lit | 0.0 | 0.38 | muted reflection |
| Glossy ceramic / clean hull | Lit | 0.0 | 0.88 | Complex Lit with full clear coat for a wet-look premium |
| Emissive signal (beacon, pickup core) | Lit | 0.0 | 0.6 | `_BaseColor` near black so only the glow reads; HDR `_EmissionColor` |
| Cloth / fabric | Lit | 0.0 | 0.1 | no sheen in URP: add the fresnel rim below at low strength for the soft edge |

Emission needs the `_EMISSION` keyword as well as the color:

```csharp
using UnityEngine;

public static class MaterialSetup
{
    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    public static void SetEmission(Material material, Color color, float intensity)
    {
        material.EnableKeyword("_EMISSION");
        // URP's material inspector switches _EMISSION off again when this flag still says "emissive is black".
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        material.SetColor(EmissionColor, color * intensity); // above 1 feeds bloom
    }
}
```

Start the intensity around 2-4 and check the result in a capture: only channels that end above the bloom threshold glow. In a build the `_EMISSION` variant exists only if a material asset uses it, so clone an emissive template (`authoring-recipes.md`).

**Read:** separate roles by smoothness/metallic contrast (matte vs glossy, metal vs plastic), not hue alone.

### Glass: real vs fake

URP has no transmission. Refraction means sampling the opaque color texture behind the surface, in a transparent shader built on the unlit skeleton below:

```hlsl
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

// In the fragment function; normalWS is an interpolated world normal, _Refraction about 0.02.
float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
float3 normalVS = TransformWorldToViewNormal(SafeNormalize(input.normalWS), true);
half3 behind = SampleSceneColor(screenUV + normalVS.xy * _Refraction);
```

- **When:** one or two hero surfaces (cockpit canopy, potion vial) at close range. In Shader Graph the same thing is the `Scene Color` node on a transparent graph.
- **Cost:** high. It needs `Opaque Texture` on in the URP asset, which copies the opaque color buffer for every camera each frame, and the surface cannot refract other transparent objects. Never use on repeated/instanced props.
- **Read:** refraction must not smear the hazard behind it into unreadability.

Cheap fake glass is a transparent URP Lit material: Surface Type `Transparent`, Blending Mode `Alpha`, `Preserve Specular Lighting` on, `_BaseColor` alpha about 0.25, `_Smoothness` 0.9. Author it as a material asset and clone it; the surface type is a set of properties, keywords, and a render queue that the inspector writes together.

- **Cost:** one transparent draw call, no extra render target, no depth write. Add the fresnel rim below for a readable edge.

## Choosing The Shader Route

- **URP Lit as it is** covers base color, metallic/smoothness, normal, occlusion, emission, and detail maps, with every pass, lightmaps, probes, and LOD cross-fade handled. Use it until a surface needs behavior it does not have.
- **Shader Graph** (URP Lit or Unlit target) generates every pass and stays SRP Batcher compatible. Prefer it when a person edits shaders in the editor or the project already has graphs. A `.shadergraph` file is a serialized graph, not text to write by hand, so code-first work uses the next route.
- **Hand-written HLSL** gives full control and makes you own the passes. The two skeletons below are the starting files; the recipes after them are edits to the lit one.

Rules that keep hand-written shaders correct and cheap:

- **SRP Batcher:** every material property sits in one `CBUFFER_START(UnityPerMaterial)` block that is identical in all passes; textures and samplers stay outside it. The shader's Inspector states whether it is SRP Batcher compatible.
- **Passes:** a shader with only a forward pass casts no shadow and is missing from the depth prepass. A recipe that moves vertices or discards pixels must do the same in `ShadowCaster` and `DepthOnly`, or the shadow and depth keep the old shape.
- **Animating:** `_Time.y` is seconds and needs no script. State (charge, dissolve progress) is a material property: set it on `renderer.material` for the one object in transition and destroy that instance afterward, or use a `MaterialPropertyBlock` and accept that the renderer leaves the SRP Batcher while it is set.
- **Variants:** a keyword added with `shader_feature` ships only if a material asset in the build enables it.

### Unlit skeleton

Fogged color and texture, nothing else. No `LightMode` tag: URP draws such a pass with the opaque or transparent objects according to the queue.

```hlsl
Shader "Game/Unlit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "Unlit"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fogFactor    : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                color.rgb = MixFog(color.rgb, InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor));
                return color;
            }
            ENDHLSL
        }
    }
}
```

For a transparent variant set `"RenderType" = "Transparent" "Queue" = "Transparent"` and add `Blend SrcAlpha OneMinusSrcAlpha` and `ZWrite Off` to the pass.

### Lit skeleton

URP's PBR lighting (`UniversalFragmentPBR`) on a surface you fill in, with the passes an opaque shadow-casting object needs. `DisplaceOS` and `ClipSurface` are the two hooks every pass calls; the marked line in the forward fragment is the third.

```hlsl
Shader "Game/LitSurface"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Metallic("Metallic", Range(0, 1)) = 0
        _Smoothness("Smoothness", Range(0, 1)) = 0.5
        [HDR] _EmissionColor("Emission", Color) = (0, 0, 0, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Metallic;
            half _Smoothness;
            half4 _EmissionColor;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float2 uv         : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // Hook: object-space vertex motion, shared by every pass.
        float3 DisplaceOS(float3 positionOS)
        {
            return positionOS;
        }

        // Hook: pixel rejection, shared by every pass.
        void ClipSurface(float3 positionOS)
        {
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                half fogFactor    : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionOS = DisplaceOS(input.positionOS.xyz);
                VertexPositionInputs positions = GetVertexPositionInputs(positionOS);
                VertexNormalInputs normals = GetVertexNormalInputs(input.normalOS);

                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = normals.normalWS;
                output.positionOS = positionOS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ClipSurface(input.positionOS);

                half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = base.rgb;
                surface.metallic = _Metallic;
                surface.smoothness = _Smoothness;
                surface.normalTS = half3(0, 0, 1);
                surface.emission = _EmissionColor.rgb;
                surface.occlusion = 1;
                surface.alpha = 1;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = NormalizeNormalPerPixel(input.normalWS);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
            #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            #endif
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                // Hook: change `surface` here. The recipes below add to surface.emission.

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return half4(color.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            // Set by URP while it renders a shadow map.
            float3 _LightDirection;
            float3 _LightPosition;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionOS = DisplaceOS(input.positionOS.xyz);
                float3 positionWS = TransformObjectToWorld(positionOS);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                output.positionOS = positionOS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ClipSurface(input.positionOS);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionOS = DisplaceOS(input.positionOS.xyz);
                output.positionCS = TransformObjectToHClip(positionOS);
                output.positionOS = positionOS;
                return output;
            }

            half Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ClipSurface(input.positionOS);
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
```

What it leaves out, on purpose: lightmaps and light probe volumes (ambient comes from the ambient probe or the object's light probes), a `DepthNormals` pass (add one, modeled on URP's `Shaders/DepthNormalsPass.hlsl`, when the renderer runs SSAO or anything else that reads the camera normals texture), the G-buffer pass the Deferred path needs, per-vertex additional lights, light cookies, rendering layers, LOD cross-fade, XR, and the DOTS instancing variants URP Lit declares through `ShaderLibrary/DOTS.hlsl` (so do not count on the GPU Resident Drawer for these objects). A surface that needs those is a case for URP Lit or Shader Graph.

## Surface Recipes

Each recipe adds properties, the matching `UnityPerMaterial` fields, and code at one of the lit skeleton's hooks.

### (a) Fresnel rim glow

```hlsl
// Properties
[HDR] _RimColor("Rim Color", Color) = (0.2, 0.8, 1, 1)
_RimPower("Rim Power", Range(0.5, 8)) = 3

// UnityPerMaterial
half4 _RimColor;
half _RimPower;

// ForwardLit fragment hook
half rim = 1.0 - saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
surface.emission += _RimColor.rgb * pow(max(0.0001, rim), _RimPower);
```

- **When:** shields, cloak/invuln states, silhouette separation from a busy background. Shader Graph: `Fresnel Effect` times a color into Emission.
- **Cost:** a few ALU ops, no extra passes.
- **Read:** the rim marks a state change; keep base color readable when the rim is off.

### (b) Scrolling emissive panels

```hlsl
// Properties
[HDR] _PanelColor("Panel Color", Color) = (0.1, 0.9, 1, 1)
_PanelSpeed("Panel Speed", Float) = 0.5

// UnityPerMaterial
half4 _PanelColor;
half _PanelSpeed;

// ForwardLit fragment hook
half scroll = frac(input.uv.y * 6.0 - _Time.y * _PanelSpeed);
half band = smoothstep(0.46, 0.5, scroll) * (1.0 - smoothstep(0.5, 0.54, scroll));
surface.emission += _PanelColor.rgb * band;
```

- **When:** energy conduits, reactor walls, loading/charge bars, boost lanes. Shader Graph: `Time` and UV into `Fraction`, two `Smoothstep` nodes, into Emission.
- **Cost:** one `frac` and two `smoothstep`, no textures.
- **Read:** scroll direction/speed should encode state (charging up, draining down); set `_PanelSpeed` from the state, including its sign.

### (c) Wind sway (foliage / flags)

Replace the body of `DisplaceOS`, so the forward, shadow, and depth passes move together. Assumes the model origin at the base, up = +Y.

```hlsl
// Properties
_SwayAmount("Sway Amount", Range(0, 0.3)) = 0.08

// UnityPerMaterial
half _SwayAmount;

// HLSLINCLUDE: replaces DisplaceOS
float3 DisplaceOS(float3 positionOS)
{
    float3 originWS = TransformObjectToWorld(float3(0, 0, 0));
    float phase = originWS.x + originWS.z; // each object or instance sways on its own beat
    float height = max(positionOS.y, 0.0);  // base stays planted, tips move most
    positionOS.x += sin(_Time.y * 1.5 + phase) * _SwayAmount * height;
    positionOS.z += cos(_Time.y * 1.1 + phase) * _SwayAmount * 0.6 * height;
    return positionOS;
}
```

- **When:** grass cards, banners, antennae, kelp — background life, not gameplay geometry. Shader Graph: `Position` (Object) plus a `Time`-driven sine into the Vertex Position block.
- **Cost:** two trig ops per vertex, in three passes; no CPU work per instance.
- **Read:** sway is ambient motion; never move collidable/interactable geometry with it. Do not static-batch or merge swaying meshes: merged vertices lose their own origin and height.

### (d) Dissolve / spawn

Threshold-discard with a glowing edge. Drive `_Dissolve` 0→1 to despawn, 1→0 to spawn. The discard goes in `ClipSurface`, so the shadow dissolves with the object.

```hlsl
// Properties
_Dissolve("Dissolve", Range(0, 1)) = 0
[HDR] _DissolveEdgeColor("Dissolve Edge", Color) = (3, 1.2, 0, 1)

// UnityPerMaterial
half _Dissolve;
half4 _DissolveEdgeColor;

// HLSLINCLUDE: add Hash13 and replace ClipSurface
float Hash13(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

void ClipSurface(float3 positionOS)
{
    clip(Hash13(floor(positionOS * 12.0)) - _Dissolve);
}

// ForwardLit fragment hook
half cell = Hash13(floor(input.positionOS * 12.0));
half edge = 1.0 - smoothstep(_Dissolve, _Dissolve + 0.08, cell);
surface.emission += _DissolveEdgeColor.rgb * edge * step(0.001, _Dissolve);
```

- **When:** enemy death, teleport-in, pickup spawn, object streaming. Shader Graph: `Simple Noise` into Alpha Clip Threshold with Alpha Clipping on, plus a `Smoothstep` edge into Emission.
- **Cost:** one hash and a `clip` (clipping disables early depth rejection; keep it on spawning objects, not the whole scene). Give the dissolving object its own material instance for the transition and return it to the shared material when done.
- **Read:** the edge color/direction telegraphs the event — spawn vs destroy must look different.

## Gradient Sky

Cheaper than a cubemap for stylized scenes: a skybox shader with a top/horizon blend plus a sun disc and halo. Unity draws the skybox behind everything; there is no dome mesh to build.

```hlsl
Shader "Game/GradientSky"
{
    Properties
    {
        _TopColor("Top", Color) = (0.23, 0.44, 0.69, 1)
        _HorizonColor("Horizon", Color) = (0.81, 0.89, 0.96, 1)
        [HDR] _SunColor("Sun", Color) = (1, 0.95, 0.8, 1)
        _SunDirection("Direction To Sun", Vector) = (0.4, 0.28, 0.6, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _HorizonColor;
                half4 _SunColor;
                float4 _SunDirection;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction  : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz; // skybox vertices are view directions
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 direction = SafeNormalize(input.direction);
                float height = saturate(direction.y * 0.5 + 0.5);
                float3 color = lerp(_HorizonColor.rgb, _TopColor.rgb, pow(max(0.0001, height), 0.6));
                float sun = saturate(dot(direction, SafeNormalize(_SunDirection.xyz)));
                color += _SunColor.rgb * (pow(max(0.0001, sun), 800.0) + pow(max(0.0001, sun), 8.0) * 0.25); // disc + halo
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
```

Assign a material using it to `RenderSettings.skybox`, and set `_SunDirection` to `-keyLight.transform.forward` when the key light moves.

- **When:** any stylized outdoor scene without a photographic backdrop.
- **Cost:** one draw call, no cubemap textures, no mips.
- **Read:** the sky renders into the HDR target before post-processing, so it is tone-mapped with the scene and a sun brighter than the bloom threshold blooms; choose that on purpose. Ambient light does not follow a new skybox by itself in a scene built from code: set the trilight ambient colors to match the sky, or keep ambient mode on Skybox and call `DynamicGI.UpdateEnvironment()` after assigning it. Keep horizon value distinct from hazards silhouetted against it.

## Post-Processing Through A Volume

Finishing pass only. URP runs post-processing itself, from the overrides on `Volume` components; there is no pass chain to build or order. Three things must be true for selective bloom: `HDR` on in the URP asset, post-processing on for the camera, and a bloom threshold above 1 so that only HDR-hot pixels pass it.

```csharp
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class RenderSetup
{
    public static Volume Build(Camera camera)
    {
        camera.allowHDR = true;
        camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;

        var volume = new GameObject("GlobalVolume").AddComponent<Volume>();
        volume.isGlobal = true;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        volume.sharedProfile = profile;

        var tonemapping = profile.Add<Tonemapping>();
        tonemapping.mode.Override(TonemappingMode.ACES); // Neutral for bright arcade reads

        var bloom = profile.Add<Bloom>();
        bloom.threshold.Override(1.1f); // above 1: only HDR emission blooms, never white walls or skies
        bloom.intensity.Override(0.6f); // 0.3-1.0
        bloom.scatter.Override(0.5f);   // 0.4-0.65: a tight halo keeps graphic edges crisp

        var vignette = profile.Add<Vignette>();
        vignette.intensity.Override(0.25f);
        vignette.smoothness.Override(0.4f);

        return volume;
    }
}
```

The same profile can be a `VolumeProfile` asset under `Assets/Art/Materials/` assigned to `sharedProfile`; an asset is easier for a person to tune and keeps post-processing variants in builds that strip unused ones (`technical-art.md`).

- **Bloom rule:** selective HDR bloom (threshold above 1) sells authored emissive (HDR `_EmissionColor`) without washing out bright lit surfaces. The threshold is a gamma-space value, so 1.1 is about 1.2 in linear light. Bloom must never replace authored geometry.
- **Exposure and grade:** add `ColorAdjustments` for `postExposure`, contrast, and saturation; keep one global volume so the look is defined in one place. `FilmGrain` at low intensity is the grain option.
- **Vignette & optical VFX:** keep the vignette subtle so the play path stays clear. For radial optical shockwaves, heat-haze, lensing, or 1–3 frame impact flashes, use `unity-aaa-vfx-builder`.
- **Mobile:** an HDR target and bloom's blur chain scale with resolution. Lower `Render Scale` first, then set bloom `downscale` to `BloomDownscaleMode.Quarter` and reduce `maxIterations`; on low-end devices leave the camera's post-processing off and compare screenshots and frame time with post on vs off.

## Cheap Tricks

- **Vertex-color AO** — bake occlusion into the mesh with `mesh.SetColors`, darkening cavities and creases. URP Lit ignores vertex colors; in the lit skeleton add `half4 color : COLOR;` to `Attributes`, pass it through the forward `Varyings`, and multiply `surface.albedo` and `surface.occlusion` by it (Shader Graph: `Vertex Color`). **When:** static props/terrain. **Cost:** one vertex attribute, zero draw calls. **Read:** ground shapes with contact darkness; don't tint gameplay-critical surfaces.
- **Polygon-offset decals** — a coplanar decal mesh drawn with the transparent unlit skeleton plus `Offset -1, -1` in the pass to kill z-fighting. **When:** panel lines, numbers, faction glyphs. **Cost:** +1 draw call each — share one material and atlas so they batch. **Read:** decals imply function/scale, not random surface noise.
- **Fake contact shadow** — a flat quad with a radial-gradient texture on the transparent unlit skeleton, under the object, shadow casting off; scale/fade alpha with height. **When:** hovering or moving props that don't warrant a shadow map. **Cost:** one draw call, no shadow pass. **Read:** anchors floating objects so position reads.
- **Emissive LOD signals** — give the far `LODGroup` level a simpler mesh with the same emissive material, or raise `_EmissionColor` with distance so far pickups/beacons still read; add geometry detail only up close. **When:** dense repeated signals. **Cost:** a mesh or property swap. **Read:** keep the signal color constant across LOD so identity survives the transition.
- **Matcap props** — lighting baked into one texture, sampled by the view-space normal in the unlit skeleton: pass `normalWS` to the fragment, then `float2 matcapUV = TransformWorldToViewNormal(SafeNormalize(input.normalWS), true).xy * 0.5 + 0.5;`. **When:** background/stylized props. **Cost:** the cheapest lit-looking material, one texture. **Read:** matcap ignores scene lights, so never use it where a dynamic light or state glow must show on the surface.
