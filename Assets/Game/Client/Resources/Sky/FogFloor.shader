// The fog floor (EdgeFog): a plane under the eye, wide to the horizon, in the fog's colour. It is
// pushed to the back of the depth, so everything drawn stands in front of it and it shows only
// where nothing is: past the edge of what is drawn, past the world's edge, in a column still
// loading. Looking down from high up, what lies beyond the drawn land is fog, not the sky nor the
// void under the terrain.
Shader "Hearth/Fog Floor"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+40" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "FogFloor"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Game/Voxels/Shaders/HearthFog.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                // At the very back of the depth (in front of the sky, which is drawn at the back
                // itself), whatever the plane's true distance: anything drawn wins over it.
            #if UNITY_REVERSED_Z
                o.positionCS.z = o.positionCS.w * 1e-6;
            #else
                o.positionCS.z = o.positionCS.w * (1.0 - 1e-6);
            #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                return half4(ClampExposed(GetPreExposureMultiplier() * HearthFogColor()), 1.0);
            }
            ENDHLSL
        }
    }
}
