// Os cubos das magias (EXTRA-13): cor acesa, sem luz, com as faces de lado um pouco mais escuras que a de
// cima, na névoa do mundo como o resto (HearthFog.hlsl). Serve às partículas do Particle System (malha de
// cubo, instanciada na placa: ParticleInstancingSetup) e às formas desenhadas por RenderMeshInstanced (_Tint).
Shader "Hearth/Magic Cube"
{
    Properties
    {
        _Glow("Brilho", Float) = 1.25
        _Boost("Acima do branco", Float) = 1.12
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareExposureTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ParticlesInstancing.hlsl"
        #include "Assets/Game/Voxels/Shaders/HearthFog.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Glow;
            float _Boost;
        CBUFFER_END

        #if !defined(UNITY_PARTICLE_INSTANCING_ENABLED)
        UNITY_INSTANCING_BUFFER_START(PerCube)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Tint)
        UNITY_INSTANCING_BUFFER_END(PerCube)
        #endif

        struct Attributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 color : TEXCOORD1;
        };

        // Como na prévia: cor vezes brilho no espaço da tela, cortada no branco.
        float3 Shine(float3 linearColour)
        {
            float3 screen = min(1.0, LinearToSRGB(saturate(linearColour)) * _Glow);
            float3 c = SRGBToLinear(screen) * _Boost;
            return max(0.0, lerp(dot(c, float3(0.2126, 0.7152, 0.0722)).xxx, c, 1.1)); // a mesma saturação de MagicFx
        }

        Varyings Vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            float3 position = input.positionOS, normal = input.normalOS, tangent = float3(1, 0, 0);
            float3 colour;
            #if defined(UNITY_PARTICLE_INSTANCING_ENABLED)
                TransformParticleMesh(position, normal, tangent);
                o.positionWS = position; // a partícula já vem no mundo
                colour = Shine(UnpackFromR8G8B8A8(unity_ParticleInstanceData[unity_InstanceID].color).rgb);
                normal = SafeNormalize(normal);
            #else
                o.positionWS = TransformObjectToWorld(position);
                normal = TransformObjectToWorldNormal(normal);
                #if defined(INSTANCING_ON)
                    colour = UNITY_ACCESS_INSTANCED_PROP(PerCube, _Tint).rgb;
                #else
                    colour = Shine(input.color.rgb);
                #endif
            #endif
            o.color = colour * (0.86 + 0.14 * dot(normal, normalize(float3(-0.35, 0.85, -0.4))));
            o.positionCS = TransformWorldToHClip(o.positionWS);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "MagicCube"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options procedural:ParticleInstancingSetup

            half4 Frag(Varyings i) : SV_Target
            {
                return half4(ClampExposed(GetPreExposureMultiplier() * HearthMixFog(i.color, i.positionWS, i.positionCS)), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options procedural:ParticleInstancingSetup

            half4 Frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
}
