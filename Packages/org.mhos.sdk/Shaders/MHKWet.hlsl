#ifndef MHK_WET_INCLUDED
#define MHK_WET_INCLUDED

#include "MHKRain.hlsl"

#define MHK_WET_WALL 0.3
#define MHK_WET_ALBEDO 0.62
#define MHK_PUDDLE_ALBEDO 0.4
#define MHK_WET_GLOSS 40.0
#define MHK_PUDDLE_GLOSS 360.0
#define MHK_WET_SHINE 0.22
#define MHK_WET_SKY 0.55
#define MHK_PUDDLE_SKY 0.68
#define MHK_PUDDLE_SCALE 0.22
#define MHK_PUDDLE_SHINE 0.4

struct MHKWetSurface
{
    half amount;
    half puddle;
    half3 normal;
    half3 view;
    float gloss;
    half shine;
    half crest;
    half uncovered;
};

half MHKWetMaterial()
{
    #if defined(_FLIPBOOK)
        return 0;
    #else
        return any(_UVScroll.xy != 0.0) || _DstBlend != 0.0 || _Fog < 0.5 ? 0 : saturate(_WetMask);
    #endif
}

half MHKWetFacing(half3 n)
{
    return saturate(n.y * 4.0 + 1.0) * lerp(MHK_WET_WALL, 1.0, smoothstep(0.35, 0.85, n.y));
}

half MHKPuddle(float2 xz, half up, half ground)
{
    float field = MHKWetNoise(xz * MHK_PUDDLE_SCALE);
    UNITY_BRANCH
    if (!MHK_DETAIL_LOW) field = field * 0.7 + MHKWetNoise(xz * (MHK_PUDDLE_SCALE * 3.7) + 19.3) * 0.3;
    float threshold = lerp(1.0, lerp(0.98, 0.68, _MHKWet.y), ground);
    return smoothstep(threshold, threshold + 0.05, field) * smoothstep(0.965, 0.99, up) * step(0.001, _MHKWet.y);
}

MHKWetSurface MHKWetSurfaceAt(float3 positionWS, half3 n)
{
    MHKWetSurface w = (MHKWetSurface)0;
    w.uncovered = -1;
    UNITY_BRANCH
    if (_MHKWet.x <= 0.0) return w;
    half material = MHKWetMaterial() * (1.0 - _Emission);
    UNITY_BRANCH
    if (material <= 0.0) return w;
    float2 rp = positionWS.xz * MHK_RIPPLE_SCALE;
    float rippleWidth = max(fwidth(rp.x), fwidth(rp.y));
    half faceUp = abs(normalize(cross(ddy(positionWS), ddx(positionWS))).y);
    half ground;
    half uncovered = MHKWetUncovered(positionWS, ground);
    w.uncovered = uncovered;
    w.amount = _MHKWet.x * MHKWetFacing(n) * uncovered * material;
    UNITY_BRANCH
    if (w.amount <= 0.0 && ground * material <= 0.0) return w;
    w.puddle = MHKPuddle(positionWS.xz, min(n.y, faceUp), ground) * material;
    w.view = SafeNormalize(GetWorldSpaceViewDir(positionWS));
    half3 ripple = MHKRipples(positionWS.xz, rippleWidth) * (w.puddle * uncovered);
    half3 level = normalize(lerp(n, half3(0, 1, 0), w.puddle));
    w.normal = normalize(level + half3(ripple.x, 0, ripple.y) * MHK_RIPPLE_SLOPE);
    w.gloss = lerp(MHK_WET_GLOSS, MHK_PUDDLE_GLOSS, w.puddle);
    w.shine = lerp(MHK_WET_SHINE * w.amount, MHK_PUDDLE_SHINE, w.puddle) * _WetShineScale;
    w.crest = ripple.z;
    return w;
}

half MHKWetAlbedo(MHKWetSurface w)
{
    return lerp(lerp(1.0, MHK_WET_ALBEDO, w.amount), MHK_PUDDLE_ALBEDO, w.puddle);
}

half3 MHKWetSpecular(Light l, half3 n, MHKWetSurface w)
{
    float3 h = SafeNormalize(float3(l.direction) + float3(w.view));
    float highlight = pow(saturate(dot(float3(w.normal), h)), w.gloss);
    half lit = l.distanceAttenuation * l.shadowAttenuation * step(0.0, dot(n, l.direction)) * w.shine;
    return l.color * (half(highlight) * lit);
}

half3 MHKWetShine(half3 col, half3 n, MHKWetSurface w, Light mainLight, half3 specular)
{
    half3 r = reflect(-w.view, w.normal);
    half3 sky = lerp(MHKAmbientCube(r), unity_FogColor.rgb, 1.0 - saturate(r.y * 2.5)) * lerp(MHK_WET_SKY, MHK_PUDDLE_SKY, w.puddle);
    half fresnel = 0.04 + 0.96 * pow(1.0 - saturate(dot(w.normal, w.view)), 5.0);
    half reflection = saturate((fresnel + w.crest * MHK_RIPPLE_CREST) * w.shine);
    half3 highlights = MHKWetSpecular(mainLight, n, w) + specular;
    return lerp(col, sky * _Tint.rgb, reflection) + highlights * _Tint.rgb;
}

#endif
