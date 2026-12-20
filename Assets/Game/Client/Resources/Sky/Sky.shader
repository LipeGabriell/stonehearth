// Fine sky pixels, high cirrus, a ringed moon and an aurora above the horizon.
// DayNight supplies linear colours, directions and weather-dependent visibility.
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

            static const float Pixels = 620.0; // sky pixels from a cube face's middle to its edge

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
                if (h < 0.9982) return 0.0;
                float c = Hash(float3(px, face * 7.0 + 3.0));
                if (c > 0.9) tint = float3(1.0, 0.78, 0.9);        // pink
                else if (c > 0.8) tint = float3(0.82, 0.76, 1.0);  // lilac
                else if (c > 0.7) tint = float3(0.75, 0.88, 1.0);  // blue
                else if (c > 0.62) tint = float3(1.0, 0.95, 0.78); // warm
                kind = h > 0.99987 ? 3.0 : h > 0.9995 ? 2.0 : 1.0;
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
                float e = pow(saturate(d.y * 1.42), 0.54) * 40.0;
                float band = saturate(floor(e + Bayer(px) - 0.5) / 40.0);
                float3 colour = lerp(_SkyHorizon.rgb, _SkyTop.rgb, band);
                // Below the horizon: the fog floor (BASE-1). Past the drawn land, past the world's
                // edge, in a column still loading, what shows is the fog's colour (the horizon's),
                // flat, as an endless plane of fog under the eye would look: never the sky beneath.
                if (raw.y < 0.0 || d.y < 0.0) return float4(_SkyHorizon.rgb, 1.0);

                // Glows on the horizon: the sun's side at dawn and dusk, all round at night; stepped
                // and dithered like the bands.
                float3 sun = normalize(_SunDir.xyz);
                float toward = saturate(dot(normalize(float3(d.x, 0.0, d.z) + 1e-5), normalize(float3(sun.x, 0.0, sun.z) + 1e-5)));
                float low = 1.0 - saturate(abs(d.y) * 2.2);
                float glow = pow(toward, 3.0) * low;
                colour = lerp(colour, _SkyGlow.rgb, saturate(glow) * _SkyGlow.a);
                float ring = 1.0 - smoothstep(0.0,0.32,abs(d.y));
                colour = lerp(colour, _SkyRing.rgb, saturate(ring) * _SkyRing.a);

                // Direction-space wisps stay continuous across the six sky faces.
                float2 plane = d.xz / max(0.12, d.y + 0.14);
                float2 wind = _Time.y * float2(0.009,0.003);
                float2 q = plane * float2(1.1,2.9) + wind;
                float veil = Noise(q,12.0)*0.62 + Noise(q*2.6,13.0)*0.26 + Noise(q*6.0,14.0)*0.12;
                float wisps = smoothstep(0.51,0.79,veil)*smoothstep(0.01,0.22,d.y);
                float3 highCloud = lerp(_SkyHorizon.rgb, _SunTint.rgb, 0.46 + 0.4*toward);
                colour = lerp(colour,highCloud,wisps*0.38*(1.0-_Night));
                float night = _Night * saturate(d.y * 8.0);
                if (night > 0.01)
                {
                    // The Milky Way: a band across the sky, in patches of lighter pixels.
                    float3 axis = normalize(float3(0.42, 0.3, 0.86));
                    float inBand = 1.0 - saturate(abs(dot(d, axis)) / 0.3);
                    float2 galaxy = float2(dot(d,float3(1,0,-0.49)), d.y)*8.0;
                    float cloud = Noise(galaxy,40.0)*0.65 + Noise(galaxy*3.2,50.0)*0.35;
                    float ribbon = d.y - 0.24 - 0.09*sin(d.x*6.0+d.z*4.0+_Time.y*0.07) - 0.08*veil;
                    float aurora = exp(-abs(ribbon)*13.0) * smoothstep(0.21,0.8,veil);
                    colour += lerp(float3(0.026,0.23,0.21),float3(0.16,0.06,0.32),smoothstep(0.0,0.16,ribbon))*aurora*night;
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

                if (_SunDir.w > 0.0)
                {
                    float2 s = OnSquare(d,sun,0.052);
                    float r = length(s);
                    colour = lerp(colour,_SunTint.rgb,0.68*exp(-r*0.45));
                    if (r < 1.0) colour = lerp(float3(1,0.97,0.81),_SunTint.rgb,smoothstep(0.72,1.0,r));
                }
                if (_MoonDir.w > 0.0)
                {
                    float2 s = OnSquare(d,normalize(_MoonDir.xyz),0.083);
                    float r = length(s);
                    float2 orbit = float2(s.x*0.94+s.y*0.34,s.y*0.94-s.x*0.34);
                    float radius = length(orbit*float2(1,3.5));
                    float rings = (smoothstep(1.27,1.34,radius)-smoothstep(1.74,1.82,radius)) *
                        (0.44+0.23*cos(radius*36.0));
                    if (r<1.0)
                    {
                        float grain = Noise(s*4.0,21.0)*0.7 + Noise(s*12.0,17.0)*0.3;
                        float light = saturate(0.62-s.x*0.52+s.y*0.24+floor(grain*6.0)*0.058-r*r*0.33);
                        float3 moon = lerp(float3(0.18,0.18,0.5),float3(0.96,0.93,0.86),light);
                        colour = lerp(colour,moon,_MoonDir.w);
                        if (orbit.y>0) rings=0;
                    }
                    colour += float3(0.17,0.24,0.48)*exp(-r*0.97)*_MoonDir.w;
                    colour = lerp(colour,float3(0.97,0.76,0.98),rings*_MoonDir.w);
                }
                return float4(colour, 1.0);
            }

            ENDHLSL
        }
    }
}
