using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A erupção em números (H4-7, evento 1): as bocas, a frente da lava, a cinza e o prazo dela.</summary>
    public struct EruptionState : IComponentData
    {
        public float2 Volcano;
        public float BaseRadius;
        /// <summary>Até quando a cinza cobre o raio de 700, e até quando a lavoura sob ela cresce pela metade.</summary>
        public double AshUntil, AshSlowUntil;
        /// <summary>A frente da lava (blocos de cada caminho, desde a boca) e o comprimento do mais longo.</summary>
        public float Front, Longest;
        public bool Veins, Bonus;
    }

    /// <summary>Uma boca nova na encosta (aberta 2 dias; depois, adormecida, que o Mago pode chamar).</summary>
    [InternalBufferCapacity(0)]
    public struct EruptionVent : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>
    /// Um ponto do caminho da lava (a conta simples: o vale mais fundo a partir da boca): a coluna,
    /// quanto da boca, se a frente já passou e se o campo de basalto já está no chão (o que estava
    /// descarregado é aplicado quando carrega).
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct LavaFlowPoint : IBufferElementData
    {
        public int2 Column;
        public float Along;
        /// <summary>De qual boca (a ordem em EruptionVent).</summary>
        public byte Vent;
        public bool Reached, Applied;
        /// <summary>O chão do gerador na coluna (achado uma vez: o resto lê daqui).</summary>
        public int Y;
        public bool HasY;
    }

    /// <summary>Um veio novo na encosta refeita (ferro negro, obsidiana, cristal ígneo), posto quando carrega.</summary>
    [InternalBufferCapacity(0)]
    public struct EruptionVein : IBufferElementData
    {
        public int2 Column;
        public ushort Block;
        public bool Applied;
        public int Y;
        public bool HasY;
    }

    /// <summary>A erupção (H4-7, evento 1): pede o vulcão (H4-6); com ou sem dragão.</summary>
    public static class Eruption
    {
        const double Hour = WorldTime.DayLength / 24.0;

        public static EruptionState Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<EruptionState>(colony) ? em.GetComponentData<EruptionState>(colony) : default;
        }

        public static void Set(EntityManager em, in EruptionState s)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<EruptionState>(colony)) em.SetComponentData(colony, s);
            else em.AddComponentData(colony, s);
        }

        public static DynamicBuffer<LavaFlowPoint> Flow(EntityManager em) => WorldEvents.Buffer<LavaFlowPoint>(em);
        public static DynamicBuffer<EruptionVent> Vents(EntityManager em) => WorldEvents.Buffer<EruptionVent>(em);
        public static DynamicBuffer<EruptionVein> Veins(EntityManager em) => WorldEvents.Buffer<EruptionVein>(em);

        public static double AshUntil(EntityManager em) => Of(em).AshUntil;

        /// <summary>Sinais e evento: as fumarolas soltam jato duas vezes mais vezes.</summary>
        public static float FumaroleFaster(EntityManager em)
        {
            WorldEventState s = WorldEvents.Of(em);
            return s.Kind == WorldEventKind.Eruption && (s.Phase == WorldEventPhase.Signs || s.Phase == WorldEventPhase.Event) ? WorldEventRules.FumaroleFaster : 1f;
        }

        /// <summary>A terra treme (os sinais): o desenho balança a tela (cliente: pendência).</summary>
        public static bool Quaking(EntityManager em) => WorldEvents.In(em, WorldEventKind.Eruption, WorldEventPhase.Signs);

        /// <summary>Elementais vivos de uma vez: 6 na erupção, 3 fora dela.</summary>
        public static int ElementalsMax(EntityManager em) =>
            WorldEvents.In(em, WorldEventKind.Eruption, WorldEventPhase.Event) ? WorldEventRules.EruptionElementals : VolcanoCreatureRules.ElementalsMax;

        /// <summary>Na erupção os elementais saem também das bocas novas (uma por vez, em rodízio).</summary>
        public static bool ElementalVent(EntityManager em, int turn, out int3 vent)
        {
            vent = default;
            if (!WorldEvents.In(em, WorldEventKind.Eruption, WorldEventPhase.Event)) return false;
            DynamicBuffer<EruptionVent> vents = Vents(em);
            if (vents.Length == 0 || turn % 2 == 0) return false;
            vent = vents[(turn / 2) % vents.Length].Cell;
            return true;
        }

        /// <summary>A cinza sobre este ponto agora (o raio de 700, até o prazo).</summary>
        public static bool Ash(EntityManager em, float2 at, double now)
        {
            EruptionState s = Of(em);
            return now < s.AshUntil && math.distance(at, s.Volcano) <= WorldEventRules.AshRadius;
        }

        /// <summary>A cinza freia a lavoura agora (nos primeiros 5 dias): onde está o vulcão.</summary>
        public static bool SlowsCrops(EntityManager em, double now, out float2 at)
        {
            Entity colony = Colony.Ensure(em);
            at = default;
            if (!em.HasComponent<EruptionState>(colony)) return false;
            EruptionState s = em.GetComponentData<EruptionState>(colony);
            at = s.Volcano;
            return now < s.AshSlowUntil;
        }

        /// <summary>O número da luz sob a cinza (o céu é de outra frente: aqui só a regra).</summary>
        public static float SkyLight(EntityManager em, float2 at, double now) => Ash(em, at, now) ? WorldEventRules.AshLight : 1f;

        // ------------------------------------------------------------------ os sinais

        /// <summary>As bocas (2 a 4, em lados sorteados, a meio caminho da encosta) e o caminho de cada
        /// lava (o vale mais fundo, 250 a 400 além da base); o dragão ganha 20 de Ira.</summary>
        public static bool Prepare(EntityManager em, double now)
        {
            WorldMap map = WorldEvents.Map(em);
            VolcanoSite site = map.Volcano;
            if (!site.Has) return false;
            WorldEventState s = WorldEvents.Of(em);
            Random r = WorldEvents.Roll(em, s.Count, 0xE6077u);
            DynamicBuffer<EruptionVent> vents = Vents(em);
            vents.Clear();
            Flow(em).Clear();
            Veins(em).Clear();
            int n = r.NextInt(WorldEventRules.VentsMin, WorldEventRules.VentsMax + 1);
            float start = r.NextFloat(0f, 2f * math.PI);
            float longest = 0f;
            for (int i = 0; i < n; i++)
            {
                float a = start + i * (2f * math.PI / n) + r.NextFloat(-0.4f, 0.4f);
                float2 p = site.Shape.Toward(new float2(math.cos(a), math.sin(a)), WorldEventRules.VentSlope);
                // No chão de verdade: perto da base o terreno pode passar por cima do cone, e a boca ficava enterrada.
                int y = math.max(VolcanoShape.Ground(site, map, p), Ground(em, (int2)math.floor(p)));
                var vent = new int3((int)math.floor(p.x), y + 1, (int)math.floor(p.y));
                vents = Vents(em);
                vents.Add(new EruptionVent { Cell = vent });
                float beyond = r.NextFloat(WorldEventRules.FlowMin, WorldEventRules.FlowMax);
                longest = math.max(longest, Trace(em, map, site, vent.xz, beyond, (byte)i));
            }
            Set(em, new EruptionState { Volcano = site.Centre, BaseRadius = site.BaseRadius, Longest = longest });
            s = WorldEvents.Of(em);
            s.Where = site.Centre;
            WorldEvents.Set(em, s);
            Dragon.AddIre(em, WorldEventRules.SignsIre, "a terra treme");
            return true;
        }

        /// <summary>
        /// O caminho de uma lava, pela conta simples: do ponto de partida desce sempre pelo lado mais
        /// baixo do relevo (o mapa geral: os vales), sem dar meia-volta, até tanto além da base do
        /// cone (ou o mar). Os pontos entram no buffer do caminho. Devolve o comprimento.
        /// </summary>
        public static float Trace(EntityManager em, in WorldMap map, in VolcanoSite site, int2 from, float beyondBase, byte vent)
        {
            DynamicBuffer<LavaFlowPoint> flow = Flow(em);
            float2 p = (float2)from + 0.5f;
            float2 dir = math.normalizesafe(p - site.Centre, new float2(1f, 0f));
            float along = 0f, beyond = 0f;
            int2 last = new int2(int.MinValue);
            for (int step = 0; step < 2000; step++)
            {
                // A direção mais baixa num leque de ±80° em volta da de agora.
                float2 best = dir;
                float low = float.MaxValue;
                for (int k = -4; k <= 4; k++)
                {
                    float a = k * math.radians(20f);
                    float2 d = new float2(dir.x * math.cos(a) - dir.y * math.sin(a), dir.x * math.sin(a) + dir.y * math.cos(a));
                    float h = Height(map, site, p + d * WorldEventRules.FlowStep * 3f) + math.abs(k) * 0.05f;
                    if (h < low) { low = h; best = d; }
                }
                dir = math.normalizesafe(dir * 0.4f + best * 0.6f, best);
                float2 next = p + dir * WorldEventRules.FlowStep;
                // Os pontos de coluna entre os dois (um por bloco).
                for (float t = 0f; t < WorldEventRules.FlowStep; t += 1f)
                {
                    int2 c = (int2)math.floor(p + dir * t);
                    if (c.Equals(last)) continue;
                    last = c;
                    flow = Flow(em);
                    flow.Add(new LavaFlowPoint { Column = c, Along = along + t, Vent = vent });
                }
                p = next;
                along += WorldEventRules.FlowStep;
                if (map.IsCreated && map.Height.IsCreated && map.HeightAt(p) < WorldMap.SeaLevel) break; // no mar: basalto ali
                if (map.IsCreated && (math.any(p < 1f) || math.any(p > (float2)(map.Size * WorldMap.CellSize) - 1f))) break; // a borda do mundo
                if (!site.Shape.Contains(p)) beyond += WorldEventRules.FlowStep;
                if (beyond >= beyondBase) break;
            }
            return along;
        }

        /// <summary>A altura do relevo para a lava: o cone dentro dele, o mapa geral fora.</summary>
        static float Height(in WorldMap map, in VolcanoSite site, float2 p)
        {
            if (site.Has && site.Shape.Contains(p)) return VolcanoShape.Ground(site, map, p);
            if (map.IsCreated && map.Blocks.Made) return map.Blocks.Ground[map.Blocks.Index((int2)math.floor(p))];
            return map.IsCreated && map.Height.IsCreated ? map.HeightAt(p) : 0f;
        }

        /// <summary>A terra treme: a cada hora, quem está a até 400 do vulcão tem "A terra tremeu".</summary>
        public static void Signs(EntityManager em, double now, bool newHour, bool newDay)
        {
            if (!newHour) return;
            float2 v = Of(em).Volcano;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (em.GetComponentData<Villager>(e).IsTrader || em.HasComponent<Travelling>(e)) continue;
                if (math.distance(em.GetComponentData<VillagerBody>(e).Position.xz, v) <= WorldEventRules.QuakeReach)
                    Thoughts.Add(em, e, ThoughtKind.EarthShook, now);
            }
        }

        // ------------------------------------------------------------------ o evento

        /// <summary>As bocas abrem (lava forte por 2 dias); a cinza começa; o dragão fica irado.</summary>
        public static void Start(EntityManager em, double now)
        {
            EruptionState s = Of(em);
            // Os prazos contam da hora marcada (o aviso disse quando), não do segundo em que o passo a viu.
            double at = math.min(now, WorldEvents.Of(em).EventAt);
            s.AshUntil = at + WorldEventRules.AshDays * WorldTime.DayLength;
            s.AshSlowUntil = at + WorldEventRules.AshSlowDays * WorldTime.DayLength;
            Set(em, s);
            double until = at + WorldEventRules.EruptionDays * WorldTime.DayLength;
            foreach (EruptionVent v in Vents(em))
                Lava.Request(em, new LavaRequest { Voxel = v.Cell, Kind = LavaRequestKind.AddVent, Amount = WorldEventRules.VentRate, Until = until });
            DragonData d = Dragon.State(em);
            if (d.Alive && d.Ire < WorldEventRules.EruptionIre)
            {
                d.Ire = WorldEventRules.EruptionIre;
                d.LastReason = "a erupção";
                Dragon.Save(em, d);
                Dragon.AddIre(em, 0f, "a erupção"); // o próximo voo vem cedo (Ira de irado)
            }
            Alerts.Warn(em, $"O vulcão entrou em erupção: {Vents(em).Length} bocas abertas nas encostas. Cinza num raio de {WorldEventRules.AshRadius:0} blocos.", WorldEvents.Cell(em, s.Volcano));
        }

        /// <summary>Dois dias: a frente da lava desce pelos caminhos; a cada hora, "Cinza no ar" a quem está ao relento.</summary>
        public static bool During(EntityManager em, double now, bool newHour)
        {
            WorldEventState w = WorldEvents.Of(em);
            EruptionState s = Of(em);
            double f = math.saturate((now - w.EventAt) / (WorldEventRules.EruptionDays * WorldTime.DayLength));
            s.Front = (float)(f * s.Longest);
            Set(em, s);
            Reach(em, s.Front, now);
            if (newHour) AshThoughts(em, now);
            return now >= w.EventAt + WorldEventRules.EruptionDays * WorldTime.DayLength;
        }

        /// <summary>Os pontos que a frente alcançou: o campo de basalto vai ao chão (o que está
        /// carregado agora; o resto, quando carregar). Na frente, com o chão carregado, a lava se vê.</summary>
        static void Reach(EntityManager em, float front, double now)
        {
            DynamicBuffer<LavaFlowPoint> flow = Flow(em);
            for (int i = 0; i < flow.Length; i++)
            {
                LavaFlowPoint p = flow[i];
                if (p.Reached || p.Along > front) continue;
                p.Reached = true;
                flow[i] = p;
                // A ponta da frente, viva: uma célula de lava (a simulação de H4-6 a espalha e esfria).
                if (front - p.Along < WorldEventRules.FlowStep * 2f)
                {
                    VoxelReader w = VoxelReader.Create(em);
                    int top = Top(ref w, p.Column, Ground(em, p.Column));
                    if (top > -9000) Lava.Request(em, new int3(p.Column.x, top + 1, p.Column.y), LavaRules.Max);
                }
                flow = Flow(em);
            }
        }

        /// <summary>A cada hora: "Cinza no ar" (−3) a quem está ao relento sob a cinza.</summary>
        static void AshThoughts(EntityManager em, double now)
        {
            EruptionState s = Of(em);
            if (now >= s.AshUntil) return;
            VoxelReader w = VoxelReader.Create(em);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (em.GetComponentData<Villager>(e).IsTrader || em.HasComponent<Travelling>(e)) continue;
                VillagerBody b = em.GetComponentData<VillagerBody>(e);
                if (math.distance(b.Position.xz, s.Volcano) > WorldEventRules.AshRadius) continue;
                if (w.IsLoaded(b.Feet) && Nav.IsSheltered(ref w, b.Feet)) continue;
                Thoughts.Add(em, e, ThoughtKind.AshInTheAir, now);
            }
        }

        /// <summary>As bocas se fecham (adormecidas: o Mago pode chamá-las); os veios novos nas encostas refeitas.</summary>
        public static void End(EntityManager em, double now)
        {
            EruptionState s = Of(em);
            WorldEventState ws = WorldEvents.Of(em);
            WorldMap map = WorldEvents.Map(em);
            VolcanoSite site = map.Volcano;
            Random r = WorldEvents.Roll(em, ws.Count, 0x7E145u);
            int n = r.NextInt(WorldEventRules.VeinsMin, WorldEventRules.VeinsMax + 1);
            int crystals = r.NextInt(WorldEventRules.CrystalVeinsMin, WorldEventRules.CrystalVeinsMax + 1);
            DynamicBuffer<EruptionVein> veins = Veins(em);
            veins.Clear();
            for (int i = 0; i < n; i++)
            {
                float a = r.NextFloat(0f, 2f * math.PI), d = r.NextFloat(0.35f, 0.85f);
                float2 p = (site.Has ? site.Shape : new PlaceShape(s.Volcano, s.BaseRadius)).Toward(new float2(math.cos(a), math.sin(a)), d);
                ushort block = i < crystals ? BlockIds.IgneousCrystal : (i % 2 == 0 ? BlockIds.BlackIron : BlockIds.Obsidian);
                veins = Veins(em);
                veins.Add(new EruptionVein { Column = (int2)math.floor(p), Block = block });
            }
            s.Veins = true;
            s.Front = s.Longest;
            Set(em, s);
            Reach(em, s.Front, now);
            ColonyLog.Post(em, $"A erupção acabou: as bocas adormeceram. Há {n} veios novos nas encostas ({crystals} de cristal ígneo). A cinza some em {WorldEvents.DaysTo(now, s.AshUntil)} dias.",
                MessageKind.Goal, WorldEvents.Cell(em, s.Volcano));
            _ = site;
        }

        /// <summary>Até a cinza sumir (10 dias): então o canteiro que ficou sob ela ganha a colheita seguinte 25% mais rápida.</summary>
        public static bool Remains(EntityManager em, double now, bool newHour)
        {
            EruptionState s = Of(em);
            if (newHour) AshThoughts(em, now);
            if (now < s.AshUntil) return false;
            if (!s.Bonus)
            {
                s.Bonus = true;
                Set(em, s);
                MarkAshen(em, s);
            }
            return true;
        }

        static void MarkAshen(EntityManager em, in EruptionState s)
        {
            using var q = em.CreateEntityQuery(typeof(Field), typeof(FieldCell));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity f in all)
            {
                Field field = em.GetComponentData<Field>(f);
                DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(f);
                for (int i = 0; i < cells.Length; i++)
                {
                    int3 g = field.Ground(i);
                    if (math.distance(((float3)g).xz, s.Volcano) > WorldEventRules.AshRadius) continue;
                    FieldCell c = cells[i];
                    c.Ashen = true;
                    cells[i] = c;
                }
            }
        }

        // ------------------------------------------------------------------ o que ficou, todo segundo

        /// <summary>Ficou ponto carregado esperando (o orçamento acabou): o sistema põe um por quadro até acabar.</summary>
        public static bool LoadedPending;

        /// <summary>O campo de basalto e os veios, postos no chão quando a área carrega (até <paramref name="budget"/> pontos por vez).</summary>
        public static void Watch(EntityManager em, double now, int budget = WorldEventRules.FieldPointsPerSecond)
        {
            LoadedPending = false;
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<LavaFlowPoint>(colony)) return;
            DynamicBuffer<LavaFlowPoint> flow = Flow(em);
            if (flow.Length == 0) return;
            VoxelReader w = VoxelReader.Create(em);
            int done = 0;
            var parts = new List<(Entity e, MechanicalPart p)>();
            bool partsRead = false;
            for (int i = 0; i < flow.Length; i++)
            {
                LavaFlowPoint p = flow[i];
                if (!p.Reached || p.Applied) continue;
                if (!p.HasY) { p.Y = Ground(em, p.Column); p.HasY = true; flow[i] = p; }
                if (!ColumnLoaded(ref w, p.Column, p.Y)) continue;
                if (done >= budget) { LoadedPending = true; break; }
                if (!partsRead) { partsRead = true; ReadParts(em, parts); }
                LayField(em, ref w, p.Column, p.Y, parts, now);
                p.Applied = true;
                flow = Flow(em);
                flow[i] = p;
                done++;
            }
            if (Of(em).Veins)
            {
                DynamicBuffer<EruptionVein> veins = Veins(em);
                for (int i = 0; i < veins.Length; i++)
                {
                    EruptionVein v = veins[i];
                    if (v.Applied) continue;
                    if (!v.HasY) { v.Y = Ground(em, v.Column); v.HasY = true; veins = Veins(em); veins[i] = v; }
                    if (!ColumnLoaded(ref w, v.Column, v.Y)) continue;
                    int top = Top(ref w, v.Column, v.Y);
                    if (top < -9000) continue;
                    for (int k = 0; k < WorldEventRules.VeinBlocks; k++)
                        VoxelWorldBootstrap.RequestEdit(em, new int3(v.Column.x, top - k, v.Column.y), v.Block);
                    v.Applied = true;
                    veins = Veins(em);
                    veins[i] = v;
                }
            }
        }

        static void ReadParts(EntityManager em, List<(Entity e, MechanicalPart p)> parts)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (Fire.Wooden(p)) parts.Add((e, p));
            }
        }

        /// <summary>Pela coluna inteira, que tem o cone: SurfaceHeight dá o terreno de antes dele, e na encosta
        /// a lava e o campo de basalto procuravam o chão dezenas de blocos abaixo.</summary>
        static int Ground(EntityManager em, int2 col) => TerrainGenerator.Column(col.x, col.y, VoxelWorldBootstrap.TerrainContextOf(em)).Surface;

        static bool ColumnLoaded(ref VoxelReader w, int2 col, int y)
        {
            return w.IsLoaded(new int3(col.x, y, col.y)) && w.IsLoaded(new int3(col.x, y + 16, col.y));
        }

        /// <summary>O topo do chão natural numa coluna carregada (−9999: nenhum).</summary>
        static int Top(ref VoxelReader w, int2 col, int around)
        {
            for (int y = around + 20; y >= around - 24; y--)
            {
                int3 v = new int3(col.x, y, col.y);
                if (!w.IsLoaded(v)) continue;
                ushort b = w.Block(v);
                if (Exploration.IsNaturalGround(b) || b == BlockIds.Basalt) return y;
            }
            return -9999;
        }

        /// <summary>
        /// O campo de basalto numa coluna do caminho (3 de largura): o chão vira basalto (sobre água,
        /// obsidiana); a madeira em cima queima pelo ponto único do fogo; planta e flor somem; pedra e
        /// o que não queima ficam (o muro de pedra fica de pé). Peças de madeira ali pegam fogo.
        /// </summary>
        static void LayField(EntityManager em, ref VoxelReader w, int2 centre, int around, List<(Entity e, MechanicalPart p)> parts, double now)
        {
            for (int dz = -WorldEventRules.FieldHalf; dz <= WorldEventRules.FieldHalf; dz++)
            for (int dx = -WorldEventRules.FieldHalf; dx <= WorldEventRules.FieldHalf; dx++)
            {
                int2 col = centre + new int2(dx, dz);
                int top = Top(ref w, col, around);
                if (top < -9000) continue;
                int3 ground = new int3(col.x, top, col.y);
                if (w.Water(ground + new int3(0, 1, 0)) > 0)
                {
                    VoxelWorldBootstrap.RequestWater(em, ground + new int3(0, 1, 0), 0);
                    VoxelWorldBootstrap.RequestEdit(em, ground + new int3(0, 1, 0), BlockIds.Obsidian);
                }
                else if (w.Block(ground) != BlockIds.Basalt) VoxelWorldBootstrap.RequestEdit(em, ground, BlockIds.Basalt);
                for (int y = 1; y <= 18; y++)
                {
                    int3 v = ground + new int3(0, y, 0);
                    if (!w.IsLoaded(v)) break;
                    ushort b = w.Block(v);
                    if (b == BlockIds.Air) continue;
                    if (Lava.Burns(b))
                    {
                        VoxelWorldBootstrap.RequestEdit(em, v, BlockIds.Air);
                        Fire.Burned(em, v, b, default, false);
                    }
                    else if (Lava.Withers(b) || BlockIds.IsSwampPlant(b) || b == BlockIds.LooseStone) VoxelWorldBootstrap.RequestEdit(em, v, BlockIds.Air);
                }
            }
            foreach (var (e, p) in parts)
            {
                if (!em.Exists(e) || em.HasComponent<BurningPart>(e)) continue;
                if (math.abs(p.Anchor.x - centre.x) > WorldEventRules.FieldHalf + 1 || math.abs(p.Anchor.z - centre.y) > WorldEventRules.FieldHalf + 1) continue;
                em.AddComponentData(e, new BurningPart { Until = now + LavaRules.BurnSeconds });
            }
        }

        /// <summary>Quanto da frente até um ponto (para o gargalo "Lava a N blocos de [lugar]"); −1: nenhuma lava vindo.</summary>
        public static float LavaDistance(EntityManager em, float2 at)
        {
            if (!WorldEvents.In(em, WorldEventKind.Eruption, WorldEventPhase.Event)) return -1f;
            float best = float.MaxValue;
            float front = Of(em).Front;
            foreach (LavaFlowPoint p in Flow(em))
                if (p.Along >= front - 2f) best = math.min(best, math.distance((float2)p.Column, at));
            return best == float.MaxValue ? -1f : best;
        }
    }
}
