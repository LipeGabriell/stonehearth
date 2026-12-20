// Hearth: the fog at the edge of what is drawn (BASE-1). It is measured flat, across the ground,
// from the point the camera looks at, not from the eye: none near the middle, growing in a
// straight line from where it starts to where it closes, closed beyond (EdgeFog sets the three
// values once a frame). The weather's fog (Unity's, by distance from the eye) still counts: the
// thicker of the two wins. Everything drawn in the world mixes its colour through here.
#ifndef HEARTH_FOG_INCLUDED
#define HEARTH_FOG_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

// xy: the centre (world x, z); z: where the fog starts, w: where it closes (blocks, flat).
// w of 0: no edge fog (before the game sets it: menus, previews, tests without a camera rig).
float4 _HearthFogArea;
// The fog's colour (RenderSettings.fogColor, linear): the sky's at the horizon.
float4 _HearthFogColor;

// 0 inside the clear middle .. 1 closed, by the flat distance from the centre.
half HearthEdgeFog(float3 positionWS)
{
    if (_HearthFogArea.w <= 0.0) return 0.0;
    float d = distance(positionWS.xz, _HearthFogArea.xy);
    return saturate((d - _HearthFogArea.z) / max(_HearthFogArea.w - _HearthFogArea.z, 1e-3));
}

// The weather's fog at a fragment (SV_Position), 0 none .. 1 closed.
half HearthWeatherFog(float4 positionCS)
{
    if (DistanceFogAvailable() && IsFogEnabled())
        return 1.0 - DistanceFogOcclusionFactor(DistanceFogNearToFarZ(positionCS));
    return 0.0;
}

// How much fog a fragment takes: the thicker of the edge's and the weather's.
half HearthFogAmount(float3 positionWS, float4 positionCS)
{
    return max(HearthEdgeFog(positionWS), HearthWeatherFog(positionCS));
}

half3 HearthFogColor()
{
    return _HearthFogArea.w > 0.0 ? half3(_HearthFogColor.rgb) : half3(unity_FogColor.rgb);
}

// A colour seen through the fog.
half3 HearthMixFog(half3 colour, float3 positionWS, float4 positionCS)
{
    return lerp(colour, HearthFogColor(), HearthFogAmount(positionWS, positionCS));
}

#endif
