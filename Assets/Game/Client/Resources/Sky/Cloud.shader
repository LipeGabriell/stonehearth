// The clouds: blocky, flat-shaded by face (white tops, pale sides, shaded undersides), tinted by
// the sky's colour now (pink at dusk, grey-blue at night), and fading into the fog far away like
// the land. Opaque: a cloud is a thing up there, the camera can climb into it.
Shader "Hearth/Cloud"
{
    Properties
    {
        _CloudLight ("Lit colour", Color) = (1, 1, 1, 1)
        _CloudShade ("Shaded colour", Color) = (0.78, 0.82, 0.9, 1)
        _Fade ("Shown (dithered in squares)", Range(0, 1)) = 1
        _Near ("No cloud closer to the eye than this (blocks; dithered in squares)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Cloud"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Game/Voxels/Shaders/HearthFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _CloudLight;
            float4 _CloudShade;
            float _Fade;
            float _Near;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionWS = p.positionWS;
                return o;
            }

            // A 4x4 ordered dither in chunky screen squares: a layer coming in shows square by square.
            float Bayer(float2 p)
            {
                const float m[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
                int2 q = int2(fmod(floor(p / 3.0), 4.0));
                return (m[q.y * 4 + q.x] + 0.5) / 16.0;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float eye = distance(i.positionWS, _WorldSpaceCameraPos);
                float shown = _Near > 0.0 ? saturate((eye - _Near) / (_Near * 0.35 + 1.0)) : 1.0;
                clip(min(_Fade, shown) - Bayer(i.positionCS.xy));
                float3 n = normalize(i.normalWS);
                // Three tones by face, no gradients: top, sides, underside.
                float3 c = n.y > 0.5 ? _CloudLight.rgb : n.y < -0.5 ? _CloudShade.rgb * 0.95 : lerp(_CloudShade.rgb, _CloudLight.rgb, abs(n.x) > 0.5 ? 0.55 : 0.35);
                // Up in the bright air only some of the haze, the weather's or the edge's: a cloud
                // near the eye is often past the drawn edge, and taking all of it there it would
                // stand in front of the land as a wall of fog.
                c = lerp(c, HearthFogColor(), HearthFogAmount(i.positionWS, i.positionCS) * 0.45);
                return half4(c, 1.0);
            }
            ENDHLSL
        }
    }
}
