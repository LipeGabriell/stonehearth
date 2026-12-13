// The sky, as a skybox, drawn as pixel art: everything in square pixels about a quarter of a degree
// across. The colour climbs from the horizon to the top in bands that meet in a dither, as pixel
// art does a gradient; at dawn and dusk a warm glow spreads along the horizon on the sun's side,
// and at night a violet one all around. The sun and the moon are squares with stepped halos (the
// moon with craters); at night square stars come out in three sizes, some of them four-pointed
// sparkles that twinkle, a few tinted pink, lilac or blue, and the Milky Way crosses the sky in
// patches of lighter pixels. DayNight sets the globals every frame.
Shader "Hearth/Sky"
{
    Properties { }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _SkyTop;       // colour at the top of the sky
            float4 _SkyHorizon;   // colour at the horizon (the fog's too)
            float4 _SkyGlow;      // the sun's warm glow on the horizon at dawn and dusk (a: strength)
            float4 _SkyRing;      // a glow all round the horizon (violet at night) (a: strength)
            float4 _SkyMilky;     // the Milky Way's colour (a: strength, at night)
            float4 _SunDir;       // toward the sun (xyz), w: 1 while it shows
            float4 _MoonDir;      // toward the moon, w: how much it shows
            float4 _SunTint;      // the sun's colour now
            float _Night;         // 0 by day, 1 deep in the night: the stars

            static const float Pixels = 180.0; // sky pixels from a cube face's middle to its edge

            struct Attributes { float4 vertex : POSITION; };
            struct Varyings { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(v.vertex.xyz);
                o.dir = v.vertex.xyz;
                return o;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Noise(float2 p, float salt)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash(float3(i, salt)), b = Hash(float3(i + float2(1, 0), salt));
                float c = Hash(float3(i + float2(0, 1), salt)), d = Hash(float3(i + float2(1, 1), salt));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Ordered dither: 0..1 by a pixel's place in a 4 x 4 tile.
            float Bayer(float2 px)
            {
                float2 p = fmod(fmod(px, 4.0) + 4.0, 4.0);
                float4 r0 = float4(0, 8, 2, 10), r1 = float4(12, 4, 14, 6), r2 = float4(3, 11, 1, 9), r3 = float4(15, 7, 13, 5);
                float4 row = p.y < 0.5 ? r0 : p.y < 1.5 ? r1 : p.y < 2.5 ? r2 : r3;
                float v = p.x < 0.5 ? row.x : p.x < 1.5 ? row.y : p.x < 2.5 ? row.z : row.w;
                return (v + 0.5) / 16.0;
            }

            // A direction's cube face (0..5) and its place on it in sky pixels.
            void Face(float3 d, out float face, out float2 uv)
            {
                float3 a = abs(d);
                if (a.x >= a.y && a.x >= a.z) { uv = float2(d.z * sign(d.x), d.y) / a.x; face = d.x > 0 ? 0 : 1; }
                else if (a.y >= a.z) { uv = float2(d.x, d.z * sign(d.y)) / a.y; face = d.y > 0 ? 2 : 3; }
                else { uv = float2(-d.x * sign(d.z), d.y) / a.z; face = d.z > 0 ? 4 : 5; }
                uv *= Pixels;
            }

            // Back from a face and a place on it to a direction.
            float3 FromFace(float face, float2 uv)
            {
                uv /= Pixels;
                if (face < 0.5) return normalize(float3(1, uv.y, uv.x));
                if (face < 1.5) return normalize(float3(-1, uv.y, -uv.x));
                if (face < 2.5) return normalize(float3(uv.x, 1, uv.y));
                if (face < 3.5) return normalize(float3(uv.x, -1, -uv.y));
                if (face < 4.5) return normalize(float3(-uv.x, uv.y, 1));
                return normalize(float3(uv.x, uv.y, -1));
            }

            // Where a direction falls on a square of a given angular half size around an axis, in
            // that square's own coordinates (-1..1 inside), or far outside when behind it.
            float2 OnSquare(float3 d, float3 axis, float halfSize)
            {
                float facing = dot(d, axis);
                if (facing <= 0.0) return float2(99.0, 99.0);
                float3 right = normalize(abs(axis.y) > 0.99 ? cross(float3(1, 0, 0), axis) : cross(float3(0, 1, 0), axis));
                float3 up = cross(axis, right);
                return float2(dot(d, right), dot(d, up)) / facing / halfSize;
            }

            // A star centred on a pixel: 0 none; else its brightness, its tint and its kind
            // (1 a dot, 2 a 2 x 2 square, 3 a four-pointed sparkle).
            float StarAt(float2 px, float face, out float3 tint, out float kind)
            {
                float h = Hash(float3(px, face * 7.0 + 1.0));
                tint = float3(0.95, 0.96, 1.0);
                kind = 0.0;
                if (h < 0.986) return 0.0;
                float c = Hash(float3(px, face * 7.0 + 3.0));
                if (c > 0.9) tint = float3(1.0, 0.78, 0.9);        // pink
                else if (c > 0.8) tint = float3(0.82, 0.76, 1.0);  // lilac
                else if (c > 0.7) tint = float3(0.75, 0.88, 1.0);  // blue
                else if (c > 0.62) tint = float3(1.0, 0.95, 0.78); // warm
                kind = h > 0.9986 ? 3.0 : h > 0.9955 ? 2.0 : 1.0;
                return kind == 1.0 ? 0.35 + 0.4 * c : 1.0;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float3 raw = normalize(i.dir);
                float face;
                float2 uv;
                Face(raw, face, uv);
                float2 px = floor(uv);
                float3 d = FromFace(face, px + 0.5);  // every pixel takes its middle's colour

                // Bands from the horizon up, dithered where they meet.
                float e = pow(saturate(d.y), 0.38) * 8.0;
                float band = saturate(floor(e + Bayer(px) - 0.5) / 8.0);
                float3 colour = lerp(_SkyHorizon.rgb, _SkyTop.rgb, band);
                if (d.y < 0.0) colour = _SkyHorizon.rgb * 0.92; // below the horizon (mostly hidden by the land)

                // Glows on the horizon: the sun's side at dawn and dusk, all round at night; stepped
                // and dithered like the bands.
                float3 sun = normalize(_SunDir.xyz);
                float toward = saturate(dot(normalize(float3(d.x, 0.0, d.z) + 1e-5), normalize(float3(sun.x, 0.0, sun.z) + 1e-5)));
                float low = 1.0 - saturate(abs(d.y) * 2.2);
                float glow = floor((pow(toward, 3.0) * low) * 4.0 + Bayer(px + 2.0)) / 4.0;
                colour = lerp(colour, _SkyGlow.rgb, saturate(glow) * _SkyGlow.a);
                float ring = floor((1.0 - saturate(abs(d.y) * 3.0)) * 4.0 + Bayer(px + 1.0) - 0.3) / 4.0;
                colour = lerp(colour, _SkyRing.rgb, saturate(ring) * _SkyRing.a);

                float night = _Night * saturate(d.y * 8.0);
                if (night > 0.01)
                {
                    // The Milky Way: a band across the sky, in patches of lighter pixels.
                    float3 axis = normalize(float3(0.42, 0.3, 0.86));
                    float inBand = 1.0 - saturate(abs(dot(d, axis)) / 0.3);
                    float cloud = Noise(px * 0.045, face + 40.0) * 0.65 + Noise(px * 0.13, face + 50.0) * 0.35;
                    float milky = floor(saturate(cloud * inBand * 1.6 - 0.25) * 3.0 + Bayer(px) * 0.9) / 3.0;
                    colour = lerp(colour, _SkyMilky.rgb, saturate(milky) * _SkyMilky.a * night);

                    // Stars. A pixel shows a star centred on it, part of a 2 x 2 one beside it, or
                    // the arm of a sparkle up to four pixels away (arms that grow and shrink).
                    float3 tint;
                    float kind;
                    float b = StarAt(px, face, tint, kind);
                    float lit = kind == 1.0 ? b : kind >= 2.0 ? 1.0 : 0.0;
                    float3 starTint = tint;
                    [unroll] for (int k = 1; k <= 4; k++)
                    {
                        [unroll] for (int j = 0; j < 4; j++)
                        {
                            float2 off = j == 0 ? float2(k, 0) : j == 1 ? float2(-k, 0) : j == 2 ? float2(0, k) : float2(0, -k);
                            float2 c = px + off;
                            float3 t2;
                            float k2;
                            StarAt(c, face, t2, k2);
                            if (k2 == 2.0 && k == 1 && (off.x < 0.0 || off.y < 0.0) && lit < 1.0) { lit = 1.0; starTint = t2; }
                            if (k2 == 3.0)
                            {
                                float arm = 2.0 + floor(Hash(float3(c, face + 9.0)) * 3.0);
                                arm *= 0.55 + 0.45 * sin(_Time.y * 2.2 + Hash(float3(c, face + 11.0)) * 40.0);
                                float a = 1.0 - (k - 1) * 0.2;
                                if (k <= arm && a > lit) { lit = a; starTint = t2; }
                            }
                        }
                    }
                    colour = lerp(colour, starTint, saturate(lit) * night);
                }

                // The sun: a square with a pale core and a warm rim, inside two stepped halos.
                if (_SunDir.w > 0.0)
                {
                    float2 s = OnSquare(d, sun, 0.05);
                    float edge = max(abs(s.x), abs(s.y));
                    if (edge < 3.2) colour = lerp(colour, _SunTint.rgb, 0.12);
                    if (edge < 2.0) colour = lerp(colour, _SunTint.rgb, 0.22);
                    if (edge < 1.0)
                    {
                        float2 sp = floor(s * 6.0);
                        bool rim = max(abs(sp.x + 0.5), abs(sp.y + 0.5)) > 4.0;
                        colour = rim ? lerp(_SunTint.rgb, float3(1.0, 0.62, 0.25), 0.45) : float3(1.0, 0.97, 0.82);
                    }
                }

                // The moon: a pale square with craters, a soft square glow round it in steps.
                if (_MoonDir.w > 0.0)
                {
                    float2 s = OnSquare(d, normalize(_MoonDir.xyz), 0.055);
                    float edge = max(abs(s.x), abs(s.y));
                    float3 halo = float3(0.82, 0.84, 1.0);
                    if (edge < 4.0) colour = lerp(colour, halo, 0.08 * _MoonDir.w);
                    if (edge < 2.8) colour = lerp(colour, halo, 0.12 * _MoonDir.w);
                    if (edge < 1.8) colour = lerp(colour, halo, 0.18 * _MoonDir.w);
                    if (edge < 1.0)
                    {
                        float2 mp = floor(s * 6.0);
                        float crater = Hash(float3(mp, 3.0));
                        bool rim = max(abs(mp.x + 0.5), abs(mp.y + 0.5)) > 4.0;
                        float3 moon = crater > 0.8 ? float3(0.78, 0.78, 0.86) : crater > 0.6 ? float3(0.88, 0.88, 0.93) : float3(0.98, 0.97, 0.9);
                        if (rim) moon *= 0.94;
                        colour = lerp(colour, moon, _MoonDir.w);
                    }
                }
                return float4(colour, 1.0);
            }

            ENDHLSL
        }
    }
}
