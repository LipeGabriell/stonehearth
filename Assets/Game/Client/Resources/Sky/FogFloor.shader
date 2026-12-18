// The fog floor (EdgeFog): a plane under the eye, endless, in the fog's colour. Drawn as one
// triangle over the whole screen at the very back of the depth: a pixel takes the fog's colour
// where its view ray goes down (it would meet the plane) and nothing is drawn in front of it, so
// it shows only where nothing is: past the edge of what is drawn, past the world's edge, in a
// column still loading. Looking down from high up, what lies beyond the drawn land is fog, never
// the sky nor the void under the terrain. (Endless, its far edge is the horizon itself.)
Shader "Hearth/Fog Floor"
{
    Properties { }
    SubShader
    {
        // After the sky (which writes no depth) and before the water: over the sky below the
        // horizon, behind every solid thing.
        Tags { "RenderType" = "Opaque" "Queue" = "Transparent-1" "RenderPipeline" = "UniversalPipeline" }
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

            // positionOS.xy: the triangle's corner in clip space (EdgeFog's mesh).
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 world : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                // At the back of the depth: whatever is drawn stands in front of it.
            #if UNITY_REVERSED_Z
                o.positionCS = float4(v.positionOS.xy, 1e-6, 1.0);
            #else
                o.positionCS = float4(v.positionOS.xy, 1.0 - 1e-6, 1.0);
            #endif
                // A point of the world on this pixel's ray, kept homogeneous: it is linear across
                // the screen, so the triangle carries it to every pixel exactly.
                o.world = mul(UNITY_MATRIX_I_VP, float4(v.positionOS.xy, 0.5, 1.0));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 onRay = i.world.xyz / i.world.w;
                clip(_WorldSpaceCameraPos.y - onRay.y); // the ray goes up: the sky's
                return half4(ClampExposed(GetPreExposureMultiplier() * HearthFogColor()), 1.0);
            }
            ENDHLSL
        }
    }
}
