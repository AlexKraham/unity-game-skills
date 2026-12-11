#ifndef GAMESKILLS_VFX_COMMON_INCLUDED
#define GAMESKILLS_VFX_COMMON_INCLUDED

// Shared building blocks for the GameSkills VFX shaders (URP, transparent, unlit).
// Include after Core.hlsl is available; this file includes it itself.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

// 1 when the rendering camera has URP's opaque depth texture, 0 otherwise. A global, set from C# with
// VfxMaterials.SetSceneDepthAvailable. At 0 every depth helper returns its "no scene nearby" answer.
float _VfxHasDepth;

// Emissive ceiling. Above this, bloom halos turn into solid white blocks.
#define VFX_HDR_CEILING 6.0

// ---------------------------------------------------------------------------------------------------------
// NaN safety. One NaN or Inf fragment in an HDR target spreads through the bloom mip chain.
// ---------------------------------------------------------------------------------------------------------

// pow() is undefined for a negative base, and for a zero base with a non-positive exponent. Use x * x for
// squares and this for every other exponent.
float VfxSafePow(float x, float p)
{
    return pow(max(1e-4, x), p);
}

// normalize() of a zero vector is NaN. This returns the zero vector instead.
float3 VfxSafeNormalize(float3 v)
{
    return v * rsqrt(max(dot(v, v), 1e-10));
}

float2 VfxSafeNormalize(float2 v)
{
    return v * rsqrt(max(dot(v, v), 1e-10));
}

// Division by a radius, a width or a uniform that can reach zero.
float VfxSafeRcp(float x)
{
    return 1.0 / max(x, 1e-4);
}

// smoothstep() is undefined when the edges are equal or reversed.
float VfxSmoothBand(float e0, float e1, float x)
{
    return smoothstep(e0, max(e1, e0 + 1e-4), x);
}

// Last line of every fragment shader: no negatives, no values past the bloom ceiling.
float3 VfxFinalColor(float3 color)
{
    return min(max(color, 0.0), VFX_HDR_CEILING);
}

// ---------------------------------------------------------------------------------------------------------
// Shared vertex stage. Every mesh shader in the kit uses VfxVert.
// ---------------------------------------------------------------------------------------------------------

struct VfxAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 color      : COLOR;
    float2 uv         : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct VfxVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv         : TEXCOORD0;
    float3 normalWS   : TEXCOORD1;
    float3 viewDirWS  : TEXCOORD2;
    // Positive view-space distance from the camera plane, in world units.
    float  eyeDepth   : TEXCOORD3;
    float4 color      : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

