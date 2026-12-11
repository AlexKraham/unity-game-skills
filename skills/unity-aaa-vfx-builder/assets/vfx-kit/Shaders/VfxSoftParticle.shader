// Depth-softened painterly smoke puff: no hard line where a billboard meets the floor or a wall.
// Reads the smoke puff texture from ProceduralVfxTextures (R top-lit shading, A silhouette).
// Works on kit quads and on a ParticleSystem renderer (vertex colour tints and fades it).
Shader "GameSkills/Vfx/SoftParticle"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Smoke Puff (R lit, A shape)", 2D) = "white" {}
        _ColorShadow ("Shadow Colour", Color) = (0.102, 0.125, 0.188, 1)
        _ColorLit ("Lit Colour", Color) = (0.420, 0.494, 0.596, 1)
        _Opacity ("Opacity", Range(0, 1)) = 1
        _Dissolve ("Dissolve", Range(0, 1)) = 0
        _SoftRange ("Depth Soft Range (world units)", Range(0.01, 4)) = 0.85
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
            #pragma multi_compile_instancing

            #include "VfxCommon.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _ColorShadow;
                float4 _ColorLit;
                float _Opacity;
                float _Dissolve;
                float _SoftRange;
            CBUFFER_END

            half4 Frag(VfxVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float opacity = _Opacity * input.color.a;
                if (opacity <= 0.001)
                    discard;

                float4 puff = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float shape = smoothstep(_Dissolve, _Dissolve + 0.24, puff.a);
                float softFade = VfxDepthFade(VfxSceneDepthDiff(input.positionCS, input.eyeDepth), _SoftRange);

                float alpha = saturate(shape * softFade * opacity);
                if (alpha < 0.01)
                    discard;

                float3 color = lerp(_ColorShadow.rgb, _ColorLit.rgb, smoothstep(0.22, 0.78, puff.r)) * input.color.rgb;
                return half4(VfxFinalColor(color), alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
