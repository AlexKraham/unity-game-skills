// Polar-twisted ground vortex, telegraph or shockwave disc with a hot dissolve rim. With a flowmap it advects
// the noise in two crossfaded phases, so the motion swirls instead of scrolling rigidly.
// Pair with VfxGeometry.PolarRing (U = angle, V = radius).
Shader "GameSkills/Vfx/GroundVortex"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("Noise Atlas", 2D) = "gray" {}
        [NoScaleOffset] _FlowTex ("Curl Flowmap", 2D) = "gray" {}
        _ColorOuter ("Outer Colour", Color) = (0.024, 0.290, 0.369, 1)
        _ColorMid ("Mid Colour", Color) = (0.086, 0.784, 0.573, 1)
        _ColorInner ("Inner Colour", Color) = (0.847, 0.918, 0.329, 1)
        _ColorHot ("Hot Colour", Color) = (0.965, 1.000, 0.894, 1)
        _HdrBoost ("HDR Boost", Range(0, 6)) = 1.8
        _NoiseScale ("Noise Repeats (X angle: whole numbers, Y radius)", Vector) = (3, 1.8, 0, 0)
        _Fades ("Radial Fade (X inner, Y outer)", Vector) = (0.08, 0.96, 0, 0)
        _SwirlTwist ("Swirl Twist", Float) = 2.6
        _SpinSpeed ("Spin Speed", Float) = 1.6
        _RadialSpeed ("Radial Speed", Float) = 0.45
        _FlowStrength ("Flow Strength", Range(0, 0.5)) = 0.14
        _Serration ("Edge Serration", Range(0, 1)) = 0.22
        _Opacity ("Opacity", Range(0, 1)) = 1
        _Dissolve ("Dissolve", Range(0, 1)) = 0
        _EffectTime ("Effect Time (seconds)", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination Blend", Float) = 10
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VfxForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex VfxVert
            #pragma fragment Frag
            // multi_compile, not shader_feature: materials are made in code, so a build cannot see which
            // variant they use and would strip it.
            #pragma multi_compile_local_fragment _ _VFX_FLOWMAP

            #include "VfxCommon.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_FlowTex);
            SAMPLER(sampler_FlowTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _ColorOuter;
                float4 _ColorMid;
                float4 _ColorInner;
                float4 _ColorHot;
                float4 _NoiseScale;
                float4 _Fades;
                float _HdrBoost;
                float _SwirlTwist;
                float _SpinSpeed;
                float _RadialSpeed;
                float _FlowStrength;
                float _Serration;
                float _Opacity;
                float _Dissolve;
                float _EffectTime;
            CBUFFER_END

            half4 Frag(VfxVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                if (_Opacity <= 0.001)
                    discard;

                float angle = input.uv.x;
                float rad = saturate(input.uv.y);

                float twist = VfxSafePow(1.0 - rad, 1.35) * _SwirlTwist;
                float2 baseUV = float2(
                    angle * _NoiseScale.x + twist - _EffectTime * _SpinSpeed,
                    rad * _NoiseScale.y + _EffectTime * _RadialSpeed);

            #if defined(_VFX_FLOWMAP)
                float4 flowSample = SAMPLE_TEXTURE2D(_FlowTex, sampler_FlowTex, float2(angle * 2.0, rad * 1.5));
                float2 flowVec = VfxDecodeFlow(flowSample, _FlowStrength);
                float4 n1 = VfxSampleFlowAdvected(TEXTURE2D_ARGS(_NoiseTex, sampler_NoiseTex), baseUV, flowVec,
                    _EffectTime * 0.65);
            #else
                float4 n1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, baseUV);
            #endif

                // Second, domain-warped lookup. The angle repeat stays a whole number to keep the seam closed.
                float2 warpUV = float2(
                    angle * (_NoiseScale.x * 2.0) + twist * 1.3 - _EffectTime * (_SpinSpeed * 1.25) + (n1.r - 0.5) * 0.24,
                    rad * (_NoiseScale.y * 1.35) - _EffectTime * (_RadialSpeed * 0.6) + (n1.g - 0.5) * 0.16);
                float4 n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, warpUV);

                float serrated = rad + (n2.g - 0.45) * _Serration + (n1.b - 0.4) * (_Serration * 0.65);
                float radialMask = smoothstep(_Fades.x, _Fades.x + 0.14, serrated)
                                 * (1.0 - smoothstep(_Fades.y - 0.18, _Fades.y, serrated));

                float energy = saturate(n1.r * 0.42 + n2.g * 0.36 + n1.b * 0.32) * radialMask;
                float mask = VfxErodeMask(energy, _Dissolve, 0.16);
                float erodeEdge = VfxErodeEdge(energy, _Dissolve);

                float3 hot = _ColorHot.rgb * _HdrBoost;
                float3 color = VfxRamp4(energy, _ColorOuter.rgb, _ColorMid.rgb, _ColorInner.rgb, hot);
                color += hot * erodeEdge * 0.85;

                float alpha = saturate(mask * _Opacity);
                if (alpha < 0.01)
                    discard;

                return half4(VfxFinalColor(color), alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
