// The hovered thing's outline: each of its parts drawn again a little bigger (pushed out from the
// part's middle and along its faces), in flat white, only outside the silhouette OutlineMask marked.
Shader "Hearth/OutlineShell"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 1, 1, 1)
        _Width ("Width (blocks)", Float) = 0.06
        _Center ("The part's middle (world)", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+51" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "OutlineShell"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Cull Off
            Stencil
            {
                Ref 64
                ReadMask 64
                Comp NotEqual
            }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Game/Voxels/Shaders/HearthFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _Width;
            float4 _Center;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                float3 normal = TransformObjectToWorldNormal(v.normalOS);
                float3 away = world - _Center.xyz;
                float3 dir = normalize(normalize(away + float3(0, 1e-4, 0)) + normal);
                o.positionWS = world + dir * _Width;
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target { return half4(HearthMixFog(_Color.rgb, i.positionWS, i.positionCS), 1); }
            ENDHLSL
        }
    }
}
