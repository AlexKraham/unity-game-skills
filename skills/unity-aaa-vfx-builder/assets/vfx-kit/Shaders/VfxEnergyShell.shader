// Translucent forcefield, shield or barrier shell. Fresnel rim, Voronoi caustics from the noise atlas (A),
// and a glowing contact rim wherever the shell cuts through the opaque scene. Pair with VfxGeometry.EnergyDome.
Shader "GameSkills/Vfx/EnergyShell"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("Noise Atlas", 2D) = "gray" {}
        _ColorBase ("Base Colour", Color) = (0.043, 0.290, 0.408, 1)
        _ColorRim ("Rim Colour", Color) = (0.141, 0.910, 0.831, 1)
        _ColorHot ("Hot Colour", Color) = (0.941, 1.000, 0.973, 1)
        _HdrBoost ("HDR Boost", Range(0, 6)) = 2.0
        _FresnelPower ("Fresnel Power", Range(0.5, 8)) = 2.4
        _ContactWidth ("Contact Rim Width (world units)", Range(0.01, 4)) = 0.65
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

            #include "VfxCommon.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _ColorBase;
                float4 _ColorRim;
                float4 _ColorHot;
                float _HdrBoost;
                float _FresnelPower;
                float _ContactWidth;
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

                float3 normalWS = VfxSafeNormalize(input.normalWS);
                float3 viewDirWS = VfxSafeNormalize(input.viewDirWS);
                float ndotv = saturate(abs(dot(normalWS, viewDirWS)));
                float fresnel = VfxSafePow(1.0 - ndotv, _FresnelPower);

                // U repeats a whole number of times, so the azimuth seam stays invisible.
                float2 noiseUV = float2(input.uv.x * 3.0 - _EffectTime * 0.25, input.uv.y * 2.0 + _EffectTime * 0.18);
                float4 noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV);
                float caustics = smoothstep(0.45, 0.92, noise.a);

                float depthDiff = VfxSceneDepthDiff(input.positionCS, input.eyeDepth);
                float contactRim = VfxContactRim(depthDiff, _ContactWidth);
                float baseRim = (1.0 - smoothstep(0.0, 0.12, input.uv.y)) * 0.55;
                float seam = max(contactRim, baseRim);

                // Dissolve 0 keeps the whole shell; 1 has eaten all of it.
                float erodeAt = _Dissolve * 1.2 - 0.2;
                float erodeMask = VfxErodeMask(noise.r, erodeAt, 0.2);
                float erodeEdge = VfxErodeEdge(noise.r, erodeAt) * step(0.001, _Dissolve);

                float3 hot = _ColorHot.rgb * _HdrBoost;
                float3 color = lerp(_ColorBase.rgb, _ColorRim.rgb * 1.25, saturate(fresnel + caustics * 0.45));
                color += hot * (seam * 1.35 + fresnel * caustics * 0.65 + erodeEdge);

                float alpha = saturate((0.18 + fresnel * 0.68 + caustics * 0.22 + seam * 0.7) * erodeMask * _Opacity);
                if (alpha < 0.01)
                    discard;

                return half4(VfxFinalColor(color), alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
