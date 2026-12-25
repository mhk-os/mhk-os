#ifndef MHK_VIEW_FOG_INCLUDED
#define MHK_VIEW_FOG_INCLUDED

float4 _MHKViewFog;
half4 _MHKViewFogColor;

half MHKViewFog(float3 positionWS)
{
    return smoothstep(0.0, 1.0, saturate((distance(positionWS, _WorldSpaceCameraPos) - _MHKViewFog.x) * _MHKViewFog.y));
}

half3 MHKMixFog(half3 col, half fogFactor, float3 positionWS)
{
    return lerp(MixFog(col, fogFactor), _MHKViewFogColor.rgb, MHKViewFog(positionWS));
}

#endif
