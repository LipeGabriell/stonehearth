using System;
using System.Collections.Generic;
using Hearth.Sheets;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>
    /// A luta no save (BASE-5, 7.1): cada lutador vivo com a ficha e as camadas pelo texto do id, vida,
    /// fase, estados, recargas e o golpe em preparação; as áreas no chão; os estados dos aldeões. Projétil
    /// no ar não vai. Ficha, golpe ou estado que não existe mais ao carregar fica de fora, e o log diz qual.
    /// </summary>
    [Serializable]
    public class CombatSave
    {
        [Serializable] public class StateDto { public string id; public double until; public int by; }
        [Serializable] public class CoolDto { public string id; public double ready; }
        [Serializable] public class PointDto { public float x, y, z; }
        [Serializable] public class FighterDto
        {
            public int fighter, owner, target, hurtBy, phases, phase;
            public string sheet; public List<string> layers = new List<string>();
            public float health, x, y, z, heading, hx, hy, hz, coolTimes; public int posture;
            public double hurtAt;
            public string cast = ""; public int castTarget; public float ax, ay, az, dx, dz, gone; public double starts, ends; public bool advancing; public long rolls;
            public List<int> struck = new List<int>();
            public string ordered = ""; public bool orderedAt; public float ox, oy, oz;
            public double nextLook, nextAim; public int aimedAt; public bool wake, inDanger, seated; public float seatAngle, sx, sy, sz; public int seatRing; public double seatTry;
            /// <summary>Onde estava no quadro de antes, para que lado, e há quanto tempo espera a vez (BodySpace).</summary>
            public bool body; public float bx, by, bz, bh, held;
            public List<StateDto> states = new List<StateDto>();
            public List<CoolDto> cooldowns = new List<CoolDto>();
            public List<PointDto> marks = new List<PointDto>();
        }
        [Serializable] public class ZoneDto { public string id, side; public double until; public int owner; public List<int> cells = new List<int>(); }
        [Serializable] public class PersonDto { public int who; public string state; public double until; public int by; }

        /// <summary>Quem já viu uma área marcada: quando entrou nela, quando reage, quando ela cai.</summary>
        [Serializable] public class DodgeDto { public int who; public double saw, acts, lands; }
        public List<DodgeDto> dodges = new List<DodgeDto>();

        public int nextId;
        /// <summary>As fichas eram as que vieram com o jogo? (o resumo do texto delas, para entender um relato de erro)</summary>
        public long sheets;
        public List<FighterDto> fighters = new List<FighterDto>();
        public List<ZoneDto> zones = new List<ZoneDto>();
        public List<PersonDto> persons = new List<PersonDto>();

        public static CombatSave Capture(EntityManager em)
        {
            var save = new CombatSave();
            em.World.GetExistingSystemManaged<Hearth.Village.VillagerSystem>()?.SaveDodges(save.dodges);
            using var world = em.CreateEntityQuery(ComponentType.ReadOnly<CombatWorld>());
            if (world.IsEmpty || CombatSheets.Set == null) return save;
            Entity w = world.GetSingletonEntity();
            save.nextId = em.GetComponentData<CombatWorld>(w).NextId;
            save.sheets = CombatSheets.Set.Fingerprint;
            SheetSet set = CombatSheets.Set;
            BodySpaceSystem space = em.World.GetExistingSystemManaged<BodySpaceSystem>();
            foreach (PersonState p in em.GetBuffer<PersonState>(w)) save.persons.Add(new PersonDto { who = p.Id, state = set.IdOf(CombatSheets.State, p.State), until = p.Until, by = p.By });
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Fighter>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Fighter f = em.GetComponentData<Fighter>(e);
                    CombatBody b = em.GetComponentData<CombatBody>(e);
                    CombatIntent i = em.GetComponentData<CombatIntent>(e);
                    Casting c = em.GetComponentData<Casting>(e);
                    var d = new FighterDto
                    {
                        fighter = f.Id, owner = f.Owner, sheet = set.IdOf(CombatSheets.Fighter, f.Sheet), phases = f.PhasesDone, phase = f.Phase, coolTimes = f.CooldownTimes, health = em.GetComponentData<Vitals>(e).Health,
                        x = b.Position.x, y = b.Position.y, z = b.Position.z, hx = b.Home.x, hy = b.Home.y, hz = b.Home.z, heading = b.Heading, posture = (int)b.Posture,
                        target = i.Target, hurtBy = i.HurtBy, hurtAt = i.HurtAt, ordered = set.IdOf(CombatSheets.Strike, i.Ordered), orderedAt = i.OrderedAt, ox = i.OrderPoint.x, oy = i.OrderPoint.y, oz = i.OrderPoint.z,
                        nextLook = i.NextLook, nextAim = i.NextAim, aimedAt = i.AimedAt, wake = i.Wake, inDanger = i.InDanger, seated = i.Seat.Has, seatAngle = i.Seat.Angle, seatRing = i.Seat.Ring, sx = i.Seat.At.x, sy = i.Seat.At.y, sz = i.Seat.At.z, seatTry = i.Seat.NextTry,
                        cast = set.IdOf(CombatSheets.Strike, c.Strike), castTarget = c.Target, ax = c.At.x, ay = c.At.y, az = c.At.z, dx = c.Dir.x, dz = c.Dir.y, starts = c.Starts, ends = c.Ends,
                        advancing = c.Advancing, gone = c.Gone, rolls = c.Rolls,
                    };
                    for (int l = 0; l < 3; l++) if (f.Layer(l) != SheetIds.None) d.layers.Add(set.IdOf(CombatSheets.Layer, f.Layer(l)));
                    for (int k = 0; k < c.Struck.Length; k++) d.struck.Add(c.Struck[k]);
                    if (space != null && space.Recall(e, out BodyMemory was)) { d.body = true; d.bx = was.At.x; d.by = was.At.y; d.bz = was.At.z; d.bh = was.Heading; d.held = was.Held; }
                    foreach (ActiveState s in em.GetBuffer<ActiveState>(e)) d.states.Add(new StateDto { id = set.IdOf(CombatSheets.State, s.State), until = s.Until, by = s.By });
                    foreach (Cooldown s in em.GetBuffer<Cooldown>(e)) d.cooldowns.Add(new CoolDto { id = set.IdOf(CombatSheets.Strike, s.Strike), ready = s.ReadyAt });
                    foreach (GroundMark m in em.GetBuffer<GroundMark>(e)) d.marks.Add(new PointDto { x = m.Centre.x, y = m.Centre.y, z = m.Centre.z });
                    save.fighters.Add(d);
                }
            save.fighters.Sort((a, b) => a.fighter.CompareTo(b.fighter));
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<GroundZone>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    GroundZone z = em.GetComponentData<GroundZone>(e);
                    var d = new ZoneDto { id = set.IdOf(CombatSheets.Zone, z.Zone), side = set.IdOf(CombatSheets.Side, z.Side), until = z.Until, owner = z.Owner };
                    foreach (ZoneCell c in em.GetBuffer<ZoneCell>(e)) { d.cells.Add(c.Cell.x); d.cells.Add(c.Cell.y); d.cells.Add(c.Cell.z); }
                    save.zones.Add(d);
                }
            return save;
        }

        /// <summary>Depois dos aldeões (os estados deles são pelo id).</summary>
        public static void Restore(EntityManager em, CombatSave save)
        {
            if (save == null) return;
            em.World.GetExistingSystemManaged<Hearth.Village.VillagerSystem>()?.LoadDodges(save.dodges);
            if (save.nextId == 0) return;
            if (!CombatSheets.Ready) { UnityEngine.Debug.LogError("[Fichas] a luta do save não entrou: " + SheetLibrary.LastReport?.Text(5)); return; }
            SheetSet set = CombatSheets.Set;
            Entity w = CombatFighters.World(em);
            CombatWorld world = em.GetComponentData<CombatWorld>(w);
            world.NextId = math.max(world.NextId, save.nextId);
            em.SetComponentData(w, world);
            ushort Of(string kind, string id, string where)
            {
                if (string.IsNullOrEmpty(id)) return SheetIds.None;
                ushort i = set.IndexOf(kind, id);
                if (i == SheetIds.None) UnityEngine.Debug.LogWarning($"[Fichas] {where}: não existe mais {kind} \"{id}\"");
                return i;
            }
            foreach (FighterDto d in save.fighters)
            {
                ushort sheet = Of(CombatSheets.Fighter, d.sheet, $"o lutador {d.fighter} do save não voltou");
                if (sheet == SheetIds.None) continue;
                var f = new Fighter { Id = d.fighter, Sheet = sheet, Layer0 = SheetIds.None, Layer1 = SheetIds.None, Layer2 = SheetIds.None, Owner = d.owner, PhasesDone = (byte)d.phases, Phase = (byte)d.phase,
                    CooldownTimes = d.coolTimes, Side = CombatSheets.Blob.Value.Fighters[sheet].Side };
                if (d.layers.Count > 0) f.Layer0 = Of(CombatSheets.Layer, d.layers[0], d.sheet);
                if (d.layers.Count > 1) f.Layer1 = Of(CombatSheets.Layer, d.layers[1], d.sheet);
                if (d.layers.Count > 2) f.Layer2 = Of(CombatSheets.Layer, d.layers[2], d.sheet);
                Entity e = CombatFighters.Create(em, f);
                em.SetComponentData(e, new CombatBody { Position = new float3(d.x, d.y, d.z), Home = new float3(d.hx, d.hy, d.hz), Heading = d.heading, Posture = (CombatPosture)d.posture });
                CombatFighters.Refresh(em, e, full: true);
                Vitals v = em.GetComponentData<Vitals>(e);
                v.Health = math.min(d.health, v.MaxHealth);
                em.SetComponentData(e, v);
                CombatIntent i = CombatIntent.Idle;
                i.Target = d.target; i.HurtBy = d.hurtBy; i.HurtAt = d.hurtAt; i.Ordered = Of(CombatSheets.Strike, d.ordered, d.sheet);
                i.OrderedAt = d.orderedAt; i.OrderPoint = new float3(d.ox, d.oy, d.oz); i.NextLook = d.nextLook; i.NextAim = d.nextAim; i.AimedAt = d.aimedAt; i.Wake = d.wake; i.InDanger = d.inDanger; i.Seat = new Seat { Has = d.seated, Target = i.Target, Angle = d.seatAngle, Ring = (byte)d.seatRing, At = new float3(d.sx, d.sy, d.sz), NextTry = d.seatTry };
                em.SetComponentData(e, i);
                var c = new Casting { Strike = Of(CombatSheets.Strike, d.cast, d.sheet), Target = d.castTarget, At = new float3(d.ax, d.ay, d.az), Dir = new float2(d.dx, d.dz), Starts = d.starts, Ends = d.ends,
                    Advancing = d.advancing, Gone = d.gone, Rolls = (uint)d.rolls };
                if (d.body) em.World.GetExistingSystemManaged<BodySpaceSystem>()?.Remember(e, new BodyMemory { At = new float3(d.bx, d.by, d.bz), Heading = d.bh, Held = d.held });
                foreach (int s in d.struck) if (c.Struck.Length < c.Struck.Capacity) c.Struck.Add(s);
                em.SetComponentData(e, c);
                foreach (StateDto s in d.states) { ushort k = Of(CombatSheets.State, s.id, d.sheet); if (k != SheetIds.None) em.GetBuffer<ActiveState>(e).Add(new ActiveState { State = k, Until = s.until, By = s.by }); }
                foreach (CoolDto s in d.cooldowns) { ushort k = Of(CombatSheets.Strike, s.id, d.sheet); if (k != SheetIds.None) em.GetBuffer<Cooldown>(e).Add(new Cooldown { Strike = k, ReadyAt = s.ready }); }
                if (c.Active) foreach (PointDto p in d.marks) em.GetBuffer<GroundMark>(e).Add(new GroundMark { Centre = new float3(p.x, p.y, p.z) });
            }
            foreach (ZoneDto d in save.zones)
            {
                ushort zone = Of(CombatSheets.Zone, d.id, "uma área do chão não voltou"), side = Of(CombatSheets.Side, d.side, "uma área do chão não voltou");
                if (zone == SheetIds.None || side == SheetIds.None) continue;
                Entity e = em.CreateEntity(typeof(GroundZone), typeof(ZoneCell));
                em.SetName(e, d.id);
                em.SetComponentData(e, new GroundZone { Zone = zone, Side = (byte)side, Until = d.until, Owner = d.owner });
                for (int i = 0; i + 2 < d.cells.Count; i += 3) em.GetBuffer<ZoneCell>(e).Add(new ZoneCell { Cell = new int3(d.cells[i], d.cells[i + 1], d.cells[i + 2]) });
            }
            foreach (PersonDto d in save.persons) { ushort k = Of(CombatSheets.State, d.state, "um estado de aldeão não voltou"); if (k != SheetIds.None) em.GetBuffer<PersonState>(w).Add(new PersonState { Id = d.who, State = k, Until = d.until, By = d.by }); }
        }
    }
}
