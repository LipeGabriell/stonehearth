// A lightning strike, drawn in one go: its bolt and branches (boxes along the zig-zag, built
// once when it strikes) and the sparks where it landed, which the vertex shader throws up and
// lets fall back with the strike's age. Unlit and bright: it is light itself.
Shader "Hearth/Bolt"
{
    Properties
    {
        _Core ("Bolt", Color) = (0.95, 0.97, 1, 1)
        _Edge ("Branches", Color) = (0.72, 0.8, 1, 1)
        _Spark ("Sparks", Color) = (1, 0.95, 0.75, 1)
        _Age ("Seconds since it struck", Float) = 0
        _Shown ("The bolt shows now (it flickers)", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+30" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Bolt"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Game/Voxels/Shaders/HearthFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Core;
            float4 _Edge;
            float4 _Spark;
            float _Age;
            float _Shown;
            CBUFFER_END

            // position: the box's centre in the world; uv0: its corner offset (already sized) and
            // what it is (0 bolt, 1 branch, 2 spark); uv1: a spark's throw (blocks a second).
            struct Attributes { float4 positionOS : POSITION; float4 corner : TEXCOORD0; float4 velocity : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 color : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float kind = v.corner.w;
                float spark = step(1.5, kind);
                float shown = spark > 0.5 ? step(_Age, 0.35) : step(0.5, _Shown);
                float3 centre = v.positionOS.xyz + spark * (v.velocity.xyz * _Age + float3(0, -9, 0) * _Age * _Age);
                o.positionWS = centre + v.corner.xyz * shown;
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = spark > 0.5 ? _Spark.rgb : kind > 0.5 ? _Edge.rgb : _Core.rgb;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                return half4(HearthMixFog(i.color, i.positionWS, i.positionCS), 1.0);
            }
            ENDHLSL
        }
    }
}
