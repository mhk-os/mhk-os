Shader "MHK/Horizon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Panorama", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1,1,1,1)
        _Horizon ("Turns, vertical scale, azimuth offset, horizon height", Vector) = (1,1,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry-100" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _Horizon;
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

            half4 frag(Varyings i) : SV_Target
            {
                float3 ray = normalize(i.ray);
                float2 polar = float2(atan2(ray.z, ray.x) * (0.5 / PI), asin(clamp(ray.y, -1.0, 1.0)) * (2.0 / PI));
                float2 uv = polar * _Horizon.xy + _Horizon.zw;
                uv.y = clamp(uv.y, 0.002, 0.998);
                // The longitude seam wraps a full turn. It must not select the coarsest mip.
                float2 dx = ddx(uv), dy = ddy(uv);
                dx.x -= round(dx.x);
                dy.x -= round(dy.x);
                return SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, uv, dx, dy) * _BaseColor;
            }
            ENDHLSL
        }
    }
}
