// Hearth: a luz da noite e do fogo, com a conta da prévia aprovada (specs/ILUMINACAO.md).
// A prévia soma as luzes em sRGB, sem correção de gama. Para sair igual na tela, a conta daqui é
// feita nesse mesmo espaço ("de tela", 0 a 1) e devolvida já descontando a curva Neutral do fim
// do quadro (HearthFromDisplay). De dia, sem lampião em volta, nada disto roda: o dia é o do URP.
//
// DayNight põe a noite (_HearthNight, _HearthAmbHigh/Low, _HearthMoon); FireLights põe as luzes do
// fogo, os blocos que fazem sombra (_HearthSolid) e as caixas dos modelos perto delas.
#ifndef HEARTH_NIGHT_INCLUDED
#define HEARTH_NIGHT_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

// Iguais a FireLights.Slots, FireLights.Shadowed e FireLights.Boxes.
#define HEARTH_LAMPS 32
#define HEARTH_SHADOWED 4
#define HEARTH_BOXES 56

float4 _HearthNight;     // x: quanto é noite (0 dia .. 1 noite), y: quantas luzes de fogo
float4 _HearthAmbHigh;   // o ambiente numa face virada para cima
float4 _HearthAmbLow;    // numa face virada para baixo
float4 _HearthMoon;      // a lua (0 quando quem está no céu é o sol)
float4 _HearthLampAt[HEARTH_LAMPS];      // xyz: onde, w: 1/raio²
float4 _HearthLampColor[HEARTH_LAMPS];   // rgb: cor vezes força, w: sombra (inteiro: o lugar + 1; fração: quanto)
float4 _HearthLampBoxes[HEARTH_SHADOWED]; // x: a primeira caixa, y: quantas
float4 _HearthBoxes[HEARTH_BOXES * 3];   // do mundo para a caixa (-0,5 a 0,5), três linhas
Texture2D<float4> _HearthSolid;          // um bit por bloco: por pedaço de 16³, 128 texels de quatro bytes

// ---------------------------------------------------------------- tela e linear

half3 HearthToDisplay(float3 linearColour)
{
    return LinearToSRGB(saturate(NeutralTonemap(linearColour)));
}

// O inverso de HearthToDisplay: a cor linear que, depois da curva Neutral, dá esta cor na tela.
float3 HearthFromDisplay(float3 display)
{
    const float scale = 1.31338;
    float3 t = SRGBToLinear(min(max(display, 0.0), 0.998)) / scale + 0.0666667;
    float3 a = 0.2 * (1.0 - t), b = 0.29 * (0.24 - t), c = 0.272 * (0.02 - 0.3 * t);
    return (sqrt(max(b * b - 4.0 * a * c, 0.0)) - b) / (2.0 * a * scale);
}

// Os claros comprimidos acima de 205/255, como na prévia: o amarelo não estoura em branco.
float3 HearthKnee(float3 display)
{
    const float knee = 0.804;
    return min(display, knee + max(display - knee, 0.0) * 0.3);
}

// ---------------------------------------------------------------- a sombra do fogo

bool HearthSolidAt(int3 cell)
{
    int3 s = cell >> 4, l = cell & 15;
    uint slot = (uint)((s.x & 7) | ((s.z & 7) << 3) | ((s.y & 3) << 6));
    uint i = (uint)(l.x | (l.z << 4) | (l.y << 8));
    uint bits = (uint)(_HearthSolid.Load(int3(i >> 5, slot, 0))[(i >> 3) & 3] * 255.0 + 0.5);
    return ((bits >> (i & 7)) & 1) != 0;
}

