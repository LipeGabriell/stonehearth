using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Sheets;
using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// A luta das fichas na tela, toda em cubinhos: o aviso no chão sai da forma do golpe (não há desenho
    /// por golpe), as partículas e o som são os nomes que a ficha dá, e o corpo é o modelo que ela cita. Lê o
    /// relógio do jogo, então pausa e velocidade valem. Sem lutador de ficha no mundo, não faz nada.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class CombatRenderSystem : SystemBase
    {
        /// <summary>Só é desenhado a até tanto da câmera.</summary>
        const float DrawReach = 160f;
        /// <summary>Os avisos inteiros mais perto da câmera, e as chamas ao mesmo tempo; o resto vira contorno ralo ou brasa.</summary>
        const int FullWarnings = 12, Flames = 48;
        /// <summary>Quanto dura o estouro de um acerto, em segundos.</summary>
        const float BurstSeconds = 0.7f;

        static readonly Color Warn = new Color(2.4f, 0.55f, 0.12f), WarnDim = new Color(1.3f, 0.25f, 0.08f);
        static readonly Color Exit = new Color(0.35f, 1.6f, 0.45f);
        static readonly Color[] Stone = { Cozy.Hex(0x8A8178), Cozy.Hex(0xA79D92), Cozy.Hex(0x6E665E) };
        static readonly Color[] Poison = { new Color(0.45f, 1.1f, 0.25f), new Color(0.3f, 0.8f, 0.2f), new Color(0.65f, 1.3f, 0.4f) };

        EntityQuery _fighters, _zones, _shots;
        readonly List<float3> _points = new List<float3>();
        readonly List<(float Far, StrikeArea Area, double Starts, double Ends)> _warnings = new List<(float, StrikeArea, double, double)>();
        readonly List<Entity> _asked = new List<Entity>();
        readonly List<DangerAnswer> _answers = new List<DangerAnswer>();
        double _heard = double.MaxValue;

        static readonly HashSet<string> Models = new HashSet<string> { "javali-de-musgo", "boneco" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install() => CombatSheets.HasModel = Models.Contains;

        protected override void OnCreate()
        {
            _fighters = GetEntityQuery(ComponentType.ReadOnly<Fighter>(), ComponentType.ReadOnly<CombatBody>(), ComponentType.ReadOnly<Vitals>());
            _zones = GetEntityQuery(ComponentType.ReadOnly<GroundZone>(), ComponentType.ReadOnly<ZoneCell>());
            _shots = GetEntityQuery(ComponentType.ReadOnly<Projectile>());
            RequireForUpdate<WorldTime>();
            RequireForUpdate<Hearth.Voxels.Construction.ColonyClock>();
        }

        protected override void OnUpdate()
        {
            CombatSystem combat = World.GetExistingSystemManaged<CombatSystem>();
            if (combat == null || CombatSheets.Set == null) return;
            if (_fighters.IsEmptyIgnoreFilter && _zones.IsEmptyIgnoreFilter && _shots.IsEmptyIgnoreFilter && combat.Impacts.Count == 0) return;
            Camera cam = Camera.main;
            float3 eye = cam != null ? (float3)cam.transform.position : float3.zero;
            double now = CombatClock.Now(SystemAPI.GetSingleton<WorldTime>(), SystemAPI.GetSingleton<Hearth.Voxels.Construction.ColonyClock>()); // o relógio das fichas
            Bodies(eye, (float)now);
            Warnings(eye, now);
            Ground(eye, (float)now);
            Shots(eye, now);
            Impacts(combat, eye, now);
            if (CombatBench.ShowDanger) Exits(combat, now);
            CubeFx.Flush();
        }

        // ------------------------------------------------------------------ corpos

        void Bodies(float3 eye, float t)
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> all = _fighters.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                CombatBody b = em.GetComponentData<CombatBody>(e);
                if (math.distance(b.Position, eye) > DrawReach || ViewSlice.HidesThingAt(b.Position.y)) continue;
                Fighter f = em.GetComponentData<Fighter>(e);
                Sheet sheet = CombatSheets.Of(CombatSheets.Fighter, f.Sheet);
                float size = CombatSheets.Blob.Value.Fighters[f.Sheet].Scale;
                for (int i = 0; i < 3; i++) if (f.Layer(i) != SheetIds.None) size *= CombatSheets.Blob.Value.Layers[f.Layer(i)].Scale;
                Casting c = em.GetComponentData<Casting>(e);
                Body(sheet.View.Str("modelo"), b, c, size, t);
                States(em.GetBuffer<ActiveState>(e, true), b, size, t, f.Id);
                if (!c.Active || c.Advancing) continue;
                // Preparando: as partículas do golpe juntam na frente dele.
                string particle = CombatSheets.Of(CombatSheets.Strike, c.Strike).View.Sub("desenho").Str("particula");
                float3 mouth = b.Position + new float3(math.sin(b.Heading), 0f, math.cos(b.Heading)) * (b.Radius + 0.5f) + new float3(0f, 1.1f * size, 0f);
                Burst(particle, mouth, t, f.Id, 0.5f, 0.25f);
                if (particle == "fogo") FireLights.Magic(LightId(f.Id, 4), mouth, FireLights.Ember, 1f, 4.6f);
            }
        }

        static void Body(string model, in CombatBody b, in Casting c, float size, float t)
        {
            // Preparando, ele treme no lugar: a prontidão que se lê de longe, até a animação própria chegar.
            float3 at = b.Position;
            if (c.Active && !c.Advancing) at.x += 0.05f * (Mathf.FloorToInt(t * 16f) % 2 == 0 ? 1f : -1f);
            if (model == "boneco" && VoxArt.Ready)
            {
                VoxArt.Draw("furniture/dummy", Matrix4x4.TRS(at, Quaternion.Euler(0f, b.Heading * Mathf.Rad2Deg, 0f), Vector3.one * size));
                return;
            }
            if (model == "javali-de-musgo" && VoxArt.Ready)
            {
                WildFaunaRenderSystem.Draw(new WildAnimal { Kind = WildAnimalKind.MossBoar, State = WildAnimalState.Hunt, Position = at, Heading = b.Heading, Moving = b.Moving, Stride = b.Stride }, t, size);
                return;
            }
            CubeFx.Add((Vector3)at + Vector3.up * size, b.Radius * 2f * size, Stone[0], false);
        }

        static void States(DynamicBuffer<ActiveState> states, in CombatBody b, float size, float t, int seed)
        {
            for (int i = 0; i < states.Length; i++)
            {
                StateBlob s = CombatSheets.Blob.Value.States[states[i].State];
                var top = (Vector3)b.Position + Vector3.up * (1.9f * size);
                if (s.Element == Element.Fire)
                {
                    // Três chamas ao longo do lombo: uma só, no meio, ficava dentro do corpo.
                    var along = new Vector3(Mathf.Sin(b.Heading), 0f, Mathf.Cos(b.Heading)) * (b.Radius * 0.9f);
                    FireLights.Add(LightId(seed, 1), top, FireLights.Blaze, 0.9f * size, 3.5f);
                    for (int k = -1; k <= 1; k++) CubeFx.Fire((Vector3)b.Position + along * k + Vector3.up * 0.95f * size, 0.6f * size, t, seed + k, 9, 3);
                }
                else if (s.Element == Element.Poison) Burst("veneno", b.Position + new float3(0f, 1.2f * size, 0f), t, seed, 0.6f, 0.3f);
                else if (s.Stops)
                    for (int k = 0; k < 4; k++) { float a = t * 4f + k * Mathf.PI / 2f; CubeFx.Add(top + new Vector3(Mathf.Cos(a) * 0.5f, 0.1f * (k & 1), Mathf.Sin(a) * 0.5f), 0.14f, CubeFx.LegendSteps[k % CubeFx.LegendSteps.Length], true); }
            }
        }

        // ------------------------------------------------------------------ avisos no chão

        void Warnings(float3 eye, double now)
        {
            EntityManager em = EntityManager;
            _warnings.Clear();
            using (NativeArray<Entity> all = _fighters.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Casting c = em.GetComponentData<Casting>(e);
                    if (!c.Active) continue;
                    StrikeBlob s = CombatSheets.Blob.Value.Strikes[c.Strike];
                    if (!s.HasArea) continue;
                    DynamicBuffer<GroundMark> marks = em.GetBuffer<GroundMark>(e, true);
                    for (int k = 0; k < math.max(1, marks.Length); k++) Mark(StrikeArea.Of(s, marks.Length > 0 ? marks[k].Centre : c.At, c.Dir), c.Starts, c.Ends);
                }
            using (NativeArray<Projectile> shots = _shots.ToComponentDataArray<Projectile>(Allocator.Temp))
                foreach (Projectile p in shots)
                {
                    // A pedra no ar continua marcando onde vai cair; a flecha rápida, não.
                    StrikeBlob s = CombatSheets.Blob.Value.Strikes[p.Strike];
                    if (s.OverWalls) Mark(StrikeArea.Of(s, p.To, float2.zero), p.Starts, p.Lands);
                }
            void Mark(StrikeArea a, double starts, double ends)
            {
                float far = math.distance(a.At, eye);
                if (far <= DrawReach && !ViewSlice.HidesThingAt(a.At.y)) _warnings.Add((far, a, starts, ends));
            }
            if (_warnings.Count > FullWarnings) _warnings.Sort((x, y) => x.Far.CompareTo(y.Far));
            for (int i = 0; i < _warnings.Count; i++)
            {
                (_, StrikeArea a, double starts, double ends) = _warnings[i];
                float p = ends > starts ? math.saturate((float)((now - starts) / (ends - starts))) : 1f;
                // Pisca mais rápido perto do fim (liga e desliga, sem esmaecer).
                Color color = Mathf.FloorToInt((float)(now - starts) * (2f + 8f * p)) % 2 == 0 ? Warn : WarnDim;
                _points.Clear();
                CombatOutline.Walk(a, i < FullWarnings ? 0.6f : 2f, _points);
                foreach (float3 q in _points) CubeFx.Add(new Vector3(q.x, q.y + 0.1f, q.z), 0.3f, color, true);
            }
        }

        // ------------------------------------------------------------------ o que fica, o que voa, o que estoura

        void Ground(float3 eye, float t)
        {
            if (_zones.IsEmptyIgnoreFilter) return;
            EntityManager em = EntityManager;
            int flames = 0;
            using NativeArray<Entity> all = _zones.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                string particle = CombatSheets.Of(CombatSheets.Zone, em.GetComponentData<GroundZone>(e).Zone).View.Str("particula");
                DynamicBuffer<ZoneCell> cells = em.GetBuffer<ZoneCell>(e, true);
                for (int i = 0; i < cells.Length; i++)
                {
                    int3 c = cells[i].Cell;
                    if (math.distance((float3)c, eye) > DrawReach || ViewSlice.HidesThingAt(c.y)) continue;
                    var foot = new Vector3(c.x + 0.5f, c.y, c.z + 0.5f);
                    if (particle == "fogo") FireLights.Patch(4, foot + Vector3.up * 0.9f, FireLights.Blaze, 0.9f, 5.5f, magic: true);
                    if (particle == "fogo" && flames < Flames) { CubeFx.Fire(foot, 0.7f, t, c.x * 31 + c.z * 7, 10, 4); flames++; }
                    else if (particle == "fogo") CubeFx.Add(foot + Vector3.up * 0.06f, 0.3f, CubeFx.EmberSteps[(c.x + c.z) & 3], true);
                    else Burst(particle, foot, t, c.x * 31 + c.z * 7, 0.8f, 0.4f);
                }
            }
        }

        void Shots(float3 eye, double now)
        {
            if (_shots.IsEmptyIgnoreFilter) return;
            using NativeArray<Projectile> shots = _shots.ToComponentDataArray<Projectile>(Allocator.Temp);
            foreach (Projectile p in shots)
            {
                StrikeBlob s = CombatSheets.Blob.Value.Strikes[p.Strike];
                float u = p.Lands > p.Starts ? math.saturate((float)((now - p.Starts) / (p.Lands - p.Starts))) : 1f;
                float3 at = math.lerp(p.From + new float3(0f, 1.4f, 0f), p.To + new float3(0f, 0.6f, 0f), u);
                if (s.OverWalls) at.y += math.distance(p.From, p.To) * 0.35f * 4f * u * (1f - u);
                if (math.distance(at, eye) > DrawReach) continue;
                float size = s.OverWalls ? 0.7f : 0.22f;
                CubeFx.Add((Vector3)at, size, Stone[1], false);
                string particle = CombatSheets.Of(CombatSheets.Strike, p.Strike).View.Sub("desenho").Str("particula");
                if (particle != "pedra") Burst(particle, at, (float)now, p.Owner, 0.4f, 0.2f);
                if (particle == "fogo") FireLights.Magic(LightId(p.Owner, 2), at, FireLights.Ember, 1.2f, 5f);
            }
        }

        void Impacts(CombatSystem combat, float3 eye, double now)
        {
            double newest = _heard;
            for (int i = 0; i < combat.Impacts.Count; i++)
            {
                CombatImpact hit = combat.Impacts[i];
                if (hit.Strike >= CombatSheets.Set.All(CombatSheets.Strike).Count) continue;
                float age = (float)(now - hit.Time);
                SheetView look = CombatSheets.Of(CombatSheets.Strike, hit.Strike).View.Sub("desenho");
                if (hit.Time > _heard || _heard == double.MaxValue)
                {
                    string sound = look.Str("som");
                    if (sound.Length > 0 && age < 0.3f) Sounds.At(sound, hit.At);
                    newest = newest == double.MaxValue ? hit.Time : math.max(newest, hit.Time);
                }
                string particle = look.Str("particula");
                if (particle == "fogo" && age <= BurstSeconds) FireLights.Magic(LightId(hit.Strike * 131 + (int)(hit.Time * 8.0), 3), (Vector3)hit.At + Vector3.up, FireLights.Phoenix, 2f * (1f - age / BurstSeconds), 7f);
                if (particle.Length == 0 || age > BurstSeconds || math.distance(hit.At, eye) > DrawReach) continue;
                // Os cubinhos estouram pela borda para fora, no tamanho da área que pegou.
                StrikeBlob s = CombatSheets.Blob.Value.Strikes[hit.Strike];
                if (!s.HasArea) { Burst(particle, hit.At + new float3(0f, 0.8f, 0f), (float)now, i, 1f, 0.5f); continue; }
                _points.Clear();
                StrikeArea a = StrikeArea.Of(s, hit.At, hit.Dir);
                a.At = hit.At;
                CombatOutline.Walk(a, 1.6f, _points);
                for (int k = 0; k < _points.Count && k < 40; k++)
                {
                    float3 q = math.lerp(a.At, _points[k], 0.35f + 0.65f * (age / BurstSeconds));
                    Burst(particle, q + new float3(0f, 0.2f + 1.2f * age, 0f), (float)now, i * 97 + k, 0.8f * (1f - age / BurstSeconds) + 0.2f, 0.25f);
                }
            }
            _heard = newest;
        }

        static int LightId(int who, int what) => (int)math.hash(new int2(who, what));

        /// <summary>Uma partícula pelo nome que a ficha usa (CombatSheets.Particles).</summary>
        static void Burst(string name, float3 at, float t, int seed, float strength, float spread)
        {
            switch (name)
            {
                case "fogo": CubeFx.Fire((Vector3)at - Vector3.up * 0.3f, 0.6f * strength, t, seed, 8, 3); break;
                case "fumaca": CubeFx.Smoke(at, t * 2f, seed, strength, 5); break;
                case "fagulhas": CubeFx.Sparks(at, t, seed, 8); break;
                case "aura": CubeFx.Aura(at, t, seed, 8); break;
                case "pedra": Bits(Stone, false); break;
                case "veneno": Bits(Poison, true); break;
            }
            void Bits(Color[] colors, bool glow)
            {
                for (int k = 0; k < 4; k++)
                {
                    uint h = math.hash(new int3(seed, k, Mathf.FloorToInt(t * 6f)));
                    var off = new Vector3((h & 255) / 255f - 0.5f, ((h >> 8) & 255) / 255f * 0.8f, ((h >> 16) & 255) / 255f - 0.5f) * (spread * 2f);
                    CubeFx.Add((Vector3)at + off, 0.12f + 0.1f * strength * ((h >> 24) & 1), colors[k % colors.Length], glow);
                }
            }
        }

        // ------------------------------------------------------------------ a bancada: áreas e saídas

        /// <summary>"perigo mostrar sim": de cada aldeão dentro de uma área, um caminho de cubos verdes até a saída dele.</summary>
        void Exits(CombatSystem combat, double now)
        {
            if (combat.Dangers.Length == 0) return;
            _asked.Clear();
            CombatBench.InDanger(EntityManager, combat, _asked);
            combat.Ask(_asked, _answers);
            for (int i = 0; i < _asked.Count; i++)
            {
                DangerAnswer a = _answers[i];
                if (!a.Inside || !a.HasExit) continue;
                float3 from = CombatBench.PositionOf(EntityManager, _asked[i]), to = CombatGround.Centre(a.Exit);
                int n = math.max(1, (int)math.distance(from, to) * 2);
                for (int k = 1; k <= n; k++) CubeFx.Add((Vector3)math.lerp(from, to, k / (float)n) + Vector3.up * 0.15f, k == n ? 0.7f : 0.16f, Exit, true);
            }
        }
    }
}
