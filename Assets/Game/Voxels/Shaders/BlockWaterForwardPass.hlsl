// Hearth: URP's SimpleLitForwardPass.hlsl, with the light worked out per block (InitializeInputData)
// and the water's look (HearthWater) on the surface.
#ifndef UNIVERSAL_SIMPLE_LIT_PASS_INCLUDED
#define UNIVERSAL_SIMPLE_LIT_PASS_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLitInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
#include "HearthFog.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLitFeatures.hlsl"

// Realtime shadows are never sampled when Receive Shadows is off at compile time;
// drop the vertex shadow-coord interpolator.
#if _RECEIVE_SHADOWS_OFF_STATICALLY_ENABLED
    #undef USE_VERTEX_SHADOW_COORD_INTERPOLATOR
    #define USE_VERTEX_SHADOW_COORD_INTERPOLATOR 0
#endif

#if FEATURES_NORMALMAP
#define REQUIRES_WORLD_SPACE_TANGENT_INTERPOLATOR 1
#endif

struct Attributes
{
    float4 positionOS    : POSITION;
    float3 normalOS      : NORMAL;
    float4 tangentOS     : TANGENT;
    float2 texcoord      : TEXCOORD0;
    float2 staticLightmapUV    : TEXCOORD1;
    float2 dynamicLightmapUV    : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

// Under the ground (the water mesher): the whole part of the u says how dark (a cave's water).
float _CaveLightFloor;

struct Varyings
{
    float2 uv                       : TEXCOORD0;
    half dark                       : TEXCOORD7;

    float3 positionWS                  : TEXCOORD1;    // xyz: posWS

    #if defined(REQUIRES_WORLD_SPACE_TANGENT_INTERPOLATOR)
        half4 normalWS                 : TEXCOORD2;    // xyz: normal, w: viewDir.x
        half4 tangentWS                : TEXCOORD3;    // xyz: tangent, w: viewDir.y
        half4 bitangentWS              : TEXCOORD4;    // xyz: bitangent, w: viewDir.z
    #else
        half3  normalWS                : TEXCOORD2;
    #endif

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        URP_LIGHT_ACCUM4 fogFactorAndVertexLight  : TEXCOORD5; // x: fogFactor, yzw: vertex light
    #else
        half  fogFactor                 : TEXCOORD5;
    #endif

    #if USE_VERTEX_SHADOW_COORD_INTERPOLATOR
        float4 shadowCoord             : TEXCOORD6;
    #endif

#if USE_LIGHTMAP_UV_INTERPOLATOR
    float2 staticLightmapUV         : LIGHTMAPUV;
#endif
#if USE_VERTEX_SH_INTERPOLATOR
    half3 vertexSH                  : VERTEXSH;
#endif
#if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
    float2 dynamicLightmapUV        : DYNLIGHTMAPUV;
#endif

#ifdef USE_APV_PROBE_OCCLUSION
    float4 probeOcclusion           : PROBEOCCLUSION;
#endif

