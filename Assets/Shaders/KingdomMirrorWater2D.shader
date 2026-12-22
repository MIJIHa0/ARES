Shader "EpochOfWar/2D/KingdomMirrorWater"
{
    Properties
    {
        _WaterShallowColor("Water Shallow Tint", Color) = (0.17, 0.12, 0.15, 1)
        _WaterDeepColor("Water Deep Tint", Color) = (0.095, 0.075, 0.105, 1)
        _ShoreFoamColor("Shoreline Glint Color", Color) = (0.43, 0.36, 0.40, 1)
        _ReflectionScale("Reflection Vertical Scale", Range(0.6, 1.35)) = 1.0
        _ReflectionStrength("Reflection Opacity", Range(0.2, 1.0)) = 0.78
        _RippleAmplitudePx("Max Ripple Offset (px)", Range(0.5, 6.0)) = 2.5
        _RippleSpeed("Ripple Speed", Range(0.5, 6.0)) = 2.2
        _FireShimmerStrength("Firelight Vertical Shimmer", Range(0.0, 1.5)) = 0.85
        _ShockwaveDistortPx("Shockwave Distort (px)", Range(1.0, 10.0)) = 5.0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "KingdomMirrorWaterPass"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _WaterShallowColor;
                half4 _WaterDeepColor;
                half4 _ShoreFoamColor;
                float _ReflectionScale;
                float _ReflectionStrength;
                float _RippleAmplitudePx;
                float _RippleSpeed;
                float _FireShimmerStrength;
                float _ShockwaveDistortPx;
            CBUFFER_END

            // Per-camera parameters pushed via MaterialPropertyBlock
            float _WaterLineUV;
            float _CamWorldMinX;
            float _CamWorldWidth;
            float _CamWorldHeight;
            float2 _VirtualRes;
            float _WaterLineWorldY;

            // Global shockwave ring buffer pushed by EpochOfWar.Core.WaterShockwaveBus
            // x = worldX, y = startTime, z = maxRadius (world units), w = strength
            float4 _WaterShockwaves[8];
            float _WaterNowTime;
            int _WaterShockwaveCount;
            float _WaterReflectionEnabled;

            half WarmLight(half3 color)
            {
                half warmth = smoothstep(0.14h, 0.48h, color.r - color.b);
                half luminance = dot(color, half3(0.299h, 0.587h, 0.114h));
                return warmth * smoothstep(0.38h, 0.76h, luminance);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;

                // Sample crisp base pixel first
                half4 baseCol = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                if (_WaterLineUV <= 0.002)
                    return baseCol;

                float2 res = max(_VirtualRes, float2(640.0, 360.0));
                float2 px = floor(uv * res);
                float2 snapUV = (px + 0.5) / res;

                // Above the shoreline: leave world completely untouched
                if (snapUV.y > _WaterLineUV)
                    return baseCol;

                float depthUV = max(0.0, _WaterLineUV - snapUV.y);
                float depthNorm = saturate(depthUV / max(_WaterLineUV, 0.001));
                float depthPx = depthUV * res.y;
                float t = _WaterNowTime > 0.001 ? _WaterNowTime : _Time.y;

                // Anchor the water grid to the world and measure rows down from the bank.
                float worldX = _CamWorldMinX + snapUV.x * _CamWorldWidth;
                float2 waterPx = floor(float2(worldX * res.x / max(_CamWorldWidth, 0.001), depthPx));

                // Depth-graded pixel-stepped horizontal sine ripple (Kingdom Two Crowns water breakup)
                float rowBand = floor(waterPx.y * 0.5);
                float wave1 = sin(rowBand * 0.85 + t * _RippleSpeed + sin(waterPx.x * 0.04 + t * 0.7) * 1.4);
                float wave2 = sin(rowBand * 1.9 - t * (_RippleSpeed * 1.35) + waterPx.x * 0.07);
                float amplitude = lerp(0.18, _RippleAmplitudePx, smoothstep(0.0, 0.14, depthNorm));
                float ripplePx = (wave1 * 0.65 + wave2 * 0.35) * amplitude;

                // Project the near-bank impact and the height of one virtual scanline.
                float worldDepth = depthUV * _CamWorldHeight;
                float dy = (worldDepth - 0.22) * 3.6;
                float rowHeight = 3.6 * _CamWorldHeight / res.y;
                float shockOffsetPx = 0.0;
                float shockFoam = 0.0;

                [unroll]
                for (int i = 0; i < 8; i++)
                {
                    float4 sw = _WaterShockwaves[i];
                    float strength = sw.w;
                    if (strength <= 0.001)
                        continue;

                    float age = t - sw.y;
                    if (age < 0.0 || age > 2.4)
                        continue;

                    float life = 1.0 - saturate(age / 2.4);
                    float maxR = max(sw.z, 2.0);
                    float currentR = maxR * saturate(age / 1.65);
                    float dx = worldX - sw.x;
                    float delta = length(float2(dx, dy)) - currentR;
                    float envelope = 1.0 - smoothstep(0.08, 0.65, abs(delta + 0.13));
                    shockOffsetPx += cos(delta * 10.0) * envelope * life * strength * _ShockwaveDistortPx;

                    // Solve the leading edge per column and fade the vertical tips.
                    // Light at most one virtual row per side of this wave.
                    float crestY = sqrt(max(0.0, currentR * currentR - dx * dx));
                    float crest = 1.0 - step(0.5 * rowHeight, abs(abs(dy) - crestY));
                    crest *= smoothstep(0.05, 0.5, crestY / max(currentR, 0.001));
                    crest *= 0.65 + 0.35 * sin(waterPx.x * 0.17 + rowBand * 0.9);
                    shockFoam = max(shockFoam, 0.18 * saturate(life * strength * crest));
                }

                // Snap horizontal distortion strictly to virtual pixel increments (Zero Mixels)
                float totalOffsetPx = floor(ripplePx + shockOffsetPx + 0.5);
                float reflX = clamp(snapUV.x + totalOffsetPx / res.x, 0.5 / res.x, 1.0 - 0.5 / res.x);
                // Measure coverage before clamping so the top row cannot stretch down the mirror.
                float reflY = _WaterLineUV + depthUV * _ReflectionScale;
                float rowsLeft = (1.0 - reflY) * res.y - 0.5;
                float coverage = smoothstep(0.0, 8.0, rowsLeft) * (1.0 - smoothstep(0.80, 1.0, depthNorm));
                reflY = clamp(reflY, 0.5 / res.y, 1.0 - 0.5 / res.y);
                float2 reflUV = (floor(float2(reflX, reflY) * res) + 0.5) / res;

                half4 source = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, reflUV);
                half3 reflCol = source.rgb;
                // Transparent gaps and nearly black apron pixels should show the water tint.
                half peak = max(reflCol.r, max(reflCol.g, reflCol.b));
                coverage *= saturate(source.a) * smoothstep(0.0h, 0.04h, peak);

                // Extend warm reflected sources down the same pixel-stepped columns.
                float2 fireStep = float2(0.0, 6.0 / res.y);
                float2 lastCenter = 1.0 - 0.5 / res;
                half3 fireNear = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, min(lastCenter, reflUV + fireStep)).rgb
                    * smoothstep(6.0, 9.0, rowsLeft);
                half3 fireFar = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, min(lastCenter, reflUV + fireStep * 2.0)).rgb
                    * smoothstep(12.0, 15.0, rowsLeft);
                half3 fireStreak = max(reflCol * WarmLight(reflCol),
                    max(fireNear * WarmLight(fireNear) * 0.82h, fireFar * WarmLight(fireFar) * 0.58h));
                float shimmer = 0.75 + 0.25 * sin(rowBand * 0.54 - t * 2.1);
                fireStreak *= _FireShimmerStrength * shimmer * (1.0 - depthNorm * 0.72);

                half3 waterTint = lerp(_WaterShallowColor.rgb, _WaterDeepColor.rgb, pow(depthNorm, 0.78));
                float reflFade = coverage * _ReflectionStrength * lerp(0.88, 0.34, depthNorm);
                half3 waterRgb = lerp(waterTint, reflCol * lerp(half3(0.82h, 0.76h, 0.88h), waterTint * 1.95h, depthNorm), reflFade);
                waterRgb += fireStreak * coverage;

                // Broad continuous twilight ribbons, softened toward the far depths.
                float sheen = 0.5 + 0.5 * sin(worldX * 0.14 - t * 0.45 + sin(rowBand * 0.35));
                float rose = 0.5 + 0.5 * sin(rowBand * 0.17 + worldX * 0.045 + t * 0.22);
                half3 twilight = lerp(half3(0.53h, 0.28h, 0.12h), half3(0.42h, 0.15h, 0.24h), rose);
                float sheenDepth = (1.0 - smoothstep(0.05, 0.94, depthNorm));
                waterRgb += twilight * (0.025 + sheen * sheen * 0.16) * sheenDepth;
                half3 rippleCrestCol = lerp(half3(0.72h, 0.78h, 0.84h), half3(0.87h, 0.78h, 0.68h), WarmLight(reflCol));
                waterRgb = lerp(waterRgb, rippleCrestCol, shockFoam);

                // Feather the first two rows against the bank, even under unlit arches.
                float shore = 1.0 - smoothstep(0.0, 2.0, depthPx);
                float tide = 0.5 + 0.5 * sin(worldX * 0.46 + t * 1.35);
                half3 wetEdge = lerp(waterTint, _ShoreFoamColor.rgb, lerp(0.045, 0.17, tide));
                waterRgb = lerp(waterRgb, wetEdge, shore);

                // Opaque bank, hull, rigging and crew always cover every water effect.
                waterRgb = lerp(waterRgb, baseCol.rgb, saturate(baseCol.a));

                return half4(waterRgb, 1.0h);
            }
            ENDHLSL
        }
    }
}
