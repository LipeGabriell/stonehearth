// A zone marked on the ground, as Stonehearth draws its designations: the area tinted in its
// kind's colour, block by block in two shades (a checker), a stronger band round its edge.
Shader "Hearth/Zone"
{
    Properties
    {
        _Color ("Colour (rgb) and edge alpha (a)", Color) = (0.2, 0.53, 1, 0.8)
        _Fill ("Fill alpha, the two shades of the checker", Vector) = (0.16, 0.24, 0, 0)
        _Size ("Size in blocks (x, z)", Vector) = (4, 4, 0, 0)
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float4 _Fill;
            float4 _Size;
            float _Edge;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.uv * _Size.xy;                      // in blocks from the corner
                float edge = min(min(p.x, p.y), min(_Size.x - p.x, _Size.y - p.y));
                if (edge < _Edge) return half4(_Color.rgb, _Color.a);
                float checker = fmod(floor(p.x) + floor(p.y), 2.0);
                return half4(_Color.rgb, lerp(_Fill.x, _Fill.y, checker));
            }
            ENDHLSL
        }
    }
}
