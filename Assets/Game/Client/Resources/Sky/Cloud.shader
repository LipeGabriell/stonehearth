// The clouds: blocky, flat-shaded by face (white tops, pale sides, shaded undersides), tinted by
// the sky's colour now (pink at dusk, grey-blue at night), and fading into the fog far away like
// the land. Opaque: a cloud is a thing up there, the camera can climb into it.
Shader "Hearth/Cloud"
{
    Properties
    {
        _CloudLight ("Lit colour", Color) = (1, 1, 1, 1)
        _CloudShade ("Shaded colour", Color) = (0.78, 0.82, 0.9, 1)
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

            CBUFFER_START(UnityPerMaterial)
            float4 _CloudLight;
            float4 _CloudShade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                // Three tones by face, no gradients: top, sides, underside.
                float3 c = n.y > 0.5 ? _CloudLight.rgb : n.y < -0.5 ? _CloudShade.rgb * 0.95 : lerp(_CloudShade.rgb, _CloudLight.rgb, abs(n.x) > 0.5 ? 0.55 : 0.35);
                c = lerp(c, MixFog(c, i.fog), 0.45); // up in the bright air: only some of the haze
                return half4(c, 1.0);
            }
            ENDHLSL
        }
    }
}
