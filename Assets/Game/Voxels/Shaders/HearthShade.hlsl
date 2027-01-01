#ifndef HEARTH_SHADE_INCLUDED
#define HEARTH_SHADE_INCLUDED

TEXTURE2D(_NightMap); // as cores do chão e das folhas à noite, no lugar das de dia (preto: as mesmas)

// Hearth: a luz de um ponto do mundo (terreno, modelos, água). De dia, a do URP como sempre foi; de
// noite, a da prévia (HearthNight.hlsl); na virada, uma passa à outra. O fogo soma por cima das duas.
half4 HearthShade(InputData inputData, SurfaceData surfaceData, float3 positionWS, float2 uv, half dark)
{
    // Under the ground: darker in steps the further from the light coming in.
    half cave = max(dark < 0.5 ? 1.0 : dark < 1.5 ? 0.6 : dark < 2.5 ? 0.33 : 0.12, _CaveLightFloor);
    half night = _HearthNight.x;
    half4 day = half4(0.0, 0.0, 0.0, surfaceData.alpha);
    [branch] if (night < 0.999)
    {
        day = UniversalFragmentBlinnPhong(inputData, surfaceData,
            UseSpecGlossMap() || UseSpecularColor(), UseAlphaPremultiply(),
            ReceiveShadows(), IsSurfaceTypeTransparent());
        day.rgb *= cave;
    }
    [branch] if (night > 0.0 || _HearthNight.y > 0.5)
    {
        AmbientOcclusionFactor occlusion = CreateAmbientOcclusionFactor(inputData, surfaceData, IsSurfaceTypeTransparent());
        float3 fire = HearthFire(positionWS, inputData.normalWS, occlusion.indirectAmbientOcclusion);
        float lit = dot(fire, 1.0);
        // De dia, onde o fogo não alcança, o ponto fica exatamente como o URP o fez.
        if (night > 0.0 || lit > 0.0)
        {
            half3 nightColour = SAMPLE_TEXTURE2D_LOD(_NightMap, sampler_BaseMap, uv, 0).rgb;
            half3 albedo = lerp(surfaceData.albedo, dot(nightColour, 1.0) > 0.0 ? nightColour * _BaseColor.rgb : surfaceData.albedo, night);
            float3 own = LinearToSRGB(albedo);
            float3 display = 0.0;
            if (night > 0.0)
            {
                Light sky = GetMainLight(inputData, half4(1.0, 1.0, 1.0, 1.0), occlusion, ReceiveShadows(), IsSurfaceTypeTransparent());
                float up = 0.5 + 0.5 * inputData.normalWS.y;
                float3 light = lerp(_HearthAmbLow.rgb, _HearthAmbHigh.rgb, up) * occlusion.indirectAmbientOcclusion;
                light += _HearthMoon.rgb * (saturate(dot(inputData.normalWS, sky.direction)) * sky.shadowAttenuation);
                display = own * light * LinearToSRGB(cave); // o escuro da caverna é medido em luz linear
            }
            if (night < 0.999) display = lerp(HearthToDisplay(day.rgb), display, night);
            // A luz do fogo também levanta as cores escuras: 26/255 somados à cor antes de multiplicar.
            display += (own + 0.102) * fire;
            display = lerp(display, HearthKnee(display), max(night, saturate(lit)));
            day.rgb = (half3)HearthFromDisplay(display);
        }
    }
    return day;
}

#endif
