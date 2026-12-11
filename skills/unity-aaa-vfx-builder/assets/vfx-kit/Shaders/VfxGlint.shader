// Additive star glint for sparks, embers, frost motes and hit sparkles. The hot centre goes above 1.0 so
// Bloom picks it up. Supports GPU instancing (Graphics.RenderMeshInstanced) and ParticleSystem renderers
// (vertex colour tints and fades it). Hide an instance by scaling it to zero.
Shader "GameSkills/Vfx/Glint"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Star Glint", 2D) = "white" {}
        _Color ("Tint", Color) = (1.000, 0.965, 0.863, 1)
        _HdrBoost ("HDR Boost", Range(0, 6)) = 2.2
        _Opacity ("Opacity", Range(0, 1)) = 1
        _SoftRange ("Depth Soft Range (0 = off)", Range(0, 4)) = 0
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
            #pragma multi_compile_instancing

            #include "VfxCommon.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _HdrBoost;
                float _Opacity;
                float _SoftRange;
            CBUFFER_END

            half4 Frag(VfxVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float opacity = _Opacity * input.color.a;
                if (opacity <= 0.001)
                    discard;

                float glint = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                float alpha = saturate(glint * opacity);
                if (_SoftRange > 0.001)
                    alpha *= VfxDepthFade(VfxSceneDepthDiff(input.positionCS, input.eyeDepth), _SoftRange);
                if (alpha < 0.01)
                    discard;

                float3 color = _Color.rgb * input.color.rgb * (glint * _HdrBoost);
                return half4(VfxFinalColor(color), alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
