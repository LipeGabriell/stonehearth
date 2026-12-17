Shader "Hearth/Building Plan"
{
    Properties
    {
        _BaseMap ("Palette", 2D) = "white" {}
        _BaseColor ("Plan tint", Color) = (0.4, 0.75, 0.92, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" "RenderType"="Opaque" }
        Pass
        {
            // One visible surface per pixel. Bias coplanar floors toward the camera.
            ZWrite On
            Cull Back
            Offset -1, -3
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            struct Output
            {
                float4 position : SV_POSITION;
                float3 local : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };
            Output Vert(float3 pos : POSITION, half3 normal : NORMAL, float2 uv : TEXCOORD0)
            {
                Output o;
                o.position = TransformObjectToHClip(pos);
                o.local = pos;
                o.normal = normal;
                o.uv = uv;
                return o;
            }
            half4 Frag(Output i) : SV_Target
            {
                half3 material = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                half light = 0.74h + dot(i.normal, half3(-0.16h, 0.26h, 0.08h));
                // Continuous diagonal hatching across faces, faded out at distant zoom.
                float stripe = dot(i.local, float3(1.5, 1.5, 1.5));
                float width = max(0.001, fwidth(stripe));
                float hatch = (1 - smoothstep(0.035, 0.035 + width, abs(frac(stripe) - 0.5))) * saturate(1 - width * 4);
                half3 tint = lerp(_BaseColor.rgb, material, 0.26h);
                return half4(tint * light + hatch * 0.07h, 1);
            }
            ENDHLSL
        }
    }
}
