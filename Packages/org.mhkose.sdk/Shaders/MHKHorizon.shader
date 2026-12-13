Shader "MHK/Horizon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Panorama", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1,1,1,1)
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _PanoramaFog ("Fade start and end (m)", Vector) = (0,0,0,0)
        _Horizon ("Turns, vertical scale, azimuth offset, horizon height", Vector) = (1,1,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry-100" }
        Pass
        {
            Blend One [_DstBlend]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ _PANORAMA_FOG
            #pragma target 3.5 _PANORAMA_FOG
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #ifdef _PANORAMA_FOG
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #endif

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _Horizon;
                float2 _PanoramaFog;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 ray : TEXCOORD0;
            };

            Varyings vert(float3 positionOS : POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(world);
                o.ray = world - GetCameraPositionWS();
                return o;
            }

            half4 frag(Varyings i
                #ifdef _PANORAMA_FOG
                    , out float depth : SV_Depth
                #endif
            ) : SV_Target
            {
                float3 ray = normalize(i.ray);
                float2 polar = float2(atan2(ray.z, ray.x) * (0.5 / PI), asin(clamp(ray.y, -1.0, 1.0)) * (2.0 / PI));
                float2 uv = polar * _Horizon.xy + _Horizon.zw;
                uv.y = clamp(uv.y, 0.002, 0.998);
                // The longitude seam wraps a full turn. It must not select the coarsest mip.
                float2 dx = ddx(uv), dy = ddy(uv);
                dx.x -= round(dx.x);
                dy.x -= round(dy.x);
                #ifdef _PANORAMA_FOG
                    // Eye depth is axial. Use ray length so the fade stays put on turns and in off-axis gates.
                    float raw = LoadSceneDepth(uint2(i.positionCS.xy));
                    float forward = max(1e-5, -TransformWorldToViewDir(ray).z);
                    float distance = LinearEyeDepth(raw, _ZBufferParams) / forward;
                    clip(distance - _PanoramaFog.x);
                    half fade = smoothstep(_PanoramaFog.x, _PanoramaFog.y, distance);
                    // Keep nearer surfaces' depth. At full fog also occlude later additive and transparent draws.
                    float endZ = max(_ProjectionParams.y, _PanoramaFog.y * forward);
                    depth = distance < _PanoramaFog.y ? raw : saturate((rcp(endZ) - _ZBufferParams.w) / _ZBufferParams.z);
                    half3 sky = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, uv, dx, dy).rgb * _BaseColor.rgb;
                    return half4(sky * fade, fade);
                #else
                    return SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, uv, dx, dy) * _BaseColor;
                #endif
            }
            ENDHLSL
        }
    }
}
