using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What a villager is thinking about: each thought has a reason the player can read
    /// and a value for the mood. Saved as its number: add new kinds at the end. O nome, o humor, a
    /// duração, a fala e o ícone de cada um ficam na ficha dele (ThoughtSheets), que é obrigatória.</summary>
    public enum ThoughtKind : byte
    {
        None = 0,
        // States: on while their condition holds.
        WellFed = 1,
        Hungry = 2,
        Starving = 3,
        Rested = 4,
        Tired = 5,
        Exhausted = 6,
        Weak = 7,
        HasATrade = 8,
        GoodAtTheirTrade = 9,
        Cheerful = 10,
        // Memories: last a while after something happened.
        SleptInBed = 11,
        AteAtTable = 12,
        // Traits.
        EnjoyingSolitude = 13,
        SavoredAMeal = 14,
        TimeInNature = 15,
        VariedMenu = 16,
        SleptInOwnBed = 17,
        // Beauty (Rooms): only good thoughts, in levels.
        AteInANicePlace = 18,
        AteInALovelyPlace = 19,
        SleptInACozyRoom = 20,
        SleptInALovelyRoom = 21,
        SleptInOwnRoom = 22,
        // Free time.
        HadAChat = 23,
        SatByTheFire = 24,
        GotAFruit = 25,
        HasAMayor = 26,
        AteFavouriteFood = 27,
        FavouriteThingNearby = 28,
        SatInAFineChair = 29,
        Festival = 30,
        CozyVillage = 31,
        /// <summary>H4-3: "Com frio" (Calor de 25 a 49). Era "frio ao relento", que saiu.</summary>
        ColdOutside = 32,
        HasACold = 33,
        PlayedWithPet = 34,
        HasAFamily = 35,
        /// <summary>Someone from the village died (the orcs): heavy, and it lasts days.</summary>
        Mourning = 36,
        /// <summary>Passed by the square's statue or fountain.</summary>
        LovelySquare = 37,
        /// <summary>Listened to the bard play.</summary>
        HeardMusic = 38,
        ReturnedFromJourney = 39,
        BroughtCaptivesHome = 40,
        // H3-4: marks, friends and family.
        RemembersCaptivity = 41,
        /// <summary>A friend lives in the same settlement (value 3 a friend, up to 6).</summary>
        FriendNearby = 42,
        FarFromFriend = 43,
        LostAFriend = 44,
        FriendCameBack = 45,
        FamilyNearby = 46,
        FarFromFamily = 47,
        FamilyMourning = 48,
        TookInAChild = 49,
        /// <summary>A parent of a family (the mark) with a child in the same settlement.</summary>
        ChildNearby = 50,
        /// <summary>A founder living in the city they founded (hook: cities are H3-1).</summary>
        FounderAtHome = 51,
        /// <summary>EXTRA-1: a named animal of theirs was sold or slaughtered.</summary>
        AnimalTaken = 52,
        /// <summary>EXTRA-1: a named animal or guard wolf of theirs was killed.</summary>
        LostAnAnimal = 53,
        /// <summary>Left an outpost for hunger (H2-1).</summary>
        StarvedAtPost = 54,
        /// <summary>H4-1: na caverna, fora do claro (estado).</summary>
        InTheDark = 55,
        /// <summary>H4-1: passou por uma relíquia exposta num pedestal (uma vez por dia).</summary>
        SawARelic = 56,
        /// <summary>H1-4: the village's banner is out of its place (a state, on while it lasts).</summary>
        LostTheBanner = 57,
        /// <summary>Their outpost was taken by the orcs (H2-4): "Perdemos [posto]".</summary>
        LostPost = 58,
        /// <summary>H2-6: mais de 4 horas na milícia convocada (renovado a cada hora).</summary>
        LongVigil = 59,
        /// <summary>H2-6: a milícia lutou e ninguém do assentamento morreu nem foi levado.</summary>
        DefendedTheVillage = 60,
        /// <summary>H3-2: a vila vizinha de onde veio virou inimiga.</summary>
        HomelandAtWar = 61,
        /// <summary>H4-3: "Gelando" (Calor abaixo de 25, e a hipotermia).</summary>
        Freezing = 70,
        /// <summary>H4-6: "A vila venceu o dragão" (+10 para todos por 10 dias, com o crânio).</summary>
        DragonSlain = 80,
        /// <summary>H4-6: o dragão queimou o assentamento (o sopro).</summary>
        DragonFire = 81,
        // H4-5: faixa 75 a 79 (as outras frentes dos Horizontes usam as de antes).
        /// <summary>Passou perto da muda ancestral crescida.</summary>
        ShadeOfOldTree = 75,
        /// <summary>Viu o cervo-branco (uma vez por aldeão a cada 10 dias).</summary>
        SawWhiteDeer = 76,
        /// <summary>Bebeu o chá da lua antes de dormir.</summary>
        DreamtWell = 77,
        // H3-3 (85 a 89: os números de 62 a 84 estão reservados por outros ramos).
        /// <summary>H3-3: "Tempos incertos" — reforma do governo, ou o Reinado sem herdeiro.</summary>
        UncertainTimes = 85,
        /// <summary>H3-3: um decreto duro do Reinado (Mutirão −5, Racionamento −8), enquanto dura.</summary>
        HardDecree = 86,
        /// <summary>H3-3: o decreto Festa do reino (+10), enquanto dura.</summary>
        RoyalFeast = 87,
        /// <summary>H3-3: a promessa da assembleia cumprida (+8 por 5 dias).</summary>
        PromiseKept = 88,
        /// <summary>H3-3: a promessa da assembleia quebrada (−8 por 5 dias).</summary>
        PromiseBroken = 89,
        // H4-4 (90 em diante).
        /// <summary>H4-4: "Enjoado" (Miasma de 50 a 99).</summary>
        Nauseous = 90,
        // H4-7 (91 em diante).
        /// <summary>H4-7: a terra tremeu (sinais da erupção, a até 400 blocos do vulcão).</summary>
        EarthShook = 91,
        /// <summary>H4-7: ao relento sob a cinza da erupção.</summary>
        AshInTheAir = 92,
        // H4-6 Fúria Vulcânica (95 em diante: 91 a 94 estão com outros ramos).
        /// <summary>H4-6: intimidado pelo rugido do dragão na Fúria Vulcânica.</summary>
        DragonRoar = 95,
        // EXTRA-10 (110 em diante).
        /// <summary>EXTRA-10: usa a aliança de um casamento que dura.</summary>
        WearsAWeddingRing = 110,
        /// <summary>De cama com febre (estado). O resfriado é <see cref="HasACold"/>.</summary>
        HasAFever = 111,
        /// <summary>De cama com a podridão do pântano (estado).</summary>
        HasRot = 112,
    }

    /// <summary>
    /// One thought in a villager's mind. Value is in hundredths of mood (+10 = +0.10). A memory
    /// lasts until Until (world seconds); a state lasts while its condition holds
    /// (Until = infinity), removed when it stops.
    /// </summary>
    [InternalBufferCapacity(8)]
    public struct Thought : IBufferElementData
    {
        public ThoughtKind Kind;
        public sbyte Value;
        public double Until;
    }

    /// <summary>
    /// The catalogue of thoughts and the mood they add up to: 0.5 plus the sum of the values,
    /// kept between a floor and 1. Thoughts explain the mood; no thought makes a villager refuse
    /// work (the notebook's rule), and the floor keeps a bad day from going lower.
    /// </summary>
    public static class Thoughts
    {
        public const float Base = 0.5f;
        /// <summary>Mood never goes below this, whatever the thoughts.</summary>
        public const float Floor = 0.2f;

        // O que cada pensamento é está nas fichas (StreamingAssets/Fichas/pensamentos).

        public static string Name(ThoughtKind kind) => ThoughtSheets.Of(kind).Name;

        /// <summary>What a villager might say about a thought in the diary (a praise for a good
        /// one, a mild complaint for a bad one). Sem fala, não vai ao diário.</summary>
        public static string Comment(ThoughtKind kind) => ThoughtSheets.Of(kind).Comment;

        /// <summary>Mood change, in hundredths.</summary>
        public static sbyte Value(ThoughtKind kind) => ThoughtSheets.Of(kind).Mood;

        /// <summary>How long a memory lasts, in days (0 for states).</summary>
        public static float DurationDays(ThoughtKind kind) => ThoughtSheets.Of(kind).Days;

        /// <summary>Conta como medo ou luto na assembleia (a promessa de segurança).</summary>
        public static bool IsFear(ThoughtKind kind) => ThoughtSheets.Of(kind).Fear;

        public static bool IsState(ThoughtKind kind) => DurationDays(kind) <= 0f;

        /// <summary>Remember something that happened: a thought of that kind already there is
        /// renewed, not doubled.</summary>
        public static void Add(DynamicBuffer<Thought> thoughts, ThoughtKind kind, double now)
        {
            double until = IsState(kind) ? double.PositiveInfinity : now + DurationDays(kind) * WorldTime.DayLength;
            for (int i = 0; i < thoughts.Length; i++)
            {
                if (thoughts[i].Kind != kind) continue;
                Thought t = thoughts[i];
                t.Value = Value(kind);
                t.Until = math.max(t.Until, until);
                thoughts[i] = t;
                return;
            }
            thoughts.Add(new Thought { Kind = kind, Value = Value(kind), Until = until });
        }

        public static void Add(EntityManager em, Entity v, ThoughtKind kind, double now)
        {
            if (!em.HasBuffer<Thought>(v)) return;
            // EXTRA-3: com o mascote no mesmo assentamento, o luto e o amigo morto duram menos.
            if (kind == ThoughtKind.FamilyMourning || kind == ThoughtKind.LostAFriend) now -= Pets.MourningCut(em, v) * WorldTime.DayLength;
            Add(em.GetBuffer<Thought>(v), kind, now);
        }

        /// <summary>A state thought on while its condition holds, gone when it does not.</summary>
        public static void Set(DynamicBuffer<Thought> thoughts, ThoughtKind kind, bool on)
        {
            for (int i = 0; i < thoughts.Length; i++)
            {
                if (thoughts[i].Kind != kind) continue;
                if (!on) thoughts.RemoveAt(i);
                return;
            }
            if (on) thoughts.Add(new Thought { Kind = kind, Value = Value(kind), Until = double.PositiveInfinity });
        }

        public static bool Has(DynamicBuffer<Thought> thoughts, ThoughtKind kind)
        {
            for (int i = 0; i < thoughts.Length; i++)
                if (thoughts[i].Kind == kind) return true;
            return false;
        }

        /// <summary>Forget memories whose time is up.</summary>
        public static void Expire(DynamicBuffer<Thought> thoughts, double now)
        {
            for (int i = thoughts.Length - 1; i >= 0; i--)
                if (thoughts[i].Until <= now) thoughts.RemoveAt(i);
        }

        /// <summary>The mood the thoughts add up to.</summary>
        public static float Mood(DynamicBuffer<Thought> thoughts)
        {
            int sum = 0;
            for (int i = 0; i < thoughts.Length; i++) sum += thoughts[i].Value;
            return Mood(sum);
        }

        public static float Mood(int sumOfValues) => math.clamp(Base + sumOfValues / 100f, Floor, 1f);

        /// <summary>The mood with bad thoughts weighed by a factor (the mourner's mark: less).</summary>
        public static float Mood(DynamicBuffer<Thought> thoughts, float badWeight)
        {
            if (badWeight == 1f) return Mood(thoughts);
            float sum = 0f;
            for (int i = 0; i < thoughts.Length; i++) sum += thoughts[i].Value < 0 ? thoughts[i].Value * badWeight : thoughts[i].Value;
            return math.clamp(Base + sum / 100f, Floor, 1f);
        }

        /// <summary>H3-3: uma lembrança com valor e prazo dados (o decreto, os tempos incertos): renovada, não somada.</summary>
        public static void AddFor(EntityManager em, Entity v, ThoughtKind kind, int value, double until)
        {
            if (!em.HasBuffer<Thought>(v)) return;
            DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(v);
            for (int i = 0; i < thoughts.Length; i++)
            {
                if (thoughts[i].Kind != kind) continue;
                Thought t = thoughts[i];
                t.Value = (sbyte)value;
                t.Until = math.max(t.Until, until);
                thoughts[i] = t;
                return;
            }
            thoughts.Add(new Thought { Kind = kind, Value = (sbyte)value, Until = until });
        }

        /// <summary>H3-3: tira uma lembrança (o decreto que acabou antes do prazo).</summary>
        public static void Remove(EntityManager em, Entity v, ThoughtKind kind)
        {
            if (!em.HasBuffer<Thought>(v)) return;
            DynamicBuffer<Thought> thoughts = em.GetBuffer<Thought>(v);
            for (int i = thoughts.Length - 1; i >= 0; i--) if (thoughts[i].Kind == kind) thoughts.RemoveAt(i);
        }

        /// <summary>A state thought whose value varies (friends nearby): on with that value, off at 0.</summary>
        public static void SetValue(DynamicBuffer<Thought> thoughts, ThoughtKind kind, int value)
        {
            for (int i = 0; i < thoughts.Length; i++)
            {
                if (thoughts[i].Kind != kind) continue;
                if (value == 0) { thoughts.RemoveAt(i); return; }
                Thought t = thoughts[i];
                t.Value = (sbyte)value;
                thoughts[i] = t;
                return;
            }
            if (value != 0) thoughts.Add(new Thought { Kind = kind, Value = (sbyte)value, Until = double.PositiveInfinity });
        }

        /// <summary>Hours left of a memory, for the sheet; -1 for a state.</summary>
        public static float HoursLeft(in Thought t, double now) =>
            double.IsPositiveInfinity(t.Until) ? -1f : (float)math.max(0.0, (t.Until - now) / WorldTime.DayLength * 24.0);
    }

    /// <summary>Five steps of mood, shown the same way everywhere (the villager's frame, the
    /// citizens list, the sheet and the town's average), as the Stonehearth does.</summary>
    public enum MoodLevel : byte
    {
        Sad = 0,
        Down = 1,
        Content = 2,
        Happy = 3,
        Radiant = 4,
    }

    public static class MoodLevels
    {
        public const int Count = 5;

        /// <summary>Where each level starts: a villager with no thoughts (0.5) is content.</summary>
        public const float DownFrom = 0.35f, ContentFrom = 0.48f, HappyFrom = 0.64f, RadiantFrom = 0.8f;

        public static MoodLevel Of(float mood) =>
            mood >= RadiantFrom ? MoodLevel.Radiant
            : mood >= HappyFrom ? MoodLevel.Happy
            : mood >= ContentFrom ? MoodLevel.Content
            : mood >= DownFrom ? MoodLevel.Down
            : MoodLevel.Sad;

        public static string Name(MoodLevel level) => level switch
        {
            MoodLevel.Sad => "Triste",
            MoodLevel.Down => "Desanimado",
            MoodLevel.Content => "Contente",
            MoodLevel.Happy => "Alegre",
            _ => "Radiante",
        };

        /// <summary>Which way the mood is going: +1 up, -1 down, 0 steady (a change under 0.02 is steady).</summary>
        public static int Trend(float before, float now) => now - before > 0.02f ? 1 : before - now > 0.02f ? -1 : 0;
    }

    /// <summary>The mood an hour or two ago, sampled every game hour, for the sheet's trend arrow.</summary>
    public struct MoodHistory : IComponentData
    {
        /// <summary>The mood at the sample before the last one.</summary>
        public float HourAgo;
        public float LastSample;
        public double SampledAt;

        public const double Every = WorldTime.DayLength / 24.0;

        /// <summary>Take a sample when an hour has passed since the last.</summary>
        public void Sample(float mood, double now)
        {
            if (SampledAt > 0.0 && now - SampledAt < Every) return;
            HourAgo = SampledAt > 0.0 ? LastSample : mood;
            LastSample = mood;
            SampledAt = now;
        }
    }
}