// 1: a chama vê este ponto; 0: há um bloco ou um modelo no caminho. Anda de bloco em bloco.
half HearthFireShadow(float3 from, float3 flame, uint place)
{
    float3 way = flame - from;
    float3 safe = float3(abs(way.x) < 1e-4 ? 1e-4 : way.x, abs(way.y) < 1e-4 ? 1e-4 : way.y, abs(way.z) < 1e-4 ? 1e-4 : way.z);
    float3 inv = 1.0 / safe;

    // As caixas dos modelos (gente, bicho, móvel). Uma que contém o ponto é a dele mesmo: não conta.
    uint first = (uint)_HearthLampBoxes[place].x, count = (uint)_HearthLampBoxes[place].y;
    [loop] for (uint b = 0; b < count; b++)
    {
        float4 r0 = _HearthBoxes[(first + b) * 3], r1 = _HearthBoxes[(first + b) * 3 + 1], r2 = _HearthBoxes[(first + b) * 3 + 2];
        float3 o = float3(dot(r0, float4(from, 1.0)), dot(r1, float4(from, 1.0)), dot(r2, float4(from, 1.0)));
        float3 d = float3(dot(r0.xyz, way), dot(r1.xyz, way), dot(r2.xyz, way));
        d = float3(abs(d.x) < 1e-5 ? 1e-5 : d.x, abs(d.y) < 1e-5 ? 1e-5 : d.y, abs(d.z) < 1e-5 ? 1e-5 : d.z);
        float3 t0 = (-0.5 - o) / d, t1 = (0.5 - o) / d;
        float3 lo = min(t0, t1), hi = max(t0, t1);
        float enter = max(lo.x, max(lo.y, lo.z)), leave = min(hi.x, min(hi.y, hi.z));
        if (enter < leave && enter > 0.0 && enter < 0.97) return 0.0;
    }

    int3 cell = (int3)floor(from), last = (int3)floor(flame);
    int3 stride = way > 0.0 ? 1 : -1;
    float3 next = ((float3)cell + (way > 0.0 ? 1.0 : 0.0) - from) * inv, delta = abs(inv);
    [loop] for (int i = 0; i < 40; i++)
    {
        if (next.x < next.y && next.x < next.z) { if (next.x >= 1.0) break; cell.x += stride.x; next.x += delta.x; }
        else if (next.y < next.z) { if (next.y >= 1.0) break; cell.y += stride.y; next.y += delta.y; }
        else { if (next.z >= 1.0) break; cell.z += stride.z; next.z += delta.z; }
        if (all(cell == last)) break;
        if (HearthSolidAt(cell)) return 0.0;
    }
    return 1.0;
}

// A soma das luzes do fogo num ponto: queda (1 - d²/r²)², nada além do raio. Em quadradinhos de
// um voxel (um décimo de bloco), nunca uma mancha redonda lisa.
float3 HearthFire(float3 positionWS, float3 normalWS, half ao)
{
    float3 q = (floor((positionWS - normalWS * 0.002) * 10.0) + 0.5) * 0.1;
    q -= normalWS * dot(q - positionWS, normalWS);
    float3 sum = 0.0;
    uint lamps = min((uint)_HearthNight.y, HEARTH_LAMPS);
    [loop] for (uint i = 0; i < lamps; i++)
    {
        float4 at = _HearthLampAt[i];
        float3 v = at.xyz - q;
        float dd = dot(v, v), fall = 1.0 - dd * at.w;
        if (fall <= 0.0) continue;
        float4 colour = _HearthLampColor[i];
        float facing = dot(normalWS, v) / max(sqrt(dd), 0.01);
        float direct = max(facing, 0.0) * 1.25;
        uint place = (uint)colour.w;
        [branch] if (place > 0 && direct > 0.0)
            direct *= 1.0 - frac(colour.w) * 1.0101 * (1.0 - HearthFireShadow(q + normalWS * 0.13, at.xyz, place - 1));
        sum += colour.rgb * (fall * fall * (0.16 * ao + direct));
    }
    // Uma parede clara ao lado da fogueira grande, ou entre várias chamas: o excesso é comprimido na
    // força, com a cor guardada. Sem isto o vermelho para no teto, o verde o alcança e tudo fica amarelo chapado.
    const float full = 1.9;
    float force = max(sum.r, max(sum.g, sum.b));
    return force > full ? sum * ((full + (force - full) * 0.25) / force) : sum;
}

// O que brilha por si (fogo, brasa, magia): de noite, a cor própria vezes 1,15 a 1,5,
// sem luz nenhuma por cima (a prévia vai até 1,9 nos cubos dela, de cores mais escuras que as de CubeFx).
half3 HearthGlow(half3 colour)
{
    float night = _HearthNight.x;
    if (night <= 0.0) return colour;
    float3 s = LinearToSRGB(max((float3)colour, 0.0));
    float strength = max(s.r, max(s.g, s.b));
    if (strength <= 1.0) return lerp(colour, (half3)HearthFromDisplay(HearthKnee(s)), night);
    float3 display = s / strength * lerp(1.15, 1.5, saturate((strength - 1.4) / 1.8));
    return lerp(colour, (half3)HearthFromDisplay(HearthKnee(display)), night);
}

#endif