    float4 positionCS                  : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

// The sky's colour now, for the water to reflect (DayNight sets it every frame; a fair sky until then).
float4 _WaterSky;
// The current (WaterFlowMap): rg the flow over the world (0.5 still), xy of _WaterFlowSize the
// world's size, z the most speed, w 1 when there is a map.
TEXTURE2D(_WaterFlow);
SAMPLER(sampler_WaterFlow);
float4 _WaterFlowSize;

float HearthHash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

float HearthNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = HearthHash(i), b = HearthHash(i + float2(1, 0)), c = HearthHash(i + float2(0, 1)), d = HearthHash(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// The water's look, all in half-block squares (nothing round, nothing smooth: water in the world's
// squares). On top: ripples stepping each square between three shades; the sky in it, more of it
// the lower one looks across, with clouds drifting over in the reflection; and now and then a square
// catching the sun, more of them looking toward it. On the sides: bands running down, the water
// pouring over. Bottoms are left as they are.
void HearthWater(float3 positionWS, float3 normalWS, inout URP_LIGHT_ACCUM4 color)
{
    float t = _Time.y;
    // Tint the lit atlas sample without changing its shadow intensity.
    color.rgb *= float3(0.52,1.08,0.91);
    if (normalWS.y < 0.5)
    {
        if (normalWS.y < -0.5) return;
        float along = abs(normalWS.x) > 0.5 ? positionWS.z : positionWS.x;
        float column = floor(along * 2.0);
        float band = floor(positionWS.y * 3.0 + t * 6.0 + HearthHash(float2(column, 7.0)) * 3.0);
        float lit = step(frac(band / 3.0), 0.2);
        color.rgb *= 1.0 + lit * 0.16;
        color.a = saturate(color.a + lit * 0.08);
        return;
    }

    // Each eighth-block square samples the current at its centre. The
    // pattern steps from square to square, never a speckle of pixels (a current read per pixel,
    // times the game's time, gave every pixel its own fleck). The speed comes in quarter steps so
    // neighbouring squares of one river move together.
    float2 centre = (floor(positionWS.xz * 8.0) + 0.5) * 0.125;
    float2 flow = float2(0.0, 0.0);
    if (_WaterFlowSize.w > 0.5)
    {
        float4 f = SAMPLE_TEXTURE2D_LOD(_WaterFlow, sampler_WaterFlow, centre / _WaterFlowSize.xy, 0);
        flow = round((f.rg - 0.5) * 2.0 * _WaterFlowSize.z * 4.0) * 0.25;
    }
    float2 drift = centre - flow * t;
    float2 cell = floor(drift * float2(3.0,6.0));
    float h = HearthHash(cell);
    float speed = length(flow);
    float fleck = step(0.988, HearthHash(cell * float2(1.3, 0.7) + 11.0)) * saturate(speed - 0.3);
    color.rgb = lerp(color.rgb, float3(0.95, 0.98, 1.0), fleck * 0.55);
    color.a = saturate(color.a + fleck * 0.15);

    // Ripples: two long waves crossing.
    float wave = sin(t * 1.4 + cell.x * 0.45 + cell.y * 0.3 + h * 1.5) * 0.6 + sin(t * 0.9 - cell.y * 0.55 + h * 4.0) * 0.4;
    float shade = floor((wave * 0.5 + 0.5) * 2.999) * 0.5 - 0.5;
    color.rgb *= 1.0 + shade * 0.14;

    // The sky in it, in steps, and clouds drifting over in the reflection.
    float3 sky = _WaterSky.a > 0.0 ? _WaterSky.rgb : float3(0.66, 0.81, 0.89);
    float3 eye = normalize(_WorldSpaceCameraPos - float3(centre.x, positionWS.y, centre.y));
    float fresnel = floor(pow(1.0 - saturate(eye.y), 1.5) * 4.0 + 0.5) * 0.25;
    color.rgb = lerp(color.rgb, sky, 0.05 + fresnel * 0.35);
    float3 r = reflect(-eye, float3(0.0, 1.0, 0.0));
    float2 onSky = centre + r.xz / max(r.y, 0.25) * 24.0;
    float cloud = step(0.62, HearthNoise(onSky / 7.0 + t * float2(0.06, 0.025)));
    color.rgb = lerp(color.rgb, lerp(sky, float3(1.0, 1.0, 1.0), 0.7), cloud * 0.10);
    color.a = saturate(color.a + fresnel * 0.2 + cloud * 0.08);

    // Glints: each square, now and then, flashes whole for a moment.
    Light sun = GetMainLight();
    float facing = saturate(normalize(sun.direction + eye).y);
    float tick = floor(t * 3.0 + h * 17.0);
    float spark = HearthHash(cell + tick * float2(1.7, 3.1));
    float rate = lerp(0.006, 0.06, pow(facing, 8.0));
    color.rgb += step(1.0 - rate, spark) * sun.color * 0.52;
}

void InitializeInputData(Varyings input, half3 normalTS, out InputData inputData)
{
    inputData = (InputData)0;

    inputData.positionWS = input.positionWS;
#if defined(DEBUG_DISPLAY)
    inputData.positionCS = input.positionCS;
#endif

    #if defined(REQUIRES_WORLD_SPACE_TANGENT_INTERPOLATOR)
        half3 viewDirWS = half3(input.normalWS.w, input.tangentWS.w, input.bitangentWS.w);
        if (UseNormalMap())
        {
            inputData.tangentToWorld = half3x3(input.tangentWS.xyz, input.bitangentWS.xyz, input.normalWS.xyz);
            inputData.normalWS = TransformTangentToWorld(normalTS, inputData.tangentToWorld);
        }
        else
        {
            inputData.normalWS = input.normalWS.xyz;
        }
    #else
        half3 viewDirWS = GetWorldSpaceNormalizeViewDir(inputData.positionWS);
        inputData.normalWS = input.normalWS;
    #endif

    inputData.normalWS = NormalizeNormalPerPixel(inputData.normalWS, UseNormalMap());
    viewDirWS = SafeNormalize(viewDirWS);

    inputData.viewDirectionWS = viewDirWS;

    #if USE_VERTEX_SHADOW_COORD_INTERPOLATOR
        inputData.shadowCoord = ShadowCoordInterpolatorAvailable() ? input.shadowCoord : TransformWorldToShadowCoord(inputData.positionWS, IsSurfaceTypeTransparent());
    #else
        inputData.shadowCoord = MainLightShadowsAvailable() ? TransformWorldToShadowCoord(inputData.positionWS, IsSurfaceTypeTransparent()) : float4(0, 0, 0, 0);
    #endif

    // Light in blocks, as Stonehearth's light field: every light is worked out at the middle of
    // the open block in front of the surface, so lamplight, firelight and the clouds' shadows fall
    // in squares. The sun's shadows were placed just above, from the true position, and stay sharp.
    inputData.positionWS = floor(input.positionWS + inputData.normalWS * 0.05) + 0.5;

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        inputData.vertexLighting = input.fogFactorAndVertexLight.yzw;
    #else
        inputData.vertexLighting = half3(0, 0, 0);
    #endif

    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

    #if defined(DEBUG_DISPLAY)
    #if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
    inputData.dynamicLightmapUV = input.dynamicLightmapUV;
    #endif
    #if USE_LIGHTMAP_UV_INTERPOLATOR
    inputData.staticLightmapUV = input.staticLightmapUV;
    #endif
    #if USE_VERTEX_SH_INTERPOLATOR
    inputData.vertexSH = input.vertexSH;
    #endif
    #if defined(USE_APV_PROBE_OCCLUSION)
    inputData.probeOcclusion = input.probeOcclusion;
    #endif
    #endif

    inputData.preExposureMultiplier = GetPreExposureMultiplier();
}

void InitializeBakedGIData(Varyings input, inout InputData inputData)
{
    GIParams giParams = (GIParams)0;

    #if USE_LIGHTMAP_UV_INTERPOLATOR
    giParams.staticLightmapUV = input.staticLightmapUV;
    #endif
    #if USE_VERTEX_SH_INTERPOLATOR
    giParams.vertexSH = input.vertexSH;
    #endif
    #if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
    giParams.dynamicLightmapUV = input.dynamicLightmapUV;
    #endif
    #ifdef USE_APV_PROBE_OCCLUSION
    giParams.vertexProbeOcclusion = input.probeOcclusion;
    #endif

    giParams.positionWS = inputData.positionWS;
    giParams.normalWS = inputData.normalWS;
    giParams.viewDirWS = inputData.viewDirectionWS;
    giParams.positionSS = input.positionCS.xy;
    giParams.isSurfaceTypeTransparent = IsSurfaceTypeTransparent();

    InitializeBakedGI(giParams, inputData.bakedGI, inputData.shadowMask);
}

///////////////////////////////////////////////////////////////////////////////
//                  Vertex and Fragment functions                            //
///////////////////////////////////////////////////////////////////////////////

// Used in Standard (Simple Lighting) shader
Varyings LitPassVertexSimple(Attributes input)
{
    Varyings output = (Varyings)0;

    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

    VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
    VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);

        half fogFactor = 0;

    float darkness = floor(input.texcoord.x);
    input.texcoord.x -= darkness;
    output.dark = darkness;
    output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
    output.positionWS.xyz = vertexInput.positionWS;
    output.positionCS = vertexInput.positionCS;

#if defined(REQUIRES_WORLD_SPACE_TANGENT_INTERPOLATOR)
    half3 viewDirWS = GetWorldSpaceViewDir(vertexInput.positionWS);
    output.normalWS = half4(normalInput.normalWS, viewDirWS.x);
    output.tangentWS = half4(normalInput.tangentWS, viewDirWS.y);
    output.bitangentWS = half4(normalInput.bitangentWS, viewDirWS.z);
#else
    output.normalWS = NormalizeNormalPerVertex(normalInput.normalWS);
#endif

#if USE_LIGHTMAP_UV_INTERPOLATOR
    output.staticLightmapUV = TransformLightmapUV(input.staticLightmapUV.xy, unity_LightmapST);
#endif
#if USE_VERTEX_SH_INTERPOLATOR
    #ifdef USE_APV_PROBE_OCCLUSION
    output.vertexSH = SampleProbeSHVertex(vertexInput.positionWS, output.normalWS.xyz, GetWorldSpaceNormalizeViewDir(vertexInput.positionWS), output.probeOcclusion);
    #else
    output.vertexSH = SampleProbeSHVertex(vertexInput.positionWS, output.normalWS.xyz, GetWorldSpaceNormalizeViewDir(vertexInput.positionWS));
    #endif
#endif
#if USE_DYNAMICLIGHTMAP_UV_INTERPOLATOR
    output.dynamicLightmapUV = TransformLightmapUV(input.dynamicLightmapUV.xy, unity_DynamicLightmapST);
#endif

    #ifdef _ADDITIONAL_LIGHTS_VERTEX
        URP_LIGHT_ACCUM3 vertexLight = VertexLighting(vertexInput.positionWS, normalInput.normalWS);
        output.fogFactorAndVertexLight = URP_LIGHT_ACCUM4(fogFactor, vertexLight);
    #else
        output.fogFactor = fogFactor;
    #endif

    #if USE_VERTEX_SHADOW_COORD_INTERPOLATOR
        output.shadowCoord = ShadowCoordInterpolatorAvailable() ? GetShadowCoord(vertexInput, IsSurfaceTypeTransparent()) : float4(0, 0, 0, 0);
    #endif

    return output;
}

// Used for StandardSimpleLighting shader
void LitPassFragmentSimple(
    Varyings input
    , out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

    SurfaceData surfaceData;
    InitializeSimpleLitSurfaceData(input.uv, surfaceData,
        UseSpecGlossMap(), UseSpecularColor(), UseGlossinessFromBaseAlpha(),
        UseAlphaModulate(), UseNormalMap(), UseEmission());

    LODFadeCrossFade(input.positionCS);

    InputData inputData;
    InitializeInputData(input, surfaceData.normalTS, inputData);
    SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));

#if defined(_DBUFFER)
    if (!IsSurfaceTypeTransparent())
        ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData, IsSpecularSetup());
#endif

    InitializeBakedGIData(input, inputData);

    URP_LIGHT_ACCUM4 color = UniversalFragmentBlinnPhong(inputData, surfaceData,
        UseSpecGlossMap() || UseSpecularColor(), UseAlphaPremultiply(),
        ReceiveShadows(), IsSurfaceTypeTransparent());
    HearthWater(input.positionWS, inputData.normalWS, color);
    half lit = input.dark < 0.5 ? 1.0 : input.dark < 1.5 ? 0.6 : input.dark < 2.5 ? 0.33 : 0.12;
    color.rgb *= max(lit, _CaveLightFloor);
    // The fog at the edge of what is drawn, or the weather's, whichever is thicker (HearthFog.hlsl).
    color.rgb = ClampExposed(inputData.preExposureMultiplier * HearthMixFog(color.rgb, input.positionWS, input.positionCS));
#if defined(_TRANSPARENT_RECEIVE_FOG)
    if (IsSurfaceTypeTransparent())
        color.rgb = MixVolumetricFog(color.rgb, color.a, _Blend, UseAlphaPremultiply(), input.positionCS);
#endif
    color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent());

    outColor = color;

#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