VfxVaryings VfxVert(VfxAttributes input)
{
    VfxVaryings output = (VfxVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
    output.positionCS = TransformWorldToHClip(positionWS);
    output.uv = input.uv;
    output.normalWS = TransformObjectToWorldNormal(input.normalOS, false);
    output.viewDirWS = GetWorldSpaceViewDir(positionWS);
    output.eyeDepth = -TransformWorldToView(positionWS).z;
    output.color = input.color;
    return output;
}

// ---------------------------------------------------------------------------------------------------------
// Depth fade. URP renders the opaque scene into _CameraDepthTexture before transparents draw, so a
// transparent shader can read it with no extra pass. Needs "Depth Texture" on (URP asset or camera).
// ---------------------------------------------------------------------------------------------------------

// Distance in world units between this fragment and the opaque scene behind it. positionCS is the fragment's
// SV_POSITION; eyeDepth comes from VfxVert. Returns a large value when no depth texture is available.
float VfxSceneDepthDiff(float4 positionCS, float eyeDepth)
{
    if (_VfxHasDepth < 0.5)
        return 99.0;

    float2 screenUV = GetNormalizedScreenSpaceUV(positionCS);
    float rawDepth = SampleSceneDepth(screenUV);
    float sceneEyeDepth = IsPerspectiveProjection()
        ? LinearEyeDepth(rawDepth, _ZBufferParams)
        : LinearDepthToEyeDepth(rawDepth);
    return max(0.0, sceneEyeDepth - eyeDepth);
}

// Soft particles: 0 where the surface touches the scene, 1 once it is `range` units clear of it.
float VfxDepthFade(float depthDiff, float range)
{
    return smoothstep(0.0, max(0.01, range), depthDiff);
}

// Contact rim: 1 where the surface cuts through the scene, 0 once it is `width` units clear. Zero without depth.
float VfxContactRim(float depthDiff, float width)
{
    return (1.0 - smoothstep(0.0, max(0.01, width), depthDiff)) * step(0.5, _VfxHasDepth);
}

// ---------------------------------------------------------------------------------------------------------
// Flowmap advection. Two half-cycle phases crossfaded by a triangle wave: the distortion never stretches
// without limit and never pops when a phase resets.
// ---------------------------------------------------------------------------------------------------------

// Signed velocity from a flowmap sample (RG packed into [0, 1]).
float2 VfxDecodeFlow(float4 flowSample, float strength)
{
    return (flowSample.rg * 2.0 - 1.0) * strength;
}

float4 VfxSampleFlowAdvected(TEXTURE2D_PARAM(tex, texSampler), float2 baseUV, float2 flowVec, float flowTime)
{
    float phase0 = frac(flowTime);
    float phase1 = frac(flowTime + 0.5);
    // 1 when phase0 is at its reset, so the sample that is about to jump carries no weight.
    float crossfade = abs(phase0 * 2.0 - 1.0);
    float4 a = SAMPLE_TEXTURE2D(tex, texSampler, baseUV + flowVec * phase0);
    float4 b = SAMPLE_TEXTURE2D(tex, texSampler, baseUV + flowVec * phase1);
    return lerp(a, b, crossfade);
}

// ---------------------------------------------------------------------------------------------------------
// Colour ramps and dissolve erosion. Energy runs 0 to 1: dark backing, saturated body, bright inner, hot core.
// Pass the hot colour already multiplied by the HDR boost.
// ---------------------------------------------------------------------------------------------------------

// Opacity mask that eats the effect away as dissolve rises from 0 to 1.
float VfxErodeMask(float energy, float dissolve, float softness)
{
    return smoothstep(dissolve, dissolve + max(1e-3, softness), energy);
}

// Thin band riding the erosion threshold: the burning edge of a dissolving effect.
float VfxErodeEdge(float energy, float dissolve)
{
    return smoothstep(dissolve, dissolve + 0.04, energy)
         * (1.0 - smoothstep(dissolve + 0.04, dissolve + 0.16, energy));
}

float3 VfxRamp4(float energy, float3 outer, float3 mid, float3 inner, float3 hot)
{
    float3 color = lerp(outer, mid, smoothstep(0.15, 0.52, energy));
    color = lerp(color, inner, smoothstep(0.52, 0.82, energy));
    return lerp(color, hot, smoothstep(0.82, 0.98, energy));
}

float3 VfxRamp3(float energy, float3 outer, float3 mid, float3 hot)
{
    float3 color = lerp(outer, mid, smoothstep(0.18, 0.56, energy));
    return lerp(color, hot, smoothstep(0.56, 0.88, energy));
}

// ---------------------------------------------------------------------------------------------------------
// SDF helpers for texture-free sigils and reticles. p is centred, in [-1, 1].
// ---------------------------------------------------------------------------------------------------------

float2 VfxRotate2D(float2 p, float angle)
{
    float s = sin(angle);
    float c = cos(angle);
    return float2(p.x * c - p.y * s, p.x * s + p.y * c);
}

// Angle of p in radians. atan2(0, 0) is undefined, so the centre is nudged off zero.
float VfxAngle(float2 p)
{
    return atan2(p.y, p.x + (abs(p.x) + abs(p.y) < 1e-6 ? 1e-6 : 0.0));
}

// Signed distance to a regular polygon with n sides and inradius r.
float VfxSdPolygon(float2 p, float r, float n)
{
    float angle = VfxAngle(p);
    float segment = 6.2831853 / n;
    return cos(floor(0.5 + angle / segment) * segment - angle) * length(p) - r;
}

// Signed distance to a circle of radius r.
float VfxSdCircle(float2 p, float r)
{
    return length(p) - r;
}

// Chebyshev distance to an axis-aligned square of half-size r.
float VfxSdSquare(float2 p, float r)
{
    float2 a = abs(p);
    return max(a.x, a.y) - r;
}

// Crisp anti-aliased glowing line from a distance d. Squares by multiplying, so it cannot produce a NaN.
float VfxGlowLine(float d, float sharpness)
{
    float x = d * sharpness;
    return exp(-(x * x));
}

#endif // GAMESKILLS_VFX_COMMON_INCLUDED
