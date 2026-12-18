// Rain and snow, all on the GPU: one mesh of little boxes made once (a unit box per drop, with
// the drop's own random numbers), and the vertex shader puts each where it is now: anchored in
// the world on a lattice that wraps round the place the camera looks at (so moving the camera
// never drags the rain along), falling and starting again from the top, carried a little by the
// wind, swaying if it is snow. Drops past the amount falling now fold away to nothing. Square
// drops, unlit, faded into the fog like everything far.
Shader "Hearth/Precipitation"
{
    Properties
    {
        _Color ("Colour", Color) = (0.72, 0.82, 0.92, 1)
        _Center ("Centre (world)", Vector) = (0, 0, 0, 0)
        _Area ("Width of the box round the centre", Float) = 96
        _Height ("Height of the box", Float) = 40
        _Speed ("Fall, blocks a second", Float) = 18
        _Size ("Drop size (x, y, z)", Vector) = (0.08, 0.5, 0.08, 0)
        _Amount ("Share of the drops falling (0..1)", Range(0, 1)) = 1
        _Wind ("Wind (x, z) and how far it carries a drop a block down (z)", Vector) = (0, 0, 0.1, 0)
        _Sway ("Sideways sway (blocks)", Float) = 0
        _Near ("No drops closer to the camera than this (blocks)", Float) = 9
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+20" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Precipitation"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Game/Voxels/Shaders/HearthFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float4 _Center;
            float _Area;
            float _Height;
            float _Speed;
            float4 _Size;
            float _Amount;
            float4 _Wind;
            float _Sway;
            float _Near;
            CBUFFER_END

            // position: the corner of a unit box (each axis -0.5 or 0.5); uv: the drop's x, z and
            // phase (0..1), and the share of the amount from which it falls (0..1).
            struct Attributes { float4 positionOS : POSITION; float4 drop : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float shade : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 c = _Center.xyz;
                float halfArea = _Area * 0.5;
                // The drop's place on a lattice one box wide, the copy that lies in the box round c.
                float x = c.x - halfArea + frac(v.drop.x - (c.x - halfArea) / _Area) * _Area;
                float z = c.z - halfArea + frac(v.drop.y - (c.z - halfArea) / _Area) * _Area;
                float top = c.y + _Height * 0.5;
                float fallen = frac(v.drop.z + _Time.y * _Speed / _Height) * _Height;
                float y = top - fallen;
                // The wind carries it the further the longer it has fallen; snow sways too.
                x += _Wind.x * fallen * _Wind.z;
                z += _Wind.y * fallen * _Wind.z;
                float phase = v.drop.z * 6.2832 + _Time.y * 1.3;
                x += sin(phase) * _Sway;
                z += cos(phase * 0.8) * _Sway;
                float shown = step(v.drop.w, _Amount);
                // None right at the camera: there a drop would be a big bar across the view.
                float3 toEye = float3(x, top - fallen, z) - _WorldSpaceCameraPos;
                shown *= step(_Near * _Near, dot(toEye, toEye));
                float3 world = float3(x, y, z) + v.positionOS.xyz * _Size.xyz * shown;
                o.positionCS = TransformWorldToHClip(world);
                o.positionWS = world;
                // Lighter on top, a touch darker below: a box, not a flat sticker.
                o.shade = v.positionOS.y > 0 ? 1.0 : 0.82;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 col = _Color.rgb * i.shade;
                return half4(HearthMixFog(col, i.positionWS, i.positionCS), 1.0);
            }
            ENDHLSL
        }
    }
}
