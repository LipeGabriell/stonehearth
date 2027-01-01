// A Fênix do Voo da Fênix (EXTRA-13): os voxels dela numa malha só, dobrados na placa. A conta é a do gerador
// aprovado (preview_fenix_magia.py, ave_pose e fenix): a batida em volta do ombro, o casulo, as asas recolhidas,
// o pescoço, a cauda, o nascer do coração para as pontas e o desfazer das pontas para o coração.
// Tudo em voxels da cena; _Frame leva ao mundo. Sem luz, como o resto das magias.
Shader "Hearth/Phoenix"
{
    Properties
    {
        _Boost("Acima do branco", Float) = 1.2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareExposureTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Assets/Game/Voxels/Shaders/HearthFog.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Boost;
        CBUFFER_END
        float4x4 _Frame, _Body;
        float4 _Wing;   // amplitude, diedro, recolhe, casulo
        float4 _Neck;   // pescoço (graus), cauda (graus), batidas (voltas), inclinação (graus)
        float4 _Clock;  // o tempo da cena, a hora de nascer, a de se desfazer, o ouro (0 a 1)
        float4 _Seal;   // de onde ela sobe

        struct Attributes
        {
            float3 corner : POSITION;   // o canto, em meio voxel
            float3 normal : NORMAL;
            half4 color : COLOR;        // a cor; em a, o índice dela
            float3 voxel : TEXCOORD0;   // o centro do voxel
            float2 odd : TEXCOORD1;     // dois sorteios fixos
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 color : TEXCOORD1;
        };

        float Step2(float x, float a, float b) { float q = saturate((x - a) / (b - a)); return q * q * (3 - 2 * q); }

        float3 Turn(float3 axis, float angle, float3 p)
        {
            float s, c;
            sincos(angle, s, c);
            return p * c + cross(axis, p) * s + axis * dot(axis, p) * (1 - c);
        }

        static const float Glows[7] = { 0.62, 1.12, 1.19, 1.09, 1.07, 1.12, 1.26 };
        static const float3 Golds[7] = { float3(168, 87, 27) / 255, float3(217, 133, 36) / 255, float3(242, 164, 49) / 255, float3(255, 192, 74) / 255, float3(255, 216, 115) / 255, float3(255, 233, 163) / 255, float3(255, 251, 224) / 255 };

        // q: o centro no corpo; o e n: o canto e a normal, que giram junto.
        void Pose(float3 p0, inout float3 q, inout float3 o, inout float3 n)
        {
            float amp = _Wing.x, dihedral = _Wing.y, fold = _Wing.z, cocoon = _Wing.w, b = 6.2831853 * _Neck.z;
            float x = p0.x, y = p0.y, z = p0.z, ax = abs(x), side = x < 0 ? -1 : 1;
            float w = saturate((ax - 6) / 45);
            float tail = saturate((-z - 12) / 10) * saturate((-z - 16) / 3);
            float wing = (1 - tail) * saturate((ax - 6) / 5) * saturate((y - 14) / 5);
            float phase = b - 0.97 * w - 0.022 * max(0, -z);
            q = p0;
            if (cocoon > 0.004)
            {
                float k = cocoon / 14.5, l = max(0, ax - 6), th = k * l * wing;
                float3 up = float3(0, 1, 0), base = float3(side * (6 + sin(k * l) / k), y, (1 - cos(k * l)) / k);
                float3 c = l > 0 ? base + Turn(up, -side * th, float3(0, 0, z)) : q;
                q += (c - q) * wing;
                o = Turn(up, -side * th, o);
                n = Turn(up, -side * th, n);
            }
            float3 e = float3(0, 0, side), shoulder = float3(side * 6, 33, 0);
            float angle = wing * (1 - cocoon) * (amp * sin(phase) + dihedral * (0.35 + 0.65 * w) - 0.045 - 0.27 * amp * cos(phase));
            q = shoulder + Turn(e, angle, q - shoulder);
            o = Turn(e, angle, o);
            n = Turn(e, angle, n);
            if (fold > 0.004)
            {
                float3 v = float3(0, side, 0);
                float back = wing * fold * (0.3 + 0.7 * w) * 1.1;
                q = shoulder + Turn(v, back, q - shoulder);
                o = Turn(v, back, o);
                n = Turn(v, back, n);
            }
            q.z += wing * w * (1 - cocoon) * (5 * cos(phase) - 3) * amp / 0.49;
            float rump = saturate((-z - 6) / 5) * saturate((26 - y) / 4) * (ax < 26 ? 1 : 0);
            float3 pivot = float3(0, 29, -5), right = float3(1, 0, 0);
            float swing = radians(rump * _Neck.y + tail * 5 * sin(b * 0.5 + z * 0.09));
            q = pivot + Turn(right, swing, q - pivot);
            o = Turn(right, swing, o);
            n = Turn(right, swing, n);
            q.x += tail * 4 * sin(b * 0.5 + z * 0.09);
            q.y += tail * (2 + 3 * sin(b + z * 0.14)) * (1 - _Neck.y / 50);
            float neck = saturate((y - 35) / 5) * saturate((9.5 - ax) / 2) * (1 - wing);
            pivot = float3(0, 37, 1);
            float nod = neck * radians(_Neck.x + clamp(0.7 * _Neck.w, -12, 45));
            q = pivot + Turn(-right, nod, q - pivot);
            o = Turn(-right, nod, o);
            n = Turn(-right, nod, n);
            q += float3(0, -30, 0);
        }

        Varyings Vert(Attributes i)
        {
            Varyings r = (Varyings)0;
            float t = _Clock.x, born = _Clock.y, gone = _Clock.z, gold = _Clock.w;
            float3 p0 = i.voxel, q, o = i.corner, n = i.normal;
            Pose(p0, q, o, n);
            float3 p = mul(_Body, float4(q, 1)).xyz;
            o = mul((float3x3)_Body, o);
            n = mul((float3x3)_Body, n);
            int h = (int)round(i.color.a * 6);
            float a = i.odd.x, b = i.odd.y;
            float d = min(1.1, length(float3(p0.x / 50, (p0.y - 32) / 42, p0.z / 40)));
            float edge = saturate((abs(p0.x) - 40) / 10);
            float3 colour = lerp(i.color.rgb, Golds[h], gold * 0.72);
            float size = 1.27 - edge * (0.34 + 0.26 * sin(25.13 * t + p0.z + p0.x)), glow = Glows[h] + edge * 0.5;
            float open = (t - 3.28) / 0.13;
            glow *= 1 + 0.5 * exp(-open * open) + 0.3 * Step2(t, gone - 0.5, gone);
            if (t < 3.3)
            {
                // Nasce: um décimo sobe em espiral de dentro do selo; o resto acende no lugar.
                float start = born + 0.56 * saturate(d) + 0.12 * a, k = Step2(t, start, start + 0.44), an = a * 6.2831853 + 7 * (1 - k) + t * 2, ra = (5 + 9 * b) * (1 - k) + 2;
                bool loose = b < 0.1;
                if (loose) p = lerp(float3(_Seal.x + ra * cos(an), _Seal.y + 2 + k * (p.y - _Seal.y) * 0.9 + 4 * b, _Seal.z + ra * sin(an)), p, k * k);
                size *= t > start && (loose || k > 0.55) ? 0.35 + 0.65 * k : 0;
                glow += (1 - k) * 0.75;
                colour = lerp(colour, float3(1, 0.823, 0.353), (1 - k) * 0.6);
            }
            if (t > gone - 0.35)
            {
                // Desfaz: as pontas soltam primeiro, estalam para fora, sobem e apagam.
                float at = gone + 1.1 * pow(max(0, 1 - saturate(d)), 1.15) + 0.16 * a, v = max(0, t - at);
                if (t > at)
                {
                    float k = saturate(v / (0.28 + 0.42 * a)), leave = 1 - exp(-3 * v);
                    float3 way = float3(frac(a * 91.7) - 0.5, frac(b * 57.3) - 0.5, frac((a + b) * 33.1) - 0.5) * 3;
                    bool stay = b >= 0.09 && b < 0.17;
                    p += float3(way.x * 9 * leave, (10 + 6 * way.y) * leave + 8 * v, way.z * 9 * leave);
                    size = stay ? 0 : 0.95 * (1 - k) * (b < 0.09 ? 1.3 : 1);
                    colour = k < 0.33 ? lerp(float3(1, 0.984, 0.878), float3(1, 0.839, 0.416), k * 3) : k < 0.66 ? lerp(float3(1, 0.839, 0.416), float3(0.941, 0.541, 0.173), k * 3 - 1) : lerp(float3(0.941, 0.541, 0.173), float3(0.541, 0.227, 0.118), saturate(k * 3 - 2));
                    glow = 1.7 - 0.9 * k;
                }
                else glow += 0.5 * saturate(1 - (at - t) / 0.35);
            }
            float3 world = mul(_Frame, float4(p + o * size, 1)).xyz;
            n = normalize(mul((float3x3)_Frame, n));
            float3 shine = SRGBToLinear(min(1.0, colour * glow)) * _Boost;
            shine = max(0.0, lerp(dot(shine, float3(0.2126, 0.7152, 0.0722)).xxx, shine, 1.1));
            r.color = shine * (0.8 + 0.2 * dot(n, normalize(float3(-0.35, 0.85, -0.4))));
            r.positionWS = world;
            r.positionCS = size > 0.06 ? TransformWorldToHClip(world) : float4(0, 0, -10, 1);
            return r;
        }
        ENDHLSL

        Pass
        {
            Name "Phoenix"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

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

            half4 Frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
}
