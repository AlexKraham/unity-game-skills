// Texture-free emitter sigil or targeting reticle on a single quad, drawn from signed distance functions.
// Styles: 0 hex accelerator ring, 1 clockwork astrolabe, 2 arcane star seal, 3 waveform ring,
// 4 void eclipse corona, 5 90-degree cyber reticle. Pair with VfxGeometry.Quad (UV [0, 1]).
Shader "GameSkills/Vfx/SdfSigil"
{
    Properties
    {
        [IntRange] _Style ("Style", Range(0, 5)) = 0
        _CoreColor ("Core Colour", Color) = (1.000, 0.965, 0.863, 1)
        _PrimaryColor ("Primary Colour", Color) = (0.141, 0.910, 0.816, 1)
        _SecondaryColor ("Secondary Colour", Color) = (0.408, 0.596, 1.000, 1)
        _Intensity ("Intensity", Range(0, 4)) = 1
        _SpinDir ("Spin Direction", Range(-1, 1)) = 1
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

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float4 _PrimaryColor;
                float4 _SecondaryColor;
                float _Style;
                float _Intensity;
                float _SpinDir;
                float _EffectTime;
            CBUFFER_END

            half4 Frag(VfxVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                if (_Intensity <= 0.001)
                    discard;

                float2 p = (input.uv - 0.5) * 2.0;
                float r = length(p);
                if (r > 1.02)
                    discard;

                float angle = VfxAngle(p);
                float2 p1 = VfxRotate2D(p, _EffectTime * 2.0 * _SpinDir);
                float2 p2 = VfxRotate2D(p, -_EffectTime * 2.9 * _SpinDir);
                float angle1 = VfxAngle(p1);
                float angle2 = VfxAngle(p2);

                float lineGlow = 0.0;
                float accent = 0.0;

                if (_Style < 0.5)
                {
                    // 0: hexagonal accelerator ring.
                    lineGlow = VfxGlowLine(abs(VfxSdPolygon(p1, 0.72, 6.0)), 26.0) * 1.1
                             + VfxGlowLine(abs(VfxSdPolygon(p2, 0.48, 6.0)), 30.0) * 0.85
                             + VfxGlowLine(VfxSdCircle(p, 0.88), 28.0) * 0.7;
                    accent = smoothstep(0.92, 0.99, cos(angle1 * 6.0))
                           * smoothstep(0.46, 0.52, r) * (1.0 - smoothstep(0.84, 0.92, r)) * 1.2;
                }
                else if (_Style < 1.5)
                {
                    // 1: clockwork astrolabe dial.
                    float teeth = smoothstep(0.45, 0.75, cos(angle1 * 12.0))
                                * smoothstep(0.78, 0.82, r) * (1.0 - smoothstep(0.90, 0.94, r));
                    lineGlow = VfxGlowLine(VfxSdCircle(p, 0.82), 32.0)
                             + VfxGlowLine(VfxSdCircle(p, 0.60), 34.0) * 0.85
                             + teeth * 0.95;
                    accent = (exp(-abs(p2.x) * 38.0) + exp(-abs(p2.y) * 38.0)) * (1.0 - smoothstep(0.42, 0.58, r));
                }
                else if (_Style < 2.5)
                {
                    // 2: interlocking arcane star seal.
                    lineGlow = (VfxGlowLine(abs(VfxSdPolygon(p1, 0.64, 3.0)), 28.0)
                              + VfxGlowLine(abs(VfxSdPolygon(-p1, 0.64, 3.0)), 28.0)) * 0.95
                             + VfxGlowLine(VfxSdCircle(p, 0.86), 30.0) * 0.9;
                    accent = smoothstep(0.70, 0.95, sin(angle2 * 16.0) * cos(angle2 * 5.0))
                           * smoothstep(0.68, 0.74, r) * (1.0 - smoothstep(0.80, 0.85, r)) * 1.15;
                }
                else if (_Style < 3.5)
                {
                    // 3: high-voltage harmonic waveform ring.
                    float waveRadius = 0.68 + 0.10 * sin(angle * 8.0 + _EffectTime * 8.0 * _SpinDir);
                    lineGlow = VfxGlowLine(r - waveRadius, 28.0) * 1.2 + VfxGlowLine(VfxSdCircle(p, 0.88), 30.0) * 0.65;
                    accent = VfxGlowLine(VfxSdCircle(p, 0.36), 26.0) * (0.5 + 0.5 * cos(angle * 12.0 - _EffectTime * 10.0));
                }
                else if (_Style < 4.5)
                {
                    // 4: void eclipse corona ring.
                    float corona = VfxGlowLine(VfxSdCircle(p, 0.64), 18.0) * (0.75 + 0.35 * sin(angle * 5.0 + _EffectTime * 5.0));
                    lineGlow = corona * 1.25 + VfxGlowLine(VfxSdCircle(p, 0.88), 24.0) * 0.6;
                    accent = VfxGlowLine(VfxSdCircle(p, 0.52), 26.0) * 1.1;
                }
                else
                {
                    // 5: 90-degree orthogonal cyber reticle.
                    float2 ap = abs(p);
                    float cornerMask = step(0.45, min(ap.x, ap.y));
                    lineGlow = VfxGlowLine(VfxSdSquare(p, 0.78), 30.0) * (0.35 + 0.85 * cornerMask)
                             + VfxGlowLine(VfxSdSquare(p, 0.44), 32.0) * 0.7;
                    accent = (exp(-ap.x * 42.0) + exp(-ap.y * 42.0))
                           * smoothstep(0.24, 0.30, r) * (1.0 - smoothstep(0.82, 0.88, r));
                }

                float edgeFade = 1.0 - smoothstep(0.92, 1.0, r);
                float3 color = _PrimaryColor.rgb * lineGlow * 1.2
                             + _SecondaryColor.rgb * accent * 1.3
                             + _CoreColor.rgb * max(lineGlow, accent) * 0.45;

                float alpha = saturate((lineGlow + accent) * edgeFade * _Intensity);
                if (alpha < 0.01)
                    discard;

                return half4(VfxFinalColor(color * _Intensity), alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
