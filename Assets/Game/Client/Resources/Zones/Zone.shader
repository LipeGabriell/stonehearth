// A zone marked on the ground, as Stonehearth draws its designations: the area tinted in its
// kind's colour, block by block in two shades (a checker), a stronger band round its edge.
Shader "Hearth/Zone"
{
    Properties
    {
        _Color ("Colour (rgb) and edge alpha (a)", Color) = (0.2, 0.53, 1, 0.8)
        _Fill ("Fill alpha, the two shades of the checker", Vector) = (0.16, 0.24, 0, 0)
        _Size ("Size in blocks (x, z)", Vector) = (4, 4, 0, 0)
        _Cells ("Drawn cell by cell, each with the sides that are edges", Float) = 0
        _Edge ("Edge band width (blocks)", Float) = 0.12
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Zone"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Game/Voxels/Shaders/HearthFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float4 _Fill;
            float4 _Size;
            float _Edge;
            float _Cells;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 sides : TEXCOORD1; float2 cell : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 sides : TEXCOORD1; float2 cell : TEXCOORD2; float3 positionWS : TEXCOORD3; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                o.sides = v.sides;
                o.cell = v.cell;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.uv * _Size.xy;                      // in blocks from the corner
                float edge = min(min(p.x, p.y), min(_Size.x - p.x, _Size.y - p.y));
                if (_Cells > 0.5)
                {
                    float4 d = float4(i.cell, 1.0 - i.cell) + (1.0 - i.sides); // left, near, right, far
                    edge = min(min(d.x, d.y), min(d.z, d.w));
                }
                // A mark on the ground: it goes into the fog with the ground under it.
                half3 colour = HearthMixFog(_Color.rgb, i.positionWS, i.positionCS);
                if (edge < _Edge) return half4(colour, _Color.a);
                float checker = fmod(floor(p.x) + floor(p.y), 2.0);
                return half4(colour, lerp(_Fill.x, _Fill.y, checker));
            }
            ENDHLSL
        }
    }
}
