using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Sheets;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A esquiva na vila (BASE-5, 3.15): quem está numa área marcada larga o que faz e sai, no tempo do nível
    /// dele. Quem decide é o <see cref="DodgeJob"/>; aqui se junta quem está perto e se cumpre a resposta.
    /// </summary>
    public partial class VillagerSystem
    {
        CombatSystem _combat;
        NativeHashMap<int, DodgeMind> _dodgeMinds;
        NativeList<DodgeOrder> _dodgeOrders;
        NativeList<Dodger> _dodgers;
        readonly List<Entity> _dodgerOf = new List<Entity>();

        /// <summary>Há alguma área marcada agora.</summary>
        bool Marked => _combat != null && _combat.Danger.Areas.Length > 0;

        void CreateDodge()
        {
            _dodgeMinds = new NativeHashMap<int, DodgeMind>(32, Allocator.Persistent);
            _dodgeOrders = new NativeList<DodgeOrder>(16, Allocator.Persistent);
            _dodgers = new NativeList<Dodger>(32, Allocator.Persistent);
        }

        void DestroyDodge()
        {
            if (!_dodgeMinds.IsCreated) return;
            _dodgeMinds.Dispose();
            _dodgeOrders.Dispose();
            _dodgers.Dispose();
        }

        /// <summary>O nível de reflexo: o do ofício de luta, ou a experiência de guarda que a milícia guarda. Quem não luta reage como Aprendiz.</summary>
        public static int ReflexLevel(EntityManager em, Entity v)
        {
            Villager who = em.GetComponentData<Villager>(v);
            if (Professions.Fights(who.Profession)) return TradeLevels.Of(who.Experience);
            return Militia.Fights(em, v) ? TradeLevels.Of(Militia.GuardExperience(em, v)) : TradeLevels.Apprentice;
        }

        /// <summary>Em quantos segundos ele percebe uma área marcada, como está agora.</summary>
        public static float ReflexOf(EntityManager em, Entity v)
        {
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            bool weak = n.Health < VillagerRules.WeakBelow || n.Energy <= 0.1f || em.HasComponent<Illness>(v);
            return DodgeRules.ReflexOf(ReflexLevel(em, v), weak, em.GetComponentData<Villager>(v).Trait == Trait.Nimble);
        }

        /// <summary>Tem ordem de ficar: vai aonde o jogador mandou, ou a ronda dele guarda aquele ponto.</summary>
        bool ToldToStay(Entity v, in Villager who, in VillagerTask task) =>
            (task.Kind == TaskKind.MoveOrder && task.Index != FleeMark) || (Patrols.OnShift(who, _time.IsNight) && Patrols.Assigned(EntityManager, who).Policy == 2);

        /// <summary>A marca (em VillagerTask.Index) de quem anda por medo, e não por ordem do jogador.</summary>
        public const int FleeMark = -8;

        void DodgeFrame(NativeArray<Entity> villagers)
        {
            _combat ??= World.GetExistingSystemManaged<CombatSystem>();
            if (_combat == null || !CombatSheets.Ready) return;
            if (!Marked && _dodgeMinds.Count == 0) return;
            EntityManager em = EntityManager;
            ushort side = CombatSheets.IndexOf(CombatSheets.Side, "vila");
            if (side == SheetIds.None) return;
            NativeList<DangerArea> areas = _combat.Danger.Areas;
            _dodgers.Clear();
            _dodgerOf.Clear();
            foreach (Entity v in villagers)
            {
                if (!em.Exists(v)) continue;
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                Villager who = em.GetComponentData<Villager>(v);
                bool near = _dodgeMinds.ContainsKey(who.Id);
                for (int i = 0; i < areas.Length && !near; i++) near = math.distance(areas[i].Area.At.xz, body.Position.xz) <= areas[i].Area.Reach + DangerField.Near;
                if (!near || body.Sleeping || em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v) || em.HasComponent<Travelling>(v)) continue;
                VillagerTask task = em.GetComponentData<VillagerTask>(v);
                var d = new Dodger
                {
                    Id = who.Id, At = body.Position, Level = (byte)ReflexLevel(em, v), Notices = ReflexOf(em, v), Ordered = ToldToStay(v, who, task),
                    Shield = who.Profession == Profession.Knight,
                };
                if (task.Kind == TaskKind.Defend && task.Entity != Entity.Null && EnemyPosition(task.Entity, out float3 foe))
                {
                    d.Foe = foe;
                    d.Reach = Combat.ReachOf(em, v, who.Profession, who.IronSword) + EnemyRadius(task.Entity);
                }
                _dodgers.Add(d);
                _dodgerOf.Add(v);
            }
            if (_dodgers.Length == 0) { _dodgeMinds.Clear(); return; }
            var walls = new NativeList<float4>(16, Allocator.TempJob);
            for (int i = 0; i < _spaceBodies.Length; i++)
            {
                SpaceBody b = _spaceBodies[i];
                if (b.Kind == BodyKind.Villager || !_bodyOf.ContainsKey(b.Entity)) continue;
                walls.Add(new float4(b.At, b.Shape.Radius + 0.85f)); // o corpo dele e o de quem passa ao lado
            }
            bool flat = !_fightTerrain.Open(out VoxelReader.JobView view);
            view.Barred = false;
            em.CompleteDependencyBeforeRO<VoxelCell>();
            new DodgeJob
            {
                Db = CombatSheets.Blob, Danger = _combat.Danger, People = _dodgers.AsArray(), Walls = walls.AsArray(), Minds = _dodgeMinds, Orders = _dodgeOrders, Terrain = view, Flat = flat, Side = (byte)side, Now = _now / _clockRate,
            }.Run();
            walls.Dispose();
            for (int i = 0; i < _dodgeOrders.Length; i++) Obey(_dodgerOf[_dodgeOrders[i].Who], _dodgeOrders[i]);
        }

        public void SaveDodges(List<CombatSave.DodgeDto> into)
        {
            foreach (KVPair<int, DodgeMind> m in _dodgeMinds) if (m.Value.Inside) into.Add(new CombatSave.DodgeDto { who = m.Key, saw = m.Value.Saw, acts = m.Value.Acts, lands = m.Value.Lands });
            into.Sort((a, b) => a.who.CompareTo(b.who));
        }

        /// <summary>A tarefa em curso não vai no save: quem já saía sai de novo, sem esperar outra vez para perceber.</summary>
        public void LoadDodges(List<CombatSave.DodgeDto> from)
        {
            _dodgeMinds.Clear();
            foreach (CombatSave.DodgeDto d in from) _dodgeMinds[d.who] = new DodgeMind { Saw = d.saw, Acts = d.acts, Lands = d.lands, Inside = true };
        }

        void Obey(Entity v, in DodgeOrder o)
        {
            EntityManager em = EntityManager;
            VillagerTask task = em.GetComponentData<VillagerTask>(v);
            switch (o.What)
            {
                case DodgeWhat.Stays: SetStatus(v, "na área marcada, porque a ordem é ficar"); return;
                case DodgeWhat.Escaped: Tally.Dodged++; return;
                case DodgeWhat.CloseCall:
                    // Por pouco: é lutando que se aprende.
                    if (Professions.Fights(em.GetComponentData<Villager>(v).Profession)) GainExperience(v, DodgeRules.CloseCallExperience);
                    return;
                case DodgeWhat.Warns: if (TacticsOn) Balloons.Cue(em, v, BalloonCueKind.Call, (int)FightCall.Watch); return;
                case DodgeWhat.Braces:
                {
                    VillagerBody body = em.GetComponentData<VillagerBody>(v);
                    body.GuardUntil = math.max(body.GuardUntil, (o.Lands + 0.2) * _clockRate);
                    em.SetComponentData(v, body);
                    SetStatus(v, "sem saída, atrás do escudo");
                    return;
                }
                case DodgeWhat.Crouches: SetStatus(v, "sem saída da área marcada"); return;
            }
            if (o.Path.Length == 0) return; // já está na célula da saída
            // Larga o que faz e sai pelo caminho que o job achou.
            if (task.Kind == TaskKind.Haul) Release(task.Entity, v);
            if (task.Kind == TaskKind.BuildObject) UnreserveObject(task.Entity, v);
            DropTask(v);
            DynamicBuffer<PathStep> steps = em.GetBuffer<PathStep>(v);
            steps.Clear();
            for (int i = 0; i < o.Path.Length; i++) steps.Add(new PathStep { Cell = o.Path[i] });
            em.SetComponentData(v, new PathState { Next = 0, Active = steps.Length > 0 });
            VillagerBody at = em.GetComponentData<VillagerBody>(v);
            at.Dodge = o.Pose;
            at.DodgeAt = _now;
            em.SetComponentData(v, at);
            int level = ReflexLevel(em, v);
            Begin(v, new VillagerTask { Kind = TaskKind.Dodge, Entity = task.Kind == TaskKind.Defend ? task.Entity : Entity.Null, Target = o.Path[o.Path.Length - 1], Index = level, Timer = DodgeRules.Back(level) }, "saindo da área marcada");
        }

        /// <summary>Fora da área: espera ela cair, retoma o fôlego e volta. O Especialista e o Mestre voltam a bater dali mesmo, sem pisar nela.</summary>
        void DoDodge(Entity v, VillagerTask task)
        {
            EntityManager em = EntityManager;
            float3 at = em.GetComponentData<VillagerBody>(v).Position;
            bool foe = task.Entity != Entity.Null && EnemyPosition(task.Entity, out _);
            if (foe && EnemyPosition(task.Entity, out float3 where)) { VillagerBody body = em.GetComponentData<VillagerBody>(v); Turn(ref body, where); em.SetComponentData(v, body); }
            if (task.Index < TradeLevels.Specialist && Marked)
            {
                // O menos experiente só volta depois que o chão perto dele limpa.
                NativeList<DangerArea> areas = _combat.Danger.Areas;
                for (int i = 0; i < areas.Length; i++)
                    if (areas[i].Lands * _clockRate > _now && math.distance(areas[i].Area.At.xz, at.xz) <= areas[i].Area.Reach + 2f) return;
            }
            task.Timer -= _dt;
            if (task.Timer > 0f) { em.SetComponentData(v, task); return; }
            VillagerBody done = em.GetComponentData<VillagerBody>(v);
            done.Dodge = DodgePose.None;
            em.SetComponentData(v, done);
            Finish(v);
            _think[v] = 0;
            _urgent.Add(v);
        }

        /// <summary>Do Experiente em diante, ninguém anda de fora para dentro de uma área marcada.</summary>
        bool KeepsOut(Entity v, float3 from, float3 to)
        {
            if (!Marked || ReflexLevel(EntityManager, v) < DodgeRules.KeepsOutFrom) return false;
            byte side = (byte)CombatSheets.IndexOf(CombatSheets.Side, "vila");
            ref CombatBlob db = ref CombatSheets.Blob.Value;
            return _combat.Danger.Inside(to, side, ref db) >= 0 && _combat.Danger.Inside(from, side, ref db) < 0;
        }
    }
}
