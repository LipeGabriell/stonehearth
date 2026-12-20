// The wind made visible, on the GPU, in little white squares:
// - streaks (mode 0): a line of squares running with the wind, wavering in steps and now and
//   then turning a loop, drawn in at its head and gone at its tail; each streak's start, way and
//   length come from the script (a few at a time), the rest is worked out here per square;
// - windmill trails (mode 1): from the tip of each sail, squares let go as it turns, carried off
//   downwind and fading; the tip's place at the moment each square left is worked back from the
//   sails' angle and turning speed now, so nothing is kept frame to frame.
// Pixel art: every offset is rounded to an eighth of a block; nothing round but the loop's path.
Shader "Hearth/WindStreak"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 1, 1, 0.6)
        _Mode ("0 streaks, 1 windmill trails", Float) = 0
        _Now ("Seconds now", Float) = 0
        _Spacing ("Blocks between a streak's squares", Float) = 0.32
        _Segments ("Squares a streak", Float) = 22
        _Size ("Square size (blocks)", Float) = 0.13
        _Wind ("Wind (x, z) and drift speed", Vector) = (1, 0, 3, 0)
        _TrailStep ("Seconds between a trail's squares", Float) = 0.06
        _TrailLength ("Squares a trail", Float) = 14
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "WindStreak"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Game/Voxels/Shaders/HearthFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _Mode;
            float _Now;
            float _Spacing;
            float _Segments;
            float _Size;
            float4 _Wind;
            float _TrailStep;
            float _TrailLength;
            CBUFFER_END

            // Streaks: origin xyz + start time; way (x, z), speed, length; loop at, loop radius, phase, life.
            float4 _StreakA[24];
            float4 _StreakB[24];
            float4 _StreakC[24];
            // Windmills: hub xyz + angle now; axle's up (u) xyz + turning speed; axle's forward (v) xyz + tip radius.
            float4 _MillA[16];
            float4 _MillB[16];
            float4 _MillC[16];

            // position: the corner of a unit box; uv: (which streak or mill, which square, which tip).
            struct Attributes { float4 positionOS : POSITION; float4 index : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float alpha : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            float Step8(float x) { return round(x * 8.0) / 8.0; }
            float3 Step8(float3 v) { return round(v * 8.0) / 8.0; }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 centre = 0;
                float size = 0;
                float alpha = 0;
                if (_Mode < 0.5)
                {
                    int s = (int)v.index.x;
                    float i = v.index.y;
                    float4 A = _StreakA[s], B = _StreakB[s], C = _StreakC[s];
                    float age = _Now - A.w;
                    float travel = age * B.z;
                    float p = travel - i * _Spacing;                 // this square's way along
                    float len = B.w;
                    bool on = age >= 0 && age <= C.w && p >= 0 && i * _Spacing <= len;
                    float3 way = float3(B.x, 0, B.y);
                    float3 across = float3(-B.y, 0, B.x);
                    float along = p;
                    float3 lift = 0;
                    // A loop: at C.x along, round a circle of radius C.y standing up along the way.
                    if (C.y > 0 && p > C.x)
                    {
                        float turn = 6.2832 * C.y;
                        if (p < C.x + turn)
                        {
                            float a = (p - C.x) / C.y;
                            along = C.x + C.y * sin(a);
                            lift = float3(0, C.y * (1 - cos(a)), 0);
                        }
                        else along = p - turn;
                    }
                    float waver = sin(along * 0.42 + C.z) * 0.55 + sin(along * 0.17 + C.z * 1.7) * 0.35;
                    float rise = sin(along * 0.29 + C.z * 0.6) * 0.25;
                    centre = A.xyz + way * along + across * Step8(waver) + float3(0, Step8(rise), 0) + Step8(lift);
                    // Thin at both ends; fading in its last moments.
                    float ends = saturate(i / 3.0) * saturate((len / _Spacing - i) / 3.0);
                    float fade = saturate((C.w - age) / 0.6) * saturate(age / 0.2);
                    size = on ? _Size * (0.55 + 0.45 * ends) : 0;
                    alpha = _Color.a * fade * (0.45 + 0.55 * ends);
                }
                else
                {
                    int m = (int)v.index.x;
                    float j = v.index.y;
                    float tip = v.index.z;
                    float4 A = _MillA[m], B = _MillB[m], C = _MillC[m];
                    float age = j * _TrailStep;
                    float angle = A.w - B.w * age + tip * 1.5708;
                    float3 at = A.xyz + C.w * (B.xyz * cos(angle) + C.xyz * sin(angle));
                    at += float3(_Wind.x, 0, _Wind.y) * _Wind.z * age;   // carried off downwind
                    centre = Step8(at);
                    float life = 1 - j / _TrailLength;
                    // Only while the sails turn (a still windmill leaves no trail).
                    float turning = saturate(abs(B.w) / 0.6);
                    size = _Size * (0.4 + 0.6 * life) * step(0.01, turning);
                    alpha = _Color.a * life * turning;
                }
                // Fading out close to the camera: there a square would be a big blot.
                float near = distance(centre, _WorldSpaceCameraPos);
                alpha *= saturate((near - 7.0) / 7.0);
                float3 world = centre + v.positionOS.xyz * size;
                o.positionCS = TransformWorldToHClip(world);
                o.alpha = alpha;
                o.positionWS = world;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                clip(i.alpha - 0.01);
                float3 c = HearthMixFog(_Color.rgb, i.positionWS, i.positionCS);
                return half4(c, i.alpha);
            }
            ENDHLSL
        }
    }
}
