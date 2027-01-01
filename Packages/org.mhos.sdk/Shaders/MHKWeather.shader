Shader "MHK/Weather"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture (white, soft alpha)", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1,1,1,0.8)
        _SceneLight ("Scene light (0 = unlit colour, 1 = colour x ambient + sun)", Range(0, 1)) = 0.5
        _LampLight ("Lamp light (share of point and spot light colour x attenuation added: headlight beams)", Range(0, 2)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _SceneLight;
            half _LampLight;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _WEATHER_SPLASH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "MHKAmbient.hlsl"
            #include "MHKParticleLight.hlsl"

            #define WEATHER_SWAY_STEPS 8.0
            #define WEATHER_NEAR_FADE_START 0.5
            #define WEATHER_MIN_ALPHA 0.002
            #define WEATHER_CULLED_POSITION float4(0, 0, -2, 1)
            #define WEATHER_GOLDEN_RATIO 0.6180339
            #define WEATHER_SPLASH_CYCLES 4096.0
            #define WEATHER_SPLASH_STEP 0.25
            #define WEATHER_SPLASH_SINK 0.03
            #define WEATHER_SPLASH_DROPS 6
            #define WEATHER_MIN_STRETCH 0.35
            #define WEATHER_MAX_STRETCH_GAIN 1.25
            #define WEATHER_BACKLIGHT_POWER 6.0
            #define WEATHER_BACKLIGHT_FLASH 0.5
            #define WEATHER_SOFT_DEPTH 1.5
            #define WEATHER_SHEET_GROUND_DROP 3.0
            #define WEATHER_SHEET_SINK 1.0
            #define WEATHER_SHEET_HAZE 0.45
            #define WEATHER_MIST_NEAR 3.0
            #define WEATHER_MIST_SINK 0.3

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_MHKWeatherCover);
            SAMPLER(sampler_MHKWeatherCover);

            float4 _WeatherArea;
            float4 _WeatherCenter;
            float4 _WeatherOffset;
            float4 _WeatherVelocity;
            float4 _WeatherCameraVelocity;
            float4 _WeatherSize;
            float4 _WeatherNear;
            float4 _WeatherCoverRect;
            float4 _WeatherCoverHeight;
            float _WeatherCoverOn;
            float4 _WeatherSplash;
            float4 _WeatherSplashSize;
            float4 _WeatherHigh;
            float4 _WeatherSheet;
            float4 _WeatherSheetSize;
            float4 _WeatherMist;
            float4 _WeatherMistSize;

            struct Attributes
            {
                float3 seedInBox : POSITION;
                float4 cornerSpeedRandom : TEXCOORD0;
                uint vertexID : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                half4 color : COLOR;
                half fogFactor : TEXCOORD1;
            };

            float3 Wrap(float3 p, float3 size) { return p - floor(p / size) * size; }

            float WeatherHash(float n) { return frac(sin(n) * 43758.5453); }

            float2 WeatherHeading()
            {
                float2 f2 = -UNITY_MATRIX_V[2].xz;
                return dot(f2, f2) > 1e-6 ? normalize(f2) : float2(0, 1);
            }

            float3 WeatherYawRight()
            {
                return normalize(float3(UNITY_MATRIX_V[0].x, 0, UNITY_MATRIX_V[0].z) + float3(1e-5, 0, 0));
            }

            float3 WeatherBoxCenter(float3 camPos, float3 scale)
            {
                float2 f2 = WeatherHeading();
                float3 c = _WeatherCenter.xyz * scale;
                return camPos + float3(f2.y, 0, -f2.x) * c.x + float3(0, c.y, 0) + float3(f2.x, 0, f2.y) * c.z;
            }

            half3 WeatherLight(float3 world, float4 positionCS)
            {
                return MHKParticleLight(world, positionCS, _SceneLight, _LampLight);
            }

            half WeatherSoftFade(float4 positionCS, float eyeDepth)
            {
                float scene = LinearEyeDepth(LoadSceneDepth(uint2(positionCS.xy)), _ZBufferParams);
                return saturate((scene - eyeDepth) * (1.0 / WEATHER_SOFT_DEPTH));
            }

            #if defined(_WEATHER_SPLASH)

            half SplashGround(float2 xz, out float height)
            {
                height = 0;
                UNITY_BRANCH
                if (_WeatherCoverOn < 0.5) return 0;
                float2 cuv = (xz - _WeatherCoverRect.xy) * _WeatherCoverRect.zw;
                if (any(cuv <= 0.0) || any(cuv >= 1.0)) return 0;
                float nearest = SAMPLE_TEXTURE2D_LOD(_MHKWeatherCover, sampler_PointClamp, cuv, 0).r;
                float filtered = SAMPLE_TEXTURE2D_LOD(_MHKWeatherCover, sampler_MHKWeatherCover, cuv, 0).r;
                height = nearest * _WeatherCoverHeight.y + _WeatherCoverHeight.x;
                return nearest > 0.0 && abs(nearest - filtered) * _WeatherCoverHeight.y < WEATHER_SPLASH_STEP ? 1 : 0;
            }

            float2 SplashSpot(float2 spot, float2 drift, float tile, float2 boxCenter)
            {
                float2 boxMin = boxCenter - tile * 0.5;
                float2 p = spot * tile + drift - boxMin;
                return boxMin + p - floor(p / tile) * tile;
            }

            half SplashFade(float3 world, float2 boxCenter, float tile, float3 camPos, float near)
            {
                float2 d = abs(world.xz - boxCenter) / (tile * 0.5);
                half alpha = saturate((1.0 - max(d.x, d.y)) * _WeatherArea.w);
                float3 toCam = camPos - world;
                alpha *= saturate(length(toCam) / max(near, 1e-3) - WEATHER_NEAR_FADE_START);
                alpha *= saturate((1.0 - abs(toCam.y) / (_WeatherArea.y * 0.5)) * _WeatherArea.w);
                return alpha;
            }

            Varyings MistVert(Attributes v, float3 camPos)
            {
                Varyings o;
                float r = v.cornerSpeedRandom.w;
                float lifeSeconds = _WeatherSplash.z * _WeatherMist.y;
                float cycle = _WeatherSplash.w / lifeSeconds + r;
                float life = frac(cycle);
                float2 spot = frac(v.seedInBox.xz + float2(WEATHER_GOLDEN_RATIO, 0.4142136) * fmod(floor(cycle), WEATHER_SPLASH_CYCLES / _WeatherMist.y));
                float tile = _WeatherMist.w;
                float2 boxCenter = camPos.xz + WeatherHeading() * _WeatherSplash.y;
                float2 xz = SplashSpot(spot, _WeatherVelocity.xz * (life * lifeSeconds), tile, boxCenter);

                float height;
                half alpha = SplashGround(xz, height);
                float3 world = float3(xz.x, height, xz.y);
                alpha *= SplashFade(world, boxCenter, tile, camPos, WEATHER_MIST_NEAR) * sin(life * PI);

                float sizeMul = 1.0 + _WeatherSize.z * (frac(r * 13.37) * 2.0 - 1.0);
                float2 corner = v.cornerSpeedRandom.xy;
                float up = corner.y * 0.5 + 0.5;
                world += WeatherYawRight() * (corner.x * 0.5 * _WeatherMistSize.x * sizeMul * (0.7 + 0.3 * life));
                world.y += up * _WeatherMistSize.y * sizeMul - WEATHER_MIST_SINK;

                bool shown = alpha > WEATHER_MIN_ALPHA;
                o.positionCS = shown ? TransformWorldToHClip(world) : WEATHER_CULLED_POSITION;
                o.uv = float4(corner.x, up, floor(r * 64.0) + life, max(o.positionCS.w, 1e-3));
                half3 light = 0;
                UNITY_BRANCH
                if (shown) light = WeatherLight(world, o.positionCS);
                o.color = half4(_BaseColor.rgb * light, _WeatherMist.z * alpha);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            Varyings vert(Attributes v)
            {
                float3 camPos = _WorldSpaceCameraPos;
                UNITY_BRANCH
                if ((float)(v.vertexID >> 2) < _WeatherMist.x) return MistVert(v, camPos);

                Varyings o;
                float r = v.cornerSpeedRandom.w;
                float cycle = _WeatherSplash.w / _WeatherSplash.z + r;
                float life = frac(cycle);
                float2 spot = frac(v.seedInBox.xz + float2(WEATHER_GOLDEN_RATIO, 0.4142136) * fmod(floor(cycle), WEATHER_SPLASH_CYCLES));
                float tile = _WeatherSplash.x;
                float2 boxCenter = camPos.xz + WeatherHeading() * _WeatherSplash.y;
                float2 xz = SplashSpot(spot, 0, tile, boxCenter);

                float height;
                half alpha = SplashGround(xz, height);
                float3 world = float3(xz.x, height, xz.y);
                alpha *= SplashFade(world, boxCenter, tile, camPos, _WeatherCenter.w);

                float sizeMul = 1.0 + _WeatherSize.z * (frac(r * 13.37) * 2.0 - 1.0);
                float2 corner = v.cornerSpeedRandom.xy;
                float up = corner.y * 0.5 + 0.5;
                world += WeatherYawRight() * (corner.x * 0.5 * _WeatherSplashSize.x * sizeMul);
                world.y += up * _WeatherSplashSize.y * sizeMul - WEATHER_SPLASH_SINK;

                bool shown = alpha > WEATHER_MIN_ALPHA;
                o.positionCS = shown ? TransformWorldToHClip(world) : WEATHER_CULLED_POSITION;
                o.uv = float4(corner.x, up, life, 0);
                half3 light = 0;
                UNITY_BRANCH
                if (shown) light = WeatherLight(world, o.positionCS);
                o.color = half4(_BaseColor.rgb * light, _BaseColor.a * alpha);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half WeatherSplashShape(float2 q, float life)
            {
                float spread = 0.25 + 0.75 * sqrt(life);
                float rise = 4.0 * life * (1.0 - life);
                half ring = saturate(1.0 - abs(length(float2(q.x, (q.y - 0.1) * 5.0)) - spread) * 8.0) * (1.0 - life);
                half drops = 0;
                [unroll] for (int k = 0; k < WEATHER_SPLASH_DROPS; k++)
                {
                    float side = (k + 0.5) / WEATHER_SPLASH_DROPS * 2.0 - 1.0;
                    float2 c = float2(side * spread, 0.1 + 0.8 * rise * (1.0 - side * side * 0.6));
                    drops = max(drops, saturate(1.0 - length((q - c) * float2(1.0, 1.25)) * 7.0));
                }
                return max(ring, drops) * (1.0 - life * life);
            }

            half WeatherSplashShapeHigh(float2 q, float life)
            {
                half crown = WeatherSplashShape(q, life);
                float late = saturate((life - 0.2) * 1.25);
                half ring = saturate(1.0 - abs(length(float2(q.x, (q.y - 0.08) * 5.0)) - (0.15 + 0.6 * sqrt(late))) * 10.0)
                    * (1.0 - late) * step(1e-3, late) * 0.7;
                float top = 0.1 + 0.75 * sin(late * PI);
                half column = saturate(1.0 - abs(q.x) * 16.0) * saturate((top - q.y) * 12.0) * saturate((q.y - 0.05) * 10.0);
                half droplet = saturate(1.0 - length((q - float2(0, top + 0.1)) * float2(1.0, 1.2)) * 9.0) * step(1e-3, late);
                return max(crown, max(ring, max(column, droplet) * (1.0 - late)));
            }

            half WeatherMistShape(float2 q, float lifeSeed)
            {
                float2 d = float2(q.x, (q.y - 0.4) * 2.0);
                half cloud = saturate(1.0 - dot(d, d));
                return cloud * cloud * (0.75 + 0.25 * sin(q.x * 4.0 + floor(lifeSeed) * 0.7 + frac(lifeSeed) * 3.0));
            }

            half4 frag(Varyings i) : SV_Target
            {
                half shape;
                UNITY_BRANCH
                if (i.uv.w > 0) shape = WeatherMistShape(i.uv.xy, i.uv.z) * WeatherSoftFade(i.positionCS, i.uv.w);
                else if (_WeatherSplashSize.z > 0.5) shape = WeatherSplashShapeHigh(i.uv.xy, i.uv.z);
                else shape = WeatherSplashShape(i.uv.xy, i.uv.z);
                half4 col = half4(i.color.rgb, i.color.a * shape);
                col.rgb = MixFog(col.rgb, i.fogFactor);
                return col;
            }

            #else

            float3 WeatherParticlePosition(Attributes v, float3 center, float3 size)
            {
                float k = v.cornerSpeedRandom.z;
                float r = v.cornerSpeedRandom.w;
                float3 p = v.seedInBox * size + _WeatherOffset.xyz * k;
                float swayMul = (6.0 + floor(frac(r * 7.13) * 5.0)) / WEATHER_SWAY_STEPS;
                float a = _WeatherOffset.w * swayMul + r * TWO_PI;
                p.xz += float2(sin(a), cos(a)) * _WeatherVelocity.w;
                float3 boxMin = center - size * 0.5;
                return boxMin + Wrap(p - boxMin, size);
            }

            half WeatherCover(float3 world)
            {
                float2 cuv = (world.xz - _WeatherCoverRect.xy) * _WeatherCoverRect.zw;
                if (any(cuv <= 0.0) || any(cuv >= 1.0)) return 1;
                float h = SAMPLE_TEXTURE2D_LOD(_MHKWeatherCover, sampler_MHKWeatherCover, cuv, 0).r * _WeatherCoverHeight.y + _WeatherCoverHeight.x;
                return saturate((world.y - h - _WeatherCoverHeight.z) * _WeatherCoverHeight.w);
            }

            float WeatherGround(float2 xz, float fallback)
            {
                float2 cuv = (xz - _WeatherCoverRect.xy) * _WeatherCoverRect.zw;
                if (any(cuv <= 0.0) || any(cuv >= 1.0)) return fallback;
                float c = SAMPLE_TEXTURE2D_LOD(_MHKWeatherCover, sampler_MHKWeatherCover, cuv, 0).r;
                return c > 0.0 ? c * _WeatherCoverHeight.y + _WeatherCoverHeight.x : fallback;
            }

            half WeatherFade(float3 world, float3 center, float3 size, float dist)
            {
                float3 d = abs(world - center) / (size * 0.5);
                half alpha = saturate((1.0 - max(d.x, max(d.y, d.z))) * _WeatherArea.w);
                alpha *= saturate(dist / max(_WeatherCenter.w, 1e-3) - WEATHER_NEAR_FADE_START);
                UNITY_BRANCH
                if (_WeatherCoverOn > 0.5) alpha *= WeatherCover(world);
                return alpha;
            }

            void WeatherQuadAxes(float k, float3 viewDir, out float3 right, out float3 up, out float stretch)
            {
                right = UNITY_MATRIX_V[0].xyz;
                up = UNITY_MATRIX_V[1].xyz;
                stretch = 1;
                UNITY_BRANCH
                if (_WeatherSize.w > 0.5)
                {
                    float3 vel = _WeatherVelocity.xyz * k - _WeatherCameraVelocity.xyz;
                    float3 axis = vel - dot(vel, viewDir) * viewDir;
                    float len = length(axis);
                    if (len > 1e-4)
                    {
                        up = axis / len;
                        right = normalize(cross(up, viewDir));
                    }
                    UNITY_BRANCH
                    if (_WeatherHigh.x > 0)
                        stretch = clamp(len / max(length(_WeatherVelocity.xyz), 1e-3), WEATHER_MIN_STRETCH, _WeatherHigh.x);
                }
            }

            Varyings SheetVert(Attributes v, float3 camPos)
            {
                Varyings o;
                float3 scale = float3(_WeatherSheet.y, 1, _WeatherSheet.y);
                float3 center = WeatherBoxCenter(camPos, scale);
                float2 size = _WeatherArea.xz * _WeatherSheet.y;
                float2 boxMin = center.xz - size * 0.5;
                float2 p = v.seedInBox.xz * size + _WeatherOffset.xz - boxMin;
                float2 xz = boxMin + p - floor(p / size) * size;

                float2 d = abs(xz - center.xz) / (size * 0.5);
                half alpha = saturate((1.0 - max(d.x, d.y)) * _WeatherArea.w);
                alpha *= saturate(distance(xz, camPos.xz) / _WeatherSheet.z - 1.0);
                float3 world = float3(xz.x, camPos.y - WEATHER_SHEET_GROUND_DROP, xz.y);
                UNITY_BRANCH
                if (_WeatherCoverOn > 0.5) world.y = WeatherGround(xz, world.y);

                float r = v.cornerSpeedRandom.w;
                float sizeMul = 1.0 + _WeatherSize.z * (frac(r * 13.37) * 2.0 - 1.0);
                float2 corner = v.cornerSpeedRandom.xy;
                float up = corner.y * 0.5 + 0.5;
                world += WeatherYawRight() * (corner.x * 0.5 * _WeatherSheetSize.x * sizeMul);
                world.y += up * _WeatherSheetSize.y * sizeMul - WEATHER_SHEET_SINK;

                bool shown = alpha > WEATHER_MIN_ALPHA;
                o.positionCS = shown ? TransformWorldToHClip(world) : WEATHER_CULLED_POSITION;
                o.uv = float4(corner.x * 0.5 + 0.5, up, r, max(o.positionCS.w, 1e-3));
                half3 light = 0;
                UNITY_BRANCH
                if (shown) light = WeatherLight(world, o.positionCS);
                o.color = half4(_BaseColor.rgb * light, _BaseColor.a * _WeatherSheetSize.z * alpha);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            Varyings vert(Attributes v)
            {
                float3 camPos = _WorldSpaceCameraPos;
                UNITY_BRANCH
                if ((float)(v.vertexID >> 2) < _WeatherSheet.x) return SheetVert(v, camPos);

                Varyings o;
                float scale = frac((v.vertexID >> 2) * WEATHER_GOLDEN_RATIO) < _WeatherNear.x ? _WeatherNear.y : 1.0;
                float3 center = WeatherBoxCenter(camPos, scale);
                float3 size = _WeatherArea.xyz * scale;
                float3 world = WeatherParticlePosition(v, center, size);
                float3 toCam = camPos - world;
                float dist = length(toCam);
                half alpha = WeatherFade(world, center, size, dist);

                float r = v.cornerSpeedRandom.w;
                float sizeMul = 1.0 + _WeatherSize.z * (frac(r * 13.37) * 2.0 - 1.0);
                float3 viewDir = toCam / max(dist, 1e-4);
                float3 right, up;
                float stretch;
                WeatherQuadAxes(v.cornerSpeedRandom.z, viewDir, right, up, stretch);
                float2 corner = v.cornerSpeedRandom.xy;
                world += right * (corner.x * 0.5 * _WeatherSize.x * sizeMul) + up * (corner.y * 0.5 * _WeatherSize.y * sizeMul * stretch);
                alpha *= min(rsqrt(stretch), WEATHER_MAX_STRETCH_GAIN);
                half bright = 1.0 + _WeatherHigh.y * (frac(r * 29.71) * 2.0 - 1.0);

                bool shown = alpha > WEATHER_MIN_ALPHA;
                o.positionCS = shown ? TransformWorldToHClip(world) : WEATHER_CULLED_POSITION;
                float2 quadUV = corner * 0.5 + 0.5;
                o.uv = float4(TRANSFORM_TEX(quadUV, _BaseMap), 0, 0);
                half3 light = 0;
                UNITY_BRANCH
                if (shown)
                {
                    light = WeatherLight(world, o.positionCS);
                    UNITY_BRANCH
                    if (_WeatherHigh.z > 0)
                    {
                        half back = pow(saturate(dot(-viewDir, _MainLightPosition.xyz)), WEATHER_BACKLIGHT_POWER);
                        light += (_MainLightColor.rgb * back + _MHKFlash.rgb * WEATHER_BACKLIGHT_FLASH) * _WeatherHigh.z;
                    }
                }
                o.color = half4(_BaseColor.rgb * light * lerp(1.0, bright, 0.5), _BaseColor.a * alpha * bright);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half WeatherSheetLayer(float2 uv, float columns, float reps, float seed)
            {
                float c = uv.x * columns;
                float h = WeatherHash(floor(c) * 12.9898 + seed * 78.233);
                half column = saturate(1.0 - abs(frac(c) - 0.5) * 5.0);
                float y = frac((uv.y + _WeatherSheet.w) * reps + h);
                half dash = (1.0 - y) * (1.0 - y) * saturate(y * 20.0);
                return column * dash * step(0.3, h);
            }

            half WeatherSheetShape(float2 uv, float seed)
            {
                half envelope = sin(uv.x * PI) * saturate(uv.y * 3.0) * saturate((1.0 - uv.y) * 2.5);
                half streaks = max(WeatherSheetLayer(uv, 9.0, 2.0, seed), WeatherSheetLayer(uv + float2(0.37, 0), 16.0, 3.0, seed + 3.1) * 0.7);
                return envelope * (WEATHER_SHEET_HAZE + (1.0 - WEATHER_SHEET_HAZE) * streaks);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 col;
                UNITY_BRANCH
                if (i.uv.w > 0)
                    col = half4(i.color.rgb, i.color.a * WeatherSheetShape(i.uv.xy, i.uv.z) * WeatherSoftFade(i.positionCS, i.uv.w));
                else
                    col = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy) * i.color;
                col.rgb = MixFog(col.rgb, i.fogFactor);
                return col;
            }

            #endif
            ENDHLSL
        }

        Pass
        {
            Name "Cover"
            Tags { "LightMode" = "MHKWeatherCover" }
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 _WeatherCoverEncode;

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float height : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(world);
                o.height = saturate((world.y - _WeatherCoverEncode.x) * _WeatherCoverEncode.y);
                return o;
            }

            float4 frag(Varyings i) : SV_Target { return i.height; }
            ENDHLSL
        }
    }
}
