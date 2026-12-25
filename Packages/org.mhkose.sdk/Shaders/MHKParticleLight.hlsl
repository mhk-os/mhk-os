#ifndef MHK_PARTICLE_LIGHT_INCLUDED
#define MHK_PARTICLE_LIGHT_INCLUDED

#include "MHKDetail.hlsl"

#define MHK_PARTICLE_SUN_SHARE 0.5
#define MHK_PARTICLE_FLASH_SHARE 0.6

half3 MHKParticleSceneLight(half amount)
{
    half3 light = 1;
    UNITY_BRANCH
    if (amount > 0)
        light = lerp(half3(1, 1, 1), saturate(MHKAmbientAverage() + _MainLightColor.rgb * MHK_PARTICLE_SUN_SHARE), amount);
    return light;
}

float2 MHKParticleScreenUV(float4 positionCS)
{
    float2 uv = float2(positionCS.x, positionCS.y * _ProjectionParams.x) / max(positionCS.w, 1e-4) * 0.5 + 0.5;
    return clamp(uv, 0.0, 0.999);
}

half3 MHKParticleLampLight(float3 world, float4 positionCS)
{
    half3 light = 0;
    #if defined(_ADDITIONAL_LIGHTS)
        InputData inputData = (InputData)0;
        inputData.positionWS = world;
        inputData.normalizedScreenSpaceUV = MHKParticleScreenUV(positionCS);
        uint lightCount = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(lightCount)
            Light l = GetAdditionalLight(lightIndex, world);
            light += l.color * l.distanceAttenuation;
        LIGHT_LOOP_END
    #endif
    return light;
}

half3 MHKParticleLight(float3 world, float4 positionCS, half sceneAmount, half lampShare)
{
    half3 lamps = 0;
    UNITY_BRANCH
    if (lampShare > 0 && !MHK_DETAIL_LOW) lamps = saturate(MHKParticleLampLight(world, positionCS) * lampShare);
    return MHKParticleSceneLight(sceneAmount) + lamps + _MHKFlash.rgb * MHK_PARTICLE_FLASH_SHARE;
}

#endif
