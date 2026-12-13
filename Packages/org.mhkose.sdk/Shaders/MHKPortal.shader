Shader "MHK/Portal"
{
    Properties { _MainTex ("Exit view", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry-10" }
        Pass
        {
            // Clamp depth after rasterization. Clamping clip Z per vertex puts the middle of a tilted
            // window behind the far plane as soon as its rim passes behind the eye.
            ZClip Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _GateU, _GateV;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(float3 positionOS : POSITION)
            {
                Varyings o;
                float4 world = float4(TransformObjectToWorld(positionOS), 1.0);
                o.uv = float2(dot(world, _GateU), dot(world, _GateV));
                o.positionCS = TransformWorldToHClip(world.xyz);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
            }
            ENDHLSL
        }
    }
}
