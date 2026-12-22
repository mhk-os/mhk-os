#ifndef MHK_VIEW_FOG_INCLUDED
#define MHK_VIEW_FOG_INCLUDED

// Hard end of the fog, set per track by RenderDistance. It is opaque from the distance where the race camera stops
// drawing geometry. The distance is measured from the eye like that culling, so nothing disappears before it is hidden.
float4 _MHKViewFog; // x = start (m), y = 1 / length of the fade (0 = off)
half4 _MHKViewFogColor;

half MHKViewFog(float3 positionWS)
{
    return smoothstep(0.0, 1.0, saturate((distance(positionWS, _WorldSpaceCameraPos) - _MHKViewFog.x) * _MHKViewFog.y));
}

// The scene's fog, then its hard end.
half3 MHKMixFog(half3 col, half fogFactor, float3 positionWS)
{
    return lerp(MixFog(col, fogFactor), _MHKViewFogColor.rgb, MHKViewFog(positionWS));
}

#endif
