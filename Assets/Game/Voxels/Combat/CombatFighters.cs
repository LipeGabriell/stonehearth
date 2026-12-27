using System.Collections.Generic;
using Hearth.Sheets;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>Criar, achar e mandar nos lutadores de ficha. Tudo aqui é da thread principal e por texto do id.</summary>
    public static class CombatFighters
    {
        static readonly Dictionary<ulong, EntityArchetype> s_archetypes = new Dictionary<ulong, EntityArchetype>();

        /// <summary>A entidade única da luta neste mundo (o contador de ids, os estados dos aldeões).</summary>
        public static Entity World(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadWrite<CombatWorld>());
            if (!q.IsEmpty) return q.GetSingletonEntity();
            Entity e = em.CreateEntity(typeof(CombatWorld), typeof(PersonState));
            em.SetName(e, "Combate");
            em.SetComponentData(e, new CombatWorld { NextId = Fighter.FirstId });
            return e;
        }

        static EntityArchetype Archetype(EntityManager em)
        {
            ulong key = em.World.SequenceNumber;
            if (!s_archetypes.TryGetValue(key, out EntityArchetype a))
                s_archetypes[key] = a = em.CreateArchetype(typeof(Fighter), typeof(Vitals), typeof(CombatBody), typeof(FighterNumbers), typeof(FighterStats), typeof(CombatIntent), typeof(Casting),
                    typeof(ActiveState), typeof(Cooldown), typeof(GroundMark));
            return a;
        }

        /// <summary>
        /// Cria um lutador da ficha, com até três camadas. Entity.Null, com o motivo, se a ficha ou a camada
        /// não existe.
        /// </summary>
        public static Entity Spawn(EntityManager em, string sheet, float3 at, float heading, out string why, IReadOnlyList<string> layers = null, int owner = 0)
        {
            why = null;
            if (!CombatSheets.Ready) { why = "as fichas de combate não carregaram: " + SheetLibrary.LastReport?.Text(3); return Entity.Null; }
            ushort index = CombatSheets.IndexOf(CombatSheets.Fighter, sheet);
            if (index == SheetIds.None) { why = $"não existe a ficha \"{sheet}\".{SheetReport.Suggest(sheet, CombatSheets.Set.Ids(CombatSheets.Fighter))}"; return Entity.Null; }
            var f = new Fighter { Sheet = index, Layer0 = SheetIds.None, Layer1 = SheetIds.None, Layer2 = SheetIds.None, Owner = owner };
            for (int i = 0; layers != null && i < layers.Count; i++)
            {
                ushort l = CombatSheets.IndexOf(CombatSheets.Layer, layers[i]);
                if (l == SheetIds.None) { why = $"não existe a camada \"{layers[i]}\".{SheetReport.Suggest(layers[i], CombatSheets.Set.Ids(CombatSheets.Layer))}"; return Entity.Null; }
                if (i == 0) f.Layer0 = l; else if (i == 1) f.Layer1 = l; else if (i == 2) f.Layer2 = l; else { why = "no máximo três camadas"; return Entity.Null; }
            }
            return Spawn(em, f, at, heading);
        }

        internal static Entity Spawn(EntityManager em, Fighter f, float3 at, float heading)
        {
            Entity world = World(em);
            CombatWorld w = em.GetComponentData<CombatWorld>(world);
            f.Id = w.NextId++;
            em.SetComponentData(world, w);
            f.CooldownTimes = 1f;
            f.Side = CombatSheets.Blob.Value.Fighters[f.Sheet].Side;
            Entity e = Create(em, f);
            em.SetComponentData(e, new CombatBody { Position = at, Home = at, Heading = heading, Radius = CombatSheets.Blob.Value.Fighters[f.Sheet].Radius });
            Refresh(em, e, full: true);
            return e;
        }

        /// <summary>A entidade com os componentes de quem luta (a leitura do save põe o resto).</summary>
        internal static Entity Create(EntityManager em, in Fighter f)
        {
            Entity e = em.CreateEntity(Archetype(em));
            em.SetName(e, CombatSheets.IdOf(CombatSheets.Fighter, f.Sheet));
            em.SetComponentData(e, f);
            em.SetComponentData(e, CombatIntent.Idle);
            em.SetComponentData(e, Casting.None);
            return e;
        }

        /// <summary>
        /// Os números e os atributos somados de novo (criou, mudou de fase, as fichas foram recarregadas). A
        /// vida guarda a mesma parte da máxima.
        /// </summary>
        public static void Refresh(EntityManager em, Entity e, bool full = false)
        {
            Fighter f = em.GetComponentData<Fighter>(e);
            Vitals v = em.GetComponentData<Vitals>(e);
            CombatBody b = em.GetComponentData<CombatBody>(e);
            Read(ref CombatSheets.Blob.Value, f, out CombatNumbers n, out FighterStats s);
            float share = full || v.MaxHealth <= 0f ? 1f : v.Share;
            em.SetComponentData(e, new FighterNumbers { Value = n });
            em.SetComponentData(e, s);
            em.SetComponentData(e, new Vitals { MaxHealth = n.Points, Health = n.Points * share });
            b.Radius = CombatSheets.Blob.Value.Fighters[f.Sheet].Radius;
            em.SetComponentData(e, b);
        }

        /// <summary>Ficha e camadas nos números da conta e nos atributos somados.</summary>
        public static void Read(ref CombatBlob db, in Fighter f, out CombatNumbers n, out FighterStats s)
        {
            ref FighterBlob sheet = ref db.Fighters[f.Sheet];
            float health = sheet.Health, attack = sheet.Attack, defense = sheet.Defense;
            for (int i = 0; i < 3; i++)
            {
                if (f.Layer(i) == SheetIds.None) continue;
                LayerBlob l = db.Layers[f.Layer(i)];
                health *= l.HealthTimes;
                attack *= l.AttackTimes;
                defense += l.DefensePlus;
            }
            n = CombatNumbers.Of(sheet, health, attack, defense);
            s = new FighterStats { Health = health, Defense = n.PlainDefense, Pace = sheet.Pace };
            for (int l = 0; l < 4; l++)
            {
                BlobSpan span = l == 0 ? sheet.Strikes : f.Layer(l - 1) != SheetIds.None ? db.Layers[f.Layer(l - 1)].Strikes : default;
                for (int k = 0; k < span.Count; k++)
                {
                    ref StrikeBlob strike = ref db.Strikes[db.StrikeLists[span.Start + k]];
                    // O alcance do golpe de perto diz onde ele fica; sem nenhum, o do golpe que chega mais longe.
                    bool melee = strike.Shape == ShapeKind.Melee, had = s.Reach > 0f && s.Reach <= 3f;
                    if (melee && (!had || strike.Length > s.Reach)) s.Reach = strike.Length;
                    else if (!melee && !had && strike.Shape != ShapeKind.Self) s.Reach = math.max(s.Reach, strike.To);
                    float each = strike.Continuous ? 1f : math.max(0.1f, strike.Cooldown);
                    for (int i = 0; i < strike.Effects.Count; i++)
                    {
                        EffectBlob e = db.Effects[strike.Effects.Start + i];
                        if (e.Kind == EffectKind.Damage && e.Share <= 0f) s.Damage = math.max(s.Damage, CombatMath.PerSecond(n.PlainAttack, 0f) * e.Weight / each);
                    }
                }
            }
        }

        /// <summary>Do meio do corpo dele ao focinho, em blocos.</summary>
        public static float FrontOf(EntityManager em, Entity e) => em.HasComponent<Fighter>(e) && CombatSheets.Ready ? CombatSheets.Blob.Value.Fighters[em.GetComponentData<Fighter>(e).Sheet].Front : 0f;

        /// <summary>É inimigo da vila: a guarda vai até ele.</summary>
        public static bool AgainstTheVillage(EntityManager em, Entity e)
        {
            ushort village = CombatSheets.IndexOf(CombatSheets.Side, "vila");
            return village != SheetIds.None && CombatSheets.Blob.Value.Hostile((byte)village, em.GetComponentData<Fighter>(e).Side);
        }

        /// <summary>O nome que o jogador lê ("Javali-rei").</summary>
        public static string Name(EntityManager em, Entity e) => CombatSheets.Name(CombatSheets.Fighter, em.GetComponentData<Fighter>(e).Sheet);

        /// <summary>Manda usar um golpe agora (qualquer golpe das fichas), com o aviso dele. Sem ponto, vai no alvo, ou à frente.</summary>
        public static void Order(EntityManager em, Entity e, ushort strike, float3? at = null)
        {
            CombatIntent i = em.GetComponentData<CombatIntent>(e);
            i.Ordered = strike;
            i.OrderedAt = at.HasValue;
            i.OrderPoint = at ?? default;
            i.Wake = true;
            em.SetComponentData(e, i);
        }

        /// <summary>Põe um estado num lutador de ficha ou num aldeão.</summary>
        public static void AddState(EntityManager em, Entity who, ushort state, double until, int by = 0)
        {
            if (em.HasBuffer<ActiveState>(who)) { StatesJob.AddState(em.GetBuffer<ActiveState>(who), state, until, by); return; }
            int id = em.GetComponentData<Hearth.Village.Villager>(who).Id;
            DynamicBuffer<PersonState> all = em.GetBuffer<PersonState>(World(em));
            for (int i = 0; i < all.Length; i++)
                if (all[i].Id == id && all[i].State == state) { PersonState p = all[i]; p.Until = math.max(p.Until, until); all[i] = p; return; }
            all.Add(new PersonState { Id = id, State = state, Until = until, By = by });
        }

        public static Entity Find(EntityManager em, int id)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Fighter>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) if (em.GetComponentData<Fighter>(e).Id == id) return e;
            return Entity.Null;
        }

        /// <summary>
        /// As fichas foram trocadas com a luta em curso: cada índice guardado passa pelo texto do id e vira
        /// o da carga nova. Quem perdeu a ficha sai do mundo, e o log diz qual.
        /// </summary>
        internal static void Remap(EntityManager em, SheetSet old)
        {
            ushort To(string kind, ushort i) => i == SheetIds.None ? i : CombatSheets.IndexOf(kind, old.IdOf(kind, i));
            using (var q = em.CreateEntityQuery(ComponentType.ReadWrite<Fighter>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Fighter f = em.GetComponentData<Fighter>(e);
                    string id = old.IdOf(CombatSheets.Fighter, f.Sheet);
                    f.Sheet = To(CombatSheets.Fighter, f.Sheet);
                    if (f.Sheet == SheetIds.None) { UnityEngine.Debug.LogWarning($"[Fichas] a ficha \"{id}\" não existe mais: o lutador saiu do mundo"); em.DestroyEntity(e); continue; }
                    f.Layer0 = To(CombatSheets.Layer, f.Layer0);
                    f.Layer1 = To(CombatSheets.Layer, f.Layer1);
                    f.Layer2 = To(CombatSheets.Layer, f.Layer2);
                    f.Side = CombatSheets.Blob.Value.Fighters[f.Sheet].Side;
                    em.SetComponentData(e, f);
                    Casting c = em.GetComponentData<Casting>(e);
                    if (c.Active) { c.Strike = To(CombatSheets.Strike, c.Strike); if (!c.Active) em.GetBuffer<GroundMark>(e).Clear(); em.SetComponentData(e, c); }
                    CombatIntent it = em.GetComponentData<CombatIntent>(e);
                    it.Ordered = To(CombatSheets.Strike, it.Ordered);
                    em.SetComponentData(e, it);
                    DynamicBuffer<ActiveState> states = em.GetBuffer<ActiveState>(e);
                    for (int i = states.Length - 1; i >= 0; i--) { ActiveState s = states[i]; s.State = To(CombatSheets.State, s.State); if (s.State == SheetIds.None) states.RemoveAt(i); else states[i] = s; }
                    DynamicBuffer<Cooldown> cool = em.GetBuffer<Cooldown>(e);
                    for (int i = cool.Length - 1; i >= 0; i--) { Cooldown s = cool[i]; s.Strike = To(CombatSheets.Strike, s.Strike); if (s.Strike == SheetIds.None) cool.RemoveAt(i); else cool[i] = s; }
                    Refresh(em, e);
                }
            using (var q = em.CreateEntityQuery(ComponentType.ReadWrite<GroundZone>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    GroundZone z = em.GetComponentData<GroundZone>(e);
                    z.Zone = To(CombatSheets.Zone, z.Zone);
                    z.Side = (byte)To(CombatSheets.Side, z.Side);
                    if (z.Zone == SheetIds.None) em.DestroyEntity(e); else em.SetComponentData(e, z);
                }
            using (var q = em.CreateEntityQuery(ComponentType.ReadWrite<Projectile>()))
                em.DestroyEntity(q); // no ar, some: como no save
            DynamicBuffer<PersonState> persons = em.GetBuffer<PersonState>(World(em));
            for (int i = persons.Length - 1; i >= 0; i--) { PersonState s = persons[i]; s.State = To(CombatSheets.State, s.State); if (s.State == SheetIds.None) persons.RemoveAt(i); else persons[i] = s; }
        }
    }
}
