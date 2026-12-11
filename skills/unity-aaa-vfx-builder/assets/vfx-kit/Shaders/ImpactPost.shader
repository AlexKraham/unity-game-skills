// Full-screen optical impact pass, drawn by ImpactPostFeature after URP post-processing (tonemapped colour).
// One pass covers: radial shockwave refraction with a chromatic fringe, localised heat haze, spherical bubble
// refraction, Einstein-ring lensing, chromatic punch, colour wash, radial flash, and five 1-3 frame graphic
// impact frames. ImpactPostFeature does not enqueue the pass while every channel is at rest.
//
// Screen positions are in UV space with (0, 0) at the bottom left, the same as Camera.WorldToViewportPoint.
Shader "Hidden/GameSkills/Vfx/ImpactPost"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        Pass
        {
            Name "ImpactPost"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // Lite keeps the shockwave, chromatic punch, wash and flash and drops the heavier branches.
            #pragma multi_compile_local_fragment _ _VFX_POST_LITE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // Set per camera through a MaterialPropertyBlock by ImpactPostFeature.
            float _VfxPostTime;
            float _VfxPostAspect;
            float4 _VfxPostTargetUV;
            float _VfxPostShockProgress;
            float _VfxPostShockStrength;
            float _VfxPostChroma;
            float _VfxPostFlash;
            float _VfxPostColorWash;
            float4 _VfxPostWashColorA;
            float4 _VfxPostWashColorB;
            float _VfxPostHeatHaze;
            float _VfxPostBubbleDistort;
            float _VfxPostBubbleRadius;
            float _VfxPostBlackHoleMass;
            float _VfxPostBlackHoleRadius;
            float _VfxPostImpactFrame;
            float _VfxPostImpactMode;
            float _VfxPostImpactAngle;

            float VfxPostSq(float x)
            {
                return x * x;
            }

            float VfxPostHash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            float2 VfxPostHash22(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453);
            }

            // Value noise around the circle; `freq` cells per turn, so it closes with no seam.
            float VfxPostAngularNoise(float angle, float freq, float seed)
            {
                float x = (angle / 6.2831853 + 0.5) * freq;
                float i = floor(x);
                float f = frac(x);
                float u = f * f * (3.0 - 2.0 * f);
                float a = VfxPostHash11(fmod(i, freq) + seed * 37.0);
                float b = VfxPostHash11(fmod(i + 1.0, freq) + seed * 37.0);
                return lerp(a, b, u);
            }

            float VfxPostSpeedLines(float angle, float r, float seed)
            {
                float l1 = VfxPostAngularNoise(angle, 160.0, 2.0 + seed);
                float l2 = VfxPostAngularNoise(angle, 320.0, 8.0 + seed);
                float streaks = saturate(l1 * 0.5 + l2 * 0.65);
                return streaks * streaks * streaks * smoothstep(0.12, 0.36, r);
            }

            // Distance to the nearest Voronoi cell border.
            float VfxPostVoronoiCrack(float2 x)
            {
                float2 cell = floor(x);
                float2 f = frac(x);
                float nearest = 8.0;
                float2 nearestOffset = float2(0.0, 0.0);
                int i;
                int j;
                for (j = -1; j <= 1; j++)
                {
                    for (i = -1; i <= 1; i++)
                    {
                        float2 g = float2(i, j);
                        float2 offset = g + VfxPostHash22(cell + g) - f;
                        float d = dot(offset, offset);
                        if (d < nearest)
                        {
                            nearest = d;
                            nearestOffset = offset;
                        }
                    }
                }

                float border = 8.0;
                for (j = -1; j <= 1; j++)
                {
                    for (i = -1; i <= 1; i++)
                    {
                        float2 g = float2(i, j);
                        float2 offset = g + VfxPostHash22(cell + g) - f;
                        float2 delta = offset - nearestOffset;
                        float deltaSq = dot(delta, delta);
                        if (deltaSq > 0.0001)
                            border = min(border, dot(0.5 * (nearestOffset + offset), delta * rsqrt(deltaSq)));
                    }
                }
                return border;
            }

            float4 VfxPostSampleScene(float2 uv)
            {
                // Explicit LOD: this is called inside branches, where a sample that needs screen derivatives is not allowed.
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv, 0.001, 0.999), 0);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 screenUV = input.texcoord.xy;
                float2 uv = screenUV;
                float2 toTarget = uv - _VfxPostTargetUV.xy;
                float2 toAspect = float2(toTarget.x * _VfxPostAspect, toTarget.y);
                float r = length(toAspect);
                float angle = atan2(toAspect.y, toAspect.x + (r < 1e-6 ? 1e-6 : 0.0));
                float2 radialDir = r > 1e-4 ? toTarget / max(length(toTarget), 1e-4) : float2(0.0, 0.0);

                // 1. Expanding radial shockwave refraction.
                float shockChroma = 0.0;
                if (_VfxPostShockStrength > 0.001 && _VfxPostShockProgress > 0.001 && _VfxPostShockProgress < 0.999)
                {
                    float waveRadius = _VfxPostShockProgress * 1.15;
                    float waveDistance = r - waveRadius;
                    float band = exp(-VfxPostSq(waveDistance / 0.065));
                    float fade = (1.0 - _VfxPostShockProgress) * _VfxPostShockStrength;
                    uv += radialDir * sin(waveDistance * 42.0) * band * 0.024 * fade;
                    shockChroma = band * fade * 0.014;
                }

            #if !defined(_VFX_POST_LITE)
                // 2. Localised thermal heat haze.
                if (_VfxPostHeatHaze > 0.001)
                {
                    float heatMask = exp(-r * r * 5.2) * _VfxPostHeatHaze;
                    float shimmerX = sin(uv.y * 58.0 - _VfxPostTime * 14.0 + uv.x * 16.0);
                    float shimmerY = cos(uv.x * 46.0 - _VfxPostTime * 11.5);
                    uv += float2(shimmerX, shimmerY) * 0.0038 * heatMask;
                }

                // 3. Spherical lens refraction for shields and stasis bubbles.
                if (_VfxPostBubbleDistort > 0.001 && r < _VfxPostBubbleRadius * 1.08)
                {
                    float normR = saturate(r / max(_VfxPostBubbleRadius, 0.001));
                    float lens = sin(normR * 3.14159265);
                    uv -= toTarget * (lens * lens * 0.048 * _VfxPostBubbleDistort * (1.0 + 0.45 * normR));
                }
            #endif

                // 4. Einstein-ring gravitational lensing.
                float photonRing = 0.0;
                float horizon = 0.0;
            #if !defined(_VFX_POST_LITE)
                if (_VfxPostBlackHoleMass > 0.001)
                {
                    float rs = max(_VfxPostBlackHoleRadius, 0.02);
                    float outside = smoothstep(rs * 0.72, rs * 1.08, r);
                    float bend = (rs * rs * 1.65 * _VfxPostBlackHoleMass) / max(r * r + rs * 0.25, 0.004);
                    uv -= radialDir * min(bend, 0.22) * outside;
                    photonRing = exp(-VfxPostSq((r - rs * 1.06) / max(rs * 0.16, 0.005))) * _VfxPostBlackHoleMass;
                    horizon = (1.0 - smoothstep(rs * 0.68, rs * 0.96, r)) * _VfxPostBlackHoleMass;
                }
            #endif

                // Scene sample, with radial chromatic aberration when a punch or a shock ring is active.
                float4 scene = VfxPostSampleScene(uv);
                float3 col = scene.rgb;
                float totalChroma = _VfxPostChroma + shockChroma;
                if (totalChroma > 0.0005)
                {
                    float2 chromaOffset = radialDir * totalChroma;
                    col.r = VfxPostSampleScene(uv + chromaOffset).r;
                    col.b = VfxPostSampleScene(uv - chromaOffset).b;
                }

                float3 washA = _VfxPostWashColorA.rgb;
                float3 washB = _VfxPostWashColorB.rgb;

                col *= 1.0 - saturate(horizon);
                col += lerp(washA, washB, 0.5) * photonRing * 1.65;

                // 5. Colour wash and brief radial flash.
                if (_VfxPostColorWash > 0.001)
                {
                    float3 wash = lerp(washA, washB, smoothstep(0.1, 0.9, screenUV.x + screenUV.y * 0.35));
                    col = lerp(col, col * wash * 1.35 + wash * 0.14, clamp(_VfxPostColorWash, 0.0, 0.85));
                }
                if (_VfxPostFlash > 0.001)
                {
                    float radialFlash = exp(-r * r * 2.2) * _VfxPostFlash;
                    col += lerp(washB, float3(1.0, 1.0, 1.0), 0.6) * radialFlash * 0.85;
                }

            #if !defined(_VFX_POST_LITE)
                // 6. Graphic impact frames, held for one to three frames.
                if (_VfxPostImpactFrame > 0.001)
                {
                    float3 ldr = saturate(col);
                    float lum = dot(ldr, float3(0.299, 0.587, 0.114));
                    float speed = VfxPostSpeedLines(angle, r, floor(_VfxPostImpactMode + 0.5));
                    float3 impact = ldr;

                    if (_VfxPostImpactMode < 0.5)
                    {
                        // 0: shattered clockwork dial inversion.
                        float dial = exp(-VfxPostSq((r - 0.34) * 42.0)) + exp(-VfxPostSq((r - 0.44) * 34.0));
                        float ticks = smoothstep(0.94, 0.99, cos(angle * 12.0))
                                    * smoothstep(0.32, 0.36, r) * (1.0 - smoothstep(0.42, 0.46, r));
                        float ink = step(0.38, 1.0 - lum);
                        impact = lerp(float3(0.03, 0.04, 0.06), washB, ink) + washA * (dial + ticks + speed * 0.9);
                    }
                    else if (_VfxPostImpactMode < 1.5)
                    {
                        // 1: diagonal dimension-cut slash inversion.
                        float cosA = cos(_VfxPostImpactAngle);
                        float sinA = sin(_VfxPostImpactAngle);
                        float across = toAspect.x * sinA + toAspect.y * cosA;
                        float cut = exp(-abs(across) * 55.0);
                        float side = step(0.0, across);
                        float3 high = lerp(float3(0.04, 0.01, 0.02), washA, step(0.32, lum));
                        impact = lerp(high, 1.0 - high, side * 0.78) + float3(1.0, 1.0, 1.0) * cut * 1.8 + washB * speed * 0.8;
                    }
                    else if (_VfxPostImpactMode < 2.5)
                    {
                        // 2: pitch-black solar eclipse corona.
                        float disc = 1.0 - smoothstep(0.18, 0.21, r);
                        float corona = exp(-VfxPostSq((r - 0.22) * 18.0)) * (1.2 + speed * 2.2);
                        impact = lerp(float3(0.02, 0.015, 0.03), washA * 1.4, corona + speed * 0.7) * (1.0 - disc);
                    }
                    else if (_VfxPostImpactMode < 3.5)
                    {
                        // 3: shattered Voronoi crystal fracture.
                        float crack = 1.0 - smoothstep(0.01, 0.06, VfxPostVoronoiCrack(toAspect * 6.5));
                        impact = lerp(float3(0.03, 0.07, 0.14), washA, step(0.42, lum))
                               + lerp(washB, float3(1.0, 1.0, 1.0), 0.7) * (crack * 1.5 + speed * 0.65);
                    }
                    else
                    {
                        // 4: high-voltage inverted RGB scan glitch.
                        float scan = step(0.5, frac(screenUV.y * 90.0 + _VfxPostTime * 20.0));
                        float3 inverted = 1.0 - ldr;
                        impact = lerp(inverted * washA * 1.5, float3(0.02, 0.03, 0.08), scan * 0.55) + washB * speed * 1.15;
                    }

                    col = lerp(col, impact, saturate(_VfxPostImpactFrame));
                }
            #endif

                return half4(max(col, 0.0), scene.a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
