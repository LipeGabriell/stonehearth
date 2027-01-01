using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using Hearth.Voxels;

namespace Hearth.Village
{
    /// <summary>
    /// A vida de cada aldeão. O que aparece ou fere na hora (o corpo subindo um degrau, a lava, o empurrão do
    /// dragão) é todo quadro. Fome, sono, doença, frio e o que pensa mudam ao longo de horas: numa vila grande
    /// cada um é atualizado na sua vez, com o tempo inteiro que passou desde a última. Quem luta não espera.
    /// </summary>
    public partial class VillagerSystem
    {
        /// <summary>Quantos por quadro antes de começar o rodízio; até este número, todos em todo quadro.</summary>
        const int LivesPerFrame = 16;
        /// <summary>A espera mais longa, em quadros (a 60 por segundo, menos de um sétimo de segundo).</summary>
        const int LongestTurn = 8;

        /// <summary>O tempo da vila somado até agora, e o quadro em que estava.</summary>
        struct LivedUntil { public int Frame; public double Seconds, Days; }

        readonly Dictionary<Entity, LivedUntil> _livedUntil = new Dictionary<Entity, LivedUntil>();
        LivedUntil _lived;
        int _lifeTurns = 1;
        /// <summary>Um bloco acabou de ser posto em cima de alguém: por uns quadros (até a edição entrar no mundo) olham-se
        /// todos, e não só quem está na vez.</summary>
        int _unburyAll;
        /// <summary>Foi a vez deste aldeão agora.</summary>
        bool _livedNow;

        void ShareLife(int villagers)
        {
            _lived.Frame++;
            _lived.Seconds += _dt;
            _lived.Days += _dayFraction;
            _lifeTurns = math.clamp((villagers + LivesPerFrame - 1) / LivesPerFrame, 1, LongestTurn);
        }

        /// <summary><paramref name="turn"/>: o lugar na fila deste quadro, que já anda um a cada quadro.</summary>
        void Live(Entity v, int turn, int kind)
        {
            SettleBody(v);
            bool fighting = kind is (int)TaskKind.Defend or (int)TaskKind.Dodge;
            _livedNow = fighting || turn % _lifeTurns == 0 || !_livedUntil.ContainsKey(v);
            if (_livedNow) LiveNow(v);
            if (!EntityManager.Exists(v)) return;
            UpdateHeat(v); // H4-6: lava nos pés, calor do vulcão sem traje
            UpdateDragonShove(v); // H4-6 Fúria: empurrado pelas asas, larga o que fazia
        }

        void LiveNow(Entity v)
        {
            float dt = _dt, day = _dayFraction;
            int frames = _livedUntil.TryGetValue(v, out LivedUntil last) ? _lived.Frame - last.Frame : 1;
            if (frames > 1 && frames <= LongestTurn) // mais que isso: esteve fora da vila (cativo), e a vida não correu
            {
                dt = (float)(_lived.Seconds - last.Seconds);
                day = (float)(_lived.Days - last.Days);
            }
            _livedUntil[v] = _lived;
            UpdateNeeds(v, dt, day);
        }

        /// <summary>O corpo volta ao chão depois de um degrau.</summary>
        void SettleBody(Entity v)
        {
            VillagerBody body = EntityManager.GetComponentData<VillagerBody>(v);
            if (body.Gait == VillagerGait.Path && body.Rise == 0f) return;
            body.Gait = VillagerGait.Path;
            body.Rise = body.Rise > 0f ? math.max(0f, body.Rise - 5f * _dt) : math.min(0f, body.Rise + 5f * _dt);
            EntityManager.SetComponentData(v, body);
        }

