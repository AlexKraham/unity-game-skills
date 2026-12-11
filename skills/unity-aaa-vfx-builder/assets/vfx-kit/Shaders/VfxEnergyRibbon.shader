// Calligraphic energy ribbon for melee slashes, weapon and hand trails, lightning strips and beam helices.
// Expects U along the length and V across the width. Streak noise (atlas G and B) scrolls along U; the core
// band runs down the middle of V.
Shader "GameSkills/Vfx/EnergyRibbon"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("Noise Atlas", 2D) = "gray" {}
        _ColorOuter ("Outer Colour", Color) = (0.039, 0.369, 0.471, 1)
        _ColorMid ("Mid Colour", Color) = (0.133, 0.894, 0.784, 1)
        _ColorHot ("Hot Colour", Color) = (0.957, 1.000, 0.918, 1)
        _HdrBoost ("HDR Boost", Range(0, 6)) = 2.0
        _ScrollSpeed ("Scroll Speed", Float) = 2.4
        _HeadFade ("Fade At U = 0", Range(0, 1)) = 0.14
        _TailFade ("Fade At U = 1", Range(0, 1)) = 0.24
        _SoftRange ("Depth Soft Range (0 = off)", Range(0, 4)) = 0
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
                float _ScrollSpeed;
                float _HeadFade;
                float _TailFade;
                float _SoftRange;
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

                float2 noiseUV = float2(input.uv.x * 2.2 - _EffectTime * _ScrollSpeed, input.uv.y * 1.15);
                float4 noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV);

                float endFade = VfxSmoothBand(0.0, _HeadFade, input.uv.x)
                              * (1.0 - VfxSmoothBand(1.0 - _TailFade, 1.0, input.uv.x));
                float crossCentre = 1.0 - abs(input.uv.y * 2.0 - 1.0);
                float coreBand = VfxSafePow(crossCentre, 1.65);

                float energy = saturate((coreBand * 0.72 + noise.g * 0.35 + noise.b * 0.25) * endFade);
                float mask = VfxErodeMask(energy, _Dissolve, 0.18);

                float3 color = VfxRamp3(energy, _ColorOuter.rgb, _ColorMid.rgb, _ColorHot.rgb * _HdrBoost);

                float alpha = saturate(mask * _Opacity);
                if (_SoftRange > 0.001)
                    alpha *= VfxDepthFade(VfxSceneDepthDiff(input.positionCS, input.eyeDepth), _SoftRange);
                if (alpha < 0.01)
                    discard;

                return half4(VfxFinalColor(color), alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
