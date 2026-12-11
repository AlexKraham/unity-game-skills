// Beam core for lasers, lances, railguns and tethers. The hot line follows the camera-facing centre of the
// tube, so the beam reads as a solid volume from any angle, and it lights a contact rim where it hits the
// scene. Pair with VfxGeometry.Beam (U along the beam, V around it, outward normals).
Shader "GameSkills/Vfx/Beam"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("Noise Atlas", 2D) = "gray" {}
        _ColorOuter ("Outer Colour", Color) = (0.039, 0.369, 0.471, 1)
        _ColorMid ("Mid Colour", Color) = (0.133, 0.894, 0.784, 1)
        _ColorHot ("Hot Colour", Color) = (0.957, 1.000, 0.918, 1)
        _HdrBoost ("HDR Boost", Range(0, 6)) = 2.4
        _CorePower ("Core Tightness", Range(0.5, 8)) = 2.2
        _ScrollSpeed ("Scroll Speed", Float) = 3.5
        _ContactWidth ("Contact Rim Width (world units)", Range(0.01, 4)) = 0.35
        _Opacity ("Opacity", Range(0, 1)) = 1
        _Dissolve ("Dissolve", Range(0, 1)) = 0
        _EffectTime ("Effect Time (seconds)", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination Blend", Float) = 1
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
                float4 _ColorOuter;
                float4 _ColorMid;
                float4 _ColorHot;
                float _HdrBoost;
                float _CorePower;
                float _ScrollSpeed;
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
                float core = VfxSafePow(ndotv, _CorePower);

                // V wraps around the tube a whole number of times, so there is no seam.
                float2 noiseUV = float2(input.uv.x * 3.0 - _EffectTime * _ScrollSpeed, input.uv.y * 2.0);
                float4 noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV);

                float endFade = smoothstep(0.0, 0.06, input.uv.x) * (1.0 - smoothstep(0.9, 1.0, input.uv.x));
                float energy = saturate((core * 0.78 + noise.g * 0.3 + noise.b * 0.22) * endFade);
                float mask = VfxErodeMask(energy, _Dissolve, 0.18);

                float3 hot = _ColorHot.rgb * _HdrBoost;
                float3 color = VfxRamp3(energy, _ColorOuter.rgb, _ColorMid.rgb, hot);

                float contactRim = VfxContactRim(VfxSceneDepthDiff(input.positionCS, input.eyeDepth), _ContactWidth);
                color += hot * contactRim;

                float alpha = saturate(max(mask, contactRim * (1.0 - _Dissolve)) * _Opacity);
                if (alpha < 0.01)
                    discard;

                return half4(VfxFinalColor(color), alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
