// Water bodies of the tracks (MHK.Race.TrackWater swaps their MHK/Lit materials for copies of this one at race start when
// the graphics options show HD water). It draws the original texture's average colour, lit like MHK/Lit,
// under two layers of scrolling wave normals (one texture, world-space, no vertex work; one layer on Medium and Low) that reflect
// the sky (ambient light into the fog colour at the horizon) by fresnel and catch the sun and lamp lights in sharp
// highlights; rain rings on uncovered water in rain (MHKRain.hlsl). Only level faces get the waves: walls and falls drawn
// with the same material keep the plain lit texture. With depth fade on (TrackWater sets it for opaque and alpha-blended
// water, which it then draws after the opaque geometry) one read of the camera depth texture tells how deep the bottom
// lies under each pixel. Shallow water shows the bottom, deeper water fades into the opaque water colour, and foam
// gathers where the water meets the shore or an object (a plain band on Low). No opaque texture reads, one pass.
Shader "MHK/Water"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture (the original water)", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1,1,1,1)
        _Tint ("Tint (effects)", Color) = (1,1,1,1)
        _UVScroll ("UV scroll (xy)", Vector) = (0,0,0,0)
        [Toggle(_FLIPBOOK)] _FlipbookOn ("Texture frame animation", Float) = 0
        [NoScaleOffset] _FlipbookArray ("Animation frames (2D array)", 2DArray) = "" {}
        _Flipbook ("Animation (x frames, y fps)", Vector) = (1,0,0,0)
        [NoScaleOffset][Normal] _WaveMap ("Wave normals (tiling)", 2D) = "bump" {}
        _WaveScale ("Wave tile sizes (m): x large, y small", Vector) = (11, 3.7, 0, 0)
        _WaveSpeed ("Wave drift (m/s)", Float) = 0.45
        _WaveStrength ("Wave strength", Range(0, 2)) = 0.35
        _Detail ("Share of the texture's detail (the rest is its average colour)", Range(0, 1)) = 0
        _Body ("Brightness of the water body under the reflection", Range(0, 1)) = 0.8
        _Reflection ("Sky reflection", Range(0, 1)) = 0.65
        _SkyBrightness ("Brightness of the reflected sky", Range(0, 3)) = 1
        _Gloss ("Highlight sharpness (Blinn-Phong exponent)", Float) = 700
        _Specular ("Highlight strength", Float) = 1.5
        _Fog ("Fog (0 = never fogged)", Range(0, 1)) = 1
        [ToggleUI] _DepthFade ("Depth fade, shore foam and underwater fog (needs the camera depth texture)", Float) = 0
        [ToggleUI] _BaseOpaque ("Ignore the texture's alpha (the original water was opaque)", Float) = 1
        _Clarity ("Underwater visibility (m): the bottom fades out over about this distance", Float) = 2.5
        _ShallowOpacity ("Opacity over the shallowest bottom", Range(0, 1)) = 0.15
        _FoamColor ("Foam colour (alpha = strength)", Color) = (1,1,1,0.85)
        _FoamDepth ("Foam where the bottom is less than this deep (m)", Float) = 0.5
        _FoamWidthScale ("Foam band scale (TrackWater narrows it on narrow water)", Range(0, 1)) = 1
        _FoamScale ("Foam pattern size (m)", Float) = 1.5
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst blend", Float) = 0
        [Enum(Off, 0, On, 1)] _ZWrite ("ZWrite", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _Tint;
            float4 _UVScroll;
            float4 _Flipbook;
            float4 _WaveScale;
            float _WaveSpeed;
            half _WaveStrength;
            half _Detail;
            half _Body;
            half _Reflection;
            half _SkyBrightness;
            float _Gloss;
            half _Specular;
            half _Fog;
            half _DepthFade;
            half _BaseOpaque;
            float _Clarity;
            half _ShallowOpacity;
            half4 _FoamColor;
            float _FoamDepth;
            float _FoamWidthScale;
            float _FoamScale;
        CBUFFER_END

        float2 MHKWaterUV(float2 uv) { return TRANSFORM_TEX(uv, _BaseMap) + _UVScroll.xy * _Time.y; }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_local _ _FLIPBOOK
            #pragma require 2darray
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "MHKAmbient.hlsl"
            #include "MHKRain.hlsl"
            #include "MHKViewFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            // Level faces (upward facing of the triangle) get the waves from 0.8 on, fully from 0.95.
            #define MHK_WATER_LEVEL_FROM 0.8
            #define MHK_WATER_LEVEL_FULL 0.95
            // Texture distortion by the wave slope, mip of the texture's average colour, broader highlights of lamps.
            #define MHK_WATER_DISTORT 0.03
            #define MHK_WATER_AVERAGE_MIP 12
            #define MHK_WATER_LAMP_GLOSS 0.15
            // Wave layers flatten while a pixel spans this share of their tile and more; the small layer counts this much
            // of the large one; the sky reflection takes this share of the slopes.
            #define MHK_WATER_WAVE_FADE_FROM 0.015
            #define MHK_WATER_WAVE_FADE_TO 0.1
            #define MHK_WATER_SMALL_WAVES 0.6
            #define MHK_WATER_REFLECTION_SLOPE 0.4
            // The foam pattern drifts at this share of the wave drift and the second value sets how sharp its edges are.
            #define MHK_WATER_FOAM_DRIFT 0.5
            #define MHK_WATER_FOAM_EDGE 4.0

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D_ARRAY(_FlipbookArray);
            SAMPLER(sampler_FlipbookArray);
            TEXTURE2D(_WaveMap);
            SAMPLER(sampler_WaveMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                #ifdef LIGHTMAP_ON
                    float2 lightmapUV : TEXCOORD1;
                #endif
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
                #ifdef LIGHTMAP_ON
                    float2 lightmapUV : TEXCOORD3;
                #endif
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = MHKWaterUV(v.uv);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                OUTPUT_LIGHTMAP_UV(v.lightmapUV, unity_LightmapST, o.lightmapUV);
                return o;
            }

            half4 SampleBase(float2 uv)
            {
                #if defined(_FLIPBOOK)
                    float frame = fmod(floor(_Time.y * _Flipbook.y), max(_Flipbook.x, 1.0));
                    return SAMPLE_TEXTURE2D_ARRAY(_FlipbookArray, sampler_FlipbookArray, uv, frame);
                #else
                    return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                #endif
            }

            // The texture's average colour: its smallest mip.
            half3 SampleAverage(float2 uv)
            {
                #if defined(_FLIPBOOK)
                    return SAMPLE_TEXTURE2D_ARRAY_LOD(_FlipbookArray, sampler_FlipbookArray, uv, 0, MHK_WATER_AVERAGE_MIP).rgb;
                #else
                    return SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, uv, MHK_WATER_AVERAGE_MIP).rgb;
                #endif
            }

            // The sun with its realtime shadow and the baked one (shadowmask or probe occlusion), as MHK/Lit combines them.
            Light WaterMainLight(Varyings i)
            {
                Light light = GetMainLight();
                #ifdef LIGHTMAP_ON
                    half4 shadowMask = SAMPLE_TEXTURE2D_LIGHTMAP(SHADOWMASK_NAME, SHADOWMASK_SAMPLER_NAME, i.lightmapUV SHADOWMASK_SAMPLE_EXTRA_ARGS);
                #else
                    half4 shadowMask = unity_ProbesOcclusion;
                #endif
                half4 shadowParams = GetMainLightShadowParams();
                half realtime = MainLightRealtimeShadow(TransformWorldToShadowCoord(i.positionWS), shadowParams, GetMainLightShadowSamplingData());
                light.shadowAttenuation = min(realtime, BakedShadow(shadowMask, _MainLightOcclusionProbes, shadowParams));
                return light;
            }

            half Highlight(Light l, half3 n, half3 view, float gloss)
            {
                float3 h = SafeNormalize(float3(l.direction) + float3(view));
                return half(pow(saturate(dot(float3(n), h)), gloss)) * l.distanceAttenuation * l.shadowAttenuation;
            }

            // Lambert of the additional lights (on the level surface) into light, their highlights (on the waves) into
            // specular.
            void AddLamps(Varyings i, half3 up, half3 n, half3 view, inout half3 light, inout half3 specular)
            {
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                    half4 shadowMask = unity_ProbesOcclusion;
                    uint lightCount = GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                        [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                        {
                            Light l = GetAdditionalLight(lightIndex, i.positionWS, shadowMask);
                            light += l.color * (saturate(dot(up, l.direction)) * l.distanceAttenuation * l.shadowAttenuation);
                            specular += l.color * Highlight(l, n, view, _Gloss * MHK_WATER_LAMP_GLOSS);
                        }
                    #endif
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light l = GetAdditionalLight(lightIndex, i.positionWS, shadowMask);
                        light += l.color * (saturate(dot(up, l.direction)) * l.distanceAttenuation * l.shadowAttenuation);
                        specular += l.color * Highlight(l, n, view, _Gloss * MHK_WATER_LAMP_GLOSS);
                    LIGHT_LOOP_END
                #endif
            }

            // How far the bottom (the camera depth texture, read without filtering) lies behind the surface at this pixel.
            // x is the distance the view ray runs under water and y is how deep the bottom is straight below the surface.
            float2 UnderwaterDepth(float4 positionCS, float3 p)
            {
                float sceneEye = LinearEyeDepth(LoadSceneDepth(uint2(positionCS.xy)), _ZBufferParams);
                float surfaceEye = -TransformWorldToView(p).z;
                float3 under = (p - GetCameraPositionWS()) * max(sceneEye / max(surfaceEye, 0.0001) - 1.0, 0.0);
                return float2(length(under), max(-under.y, 0.0));
            }

            // A random value per cell without sin, which loses its precision on some GPUs for the large arguments of
            // world coordinates.
            float FoamHash(float2 c)
            {
                float3 h = frac(float3(c.xyx) * 0.1031);
                h += dot(h, h.yzx + 33.33);
                return frac((h.x + h.y) * h.z);
            }

            // Smooth value noise, 0 to 1, one value per whole coordinate.
            float FoamNoise(float2 x)
            {
                float2 c = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(FoamHash(c), FoamHash(c + float2(1, 0)), f.x),
                    lerp(FoamHash(c + float2(0, 1)), FoamHash(c + float2(1, 1)), f.x), f.y);
            }

            // The depth-faded water as colour premultiplied by its alpha. `body` is the lit water colour that deep water
            // shows. The bottom shows through where the water is shallow and it fades into `body` over _Clarity metres of
            // water. Foam gathers where the bottom comes close to the surface (shores, posts, rocks). It closes up into a
            // solid line right at the edge and thins out quickly with depth. Low draws it as a plain line. The higher tiers
            // break it up with two drifting layers of noise, which settle to their average where a pixel spans a whole
            // noise cell (`foamWidth`), so it never sparkles. _FoamWidthScale shrinks the foam depth and with it the band's
            // width on narrow water (TrackWater sets it per water body).
            half4 DepthFaded(float4 positionCS, float3 p, half texAlpha, half3 body, half3 sky, half reflection, half3 specular,
                half3 light, half level, half fogFactor, float2 foamUV, float foamWidth)
            {
                float2 under = UnderwaterDepth(positionCS, p);
                half clear = (1.0 - _ShallowOpacity) * exp(-under.x / max(_Clarity, 0.01));
                half alpha = lerp(1.0, 1.0 - clear, level) * (_BaseOpaque > 0.5 ? 1.0 : texAlpha * _BaseColor.a);
                half shore = saturate(1.0 - under.y / max(_FoamDepth * _FoamWidthScale, 0.001)) * level;
                half reach = shore * shore;
                half foam = reach * reach;
                UNITY_BRANCH
                if (!MHK_DETAIL_LOW)
                {
                    float drift = _Time.y * _WaveSpeed * MHK_WATER_FOAM_DRIFT;
                    float pattern = FoamNoise(foamUV) * 0.6 + FoamNoise(foamUV * 2.7 + float2(drift, -drift)) * 0.4;
                    pattern = lerp(pattern, 0.5, saturate(foamWidth * 1.5));
                    foam = saturate((pattern - (1.0 - reach)) * MHK_WATER_FOAM_EDGE);
                }
                foam *= _FoamColor.a;
                half3 c = lerp(body * alpha, sky, reflection);
                alpha = lerp(alpha, 1.0, reflection);
                c = lerp(c, _FoamColor.rgb * light, foam);
                alpha = lerp(alpha, 1.0, foam);
                c = (c + specular) * (_Tint.rgb * _Tint.a);
                alpha *= _Tint.a;
                // The fog works on the colour the pixel shows, which then goes back to premultiplied.
                half3 shown = c / max(alpha, 0.001);
                shown = lerp(shown, MHKMixFog(shown, fogFactor, p), _Fog);
                return half4(shown * alpha, alpha);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.positionWS;
                half3 view = SafeNormalize(GetWorldSpaceViewDir(p));
                // Derivatives first (uniform control flow): the drawn face's own normal and the rain rings' filter width.
                float3 face = cross(ddy(p), ddx(p));
                half3 up = half3(SafeNormalize(face * sign(dot(face, float3(view)))));
                float2 rp = p.xz * MHK_RIPPLE_SCALE;
                float rippleWidth = max(fwidth(rp.x), fwidth(rp.y));
                half level = smoothstep(MHK_WATER_LEVEL_FROM, MHK_WATER_LEVEL_FULL, up.y);

                // Two wave layers drifting across each other, the second turned and smaller, so the tiling never shows
                // (the first alone below the High graphics tier, MHKDetail.hlsl). A layer flattens where a pixel spans a
                // good part of its tile (far away, at grazing angles): there its normals would only sparkle and show the
                // tiling. The second samples with explicit gradients, inside its tier branch.
                float drift = _Time.y * _WaveSpeed;
                float2 uv1 = (p.xz + float2(drift, drift * 0.35)) / _WaveScale.x;
                float2 turned = float2(p.x * 0.8 - p.z * 0.6, p.x * 0.6 + p.z * 0.8);
                float2 uv2 = (turned + float2(-drift * 0.7, drift)) / _WaveScale.y;
                float2 dx2 = ddx(uv2), dy2 = ddy(uv2);
                half fade1 = 1.0 - smoothstep(MHK_WATER_WAVE_FADE_FROM, MHK_WATER_WAVE_FADE_TO, max(length(ddx(uv1)), length(ddy(uv1))));
                half fade2 = 1.0 - smoothstep(MHK_WATER_WAVE_FADE_FROM, MHK_WATER_WAVE_FADE_TO, max(length(dx2), length(dy2)));
                float2 foamUV = (p.xz + float2(-drift, drift * 0.6) * MHK_WATER_FOAM_DRIFT) / _FoamScale;
                float foamWidth = max(length(ddx(foamUV)), length(ddy(foamUV)));
                half2 slope = UnpackNormal(SAMPLE_TEXTURE2D(_WaveMap, sampler_WaveMap, uv1)).xy * fade1;
                UNITY_BRANCH
                if (!MHK_DETAIL_REDUCED)
                    slope += UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_WaveMap, sampler_WaveMap, uv2, dx2, dy2)).xy * (fade2 * MHK_WATER_SMALL_WAVES);
                slope *= _WaveStrength * level;
                half crest = 0;
                // Rain rings (none on the Low tier).
                UNITY_BRANCH
                if (_MHKWet.x > 0.0 && level > 0.0 && !MHK_DETAIL_LOW)
                {
                    half ground;
                    half3 rings = MHKRipples(p.xz, rippleWidth) * (MHKWetUncovered(p, ground) * _MHKWet.x * level);
                    slope += rings.xy * MHK_RIPPLE_SLOPE;
                    crest = rings.z;
                }
                half3 n = normalize(up + half3(slope.x, 0, slope.y));

                half4 tex = SampleBase(i.uv + slope * MHK_WATER_DISTORT);
                half3 albedo = lerp(tex.rgb, lerp(SampleAverage(i.uv), tex.rgb, _Detail), level) * _BaseColor.rgb;

                Light sun = WaterMainLight(i);
                half3 light = MHKAmbientCube(up) + sun.color * (saturate(dot(up, sun.direction)) * sun.distanceAttenuation * sun.shadowAttenuation);
                half3 specular = sun.color * Highlight(sun, n, view, _Gloss);
                AddLamps(i, up, n, view, light, specular);
                light = saturate(light + _MHKFlash.rgb);
                half3 col = albedo * light * lerp(1.0, _Body, level);

                // Fresnel reflection of the sky, fading into the fog colour at the horizon. It takes a calmer normal than
                // the highlights: at grazing angles the full slopes would turn it into salt-and-pepper speckles.
                half3 calm = normalize(up + half3(slope.x, 0, slope.y) * MHK_WATER_REFLECTION_SLOPE);
                half3 r = reflect(-view, calm);
                half3 sky = lerp(MHKAmbientCube(r) * _SkyBrightness, unity_FogColor.rgb, 1.0 - saturate(r.y * 2.5));
                half fresnel = 0.02 + 0.98 * pow(1.0 - saturate(dot(calm, view)), 5.0);
                half reflection = saturate((fresnel + crest * MHK_RIPPLE_CREST) * _Reflection) * level;
                UNITY_BRANCH
                if (_DepthFade > 0.5 && unity_OrthoParams.w < 0.5)
                    return DepthFaded(i.positionCS, p, tex.a, col, sky, reflection, specular * (_Specular * level), light, level,
                        i.fogFactor, foamUV, foamWidth);
                col = lerp(col, sky, reflection) + specular * (_Specular * level);
                col *= _Tint.rgb;
                col = lerp(col, MHKMixFog(col, i.fogFactor, p), _Fog);
                // Blended water grows opaque where it mirrors the sky, as real water does.
                half alpha = lerp(tex.a * _BaseColor.a, 1.0, reflection) * _Tint.a;
                return half4(col, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        // The water's footprint seen from above for TrackWater's width estimate, with the drawn renderer's number in red
        // (low byte) and green (high byte), 0 for the opaque geometry drawn as cover. The depth test keeps the topmost
        // surface. URP never draws this light mode.
        Pass
        {
            Name "WaterMask"
            Tags { "LightMode" = "MHKWaterMask" }
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float _MHKWaterMaskId;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                return float4(fmod(_MHKWaterMaskId, 256.0), floor(_MHKWaterMaskId / 256.0), 0.0, 255.0) / 255.0;
            }
            ENDHLSL
        }
    }
}