        /// <summary>Fome, sono, vida, doença, frio, Miasma e o que pensa, pelo tempo que passou desde a última vez
        /// (<paramref name="dt"/> em segundos da vila, <paramref name="day"/> em dias).</summary>
        void UpdateNeeds(Entity v, float dt, float day)
        {
            EntityManager em = EntityManager;
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            Villager villager = em.GetComponentData<Villager>(v);
            float hunger = villager.Trait == Trait.Hearty ? 0.75f : 1f;
            hunger *= VillagerTraits.FoodFactor(villager);
            float tiring = villager.Trait == Trait.Sleepyhead ? 1.25f : 1f;
            // Diligence: needs less sleep, so rest refills energy faster.
            float resting = (villager.Trait == Trait.Sleepyhead ? 1.3f : 1f) * villager.Stats.RestFactor * (_cozyPath ? 1.2f : 1f);
            needs.Food = math.max(0f, needs.Food - VillagerRules.FoodPerDay * hunger * day);
            // H4-2: as poções passam com o tempo; o vigor tira o sono (a energia não cai).
            Alchemy.Tick(em, v, _now, ref _w);
            if (Alchemy.Wakeful(em, v)) tiring = 0f;
            if (body.Sleeping && Alchemy.Active(em, v, Potion.MoonTea)) resting *= ForestRules.MoonTeaRest; // H4-5: o chá da lua
            if (body.Sleeping) resting *= Pets.SleepFactor(em, v); // EXTRA-3: o mascote deitado ao lado da cama
            needs.Energy = body.Sleeping
                ? math.min(1f, needs.Energy + VillagerRules.SleepPerDay * resting * day)
                : math.max(0f, needs.Energy - VillagerRules.EnergyPerDay * tiring * day);
            bool suffering = needs.Food <= 0f || needs.Energy <= 0f;
            // Willpower: health mends faster.
            float mend = VillagerRules.MendPerDay * VillagerTraits.MendFactor(villager) * villager.Stats.MendFactor * (body.Sleeping ? 2f : 1f);
            // Health never drops below a sliver: in this village nobody dies of a bad week.
            bool infirmary = body.Sleeping && _sleepingIn.TryGetValue(v, out Entity bedUsed) && Colds.IsInfirmary(em, bedUsed);
            if (infirmary) mend *= Colds.InfirmaryMend;
            // A fever only mends with treatment: untreated, it takes its toll each day.
            if (Colds.HasFever(em, v)) mend = 0f;
            // H4-6: no quente do vulcão sem traje (e com os pés na lava), a vida não se refaz.
            if (em.HasComponent<HeatFelt>(v) && em.GetComponentData<HeatFelt>(v).Hot && !Heat.Suited(em, v)) mend = 0f;
            // H4-5: o bálsamo de seiva devolve a vida inteira em uma hora.
            if (Alchemy.Active(em, v, Potion.SapBalm)) mend = math.max(mend, 24f / ForestRules.BalmHours);
            // H4-4: o tônico de sangue, 2% da vida por minuto de jogo.
            if (Alchemy.Active(em, v, Potion.BloodTonic)) mend = math.max(mend, AlchemyRules.BloodTonicPerMinute * 24f * 60f);
            needs.Health = suffering
                ? math.max(0.05f, needs.Health - VillagerRules.HurtPerDay * day)
                : math.min(1f, needs.Health + mend * day);
            em.SetComponentData(v, needs);
            if (Catch(v, body, dt, day, infirmary)) return; // the fever took them
            UpdateWarmth(v); // H4-3: o Calor, uma vez por hora de jogo
            UpdateMiasma(v, dt); // H4-4: o Miasma, uma vez por hora; o veneno de aranha
            needs = em.GetComponentData<VillagerNeeds>(v);
            if (!em.HasBuffer<Thought>(v)) return;

            // Mood is what the thoughts add up to: each one a reason the sheet can show.
            DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(v);
            Thoughts.Expire(thoughts, _now);
            Thoughts.Set(thoughts, ThoughtKind.Starving, needs.Food <= 0f);
            Thoughts.Set(thoughts, ThoughtKind.Hungry, needs.Food > 0f && needs.Food < 0.3f);
            Thoughts.Set(thoughts, ThoughtKind.WellFed, needs.Food >= 0.6f);
            Thoughts.Set(thoughts, ThoughtKind.Exhausted, needs.Energy <= 0f);
            Thoughts.Set(thoughts, ThoughtKind.Tired, needs.Energy > 0f && needs.Energy < 0.25f);
            Thoughts.Set(thoughts, ThoughtKind.Rested, needs.Energy >= 0.6f);
            Thoughts.Set(thoughts, ThoughtKind.Weak, needs.Health < VillagerRules.WeakBelow);
            bool trade = villager.Profession != Profession.Worker;
            Thoughts.Set(thoughts, ThoughtKind.HasATrade, trade);
            Thoughts.Set(thoughts, ThoughtKind.GoodAtTheirTrade, trade && villager.Stats.BestProfession() == villager.Profession);
            Thoughts.Set(thoughts, ThoughtKind.Cheerful, villager.Trait == Trait.Cheerful);
            Thoughts.Set(thoughts, ThoughtKind.HasAMayor, HasMayor(v)); // H3-1: o prefeito da cidade conta para quem mora nela
            Thoughts.Set(thoughts, ThoughtKind.FounderAtHome, FounderAtHome(v, villager));
            Thoughts.SetValue(thoughts, ThoughtKind.Festival, _festival ? _festivalMood : 0);
            Thoughts.Set(thoughts, ThoughtKind.CozyVillage, _cozyPath);
            // H4-3: "Com frio" e "Gelando" vêm do Calor (o "frio ao relento" saiu).
            WarmthBand band = em.HasComponent<Warmth>(v) ? Frost.Band(em.GetComponentData<Warmth>(v).Value) : WarmthBand.Fine;
            Thoughts.Set(thoughts, ThoughtKind.ColdOutside, band == WarmthBand.Chilly);
            Thoughts.Set(thoughts, ThoughtKind.Freezing, band >= WarmthBand.Freezing);
            Thoughts.Set(thoughts, ThoughtKind.Nauseous, Swamps.Nauseous(Swamps.MiasmaOf(em, v))); // H4-4
            // Cada doença com o seu pensamento: a de agora fica, as outras saem.
            ThoughtKind ill = em.HasComponent<Illness>(v) ? Colds.ThoughtOf(em.GetComponentData<Illness>(v).Kind) : ThoughtKind.None;
            Thoughts.Set(thoughts, ThoughtKind.HasACold, ill == ThoughtKind.HasACold);
            Thoughts.Set(thoughts, ThoughtKind.HasAFever, ill == ThoughtKind.HasAFever);
            Thoughts.Set(thoughts, ThoughtKind.HasRot, ill == ThoughtKind.HasRot);
            Thoughts.Set(thoughts, ThoughtKind.HasAFamily, em.HasComponent<Family>(v));
            Thoughts.Set(thoughts, ThoughtKind.WearsAWeddingRing, Rings.Wears(em, v)); // EXTRA-10
            Thoughts.Set(thoughts, ThoughtKind.LostTheBanner, _bannerOut); // H1-4
            // EXTRA-3: "Brincou com o mascote" vem só da brincadeira (DoLeisure), não de estar perto.
            needs.Mood = Thoughts.Mood(thoughts, Marks.BadThoughtWeight(villager)); // a mourner feels the bad less
            em.SetComponentData(v, needs);
            if (em.HasComponent<MoodHistory>(v))
            {
                MoodHistory history = em.GetComponentData<MoodHistory>(v);
                history.Sample(needs.Mood, _now);
                em.SetComponentData(v, history);
            }
        }
    }
}
