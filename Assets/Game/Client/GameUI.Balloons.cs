using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The villagers' balloons, in pixel art (square, cut corners, a stepped tail; nothing round):
    /// speech when they chat (their own made-up writing, PixelScript, and now and then what they
    /// talk about: food, work, someone's face, a heart), each in their own little voice
    /// (VillagerVoice); thoughts for what they feel and need (hungry, sleepy, cold, missing
    /// someone); a mood balloon rising green or red as a thought comes or goes; the market's balloon
    /// over a trader or whoever tends the stall, and a sale's coins; a cry over whoever is held up.
    /// One balloon a villager at a time, the more important first; only near the camera, and only
    /// so many at once.
    /// </summary>
    public partial class GameUI
    {
        enum BalloonShape { Speech, Thought, Market }

        sealed class Balloon
        {
            public VisualElement Root;
            public float Start, Until, Rise;
            public int Priority;
            /// <summary>Little hearts or stars round the balloon, bobbing and twinkling.</summary>
            public List<VisualElement> Bits;
        }

        /// <summary>What floats round a balloon: nothing, hearts (a fruit given), stars (a level up).</summary>
        enum Around { None, Hearts, Stars }

        /// <summary>Where the little things round a balloon sit (x, y as a share of its box, out past
        /// its edges) and how big (pixels of their own).</summary>
        static readonly Vector3[] AroundSpots =
        {
            new Vector3(-0.32f, 0.05f, 0.8f), new Vector3(1.12f, -0.05f, 0.9f), new Vector3(0.2f, -0.55f, 0.65f),
            new Vector3(0.82f, -0.62f, 0.75f), new Vector3(-0.28f, 0.62f, 0.6f), new Vector3(1.1f, 0.6f, 0.65f),
        };

        /// <summary>What the balloons know of a villager.</summary>
        sealed class Mind
        {
            public Balloon Current;
            public readonly HashSet<ThoughtKind> Thoughts = new HashSet<ThoughtKind>();
            public bool Known;
            public float NextThoughtLook, NextNeed, NextMarket, NextSleep, NextProblem, NextHum;
        }

        readonly Dictionary<Entity, Mind> _minds = new Dictionary<Entity, Mind>();
        readonly Dictionary<ulong, int> _chatTurns = new Dictionary<ulong, int>();
        /// <summary>Panel units a pixel of the balloons' art.</summary>
        const float Px = 4f;
        /// <summary>Icons in a balloon, and its light paper.</summary>
        const float IconSize = 28f;
        static readonly Color BalloonPaper = new Color(0.99f, 0.96f, 0.89f);
        /// <summary>The balloons' ink: their edges and writing, a dark brown.</summary>
        static readonly Color BalloonInk = new Color(0.27f, 0.18f, 0.12f);
        const int MostBalloons = 14;
        const float BalloonReach = 75f, VoiceReach = 50f, ChatTurn = 1.7f;
        int _balloonsShown;

        /// <summary>Balloons up now (tests).</summary>
        public int BalloonsShown => _balloonsShown;

        static float Hash01(int a) => (math.hash(new int2(a, 0x5A11)) & 0xFFFF) / 65536f;

        void UpdateBalloons()
        {
            VillagerVoice.Update();
            if (_camera == null || !GameBootstrap.Playing) return;
            EntityManager em = Em;
            float now = Time.time;
            Vector3 eye = _camera.transform.position;
            _balloonsShown = 0;
            foreach (Mind m in _minds.Values)
                if (m.Current != null && now < m.Current.Until) _balloonsShown++;

            // What the game says happened (a sale, a level, a gift, an arrival).
            using (var cq = em.CreateEntityQuery(typeof(BalloonCue)))
                if (!cq.IsEmpty)
                {
                    Entity colony = cq.GetSingletonEntity();
                    DynamicBuffer<BalloonCue> buffer = em.GetBuffer<BalloonCue>(colony);
                    if (buffer.Length > 0)
                    {
                        NativeArray<BalloonCue> cues = buffer.ToNativeArray(Allocator.Temp);
                        buffer.Clear();
                        foreach (BalloonCue cue in cues) ShowCue(em, cue, now);
                        cues.Dispose();
                    }
                }

            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            var seen = new HashSet<Entity>();
            foreach (Entity v in all)
            {
                seen.Add(v);
                Mind mind = MindOf(v, now);
                VillagerBody body = em.GetComponentData<VillagerBody>(v);
                Vector3 head = HeadOf(body);
                if (mind.Current != null && now >= mind.Current.Until) Drop(mind);
                bool near = Vector3.Distance(eye, head) < BalloonReach && !ViewSlice.HidesThingAt(body.Position.y)
                            && !em.HasComponent<Captive>(v) && !em.HasComponent<Travelling>(v);
                if (!near)
                {
                    if (mind.Current != null) mind.Current.Root.style.display = DisplayStyle.None;
                    continue;
                }
                Hearth.Village.Villager who = em.GetComponentData<Hearth.Village.Villager>(v);
                VillagerTask task = em.HasComponent<VillagerTask>(v) ? em.GetComponentData<VillagerTask>(v) : default;
                VillagerStatus status = em.HasComponent<VillagerStatus>(v) ? em.GetComponentData<VillagerStatus>(v) : default;

                // A thought that came: the mood goes up or down.
                if (now >= mind.NextThoughtLook && em.HasBuffer<Thought>(v))
                {
                    mind.NextThoughtLook = now + 0.5f;
                    _held.Clear();
                    ThoughtKind newest = ThoughtKind.None;
                    int value = 0;
                    foreach (Thought t in em.GetBuffer<Thought>(v))
                    {
                        if (t.Kind == ThoughtKind.None) continue;
                        _held.Add(t.Kind);
                        if (mind.Known && !mind.Thoughts.Contains(t.Kind) && t.Value != 0 && math.abs(t.Value) > math.abs(value))
                        {
                            newest = t.Kind;
                            value = t.Value;
                        }
                    }
                    mind.Thoughts.Clear();
                    mind.Thoughts.UnionWith(_held);
                    if (!mind.Known) mind.Known = true; // what they think already is old news
                    else if (newest != ThoughtKind.None)
                        Show(v, mind, BalloonShape.Thought, value > 0 ? Cozy.Sage : Cozy.Terracotta, MoodContent(newest, value), 3, 2.6f, now, rise: 16f);
                }

                // Held up by something.
                if (status.IsProblem && now >= mind.NextProblem)
                {
                    mind.NextProblem = now + 7f;
                    (string icon, Color colour) = IdleLook(status.Shown);
                    var content = Row();
                    // What they lack, as the thing itself when it is one (food, a tool, room in the stock).
                    content.Add(status.Shown switch
                    {
                        IdleReason.NoFood => Thing(Item.Bread),
                        IdleReason.NoTool => Thing(Item.Axe),
                        IdleReason.StockFull => Thing(Item.Chest),
                        _ => Cozy.Icon(icon, colour, IconSize),
                    });
                    content.Add(Gap(PixelScript.Element(PixelScript.Cry, Cozy.Terracotta, Px)));
                    Show(v, mind, BalloonShape.Thought, Cozy.Terracotta, content, 4, 3.2f, now);
                }

                // A chat: whoever started it keeps the turns for both.
                if (task.Kind == TaskKind.Leisure && (task.Index == Leisure.Chat || task.Index == Leisure.GiveFruit)
                    && task.Step == 0 && body.Working && task.Entity != Entity.Null && em.Exists(task.Entity))
                {
                    Entity partner = task.Entity;
                    ulong pair = ((ulong)(uint)v.Index << 32) | (uint)partner.Index;
                    int turn = (int)math.floor(now / ChatTurn + Hash01(v.Index * 31 + partner.Index));
                    if (!_chatTurns.TryGetValue(pair, out int last) || last != turn)
                    {
                        _chatTurns[pair] = turn;
                        Entity speaker = (turn & 1) == 0 ? v : partner;
                        Entity listener = speaker == v ? partner : v;
                        Chat(em, speaker, listener, (uint)(pair * 2654435761UL) ^ (uint)turn, task.Index == Leisure.GiveFruit, now);
                    }
                }

                // By the fire: a hummed tune, or the warmth.
                if (task.Kind == TaskKind.Leisure && task.Index == Leisure.Campfire && body.Working && now >= mind.NextHum)
                {
                    mind.NextHum = now + 7f + Hash01(v.Index + (int)now) * 7f;
                    if (Hash01(v.Index * 7 + (int)now) < 0.5f)
                    {
                        var tune = Row();
                        tune.Add(PixelScript.Element(PixelScript.Note, Cozy.Berry, Px));
                        tune.Add(Gap(PixelScript.Element(PixelScript.Note, Cozy.Berry, Px)));
                        if (Show(v, mind, BalloonShape.Speech, BalloonInk, tune, 1, 2.4f, now))
                            Voice(em, v, who, head, 5);
                    }
                    else
                    {
                        var warm = Row();
                        warm.Add(Cozy.Icon("icons/campfire", Cozy.Honey, IconSize));
                        warm.Add(Gap(PixelScript.Element(PixelScript.Heart, Cozy.Berry, Px)));
                        Show(v, mind, BalloonShape.Thought, BalloonInk, warm, 1, 2.6f, now);
                    }
                }

                // Asleep.
                if (body.Sleeping && now >= mind.NextSleep)
                {
                    mind.NextSleep = now + 4.5f;
                    var z = Row();
                    z.Add(PixelScript.Element(PixelScript.Sleep, Cozy.InkSoft, Px));
                    VisualElement small = PixelScript.Element(PixelScript.Sleep, Cozy.InkSoft, Px * 0.6f);
                    small.style.marginLeft = Px;
                    small.style.marginBottom = 3 * Px;
                    z.Add(small);
                    Show(v, mind, BalloonShape.Thought, Cozy.InkSoft, z, 1, 3f, now, rise: 8f);
                }

                // What they need, now and then.
                if (now >= mind.NextNeed)
                {
                    mind.NextNeed = now + 22f + Hash01(v.Index * 13 + (int)now) * 18f;
                    ThoughtKind need = StrongestNeed(mind.Thoughts);
                    if (need != ThoughtKind.None)
                        Show(v, mind, BalloonShape.Thought, BalloonInk, NeedContent(need), 2, 3f, now);
                }

                // The market: a trader in the village, or whoever tends the stall.
                bool tending = task.Kind == TaskKind.TendStall && body.Working;
                if ((em.HasComponent<TraderVisit>(v) || tending) && now >= mind.NextMarket)
                {
                    mind.NextMarket = now + 9f + Hash01(v.Index * 5 + (int)now) * 6f;
                    var stall = Row();
                    stall.Add(PixelScript.Element(PixelScript.Coin, Cozy.Honey, Px));
                    stall.Add(Gap(Thing(Goods[(int)(Hash((uint)v.Index * 31u + (uint)now) % (uint)Goods.Length)])));
                    stall.Add(Gap(PixelScript.Line((uint)v.Index * 977u + (uint)now, 1, BalloonInk, Px)));
                    if (Show(v, mind, BalloonShape.Market, Cozy.Honey, stall, 2, 3.2f, now))
                        Voice(em, v, who, head, 3);
                }

                Place(v, mind, head, now);
            }

            var gone = new List<Entity>();
            foreach (var pair in _minds) if (!seen.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (Entity e in gone) { Drop(_minds[e]); _minds.Remove(e); }
            if (_chatTurns.Count > 256) _chatTurns.Clear();
        }

        Mind MindOf(Entity v, float now)
        {
            if (_minds.TryGetValue(v, out Mind mind)) return mind;
            float jitter = Hash01(v.Index);
            mind = new Mind
            {
                NextNeed = now + 8f + jitter * 20f,
                NextMarket = now + 2f + jitter * 6f,
                NextSleep = now + jitter * 3f,
                NextProblem = now + jitter * 2f,
                NextHum = now + 3f + jitter * 5f,
            };
            _minds[v] = mind;
            return mind;
        }

        /// <summary>A world point on the panel, whatever the camera draws to (the screen, or a
        /// capture's texture): its share of the camera's picture times the panel's size.</summary>
        bool PanelPoint(Vector3 world, out Vector2 panel)
        {
            Vector3 s = _camera.WorldToScreenPoint(world);
            panel = default;
            if (s.z <= 0f || _camera.pixelWidth <= 0 || _camera.pixelHeight <= 0) return false;
            Rect box = _root.layout;
            panel = new Vector2(s.x / _camera.pixelWidth * box.width, (1f - s.y / _camera.pixelHeight) * box.height);
            return true;
        }

        /// <summary>Where a balloon's tail points: just over the top of the head (the hair).</summary>
        static Vector3 HeadOf(in VillagerBody body) => (Vector3)(float3)body.Position + Vector3.up * (CharacterScale.Height + 0.15f);

        /// <summary>One turn of a chat: the speaker's balloon (their words, or what they are on
        /// about) in their voice.</summary>
        void Chat(EntityManager em, Entity speaker, Entity listener, uint seed, bool fruit, float now)
        {
            if (!em.Exists(speaker) || !em.HasComponent<VillagerBody>(speaker)) return;
            Mind mind = MindOf(speaker, now);
            VillagerBody body = em.GetComponentData<VillagerBody>(speaker);
            Vector3 head = HeadOf(body);
            if (Vector3.Distance(_camera.transform.position, head) >= BalloonReach) return;
            Hearth.Village.Villager who = em.GetComponentData<Hearth.Village.Villager>(speaker);
            var content = Row();
            int syllables;
            float roll = (Hash(seed) & 0xFFFF) / 65536f;
            bool hearts = false;
            if (fruit && roll < 0.35f)
            {
                content.Add(Cozy.ItemIcon(Item.Apple, IconSize + 14f));
                hearts = true;
                syllables = 3;
            }
            else if (roll < 0.3f)
            {
                // What they talk about: food, wood, a house, coins, the fire, or someone (their face).
                Topic(em, content, listener, seed);
                int words = 1;
                content.Add(Gap(PixelScript.Line(seed, words, BalloonInk, Px)));
                syllables = math.max(2, PixelScript.LettersIn(seed, words) / 2 + 1);
            }
            else
            {
                int words = 1 + (int)(Hash(seed + 1u) % 3u);
                content.Add(PixelScript.Line(seed, words, BalloonInk, Px));
                syllables = math.max(2, PixelScript.LettersIn(seed, words) / 2 + 1);
            }
            if (Show(speaker, mind, BalloonShape.Speech, BalloonInk, content, 2, ChatTurn * 0.92f, now, around: hearts ? Around.Hearts : Around.None))
                Voice(em, speaker, who, head, syllables);
        }

        void Topic(EntityManager em, VisualElement content, Entity listener, uint seed)
        {
            switch (Hash(seed + 7u) % 7u)
            {
                case 0: content.Add(Thing(Hash(seed + 11u) % 2u == 0 ? Item.Bread : Item.Stew)); break;
                case 1: content.Add(Thing(Item.Log)); break;
                case 2: content.Add(Cozy.Icon("icons/house", BalloonInk, IconSize)); break;
                case 3: content.Add(PixelScript.Element(PixelScript.Coin, Cozy.Honey, Px)); break;
                case 4: content.Add(Cozy.Icon("icons/campfire", Cozy.Honey, IconSize)); break;
                case 5: content.Add(PixelScript.Element(PixelScript.Ask, BalloonInk, Px)); break;
                default:
                {
                    // Someone else of the village: gossip, with their face.
                    using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager));
                    using var people = q.ToEntityArray(Allocator.Temp);
                    if (people.Length == 0) { content.Add(PixelScript.Element(PixelScript.Heart, Cozy.Berry, Px)); break; }
                    Entity about = people[(int)(Hash(seed + 3u) % (uint)people.Length)];
                    if (about == listener && people.Length > 1) about = people[(int)((Hash(seed + 3u) + 1u) % (uint)people.Length)];
                    Hearth.Village.Villager them = em.GetComponentData<Hearth.Village.Villager>(about);
                    content.Add(Portraits.Element(them.VisualLook, them.Profession, 34f));
                    break;
                }
            }
        }

        void ShowCue(EntityManager em, BalloonCue cue, float now)
        {
            if (cue.Who == Entity.Null || !em.Exists(cue.Who) || !em.HasComponent<VillagerBody>(cue.Who)) return;
            Mind mind = MindOf(cue.Who, now);
            VillagerBody body = em.GetComponentData<VillagerBody>(cue.Who);
            Vector3 head = HeadOf(body);
            if (Vector3.Distance(_camera.transform.position, head) >= BalloonReach) return;
            Hearth.Village.Villager who = em.GetComponentData<Hearth.Village.Villager>(cue.Who);
            var content = Row();
            switch (cue.Kind)
            {
                case BalloonCueKind.Sale:
                    content.Add(PixelScript.Element(PixelScript.Coin, Cozy.Honey, Px));
                    content.Add(Gap(Cozy.Text($"+{cue.Value}", 22f, BalloonInk, bold: true)));
                    if (Show(cue.Who, mind, BalloonShape.Market, Cozy.Honey, content, 5, 3f, now, rise: 12f)) Voice(em, cue.Who, who, head, 3);
                    break;
                case BalloonCueKind.LevelUp:
                    VillagerModel.Cheer(cue.Who, now); // a little jump for joy, an arm up, a happy face
                    content.Add(PixelScript.Element(PixelScript.Up, Cozy.Sage, Px * 1.2f));
                    content.Add(Gap(Cozy.Text(cue.Value.ToString(), 26f, Cozy.SageDark, bold: true)));
                    if (Show(cue.Who, mind, BalloonShape.Thought, Cozy.Honey, content, 5, 3.4f, now, rise: 14f, around: Around.Stars)) Voice(em, cue.Who, who, head, 4);
                    break;
                case BalloonCueKind.GaveFruit:
                    content.Add(Cozy.ItemIcon(FruitOf(cue.Item), IconSize + 14f));
                    Show(cue.Who, mind, BalloonShape.Speech, BalloonInk, content, 4, 2.4f, now, around: Around.Hearts);
                    break;
                case BalloonCueKind.GotFruit:
                    content.Add(Cozy.ItemIcon(FruitOf(cue.Item), IconSize + 14f));
                    if (Show(cue.Who, mind, BalloonShape.Thought, Cozy.Sage, content, 4, 2.6f, now, rise: 12f, around: Around.Hearts)) Voice(em, cue.Who, who, head, 2);
                    break;
                case BalloonCueKind.Call: ShowCall(cue, mind, content, now); break;
                case BalloonCueKind.Arrived:
                    content.Add(Cozy.Icon("icons/person", BalloonInk, IconSize)); // "here I am" (the hand is the worker's hammer now)
                    content.Add(Gap(PixelScript.Line((uint)cue.Who.Index * 31u + 5u, 1, BalloonInk, Px)));
                    if (Show(cue.Who, mind, BalloonShape.Speech, Cozy.Honey, content, 4, 2.8f, now)) Voice(em, cue.Who, who, head, 3);
                    break;
            }
        }

        void Voice(EntityManager em, Entity v, in Hearth.Village.Villager who, Vector3 at, int syllables)
        {
            if (Vector3.Distance(_camera.transform.position, at) > VoiceReach) return;
            VillagerVoice.Say(who.VisualLook ^ ((uint)who.Id * 7919u), em.HasComponent<Child>(v), at, syllables);
        }

        static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16;
            return x;
        }

        /// <summary>Os pensamentos que a pessoa tem agora (reaproveitado; um conjunto, sem limite de número).</summary>
        readonly HashSet<ThoughtKind> _held = new HashSet<ThoughtKind>();

        static readonly ThoughtKind[] Needs = { ThoughtKind.Starving, ThoughtKind.Exhausted, ThoughtKind.Hungry, ThoughtKind.Tired,
            ThoughtKind.HasRot, ThoughtKind.HasAFever, ThoughtKind.HasACold, ThoughtKind.Freezing, ThoughtKind.ColdOutside, ThoughtKind.Mourning };

        /// <summary>The worst of what they need: starving, exhausted, hungry, tired, ill, cold, mourning.</summary>
        static ThoughtKind StrongestNeed(HashSet<ThoughtKind> held)
        {
            foreach (ThoughtKind k in Needs) if (held.Contains(k)) return k;
            return ThoughtKind.None;
        }

        VisualElement NeedContent(ThoughtKind need)
        {
            var row = Row();
            switch (need)
            {
                case ThoughtKind.Starving:
                case ThoughtKind.Hungry:
                    row.Add(Thing(Item.Bread));
                    row.Add(Gap(PixelScript.Element(PixelScript.Ask, BalloonInk, Px)));
                    break;
                case ThoughtKind.Exhausted:
                case ThoughtKind.Tired:
                    row.Add(PixelScript.Element(PixelScript.Sleep, need == ThoughtKind.Exhausted ? Cozy.Terracotta : Cozy.InkSoft, Px));
                    row.Add(Gap(Thing(Item.Bed)));
                    break;
                case ThoughtKind.HasAFever:
                case ThoughtKind.HasRot:
                    row.Add(Cozy.Icon("icons/heart", Cozy.Terracotta, IconSize));
                    row.Add(Gap(PixelScript.Element(PixelScript.Down, Cozy.Terracotta, Px)));
                    break;
                case ThoughtKind.HasACold:
                case ThoughtKind.Freezing:
                case ThoughtKind.ColdOutside:
                    row.Add(PixelScript.Element(PixelScript.Snow, new Color(0.45f, 0.62f, 0.85f), Px));
                    if (need == ThoughtKind.HasACold) row.Add(Gap(PixelScript.Element(PixelScript.Down, Cozy.Terracotta, Px)));
                    break;
                default: // mourning
                    row.Add(PixelScript.Element(PixelScript.Heart, Cozy.InkSoft, Px));
                    row.Add(Gap(PixelScript.Element(PixelScript.Down, Cozy.InkSoft, Px)));
                    break;
            }
            return row;
        }

        /// <summary>A thought's mood balloon: what it is about, and an arrow up (green) or down (red).</summary>
        VisualElement MoodContent(ThoughtKind kind, int value)
        {
            var row = Row();
            row.Add(ThoughtIcon(kind));
            row.Add(Gap(PixelScript.Element(value > 0 ? PixelScript.Up : PixelScript.Down, value > 0 ? Cozy.Sage : Cozy.Terracotta, Px)));
            return row;
        }

        static VisualElement ThoughtIcon(ThoughtKind kind) => kind switch
        {
            ThoughtKind.WellFed or ThoughtKind.AteAtTable or ThoughtKind.SavoredAMeal or ThoughtKind.VariedMenu
                or ThoughtKind.AteFavouriteFood or ThoughtKind.AteInANicePlace or ThoughtKind.AteInALovelyPlace => Thing(Item.Stew),
            ThoughtKind.GotAFruit => Thing(Item.Apple),
            ThoughtKind.Hungry or ThoughtKind.Starving => Thing(Item.Bread),
            ThoughtKind.Tired or ThoughtKind.Exhausted => PixelScript.Element(PixelScript.Sleep, Cozy.InkSoft, Px),
            ThoughtKind.Rested or ThoughtKind.SleptInBed or ThoughtKind.SleptInOwnBed or ThoughtKind.SleptInACozyRoom
                or ThoughtKind.SleptInALovelyRoom or ThoughtKind.SleptInOwnRoom => Thing(Item.Bed),
            ThoughtKind.SatInAFineChair => Thing(Item.Chair),
            ThoughtKind.HasATrade or ThoughtKind.GoodAtTheirTrade => Thing(Item.Trophy),
            ThoughtKind.HadAChat or ThoughtKind.HasAFamily => Cozy.Icon("icons/people", BalloonInk, IconSize),
            ThoughtKind.SatByTheFire => Cozy.Icon("icons/campfire", Cozy.Honey, IconSize),
            ThoughtKind.HasAMayor => Cozy.Icon("icons/crown", Cozy.Honey, IconSize),
            ThoughtKind.TimeInNature => Thing(Item.Sapling),
            ThoughtKind.EnjoyingSolitude => Cozy.Icon("icons/person", BalloonInk, IconSize),
            ThoughtKind.ColdOutside or ThoughtKind.Freezing or ThoughtKind.HasACold => PixelScript.Element(PixelScript.Snow, new Color(0.45f, 0.62f, 0.85f), Px),
            ThoughtKind.HasAFever => Cozy.Icon("uiicons/fever", Color.white, IconSize),
            ThoughtKind.HasRot => Cozy.Icon("icons/heart", Cozy.Terracotta, IconSize),
            ThoughtKind.LovelySquare or ThoughtKind.Festival or ThoughtKind.CozyVillage => Cozy.Icon("icons/flag", Cozy.Berry, IconSize),
            ThoughtKind.Weak => Cozy.Icon("icons/person", Cozy.Terracotta, IconSize),
            _ => PixelScript.Element(PixelScript.Heart, kind == ThoughtKind.Mourning ? Cozy.InkSoft : Cozy.Berry, Px),
        };

        /// <summary>An item drawn from its own voxel model (Sprites/itemicons), a little bigger than
        /// the flat icons: in a balloon a thing reads best as the thing itself.</summary>
        static VisualElement Thing(Item item) => Cozy.ItemIcon(item, IconSize + 6f);

        /// <summary>The fruit of a cue (an apple when it does not say).</summary>
        static Item FruitOf(Item item) => item == Item.Orange || item == Item.Berries ? item : Item.Apple;

        /// <summary>Goods on a stall's balloon, a different one now and then.</summary>
        static readonly Item[] Goods = { Item.Bread, Item.ApplePie, Item.Cloth, Item.Pot, Item.Vase, Item.Honey, Item.Candle, Item.Chair };

        static VisualElement Row()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.pickingMode = PickingMode.Ignore;
            return row;
        }

        static VisualElement Gap(VisualElement e)
        {
            e.style.marginLeft = 2 * Px;
            return e;
        }

        /// <summary>Put up a balloon over someone, if nothing more important is showing there and
        /// there is room on screen. False: not shown.</summary>
        bool Show(Entity v, Mind mind, BalloonShape shape, Color edge, VisualElement content, int priority, float seconds, float now, float rise = 0f, Around around = Around.None)
        {
            if (mind.Current != null && now < mind.Current.Until - 0.25f && mind.Current.Priority > priority) return false;
            bool replacing = mind.Current != null && now < mind.Current.Until;
            if (!replacing && _balloonsShown >= MostBalloons && priority < 4) return false;
            Drop(mind);
            var balloon = new Balloon { Root = Frame(shape, edge, content), Start = now, Until = now + seconds, Rise = rise, Priority = priority };
            if (around != Around.None)
            {
                // Round the box (its first child): absolute, placed by share of its size.
                VisualElement box = balloon.Root[0];
                balloon.Bits = new List<VisualElement>();
                for (int i = 0; i < AroundSpots.Length; i++)
                {
                    Vector3 spot = AroundSpots[i];
                    VisualElement bit = around == Around.Hearts
                        ? PixelScript.Element(PixelScript.Heart, i % 2 == 0 ? Cozy.Berry : new Color(0.93f, 0.5f, 0.6f), Px * spot.z)
                        : PixelScript.Element(PixelScript.Star, i % 2 == 0 ? Cozy.Honey : new Color(1f, 0.92f, 0.55f), Px * spot.z);
                    bit.style.position = Position.Absolute;
                    bit.style.left = Length.Percent(spot.x * 100f);
                    bit.style.top = Length.Percent(spot.y * 100f);
                    box.Add(bit);
                    balloon.Bits.Add(bit);
                }
            }
            _tags.Add(balloon.Root);
            mind.Current = balloon;
            if (!replacing) _balloonsShown++;
            return true;
        }

        static void Drop(Mind mind)
        {
            if (mind.Current == null) return;
            mind.Current.Root.RemoveFromHierarchy();
            mind.Current = null;
        }

        void Place(Entity v, Mind mind, Vector3 head, float now)
        {
            Balloon b = mind.Current;
            if (b == null) return;
            if (!PanelPoint(head, out Vector2 panel)) { b.Root.style.display = DisplayStyle.None; return; }
            float age = now - b.Start, left = b.Until - now;
            bool name = _nameShown.TryGetValue(v, out bool shown) && shown;
            b.Root.style.display = DisplayStyle.Flex;
            b.Root.style.left = panel.x;
            b.Root.style.top = panel.y - (name ? 22f : 0f) - age * b.Rise;
            b.Root.style.opacity = math.saturate(math.min(age / 0.12f, left / 0.35f));
            if (b.Bits != null)
                for (int i = 0; i < b.Bits.Count; i++)
                {
                    // Bobbing each on its own beat, popping in one after another, twinkling (stars) or beating (hearts).
                    float beat = age * 5f + i * 1.3f;
                    VisualElement bit = b.Bits[i];
                    bit.style.translate = new Translate(0f, Mathf.Round(Mathf.Sin(beat) * 3f));
                    float pop = math.saturate((age - i * 0.08f) / 0.15f);
                    bit.style.scale = new Scale(Vector2.one * (pop * (0.85f + 0.15f * Mathf.Abs(Mathf.Sin(beat * 0.7f)))));
                }
        }

        /// <summary>
        /// A balloon in pixel art: a box with its corners cut (four edge bars round a paper fill),
        /// what it says inside, and under it a stepped tail (speech, the market) or two little
        /// squares (a thought). Anchored by its tail's tip to the point it is placed at.
        /// </summary>
        static VisualElement Frame(BalloonShape shape, Color edge, VisualElement content)
        {
            var root = new VisualElement();
            root.style.position = Position.Absolute;
            root.style.alignItems = Align.FlexStart;
            root.style.translate = new Translate(Length.Percent(-50), Length.Percent(-100));
            root.pickingMode = PickingMode.Ignore;

            var box = new VisualElement();
            box.pickingMode = PickingMode.Ignore;
            box.style.paddingLeft = box.style.paddingRight = 3 * Px;
            box.style.paddingTop = box.style.paddingBottom = 2.5f * Px;
            void Piece(float? left, float? right, float? top, float? bottom, float? width, float? height, Color c)
            {
                var p = new VisualElement { pickingMode = PickingMode.Ignore };
                p.style.position = Position.Absolute;
                if (left.HasValue) p.style.left = left.Value;
                if (right.HasValue) p.style.right = right.Value;
                if (top.HasValue) p.style.top = top.Value;
                if (bottom.HasValue) p.style.bottom = bottom.Value;
                if (width.HasValue) p.style.width = width.Value;
                if (height.HasValue) p.style.height = height.Value;
                p.style.backgroundColor = c;
                box.Add(p);
            }
            Color paper = shape == BalloonShape.Market ? new Color(1f, 0.93f, 0.72f) : BalloonPaper;
            Piece(Px, Px, Px, Px, null, null, paper);              // the fill
            Piece(Px, Px, 0, null, null, Px, edge);                // top edge
            Piece(Px, Px, null, 0, null, Px, edge);                // bottom edge
            Piece(0, null, Px, Px, Px, null, edge);                // left edge
            Piece(null, 0, Px, Px, Px, null, edge);                // right edge
            content.style.position = Position.Relative;
            box.Add(content);
            root.Add(box);

            var tail = new VisualElement { pickingMode = PickingMode.Ignore };
            tail.style.alignSelf = Align.Center;
            tail.style.alignItems = Align.Center;
            if (shape == BalloonShape.Thought)
            {
                tail.Add(Square(2 * Px, edge, Px));
                tail.Add(Square(Px, edge, Px));
            }
            else
            {
                // A stepped point: two squares and one, a little off the middle.
                var step = new VisualElement { pickingMode = PickingMode.Ignore };
                step.style.flexDirection = FlexDirection.Row;
                step.Add(Square(Px, paper, 0));
                step.Add(Square(Px, paper, 0));
                step.style.borderLeftWidth = step.style.borderRightWidth = step.style.borderBottomWidth = Px;
                step.style.borderLeftColor = step.style.borderRightColor = step.style.borderBottomColor = edge;
                tail.Add(step);
                tail.Add(Square(Px, edge, 0));
                step.style.marginTop = -Px; // over the box's bottom edge: the point opens out of it
            }
            root.Add(tail);
            return root;
        }

        static VisualElement Square(float size, Color c, float top)
        {
            var s = new VisualElement { pickingMode = PickingMode.Ignore };
            s.style.width = s.style.height = size;
            s.style.marginTop = top;
            s.style.backgroundColor = c;
            return s;
        }
    }
}
