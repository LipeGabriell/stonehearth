using System.Collections.Generic;
using System.Reflection;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Bancada, família Mundo: câmera num lugar especial, revelar, carregar a área, pôr e
    /// tirar bloco, água, lava e fogo num ponto.</summary>
    static class BenchWorldCommands
    {
        const string F = "mundo";

        public static void Register()
        {
            DebugBench.Register(F, "camera", "[olhar=vila] [distancia=40] [giro=45] [inclinacao=52] [seguir=nao] [altura=chao]", "Leva a câmera a um lugar (aqui, vila, vulcao, cratera, pantano, coracao, cabana, floresta, macico, mesa, caverna[N], vizinha[N], acampamento, posto[N], x,z).", Camera, changes: false);
            DebugBench.Register(F, "corte", "[em=aqui] [acima=4] [desligar=nao]", "Corta a vista acima do ponto (para ver cavernas), como as teclas de camada; desligar=sim volta à superfície.", Cut, changes: false);
            DebugBench.Register(F, "ver-tudo", "[sim|nao]", "Desenha orcs e predadores mesmo fora da vista dos aldeões (só a tela; o jogo continua igual).", c =>
            {
                bool on = DebugBench.Normalize(c.Positional(0, "sim")) != "nao";
                if (DebugBench.SeeAllHook == null) return "Sem tela (fora do jogo).";
                DebugBench.SeeAllHook(on);
                return on ? "Vendo tudo." : "Só o que os aldeões veem.";
            }, changes: false);
            DebugBench.Register(F, "revelar", "[em=aqui] [raio=7]", "Revela: as vilas vizinhas ficam conhecidas, as cavernas profundas achadas e o subterrâneo visto em volta do ponto.", Reveal);
            DebugBench.Register(F, "carregar", "[em=aqui] [raio=7] [camadas=1]", "Carrega o terreno em volta do ponto (raio em colunas de 16), como os testes de captura fazem longe da vila.", Load);
            DebugBench.Register(F, "bloco", "tipo=pedra [em=aqui] [n=1]", "Põe um bloco (ar tira). n= empilha. Tipos: nome de BlockIds ou ar, pedra, terra, grama, areia, neve, gelo, tabuas, tora, basalto, obsidiana, estrada.", Block);
            DebugBench.Register(F, "agua", "[em=aqui] [n=64]", "Água num ponto (64 = bloco cheio).", c => { int3 p = c.Pos("em", "aqui"); VoxelWorldBootstrap.RequestWater(c.Em, p, (byte)math.clamp(c.Int("n", 64), 1, 64)); return $"Água em {p}."; });
            DebugBench.Register(F, "lava", "[em=aqui] [n=64]", "Lava num ponto (64 = bloco cheio).", c => { int3 p = c.Pos("em", "aqui"); Lava.Request(c.Em, p, (byte)math.clamp(c.Int("n", 64), 1, 64)); return $"Lava em {p}."; });
            DebugBench.Register(F, "fogo", "[em=aqui] [raio=2]", "Acende fogo em volta do ponto (o que queima pega).", c => { int3 p = c.Pos("em", "aqui"); Fire.Ignite(c.Em, p, math.clamp(c.Int("raio", 2), 0, 8), c.Now); return $"Fogo em {p}."; });
        }

        static string Camera(BenchCall c)
        {
            int3 at = c.Pos("olhar", c.Positional(0, "vila"));
            if (DebugBench.CameraHook == null) return $"Sem câmera (fora do jogo): o lugar é {at}.";
            if (c.Bool("seguir", false))
            {
                // Só o que anda (dragao, troll, orc, druida, carroca...): relido a cada quadro pela câmera.
                string what = DebugBench.Normalize(c.Str("olhar"));
                EntityManager em = c.Em;
                float3 last = at;
                DebugBench.CameraHook(at, c.Float("giro", float.NaN), c.Float("inclinacao", float.NaN), c.Float("distancia", float.NaN));
                DebugBench.FollowHook?.Invoke(() =>
                {
                    try { int3? p = new BenchCall(em, new List<string>(), last).Nearest(what); if (p.HasValue) last = p.Value; return p; }
                    catch (BenchError) { return null; }
                });
                return $"Câmera seguindo {what}, em {at}.";
            }
            // altura=chao: a câmera assenta sozinha no chão, como para o jogador (nas cenas ela fica na altura pedida).
            bool held = DebugBench.HoldCameraHeight;
            if (DebugBench.Normalize(c.Str("altura", "")) == "chao") DebugBench.HoldCameraHeight = false;
            DebugBench.CameraHook(at, c.Float("giro", float.NaN), c.Float("inclinacao", float.NaN), c.Float("distancia", float.NaN));
            DebugBench.HoldCameraHeight = held;
            return $"Câmera em {at}.";
        }

        static string Cut(BenchCall c)
        {
            if (c.Bool("desligar", false)) { ViewSlice.Set(c.Em, ViewSlice.Off); return "Vista inteira."; }
            int3 p = c.Pos("em", "aqui");
            ViewSlice.Set(c.Em, p.y + c.Int("acima", 4));
            return $"Vista cortada na altura {p.y + c.Int("acima", 4)}.";
        }

        static string Reveal(BenchCall c)
        {
            int towns = 0;
            foreach (Entity t in BenchCall.All<Town>(c.Em))
            {
                Town town = c.Em.GetComponentData<Town>(t);
                if (town.Known) continue;
                town.Known = true;
                c.Em.SetComponentData(t, town);
                towns++;
            }
            int halls = 0;
            if (DeepHalls.Any(c.Map))
            {
                DynamicBuffer<DeepHallState> all = DeepHalls.Of(c.Em, c.Now);
                for (int i = 0; i < all.Length; i++)
                {
                    DeepHallState s = all[i];
                    if (s.Found) continue;
                    s.Found = true;
                    all[i] = s;
                    halls++;
                }
            }
            int3 p = c.Pos("em", "aqui");
            VoxelReader reader = VoxelReader.Create(c.Em);
            int regions = Exploration.Reveal(c.Em, ref reader, p, math.clamp(c.Int("raio", Exploration.SightSteps), 1, 64));
            return $"{towns} vila(s) conhecida(s), {halls} salão(ões) achado(s), {regions} região(ões) vista(s) em volta de {p}.";
        }

        static string Load(BenchCall c)
        {
            int3 p = c.Pos("em", "aqui");
            using var q = c.Em.CreateEntityQuery(typeof(VoxelWorldConfig));
            VoxelWorldConfig config = q.GetSingleton<VoxelWorldConfig>();
            int r = math.clamp(c.Int("raio", 7), 1, 16);
            int2 centre = p.xz / config.SubchunkSize.xz;
            int n = VoxelWorldBootstrap.RequestLoadAroundSurface(c.Em, config, centre - r, centre + r, math.clamp(c.Int("camadas", 1), 0, 12));
            return $"{n} pedaços pedidos em volta de {p}.";
        }

        static Dictionary<string, ushort> s_blocks;

        static ushort BlockNamed(string s)
        {
            if (s_blocks == null)
            {
                s_blocks = new Dictionary<string, ushort>
                {
                    { "ar", BlockIds.Air }, { "pedra", BlockIds.Stone }, { "terra", BlockIds.Dirt }, { "grama", BlockIds.Grass },
                    { "areia", BlockIds.Sand }, { "neve", BlockIds.Snow }, { "gelo", BlockIds.Ice }, { "tabuas", BlockIds.Planks },
                    { "tora", BlockIds.Log }, { "basalto", BlockIds.Basalt }, { "obsidiana", BlockIds.Obsidian }, { "estrada", BlockIds.Road },
                };
                foreach (FieldInfo f in typeof(BlockIds).GetFields(BindingFlags.Public | BindingFlags.Static))
                    if (f.IsLiteral && f.FieldType == typeof(ushort)) s_blocks[DebugBench.Normalize(f.Name)] = (ushort)f.GetRawConstantValue();
            }
            if (s != null && s_blocks.TryGetValue(DebugBench.Normalize(s), out ushort b)) return b;
            throw new BenchError($"Bloco desconhecido: \"{s}\".");
        }

        static string Block(BenchCall c)
        {
            ushort block = BlockNamed(c.Word("tipo", "pedra"));
            int3 p = c.Pos("em", "aqui");
            int n = math.clamp(c.Int("n", 1), 1, 64);
            // Tirar: o bloco do chão (abaixo dos pés); pôr: a partir dos pés, para cima.
            if (block == BlockIds.Air) p -= new int3(0, 1, 0);
            for (int i = 0; i < n; i++) VoxelWorldBootstrap.RequestEdit(c.Em, p + new int3(0, block == BlockIds.Air ? -i : i, 0), block);
            return $"{n} bloco(s) {c.Word("tipo", "pedra")} em {p}.";
        }
    }
}
