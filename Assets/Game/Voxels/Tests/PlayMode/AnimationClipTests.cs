using System.Collections;
using System.Collections.Generic;
using System.Text;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// The voxel art must not clip through itself while it moves: every machine at work, a
    /// villager of each trade working, carrying, sleeping (on the floor and in bed) and standing,
    /// villagers working at stations where the game puts them, all on a real floor, are drawn for a few seconds of animation. No
    /// model may have a voxel inside a voxel of another (apart from the few joints made to touch)
    /// or inside the ground, and every object's art must stay inside the blocks it holds on the
    /// building grid (which must be free to place it).
    /// </summary>
    public class AnimationClipTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ClipProbe.Recording = false;
            ClipProbe.Frame.Clear();
            ObjectArtRenderSystem.ShowWork = false;
            ObjectArtRenderSystem.ForceFeed = null;
            ObjectArtRenderSystem.DoorsOpen = null;
            Time.captureFramerate = 0;
            GameBootstrap.AutoStartSeed = null;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        /// <summary>How many voxels two models of one thing may share because they are made to touch:
        /// a pin in its eye, pegs of gears in mesh, a tool in the hand.</summary>
        static int Allowed(string a, string b)
        {
            bool Is(string x, string y) => (a == x && b == y) || (a == y && b == x);
            if (Is("machines/mill_crown", "machines/millstone_runner")) return 3;
            if (Is("machines/gear_crown", "machines/gear_crown")) return 3;
            bool hand = a.StartsWith("villager/hand") || b.StartsWith("villager/hand");
            bool tool = a.StartsWith("villager/tool_") || b.StartsWith("villager/tool_");
            return hand && tool ? int.MaxValue : 0;
        }

        static void Note(Dictionary<string, (int voxels, int frames, string where)> worst, string key, int voxels, string where)
        {
            worst.TryGetValue(key, out var w);
            worst[key] = (Mathf.Max(w.voxels, voxels), w.frames + 1, w.where ?? where);
        }

        /// <summary>A villager may brush what is around: a decorative frame (a window's, a door's
        /// jambs and lintel) a little more, anything else a touch. Nothing more.</summary>
        static int Touch(ClipProbe.Hit h)
        {
            bool villager = Kind(h.OwnerA) == "villager" || Kind(h.OwnerB) == "villager";
            if (!villager) return 0;
            return OnTheWall(h.PathA) || OnTheWall(h.PathB) ? 30 : 6;
        }

        /// <summary>A frame that stands proud of the wall it is set in (a window's, a door's jambs and
        /// beam): decoration over the wall's face, out of its own blocks by a few voxels.</summary>
        static bool OnTheWall(string path) => path == "furniture/window_frame" || path.StartsWith("furniture/door_jamb") || path.StartsWith("furniture/door_beam") || path.StartsWith("furniture/door_head");

        static string Kind(string owner) => owner.Contains("#") ? owner.Substring(0, owner.IndexOf('#')) : owner;

        [UnityTest, Timeout(600000)]
        public IEnumerator Cart_DriverHandsStayOnShafts()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 start = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            ClipProbe.Recording = true;
            foreach (bool visitor in new[] { false, true })
            {
                Entity person = ColonySetup.SpawnVillager(em, "Condutor", start, visitor ? Profession.Worker : Profession.Cook, 15u, trader: visitor);
                Entity group = em.CreateEntity(typeof(TravelGroup), typeof(TravelStep));
                Entity cart = Entity.Null;
                em.AddComponentData(person, new Travelling { Group = group });
                if (visitor)
                {
                    em.AddComponentData(group, new NeighbourCaravan());
                    em.AddComponentData(person, new NeighbourFolk());
                }
                else
                {
                    cart = em.CreateEntity(typeof(Cart));
                    em.AddComponentData(group, new TravelCart { Cart = cart, Driver = person });
                }
                var road = em.GetBuffer<TravelStep>(group);
                road.Add(new TravelStep { Cell = start });
                road.Add(new TravelStep { Cell = start + new int3(1, 0, 0) });
                for (int frame = 0; frame < 16; frame++)
                {
                    float progress = frame / 15f;
                    em.SetComponentData(group, new TravelGroup { Progress = progress });
                    var body = em.GetComponentData<VillagerBody>(person);
                    body.Walk = frame * Mathf.PI / 8f;
                    em.SetComponentData(person, body);
                    ClipProbe.Frame.Clear();
                    Vector3 pos = new Vector3(start.x + 0.5f + progress, start.y, start.z + 0.5f);
                    OutpostRenderSystem.DrawCart(pos, Quaternion.LookRotation(Vector3.right), visitor, frame >= 8);
                    VillagerModel.Draw(em, person, 0f, false);
                    Assert.IsTrue(ClipProbe.Frame.Exists(i => i.Path == (visitor ? "frontier/carroca_viagem" : "frontier/carroca_campo")));
                    Assert.AreEqual(2, ClipProbe.Frame.FindAll(i => i.Path.StartsWith("frontier/roda_")).Count);
                    Assert.AreEqual(frame >= 8, ClipProbe.Frame.Exists(i => i.Path == "frontier/carga"));
                    foreach (int side in new[] { -1, 1 })
                    {
                        var hand = ClipProbe.Frame.Find(i => i.Path == (side > 0 ? "villager/hand_cart" : "villager/hand_cart_left"));
                        Assert.Less(Vector3.Distance(hand.Matrix.GetPosition(), pos + new Vector3(2.9f, 0.95f, -side * 0.7f)), 0.002f);
                    }
                    var hits = ClipProbe.Overlaps(ClipProbe.Frame, (a,b) => true);
                    Assert.IsEmpty(hits, string.Join(", ", hits));
                }
                if (visitor)
                {
                    em.SetComponentData(person, new NeighbourFolk { Guard = true });
                    var guard = em.GetComponentData<VillagerBody>(person);
                    guard.Position = VillagerBody.Centre(start);
                    Assert.IsFalse(OutpostRenderSystem.PlaceTraveller(em, person, ref guard));
                    Assert.Greater(math.abs(guard.Position.z - start.z - 0.5f), 3f);
                }
                em.DestroyEntity(person);
                em.DestroyEntity(group);
                if (cart != Entity.Null) em.DestroyEntity(cart);
            }
            ClipProbe.Recording = false;
            ClipProbe.Frame.Clear();
        }

        /// <summary>Arte H4: as criaturas com partes que se mexem, em vários momentos do movimento que
        /// o jogo dá a cada uma: o cervo-branco andando, o
        /// abutre batendo as asas e o elemental no golpe. Nenhuma parte dentro de outra da mesma
        /// criatura, e nada dentro do chão.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator H4Creatures_DoNotClipWhileMoving()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            int3 o = banner + new int3(0, 10, 26);
            for (int x = -6; x <= 58; x++)
            for (int z = -6; z <= 26; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, z), BlockIds.Stone);
                for (int y = 0; y <= 9; y++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Air);
            }
            VoxelReader reader = default;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                reader = VoxelReader.Create(em);
                if (reader.IsSolid(o + new int3(58, -1, 26)) && reader.Block(o + new int3(-6, 9, -6)) == BlockIds.Air) break;
            }
            Assert.IsTrue(reader.IsSolid(o + new int3(58, -1, 26)), "the test floor is in place");
            Vector3 At(float x, float y, float z) => new Vector3(o.x + x, o.y + y, o.z + z);

            // BASE-5: quem luta, encostado no inimigo e nos seus, à distância que o jogo dá.
            var guards = new List<Entity>();
            foreach (Profession p in new[] { Profession.Guard, Profession.Guard, Profession.Guard, Profession.Knight, Profession.Guard, Profession.Guard, Profession.Guard, Profession.Guard })
                guards.Add(ColonySetup.SpawnVillager(em, $"Luta{guards.Count}", o, p, (uint)(90 + guards.Count)));

            const int frames = 48;
            var worst = new Dictionary<string, (int voxels, int frames, string where)>();
            ClipProbe.Recording = true;
            for (int f = 0; f < frames; f++)
            {
                float t = f * 0.11f;
                ClipProbe.Frame.Clear();
                ClipProbe.Owner = "cervo-branco";
                Wildlife.DrawWhiteDeer(Matrix4x4.Translate(At(22.5f, 0f, 2.5f)), true, f * Mathf.PI / 12f);
                ClipProbe.Owner = "abutre";
                VolcanoRenderSystem.DrawVulture(Matrix4x4.Translate(At(26.5f, 0f, 2.5f)), Mathf.Sin(t * 2f) * 15f);
                ClipProbe.Owner = "elemental";
                VolcanoRenderSystem.Creature(new VolcanoCreature { Kind = VolcanoCreatureKind.FireElemental, Position = At(32.5f, 0f, 2.5f), NextBlow = t + 1.5 - (f % 8) * 0.07 }, t);
                Hunting(At, t, f);
                Fighting(em, guards, At, t, f);
                // Cada bicho com ele mesmo; e na caçada (BASE-5, 3.14), também um com o outro.
                List<ClipProbe.Hit> hits = ClipProbe.Overlaps(ClipProbe.Frame, (a, b) => a.Owner.StartsWith("luta") ? Meet(a, b) : a.Owner.StartsWith("caçada") ? b.Owner.StartsWith("caçada") && a.Owner != b.Owner : a.Owner == b.Owner);
                foreach (ClipProbe.Hit h in hits)
                    Note(worst, $"{h.OwnerA}: {h.PathA} x {h.PathB}", h.Voxels, $"{h.WhereModel} {h.Where}");
                foreach (ClipProbe.Instance inst in ClipProbe.Frame)
                {
                    VoxelReader ground = reader;
                    int g = ClipProbe.Outside(inst, c => !ground.IsSolid(new int3(c.x, c.y, c.z)), out Vector3Int gat);
                    if (g > 0) Note(worst, $"{inst.Owner} {inst.Path} in the ground", g, $"{inst.Path} {gat}");
                }
                }
            ClipProbe.Recording = false;
            ClipProbe.Frame.Clear();
            var report = new StringBuilder();
            foreach (var pair in worst)
                report.AppendLine($"{pair.Key}: up to {pair.Value.voxels} voxels, in {pair.Value.frames} of {frames} frames, e.g. {pair.Value.where}");
            Debug.Log("[AnimationClip H4]\n" + report);
            Assert.AreEqual(0, worst.Count, "creature art clipping:\n" + report);
        }

        /// <summary>O Rubro e o errante em todos os atos aprovados em 26/12, a cada 0,07 s da prévia: o corpo
        /// não dobra sobre si nem encontra outra parte dele, as asas não entram no corpo, e em terra nada
        /// entra no chão.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator Dragon_EveryMove_DoesNotClip()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            int3 o = Object.FindAnyObjectByType<GameBootstrap>().Banner + new int3(0, 14, 34);
            for (int x = -14; x <= 14; x++)
            for (int z = -14; z <= 14; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, z), BlockIds.Stone);
                for (int y = 0; y <= 12; y++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Air);
            }
            VoxelReader reader = default;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                reader = VoxelReader.Create(em);
                if (reader.IsSolid(o + new int3(14, -1, 14)) && reader.Block(o + new int3(-14, 12, -14)) == BlockIds.Air) break;
            }
            Assert.IsTrue(reader.IsSolid(o + new int3(14, -1, 14)), "the test floor is in place");
            var at = new Vector3(o.x + 0.5f, o.y, o.z + 0.5f);
            var acts = new (DragonAct act, float from, float to, bool air, bool leaves)[]
            {
                (DragonAct.Idle, 0f, 6f, false, false), (DragonAct.Sleep, 0f, 6f, false, false), (DragonAct.Fly, 0f, 3.6f, true, false),
                (DragonAct.Roar, -DragonPose.RoarLead, DragonPose.After, false, false), (DragonAct.Roar, -DragonPose.RoarLead, DragonPose.After, true, false),
                (DragonAct.Breath, -DragonPose.BreathLead, DragonPose.After, false, false), (DragonAct.Breath, -DragonPose.BreathLead, DragonPose.After, true, false),
                (DragonAct.Dive, 0f, DragonPose.DiveEnd, true, false), (DragonAct.WingBeat, 0f, 5f, false, false), (DragonAct.WingBeat, 0f, 5.6f, false, true),
            };
            var worst = new Dictionary<string, (int voxels, int frames, string where)>();
            int drawn = 0;
            double ms = 0;
            var clock = new System.Diagnostics.Stopwatch();
            foreach (bool wanderer in new[] { false, true })
            foreach (var a in acts)
            {
                // O errante é o mesmo corpo com outra tinta: basta o que ele faz.
                if (wanderer && !(a.act is DragonAct.Fly or DragonAct.Idle or DragonAct.Breath)) continue;
                int inAct = 0;
                for (float s = a.from; s <= a.to; s += wanderer ? 0.3f : 0.07f)
                {
                    // Na queda, do baque em diante ele está em terra; na decolagem, dos pés soltos em diante, no ar.
                    bool air = a.act == DragonAct.Dive ? s < DragonPose.DiveHit : a.air;
                    DragonPose pose = DragonPose.Of(a.act, s + 7.3, s, a.air, a.leaves);
                    bool planted = pose.Planted >= 1f;
                    int who = wanderer ? DragonArt.Wanderer : DragonArt.Rubro;
                    clock.Restart();
                    DragonArt.Draw(wanderer, air ? at + Vector3.up * 12f : at, 0f, air, pose, who, planted: planted);
                    ms += clock.Elapsed.TotalMilliseconds;
                    drawn++;
                    ClipProbe.Frame.Clear();
                    ClipProbe.Owner = "dragão";
                    ClipProbe.Recording = true;
                    DragonArt.Draw(wanderer, air ? at + Vector3.up * 12f : at, 0f, air, pose, who, planted: planted);
                    ClipProbe.Recording = false;
                    Assert.AreEqual(2, ClipProbe.Frame.Count, "o corpo e as asas");
                    string act = $"{a.act}{(a.air ? " no ar" : "")}{(a.leaves ? " decolando" : "")}";
                    ClipProbe.Instance body = ClipProbe.Frame[0];
                    if (body.Folds > 0) Note(worst, $"{act}: o corpo sobre si", body.Folds, $"s {s:0.00}, {body.Fold}");
                    foreach (ClipProbe.Hit h in ClipProbe.Overlaps(ClipProbe.Frame, (x, y) => true))
                        if (h.Voxels > WingTouch) Note(worst, $"{act}: asas no corpo", h.Voxels, $"s {s:0.00}, {h.Where}");
                    if (!air && planted)
                        foreach (ClipProbe.Instance inst in ClipProbe.Frame)
                        {
                            VoxelReader ground = reader;
                            int g = ClipProbe.Outside(inst, c => !ground.IsSolid(new int3(c.x, c.y, c.z)), out Vector3Int gat);
                            if (g > 0) Note(worst, $"{act}: {inst.Path} no chão", g, $"s {s:0.00}, {gat}");
                        }
                    if (++inAct % 12 == 0) yield return null;
                }
            }
            ClipProbe.Frame.Clear();
            var report = new StringBuilder();
            foreach (var pair in worst) report.AppendLine($"{pair.Key}: até {pair.Value.voxels}, em {pair.Value.frames} poses, p. ex. {pair.Value.where}");
            Debug.Log($"[Rubro] {drawn} poses; o corpo e as asas refeitos em {ms / drawn:0.000} ms por quadro ({Rig.Body("dragon").Faces} + {DragonWings.Faces} faces)\n{report}");
            Assert.AreEqual(0, worst.Count, "o dragão atravessa algo:\n" + report);
        }

        /// <summary>Quantos pontos das asas podem roçar a pele do corpo (meio voxel, junto do ombro).</summary>
        const int WingTouch = 3;

        /// <summary>A fauna selvagem do lote G: cada corpo parado, andando, a galope, pastando e mordendo não dobra sobre si
        /// nem entra no chão, e a pata apoiada não desliza. Mede também quanto custa pô-los em pose.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WildFauna_EveryBody_DoesNotClip()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            var worst = new Dictionary<string, (int voxels, int frames, string where)>();
            var bones = new Bone[BeastPose.Bones];
            List<(string name, WildArt.Look look)> all = WildArt.Every();
            Assert.Greater(all.Count, 35, "todos os corpos");
            int poses = 0;
            foreach ((string name, WildArt.Look look) in all)
            {
                bool hop = look.Kind == WildArt.Rabbit, grown = hop || look.Frame.Size >= 0.9f;
                foreach (string act in new[] { "parado", "andando", "a galope", "pastando", "mordendo" })
                {
                    if (act == "mordendo" && (hop || !grown || look.Kind == BeastPose.Deer) || act == "a galope" && hop) continue;
                    float length = act == "parado" ? 7f : act == "mordendo" ? 1.75f : 1f, step = act == "parado" ? 0.35f : 0.0625f;
                    for (float t = 0f; t < length; t += step)
                    {
                        ClipProbe.Frame.Clear();
                        ClipProbe.Owner = name;
                        ClipProbe.Recording = true;
                        float move = act is "andando" or "a galope" ? 1f : 0f;
                        if (hop) WildArt.Draw(look, new HopPose { Time = t, Move = move, Cycle = t, Feed = act == "pastando" ? 1f : 0f }, Matrix4x4.identity, 7000);
                        else WildArt.Draw(look, new BeastPose { Time = t, Move = move, Cycle = t, Run = act == "a galope" ? 1f : 0f, Feed = act == "pastando" ? 1f : 0f, Blow = act == "mordendo" ? BeastBlow.Bite : BeastBlow.None, Into = t }, Matrix4x4.identity, 7000);
                        ClipProbe.Recording = false;
                        Assert.AreEqual(1, ClipProbe.Frame.Count, name);
                        ClipProbe.Instance inst = ClipProbe.Frame[0];
                        if (inst.Folds > 0) Note(worst, $"{name} {act}: sobre si", inst.Folds, $"t {t:0.00}, {inst.Fold}");
                        int low = 0;
                        foreach (Vector3 p in inst.Posed) if (inst.Matrix.MultiplyPoint3x4(p).y < 0f) low++;
                        if (low > 0) Note(worst, $"{name} {act}: no chão", low, $"t {t:0.00}");
                        if (++poses % 25 == 0) yield return null;
                    }
                }
                if (hop) continue;
                // A pata apoiada fica no lugar enquanto o corpo anda, a passo e a galope.
                for (int gait = 0; gait < 2; gait++)
                for (int leg = 0; leg < 4; leg++)
                {
                    var (paw, sole) = BeastPose.Sole(look.Frame, leg);
                    float stride = BeastPose.StrideOf(look.Frame, gait);
                    float3 before = default;
                    bool was = false;
                    for (float cycle = 0f; cycle < 2f; cycle += 0.01f)
                    {
                        new BeastPose { Kind = look.Kind, Frame = look.Frame, Move = 1f, Run = gait, Cycle = math.frac(cycle) }.Solve(bones);
                        float3 now = bones[paw].At(sole) + new float3(0f, 0f, cycle * stride);
                        bool down = now.y < 1e-3f;
                        if (down && was) Assert.AreEqual(before.z, now.z, 0.02f, $"{name}, pata {leg}, galope {gait}: o chão desliza");
                        was = down;
                        before = now;
                    }
                }
            }
            ClipProbe.Frame.Clear();
            // O custo: sessenta bichos andando no mesmo quadro.
            var watch = new System.Diagnostics.Stopwatch();
            const int herd = 60, turns = 60;
            for (int f = 0; f < turns + 1; f++)
            {
                if (f == 1) watch.Reset(); // o primeiro quadro monta as malhas
                watch.Start();
                for (int k = 0; k < herd; k++)
                {
                    WildArt.Look look = all[k % all.Count].look;
                    var at = Matrix4x4.Translate(new Vector3(k % 10 * 6f, 60f, k / 10 * 6f));
                    if (look.Kind == WildArt.Rabbit) WildArt.Draw(look, new HopPose { Time = f * 0.03, Move = 1f, Cycle = f * 0.03f }, at, 7100 + k);
                    else WildArt.Draw(look, new BeastPose { Time = f * 0.03, Move = 1f, Cycle = f * 0.03f }, at, 7100 + k);
                }
                watch.Stop();
                yield return null;
            }
            var report = new StringBuilder();
            foreach (var pair in worst)
                report.AppendLine($"{pair.Key}: até {pair.Value.voxels}, em {pair.Value.frames} poses, p. ex. {pair.Value.where}");
            Debug.Log($"[Fauna] {all.Count} corpos, {poses} poses; {herd} bichos postos em pose em {watch.Elapsed.TotalMilliseconds / turns:0.000} ms por quadro\n{report}");
            Assert.AreEqual(0, worst.Count, "a fauna atravessa algo:\n" + report);
        }

        /// <summary>As quatro formas do Druida em todos os movimentos aprovados (repouso, passo em três
        /// velocidades, cada golpe): o corpo não dobra sobre si, nada entra no chão, e a pata apoiada não
        /// desliza. O gesto e a transformação, com cinco cabelos, com e sem barba.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator DruidForms_EveryMove_DoesNotClip()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            int3 o = Object.FindAnyObjectByType<GameBootstrap>().Banner + new int3(0, 14, 34);
            for (int x = -8; x <= 8; x++)
            for (int z = -8; z <= 8; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, z), BlockIds.Stone);
                for (int y = 0; y <= 8; y++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Air);
            }
            VoxelReader reader = default;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                reader = VoxelReader.Create(em);
                if (reader.IsSolid(o + new int3(8, -1, 8)) && reader.Block(o + new int3(-8, 8, -8)) == BlockIds.Air) break;
            }
            Assert.IsTrue(reader.IsSolid(o + new int3(8, -1, 8)), "the test floor is in place");
            var root = Matrix4x4.Translate(new Vector3(o.x + 0.5f, o.y, o.z + 0.5f));
            var worst = new Dictionary<string, (int voxels, int frames, string where)>();
            var bones = new Bone[BeastPose.Bones];
            string[] names = { "lobo", "urso", "cervo", "coruja" };
            void Check(string what, string when)
            {
                foreach (ClipProbe.Instance inst in ClipProbe.Frame)
                {
                    if (inst.Folds > 0) Note(worst, $"{what}: {inst.Path} sobre si", inst.Folds, $"{when}, {inst.Fold}");
                    VoxelReader ground = reader;
                    int g = ClipProbe.Outside(inst, c => !ground.IsSolid(new int3(c.x, c.y, c.z)), out Vector3Int gat);
                    if (g > 0) Note(worst, $"{what}: {inst.Path} no chão", g, $"{when}, {gat}");
                }
                foreach (ClipProbe.Hit h in ClipProbe.Overlaps(ClipProbe.Frame, (a, b) => true))
                    if (h.Voxels > Allowed(h.PathA, h.PathB)) Note(worst, $"{what}: {h.PathA} x {h.PathB}", h.Voxels, $"{when}, {h.WhereModel} {h.Where}");
            }
            int poses = 0;
            for (int kind = 0; kind < 4; kind++)
            {
                BeastBlow[] blows = kind == BeastPose.Wolf ? new[] { BeastBlow.Bite } : kind == BeastPose.Bear ? new[] { BeastBlow.Bite, BeastBlow.Rear }
                    : kind == BeastPose.Deer ? new[] { BeastBlow.Horns, BeastBlow.Kick } : new[] { BeastBlow.Talons };
                var runs = new List<(string name, float move, BeastBlow blow, float length)> { ("parado", 0f, BeastBlow.None, 6f), ("andando", 1f, BeastBlow.None, 3f), ("começando a andar", 0.5f, BeastBlow.None, 3f) };
                foreach (BeastBlow b in blows) runs.Add((b.ToString(), 0f, b, BeastPose.Seconds(b)));
                foreach (var run in runs)
                {
                    for (float t = 0f; t <= run.length; t += 0.05f)
                    {
                        ClipProbe.Frame.Clear();
                        ClipProbe.Owner = names[kind];
                        ClipProbe.Recording = true;
                        BeastArt.Draw(new BeastPose { Kind = kind, Time = t, Move = run.move, Cycle = t * 1.13f, Blow = run.blow, Into = t }, root, 900 + kind, bones);
                        ClipProbe.Recording = false;
                        Assert.AreEqual(1, ClipProbe.Frame.Count);
                        Check($"{names[kind]} {run.name}", $"t {t:0.00}");
                        if (++poses % 15 == 0) yield return null;
                    }
                }
                if (kind == BeastPose.Owl) continue;
                // A pata apoiada: enquanto o corpo anda, a sola não sai do lugar no mundo.
                float stride = BeastPose.StrideOf(kind);
                int planted = 0;
                for (int leg = 0; leg < 4; leg++)
                {
                    var (paw, sole) = BeastPose.Sole(kind, leg);
                    float3 before = default;
                    bool was = false;
                    for (float cycle = 0f; cycle < 2f; cycle += 0.01f)
                    {
                        new BeastPose { Kind = kind, Time = 0, Move = 1f, Cycle = math.frac(cycle) }.Solve(bones);
                        float3 now = bones[paw].At(sole) + new float3(0f, 0f, cycle * stride);
                        bool down = now.y < 1e-3f;
                        if (down && was) { Assert.AreEqual(before.z, now.z, 0.02f, $"{names[kind]}, pata {leg}: o chão desliza"); Assert.AreEqual(before.x, now.x, 0.02f); planted++; }
                        was = down;
                        before = now;
                    }
                }
                Assert.Greater(planted, 350, "cada pata passa mais da metade da passada no chão");
            }

            // O gesto de erguer o cajado, e os voxels no caminho, em cada aparência.
            for (int k = 0; k < 10; k++)
            {
                Entity d = ColonySetup.SpawnVillager(em, $"Druida{k}", o, Profession.Druid, (uint)(60 + k));
                Villager who = em.GetComponentData<Villager>(d);
                who.Face = Appearance.Make(k % 5, k % 10, k % 5, k >= 5, 0);
                em.SetComponentData(d, who);
                em.AddComponentData(d, new Druid());
                VillagerBody b = em.GetComponentData<VillagerBody>(d);
                b.Position = (float3)(Vector3)root.GetColumn(3);
                b.Heading = 0f;
                em.SetComponentData(d, b);
                DruidForm form = (DruidForm)(1 + k % 4);
                em.SetComponentData(d, new Druid { Form = DruidForm.Wolf }); // visto já em forma: sem transformação
                Assert.IsTrue(BeastArt.Draw(em, d, 100.1f), "visto pela primeira vez, já é o bicho");
                int gestures = 0, moving = 0, beasts = 0;
                void Run(DruidForm to, float from, float length)
                {
                    em.SetComponentData(d, new Druid { Form = to });
                    for (float t = 0f; t < length; t += 0.07f)
                    {
                        ClipProbe.Frame.Clear();
                        ClipProbe.Owner = "druida";
                        ClipProbe.Recording = true;
                        bool beast = BeastArt.Draw(em, d, from + t);
                        if (!beast) VillagerModel.Draw(em, d, from + t, false);
                        ClipProbe.Recording = false;
                        if (!beast) { if (BeastArt.CastOf(who.Id, from + t) >= 0f) gestures++; }
                        else if (ClipProbe.Frame.Exists(i => i.Path == "rigs/transformação")) moving++;
                        else beasts++;
                        Check($"druida {k} para {to}", $"t {t:0.00}");
                    }
                }
                Run(DruidForm.Human, 100.2f, 3f);
                Assert.Greater(moving, 15, "os voxels voltam a ser gente");
                Assert.Greater(gestures, 5, "e o gesto se desfaz");
                gestures = moving = beasts = 0;
                Assert.IsFalse(BeastArt.Draw(em, d, 103.25f), "de gente: o modelo dele");
                Run(form, 103.3f, 3f);
                Assert.Greater(gestures, 5, "o gesto");
                Assert.Greater(moving, 15, "os voxels a caminho");
                Assert.Greater(beasts, 5, "e o bicho");
                em.DestroyEntity(d);
                yield return null;
            }
            BeastArt.Clear();
            ClipProbe.Frame.Clear();
            var report = new StringBuilder();
            foreach (var pair in worst) report.AppendLine($"{pair.Key}: até {pair.Value.voxels}, em {pair.Value.frames} poses, p. ex. {pair.Value.where}");
            Debug.Log($"[Druida] {poses} poses\n{report}");
            Assert.AreEqual(0, worst.Count, "o Druida atravessa algo:\n" + report);
        }

        /// <summary>As 21 poses de combate do lote 3, em 24 pontos da volta: nada do aldeão entra em nada dele nem
        /// no chão, com cada cabelo, com e sem barba, de elmo, de chapéu e de manto (as de quem as faz).</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator CombatPoses_DoNotClip()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            int3 o = Object.FindAnyObjectByType<GameBootstrap>().Banner + new int3(0, 14, 34);
            for (int x = -4; x <= 4; x++)
            for (int z = -4; z <= 4; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, z), BlockIds.Stone);
                for (int y = 0; y <= 6; y++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Air);
            }
            VoxelReader reader = default;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                reader = VoxelReader.Create(em);
                if (reader.IsSolid(o + new int3(4, -1, 4)) && reader.Block(o + new int3(-4, 6, -4)) == BlockIds.Air) break;
            }
            Assert.IsTrue(reader.IsSolid(o + new int3(4, -1, 4)), "the test floor is in place");

            var fighters = new List<Entity>();
            var archers = new List<Entity>();
            var helpers = new List<Entity>();
            Entity Person(Profession job, int style, bool beard, bool helmet = false)
            {
                Entity e = ColonySetup.SpawnVillager(em, "Pose", o, job, (uint)(70 + fighters.Count + archers.Count + helpers.Count));
                Villager who = em.GetComponentData<Villager>(e);
                who.Face = Appearance.Make(style % 5, style % 10, style, beard, 0);
                em.SetComponentData(e, who);
                if (helmet) em.AddComponentData(e, new Equipment { Helmet = true, Vest = true });
                VillagerBody b = em.GetComponentData<VillagerBody>(e);
                b.Position = VillagerBody.Centre(o);
                b.Heading = 0f;
                em.SetComponentData(e, b);
                return e;
            }
            for (int style = 0; style < 5; style++)
                foreach (bool beard in new[] { false, true })
                {
                    fighters.Add(Person(Profession.Guard, style, beard));
                    archers.Add(Person(Profession.Archer, style, beard));
                    helpers.Add(Person(Profession.Healer, style, beard));
                    helpers.Add(Person(Profession.Druid, style, beard));
                }
            fighters.Add(Person(Profession.Knight, 1, true, helmet: true));
            archers.Add(Person(Profession.Archer, 0, true, helmet: true));
            // Lote 3: as roupas aprovadas na luta, e a lâmina estelar na mão de quem a tem.
            foreach (var (worn, style, beard) in new[]
            {
                (new Equipment { Coat = true }, 1, true), (new Equipment { ScaleVest = true, Helmet = true, Mask = true, StarBlade = true }, 0, false),
                (new Equipment { Suit = true }, 2, true), (new Equipment { Scales = true, StarBlade = true }, 3, false),
            })
            {
                Entity guard = Person(Profession.Guard, style, beard), archer = Person(Profession.Archer, style == 1 ? 0 : style, beard); // o comprido roça na aljava (PENDENCIAS)
                em.AddComponentData(guard, worn);
                em.AddComponentData(archer, worn);
                fighters.Add(guard);
                archers.Add(archer);
            }
            foreach (Profession job in new[] { Profession.Farmer, Profession.Cook, Profession.Carpenter, Profession.FireMage, Profession.Worker }) helpers.Add(Person(job, 1, true));

            var worst = new Dictionary<string, (int voxels, int frames, string where)>();
            var props = new HashSet<string>();
            var dumped = new StringBuilder();
            int poses = 0;
            float clock = 1000f;
            foreach (string name in CombatPose.Names)
            {
                Assert.IsTrue(CombatPose.Named(name, out CombatMove move, out _));
                foreach (Entity e in move == CombatMove.Bow ? archers : move == CombatMove.Aid ? helpers : fighters)
                {
                    int id = em.GetComponentData<Villager>(e).Id;
                    BenchPoses.Clear();
                    BenchPoses.Ask(id, name);
                    clock += 5f;
                    for (int k = 0; k <= 24; k++)
                    {
                        ClipProbe.Frame.Clear();
                        ClipProbe.Recording = true;
                        VillagerModel.Draw(em, e, clock + CombatPose.Seconds(move) * math.min(k / 24f, 0.999f), false);
                        ClipProbe.Recording = false;
                        poses++;
                        ClipProbe.Dump(dumped, $"{name} {k}", Outfit);
                        string when = $"{em.GetComponentData<Villager>(e).Profession}, t {k / 24f:0.00}";
                        foreach (ClipProbe.Instance inst in ClipProbe.Frame)
                        {
                            if (inst.Path.StartsWith("villager/combat_")) props.Add(inst.Path);
                            VoxelReader ground = reader;
                            int g = ClipProbe.Outside(inst, c => !ground.IsSolid(new int3(c.x, c.y, c.z)), out Vector3Int gat);
                            if (g > 0) Note(worst, $"{name}: {inst.Path} no chão", g, $"{when}, {gat}");
                        }
                        foreach (ClipProbe.Hit h in ClipProbe.Overlaps(ClipProbe.Frame, (a, b) => true))
                            if (h.Voxels > Held(h.PathA, h.PathB)) Note(worst, $"{name}: {h.PathA} x {h.PathB}", h.Voxels, $"{when}, {h.WhereModel} {h.Where}");
                    }
                    if (poses % 100 == 0) yield return null;
                }
            }
            BenchPoses.Clear();
            ClipProbe.Frame.Clear();
            SavePoses("poses-combate.txt", dumped);
            Assert.AreEqual(8, props.Count, "o arco, a corda e os seis acessórios: " + string.Join(", ", props));
            var report = new StringBuilder();
            foreach (var pair in worst) report.AppendLine($"{pair.Key}: até {pair.Value.voxels}, em {pair.Value.frames} poses, p. ex. {pair.Value.where}");
            Debug.Log($"[Combate] {poses} poses\n{report}");
            Assert.AreEqual(0, worst.Count, "as poses de combate atravessam algo:\n" + report);
        }

        /// <summary>Os torsos do lote 3 (Tools/voxart/roupas.py).</summary>
        static bool Outfit(string path) => path.StartsWith("villager/torso_furcoat") || path.StartsWith("villager/torso_scalevest")
            || path.StartsWith("villager/torso_salamander") || path.StartsWith("villager/torso_dragon");

        /// <summary>As poses de quem veste as roupas, para Tools/voxart/atravessa.py.</summary>
        static void SavePoses(string name, StringBuilder poses)
        {
            string dir = System.Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(dir)) System.IO.File.WriteAllText(System.IO.Path.Combine(dir, name), poses.ToString());
        }

        /// <summary>O que se toca de propósito nas poses de combate: o que a mão segura, a corda no arco, na flecha
        /// e na alça do tambor.</summary>
        static int Held(string a, string b)
        {
            bool Hand(string x) => x.StartsWith("villager/hand");
            bool Prop(string x) => x.StartsWith("villager/combat_") || x.StartsWith("villager/tool_");
            if ((Hand(a) && Prop(b)) || (Prop(a) && Hand(b))) return int.MaxValue;
            bool Strung(string x) => x == CombatPose.Cord || x == CombatPose.BowStave || x == CombatPose.Arrow;
            if ((Strung(a) && Strung(b)) || (a == CombatPose.Cord && b == CombatPose.DrumBody) || (b == CombatPose.Cord && a == CombatPose.DrumBody)) return int.MaxValue;
            return Allowed(a, b);
        }

        /// <summary>A escolha da pose pela situação: escudo alto contra flecha, empurrão só de veterano, estocada no
        /// aperto, arco pela distância, socorro pelo recurso.</summary>
        [Test]
        public void CombatPoses_FollowTheSituation()
        {
            var calm = new CombatArt.Situation { Foes = 1, Distance = 2f };
            var arrows = calm; arrows.Arrows = true;
            Assert.AreEqual((CombatMove.Guard, 1), CombatArt.Melee(0, arrows), "vem flecha: escudo alto");
            bool shoved = false;
            for (int level = 0; level <= 4; level++)
            {
                int guards = 0;
                var seen = new HashSet<int>();
                for (int k = 0; k < 24; k++)
                {
                    var s = calm;
                    s.Level = level;
                    var (move, version) = CombatArt.Melee(k, s);
                    if (move == CombatMove.Guard) { guards++; if (version == 2) { Assert.GreaterOrEqual(level, 3, "empurrão é de veterano"); shoved = true; } }
                    else seen.Add(version);
                    s.Tight = true;
                    if (CombatArt.Melee(k, s).Item1 == CombatMove.Sword) Assert.AreEqual(2, CombatArt.Melee(k, s).Item2, "sem lado para girar, estocada");
                }
                Assert.AreEqual(level >= 2 ? 8 : 6, guards, "quem tem mais prática apara mais");
                Assert.AreEqual(level == 0 ? 1 : 3, seen.Count, "o novato só sabe um corte");
            }
            Assert.IsTrue(shoved);
            var many = calm; many.Level = 1; many.Foes = 3;
            Assert.AreEqual((CombatMove.Sword, 1), CombatArt.Melee(0, many), "vários: o corte que varre");
            Assert.AreEqual(1, CombatArt.Bow(new CombatArt.Situation { Distance = 6.5f }));
            Assert.AreEqual(0, CombatArt.Bow(new CombatArt.Situation { Distance = 5f }));
            Assert.AreEqual(2, CombatArt.Bow(new CombatArt.Situation { Distance = 2f }));
            Assert.AreEqual(1, CombatArt.Aid(new VillagerTask { Kind = TaskKind.HelpUp, Item = Item.HealingPotion, Count = 1 }, true));
            Assert.AreEqual(2, CombatArt.Aid(new VillagerTask { Kind = TaskKind.HelpUp }, true));
            Assert.AreEqual(0, CombatArt.Aid(new VillagerTask { Kind = TaskKind.HelpUp }, false));
            Assert.AreEqual(1, CombatArt.Aid(new VillagerTask { Kind = TaskKind.TreatPatient, Item = Item.FeverTonic }, true));
        }

        /// <summary>Batidas as asas, o jogo põe o dragão no voo sobre o vulcão no mesmo passo; quem decide se ele está à
        /// vista ainda o procura no chão de onde sai, senão ele some no lugar da decolagem.</summary>
        [Test]
        public void Dragon_TakingOff_IsStillSeenWhereItFought()
        {
            var here = new float3(20f, 30f, 20f);
            var far = new float3(700f, 110f, -500f);
            var d = new DragonData { State = DragonState.Grounded, Position = here, Health = 300f, Fury = true };
            var f = new DragonFuryState { Special = DragonSpecial.WingBeat, Starts = 100.0, Ends = 102.0, At = here };
            DragonArt.Draw(d, f, 101.0, 2f);
            Assert.AreEqual(here, DragonArt.Seen(d, 101.0, 2f), "batendo as asas");
            d.State = DragonState.Flying;
            d.Position = far;
            DragonArt.Draw(d, default, 102.1, 2f);
            Assert.AreEqual(here, DragonArt.Seen(d, 104.0, 2f), "um segundo de tela depois, ainda sai dali");
            Assert.AreEqual(far, DragonArt.Seen(d, 110.0, 2f), "e depois está onde o jogo o tem");
        }

        /// <summary>Dois da mesma cena de luta, um com o outro. A arma que bate encosta em quem apanha: não conta, nem a mão que a leva.</summary>
        static bool Meet(ClipProbe.Instance a, ClipProbe.Instance b)
        {
            if (!b.Owner.StartsWith("luta") || a.Owner == b.Owner) return false;
            string Scene(string owner) => owner.Substring(0, owner.IndexOf('|'));
            bool Weapon(string path) => path.StartsWith("villager/tool_");
            return Scene(a.Owner) == Scene(b.Owner) && !Weapon(a.Path) && !Weapon(b.Path);
        }

        /// <summary>Guarda e orc de frente, dois lado a lado, a fila, o chefe, o lobo no peito e no flanco, o urso com o orc.</summary>
        static void Fighting(EntityManager em, List<Entity> guards, System.Func<float, float, float, Vector3> at, float t, int f)
        {
            var sizes = Hearth.Fighting.CombatBodies.Table;
            int next = 0;
            void Guard(string scene, Vector3 where, float heading, bool strikes)
            {
                Entity v = guards[next++];
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                b.Position = (float3)where;
                b.Heading = heading;
                b.Working = strikes;
                b.Gait = strikes ? VillagerGait.Path : VillagerGait.Stepping;
                if (em.HasComponent<VillagerTask>(v)) em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 100f }); else em.AddComponentData(v, new VillagerTask { Kind = TaskKind.Defend, Timer = 100f });
                b.Walk = f * Mathf.PI / 12f;
                em.SetComponentData(v, b);
                if (em.HasComponent<PathState>(v)) em.SetComponentData(v, new PathState());
                int from = ClipProbe.Frame.Count;
                VillagerModel.Draw(em, v, t, false);
                for (int i = from; i < ClipProbe.Frame.Count; i++) { ClipProbe.Instance n = ClipProbe.Frame[i]; n.Owner = $"luta {scene}|guarda{next}"; ClipProbe.Frame[i] = n; }
            }
            void Orc(string scene, Vector3 where, float heading, RaiderKind kind = RaiderKind.Raider, bool strikes = true, int k = 0)
            {
                ClipProbe.Owner = $"luta {scene}|orc{k}";
                ColonyRenderSystem.DrawOrc(new Raider { Kind = kind, Position = (float3)where, Heading = heading, StrikeUntil = strikes ? t + 1f : 0f, Moving = !strikes, Stride = f * Mathf.PI / 12f }, t);
            }
            void Beast(string scene, WildAnimalKind kind, Vector3 where, float heading)
            {
                ClipProbe.Owner = $"luta {scene}|bicho";
                WildFaunaRenderSystem.Draw(new WildAnimal { Kind = kind, State = WildAnimalState.Hunt, Position = (float3)where, Heading = heading, Stride = f * Mathf.PI / 12f, Moving = kind != WildAnimalKind.Bear && f % 2 == 0 }, t);
            }
            const float Back = Mathf.PI, Touch = Hearth.Fighting.CombatSeats.Touch;
            float meet = sizes.Villager.Front + sizes.Orc.Radius + Touch, beside = 2f * (sizes.Villager.Radius + sizes.Villager.Side);
            Vector3 a = at(2.5f, 0f, 22.5f);
            Orc("frente", a, 0f);
            Guard("frente", a + Vector3.forward * meet, Back, true);
            Vector3 b0 = at(8.5f, 0f, 22.5f);
            Guard("lado a lado", b0, 0f, true);
            Guard("lado a lado", b0 + Vector3.right * beside, 0f, true);
            Vector3 c = at(14.5f, 0f, 22.5f);
            Orc("chefe", c, 0f, RaiderKind.Chief);
            Guard("chefe", c + Vector3.forward * (sizes.Villager.Front + sizes.Chief.Radius + Touch), Back, true);
            Vector3 d = at(19.5f, 0f, 22.5f);
            Guard("fila", d, 0f, false);
            Guard("fila", d + Vector3.forward * (2f * sizes.Villager.Radius), 0f, true);
            var wolf = Hearth.Fighting.Beasts.Of(WildAnimalKind.Wolf).Shape;
            var bear = Hearth.Fighting.Beasts.Of(WildAnimalKind.Bear).Shape;
            Vector3 e = at(25.5f, 0f, 22.5f);
            Beast("lobo", WildAnimalKind.Wolf, e, 0f);
            Guard("lobo", e + Vector3.forward * (wolf.Front + sizes.Villager.Front + Touch), Back, true);
            Guard("lobo", e + Vector3.right * (wolf.Radius + sizes.Villager.Front + Touch), -Mathf.PI / 2f, true);
            Vector3 g = at(33.5f, 0f, 24.5f);
            Beast("urso", WildAnimalKind.Bear, g, 0f);
            Orc("urso", g + Vector3.forward * (bear.Front + sizes.Orc.Front + Touch), Back);
            Orc("urso", g + Vector3.right * (bear.Radius + sizes.Orc.Front + Touch), -Mathf.PI / 2f, k: 1);
            Vector3 h = at(42.5f, 0f, 24.5f);
            Orc("orcs lado a lado", h, 0f);
            Orc("orcs lado a lado", h + Vector3.right * (2f * (sizes.Orc.Radius + sizes.Orc.Side)), 0f, k: 1);
        }

        /// <summary>A matilha mordendo o cervo que corre e comendo em volta dele e do coelho, no lugar em que o jogo põe cada um.</summary>
        static void Hunting(System.Func<float, float, float, Vector3> at, float t, int f)
        {
            float stride = f * Mathf.PI / 12f;
            void Around(string name, Vector3 prey, WildAnimalKind kind, bool eating, int wolves)
            {
                float touch = Hearth.Fighting.Beasts.Of(kind).Front + Hearth.Fighting.Beasts.Of(WildAnimalKind.Wolf).Front + HuntRules.Gap + (eating ? HuntRules.SeatGap : 0f);
                for (int k = 0; k < wolves; k++)
                {
                    float turn = eating ? k * 2f * Mathf.PI / Mathf.Max(3, wolves) + 0.6f : Mathf.PI + (k - 1) * Mathf.PI / 3f;
                    var off = new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn));
                    ClipProbe.Owner = $"caçada {name} lobo{k}";
                    WildFaunaRenderSystem.Draw(new WildAnimal
                    {
                        Kind = WildAnimalKind.Wolf, State = eating ? WildAnimalState.Eat : WildAnimalState.Hunt, Moving = !eating, Stride = eating ? k : stride + k,
                        Position = prey + off * touch, Heading = Mathf.Atan2(-off.x, -off.z),
                    }, t);
                }
            }
            ClipProbe.Owner = "caçada correndo cervo";
            WildFaunaRenderSystem.Draw(new WildAnimal { Kind = WildAnimalKind.Deer, State = WildAnimalState.Flee, Moving = true, Stride = stride, Position = at(28.5f, 0f, 20.5f) }, t);
            Around("correndo", at(28.5f, 0f, 20.5f), WildAnimalKind.Deer, false, 3);
            ClipProbe.Owner = "caçada caído cervo";
            WildFaunaRenderSystem.DrawFallen(new Carcass { Kind = WildAnimalKind.Deer, Position = at(42.5f, 0f, 20.5f), Heading = 0.4f });
            Around("caído", at(42.5f, 0f, 20.5f), WildAnimalKind.Deer, true, 5);
            ClipProbe.Owner = "caçada caído coelho";
            WildFaunaRenderSystem.DrawFallen(new Carcass { Kind = WildAnimalKind.Rabbit, Position = at(55.5f, 0f, 20.5f) });
            Around("caído", at(55.5f, 0f, 20.5f), WildAnimalKind.Rabbit, true, 3);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator VoxelArt_DoesNotClipWhileAnimating()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            // A flat stone floor with open air above, beside the village: everything stands on it
            // as it would in the game, on the building grid.
            int3 o = banner + new int3(0, 10, 26);
            for (int x = -6; x <= 42; x++)
            for (int z = -6; z <= 37; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, z), BlockIds.Stone);
                for (int y = 0; y <= 8; y++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Air);
            }
            // A bit of house wall with a 2 x 2 window opening (x 32..33, a block up).
            for (int x = 30; x <= 35; x++)
            for (int y = 0; y <= 3; y++)
                if (!((x == 32 || x == 33) && (y == 1 || y == 2)))
                    VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, 20), BlockIds.Planks);
            // And a wall with two doors side by side (x 29..34, one wide door) and one alone (x 37..39).
            for (int x = 27; x <= 41; x++)
            for (int y = 0; y <= 4; y++)
                if (!(((x >= 29 && x <= 34) || (x >= 37 && x <= 39)) && y <= 3))
                    VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, 25), BlockIds.Planks);
            VoxelReader reader = default;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                reader = VoxelReader.Create(em);
                if (reader.IsSolid(o + new int3(42, -1, 37)) && reader.Block(o + new int3(-6, 8, -6)) == BlockIds.Air) break;
            }
            Assert.IsTrue(reader.IsSolid(o + new int3(42, -1, 37)) && reader.IsSolid(o + new int3(-6, -1, -6)), "the test floor is in place");

            var parts = new Dictionary<string, HashSet<Vector3Int>>(); // owner -> its footprint blocks
            Entity Put(PartKind kind, int3 at, byte orientation = 0, ushort closed = 0, byte style = 0)
            {
                // Windows go in by themselves when a house is done (into its openings), unchecked.
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, kind, o + at, orientation, out Entity e, built: true, check: kind != PartKind.Window && kind != PartKind.Door, style: style), $"{kind} placed on the grid");
                if (closed != 0) MechanicsApi.SetClosed(em, e, closed);
                var cells = new Unity.Collections.NativeList<int3>(32, Unity.Collections.Allocator.Temp);
                PartCatalog.Footprint(kind, o + at, orientation, cells);
                var set = new HashSet<Vector3Int>();
                foreach (int3 c in cells) set.Add(new Vector3Int(c.x, c.y, c.z));
                // F-003 (22/12): o suporte ocupa 2 de altura; acima disso (as lanças em pé, até 4,5) é só
                // desenho, e a colocação guarda esses blocos livres (PartCatalog.Headroom).
                for (int i = 0; i < cells.Length; i++)
                    for (int h = 1; cells[i].y == o.y + at.y && h < PartCatalog.Headroom(kind); h++)
                        set.Add(new Vector3Int(cells[i].x, cells[i].y + h, cells[i].z));
                cells.Dispose();
                parts[$"{kind}#{e.Index}"] = set;
                return e;
            }
            // A crank driving a gearbox, which passes the power on two ways; a closed-off gearbox beside it.
            Put(PartKind.HandCrank, new int3(0, 0, 0));
            Put(PartKind.Shaft, new int3(1, 0, 0));
            Put(PartKind.Gearbox, new int3(2, 0, 0));
            Put(PartKind.Shaft, new int3(3, 0, 0));
            Put(PartKind.Shaft, new int3(2, 0, 1), 2);
            Put(PartKind.VerticalShaft, new int3(2, 1, 0));
            Put(PartKind.Gearbox, new int3(4, 0, 0), 0, 1 << 4);
            Put(PartKind.Shaft, new int3(1, 0, 6));
            Entity mill = Put(PartKind.Millstone, new int3(3, 0, 6));
            Put(PartKind.WaterWheel, new int3(12, 3, 0));
            Put(PartKind.Shaft, new int3(13, 3, 0));
            for (int x = 20; x <= 22; x++) Put(PartKind.WaterWheel, new int3(x, 3, -4)); // three in a row: one wide wheel
            Entity bench = Put(PartKind.Workbench, new int3(8, 0, 9));
            Entity oven = Put(PartKind.Oven, new int3(12, 0, 9));
            // The fine pieces: the designs with the most on them (the grand bed, the cloth on the table).
            Entity bed = Put(PartKind.Bed, new int3(16, 0, 9), style: PartStyles.Fine);
            Put(PartKind.Table, new int3(8, 0, 14), style: PartStyles.Fine);
            Entity chair = Put(PartKind.Chair, new int3(12, 0, 14), style: PartStyles.Fine);
            Entity robeChair = Put(PartKind.Chair, new int3(4, 0, 14), style: PartStyles.Fine); // o Druida sentado, no traje
            Entity robeBed = Put(PartKind.Bed, new int3(1, 0, 9), style: PartStyles.Fine);      // o Mago deitado (o manto sai na cama)
            Entity window = Put(PartKind.Window, new int3(32, 1, 20));
            Entity forge = Put(PartKind.Forge, new int3(6, 0, 20));
            Entity anvil = Put(PartKind.Anvil, new int3(9, 0, 20));
            Entity masonBench = Put(PartKind.MasonBench, new int3(12, 0, 20));
            Entity dummy = Put(PartKind.TrainingDummy, new int3(16, 0, 21));
            // Doors in three designs: the plain one, a carved leaf in the worked surround, the reinforced one bound in iron.
            Put(PartKind.Door, new int3(30, 0, 25));
            Put(PartKind.Door, new int3(33, 0, 25), style: PartStyles.Door(PartStyles.WorkedSurround, 2));
            Put(PartKind.Door, new int3(38, 0, 25), style: PartStyles.Door(PartStyles.WorkedSurround, PartStyles.ReinforcedLeaf));
            // F-003 (22/12): o poço 07A, que ocupa 2 x 2 (o modelo inteiro dentro dos seus blocos).
            int3 wellAt = new int3(-5, 0, 9);
            Entity well = Put(PartKind.Well, wellAt);
            // F-003: o suporte de armas, 3 x 1 x 2, com lanças em pé e (F-004) fundas penduradas.
            Entity rack = Put(PartKind.WeaponRack, new int3(-4, 0, 16));
            Militia.SetRack(em, rack, new WeaponRack { Spears = 2, Slings = 2 });

            // Villagers: one of each trade at work, two carrying, one asleep on the floor and one in
            // bed, one standing, a trader; one at each station where the game puts them to work (a
            // free cell beside it, facing it).
            Profession[] jobs = { Profession.Worker, Profession.Tanner, Profession.Weaver, Profession.Farmer, Profession.Carpenter, Profession.Cook, Profession.Fisher };
            var poses = new List<(Entity v, float3 at, float heading, bool working, bool sleeping, int carry, Entity station)>();
            for (int i = 0; i < jobs.Length; i++)
                poses.Add((ColonySetup.SpawnVillager(em, $"V{i}", o, jobs[i], (uint)(i * 2654435761u + 7u)), o + new float3(20.5f + i * 3, 0, 0.5f), 0f, true, false, -1, Entity.Null));
            // The trades with a tool of their own and no station: crook, snare, sword, bow, shield,
            // bandage and compass, each swung at work (a row of their own, clear of the bed).
            Profession[] more = { Profession.Shepherd, Profession.Trapper, Profession.Guard, Profession.Archer, Profession.Knight, Profession.Healer, Profession.Cartographer, Profession.Weaver };
            for (int i = 0; i < more.Length; i++)
                poses.Add((ColonySetup.SpawnVillager(em, $"W{i}", o, more[i], (uint)(i * 2246822519u + 3u)), i < 7 ? o + new float3(22.5f + i * 3, 0, 11.5f) : o + new float3(30.5f + (i - 7) * 3, 0, 14.5f), 0f, true, false, -1, Entity.Null));
            // The knight in a helmet and a vest: armour drawn over the clothes, the hair under the helmet.
            foreach (var pose in poses)
                if (em.GetComponentData<Villager>(pose.v).Profession == Profession.Knight)
                    em.AddComponentData(pose.v, new Equipment { Helmet = true, Vest = true });
            {
                // Lote 1 de arte: um miliciano com a lança B, em estocada (a lança passa 4 blocos à frente).
                Entity spearman = ColonySetup.SpawnVillager(em, "Lanca", o, Profession.Worker, 33u);
                em.SetComponentData(spearman, new Militiaman { Marked = true, Weapon = MilitiaWeapon.Spear });
                poses.Add((spearman, o + new float3(36.5f, 0, 14.5f), math.PI / 2f, true, false, -1, Entity.Null));
            }
            {
                // Arte H4: o Druida e o Mago de fogo no traje, nos cinco cabelos (o comprido vai preso em
                // rabo de cavalo), com e sem barba: trabalhando (o cajado em estocada), parados e carregando.
                var robes = new (Profession job, int style, bool beard, bool working, int carry)[]
                {
                    (Profession.Druid, 0, false, true, -1), (Profession.Druid, 1, true, true, -1), (Profession.Druid, 2, true, false, -1), (Profession.Druid, 3, false, false, (int)Item.Log),
                    (Profession.FireMage, 4, true, true, -1), (Profession.FireMage, 1, false, true, -1), (Profession.FireMage, 3, true, false, -1), (Profession.FireMage, 0, false, false, (int)Item.Grain),
                };
                for (int i = 0; i < robes.Length; i++)
                {
                    Entity r = ColonySetup.SpawnVillager(em, $"Traje{i}", o, robes[i].job, (uint)(40 + i));
                    Villager who = em.GetComponentData<Villager>(r);
                    who.Face = Appearance.Make(i % 5, i % 10, robes[i].style, robes[i].beard, 0);
                    em.SetComponentData(r, who);
                    poses.Add((r, o + new float3(0.5f + i * 2.5f, 0, 17.5f), math.PI / 2f, robes[i].working, false, robes[i].carry, Entity.Null));
                }
            }
            {
                // Lote 3: as roupas aprovadas, com e sem barba, com rabo de cavalo, a máscara com e sem elmo e a lâmina
                // estelar: trabalhando, paradas e carregando (bem longe do resto da cena).
                var outfits = new (Equipment worn, int style, bool beard, bool working, int carry)[]
                {
                    (new Equipment { Coat = true }, 0, false, true, -1), (new Equipment { Coat = true }, 1, true, false, -1), (new Equipment { Coat = true }, 2, false, false, (int)Item.Log),
                    (new Equipment { ScaleVest = true, Helmet = true, StarBlade = true }, 0, true, true, -1), (new Equipment { ScaleVest = true, Mask = true }, 3, false, false, (int)Item.Grain),
                    (new Equipment { Suit = true }, 1, true, true, -1), (new Equipment { Suit = true }, 4, false, false, -1),
                    (new Equipment { Scales = true, StarBlade = true }, 0, false, true, -1), (new Equipment { Scales = true, Mask = true }, 2, true, false, -1), (new Equipment { Scales = true }, 3, true, false, (int)Item.Log),
                    (new Equipment { Helmet = true, Mask = true }, 0, true, false, -1), (new Equipment { Mask = true }, 1, true, true, -1),
                };
                for (int i = 0; i < outfits.Length; i++)
                {
                    Entity r = ColonySetup.SpawnVillager(em, $"Roupa{i}", o, Profession.Guard, (uint)(80 + i));
                    Villager who = em.GetComponentData<Villager>(r);
                    who.Face = Appearance.Make(i % 5, i % 10, outfits[i].style, outfits[i].beard, 0);
                    em.SetComponentData(r, who);
                    em.AddComponentData(r, outfits[i].worn);
                    poses.Add((r, o + new float3(20.5f + i % 6 * 3.2f, 0, 30.5f + i / 6 * 4f), math.PI / 2f, outfits[i].working, false, outfits[i].carry, Entity.Null));
                }
            }
            poses.Add((ColonySetup.SpawnVillager(em, "Carrega", o, Profession.Worker, 11u), o + new float3(20.5f, 0, 5.5f), 0f, false, false, (int)Item.Log, Entity.Null));
            poses.Add((ColonySetup.SpawnVillager(em, "Carrega2", o, Profession.Cook, 12u), o + new float3(23.5f, 0, 5.5f), 0f, false, false, (int)Item.Grain, Entity.Null));
            poses.Add((ColonySetup.SpawnVillager(em, "Dorme", o, Profession.Farmer, 13u), o + new float3(26.5f, 0, 5.5f), 0f, false, true, -1, Entity.Null));
            poses.Add((ColonySetup.SpawnVillager(em, "Parado", o, Profession.Weaver, 14u), o + new float3(29.5f, 0, 5.5f), 0f, false, false, -1, Entity.Null));
            poses.Add((ColonySetup.SpawnVillager(em, "Mascate", o, Profession.Worker, 15u, trader: true), o + new float3(32.5f, 0, 5.5f), 0f, false, false, -1, Entity.Null));
            var spots = new List<int3>();
            foreach (var (station, job) in new[] { (bench, Profession.Carpenter), (oven, Profession.Cook), (mill, Profession.Cook),
                (forge, Profession.Smith), (anvil, Profession.Smith), (masonBench, Profession.Mason) })
            {
                Workplaces.Spots(em, ref reader, station, spots);
                Assert.Greater(spots.Count, 0, "a free cell to work at the station from");
                int3 facing = Workplaces.Facing(em, station, spots[0]);
                float3 feet = VillagerBody.Centre(spots[0]);
                float3 d = (float3)facing + 0.5f - feet;
                poses.Add((ColonySetup.SpawnVillager(em, "Oficina", o, job, 21u), feet, math.atan2(d.x, d.z), true, false, -1, station));
            }
            var trainees = new Dictionary<Entity, Entity>();
            {
                // Practising at the training dummy, from a free cell beside it, facing it.
                Workplaces.Spots(em, ref reader, dummy, spots);
                Assert.Greater(spots.Count, 0, "a free cell beside the dummy");
                int3 facing = Workplaces.Facing(em, dummy, spots[0]);
                float3 feet = VillagerBody.Centre(spots[0]);
                float3 d = (float3)facing + 0.5f - feet;
                Entity trainee = ColonySetup.SpawnVillager(em, "Treino", o, Profession.Tanner, 32u);
                poses.Add((trainee, feet, math.atan2(d.x, d.z), true, false, -1, Entity.Null));
                trainees[trainee] = dummy;
            }
            // In bed and on the chair, at their use spots, as the game puts them there.
            var tasks = new Dictionary<Entity, VillagerTask>();
            foreach (var t in trainees)
                tasks[t.Key] = new VillagerTask { Kind = TaskKind.Train, Entity = t.Value, Target = em.GetComponentData<MechanicalPart>(t.Value).Anchor, Timer = 9999f };
            // O lugar de uso serve para qualquer um: os cinco cabelos com e sem barba, os chapéus dos ofícios,
            // o elmo e a galhada com a coroa de folhas, todos no mesmo ponto (aldeão com aldeão não conta).
            void Everyone(string name, float3 feet, float heading, VillagerTask task)
            {
                for (int k = 0; k < 10; k++) Stand(k, Profession.Worker, Appearance.Make(k % 5, k % 10, k % 5, k >= 5, 0), false);
                Profession[] hats = { Profession.Farmer, Profession.Cook, Profession.Smith, Profession.Archer, Profession.Trapper, Profession.Mason, Profession.Druid, Profession.FireMage };
                for (int k = 0; k < hats.Length; k++) Stand(10 + k, hats[k], Appearance.Make(k % 5, k % 10, hats[k] == Profession.Archer ? 0 : 1, true, 0), false); // o Arqueiro de cabelo curto: o comprido roça na aljava (PENDENCIAS)
                Stand(18, Profession.Guard, Appearance.Make(0, 1, 1, true, 0), true);
                Stand(19, Profession.Worker, Appearance.Make(1, 3, 1, true, 0), false);
                void Stand(int k, Profession job, uint face, bool helmet)
                {
                    Entity user = ColonySetup.SpawnVillager(em, $"{name}{k}", o, job, (uint)(60 + k));
                    Villager who = em.GetComponentData<Villager>(user);
                    who.Face = face;
                    em.SetComponentData(user, who);
                    if (helmet) em.AddComponentData(user, new Equipment { Helmet = true });
                    poses.Add((user, feet, heading, true, false, -1, Entity.Null)); // como no jogo: trabalhando (e o modelo fica de pé)
                    tasks[user] = task;
                }
            }
            {
                // Tirando água do poço, de uma célula livre ao lado dele (não dentro), virado para ele.
                Workplaces.Spots(em, ref reader, well, spots);
                Assert.Greater(spots.Count, 0, "a free cell beside the well");
                int3 facing = Workplaces.Facing(em, well, spots[0]);
                float3 feet = Workplaces.WellStandPoint(spots[0], facing); // onde o jogo o põe
                float3 d = (float3)facing + 0.5f - feet;
                Everyone("Poco", feet, math.atan2(d.x, d.z), new VillagerTask { Kind = TaskKind.WaterField, Step = 1, Block = 1, Extra = o + wellAt, Timer = 9999f });
            }
            {
                // Pegando a arma no suporte, de uma célula livre ao lado dele, virado para ele.
                Workplaces.Spots(em, ref reader, rack, spots);
                Assert.Greater(spots.Count, 0, "a free cell beside the rack");
                int3 facing = Workplaces.Facing(em, rack, spots[0]);
                float3 feet = Workplaces.RackStandPoint(spots[0], facing); // onde o jogo o põe
                float3 d = (float3)facing + 0.5f - feet;
                Everyone("Suporte", feet, math.atan2(d.x, d.z), new VillagerTask { Kind = TaskKind.Militia, Entity = rack, Target = em.GetComponentData<MechanicalPart>(rack).Anchor, Timer = 9999f });
            }
            foreach (var (piece, name, task, sleeping) in new[]
            {
                (bed, "NaCama", new VillagerTask { Kind = TaskKind.Sleep, Entity = bed, Step = 1, Timer = 9999f }, true),
                (chair, "Sentado", new VillagerTask { Kind = TaskKind.Eat, Entity = chair, Index = 1, Step = 2, Timer = 9999f }, false),
                (robeChair, "DruidaSentado", new VillagerTask { Kind = TaskKind.Eat, Entity = robeChair, Index = 1, Step = 2, Timer = 9999f }, false),
                (robeBed, "MagoNaCama", new VillagerTask { Kind = TaskKind.Sleep, Entity = robeBed, Step = 1, Timer = 9999f }, true),
            })
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(piece);
                PartCatalog.UseInWorld(part.Kind, part.Anchor, part.Orientation, out float3 point, out float heading, out _);
                Entity who = ColonySetup.SpawnVillager(em, name, o, piece == robeChair ? Profession.Druid : piece == robeBed ? Profession.FireMage : Profession.Farmer, 22u);
                poses.Add((who, point, heading, !sleeping, sleeping, -1, Entity.Null));
                tasks[who] = task;
            }
            {
                // Inside, at the window, opening and shutting it.
                MechanicalPart w = em.GetComponentData<MechanicalPart>(window);
                PartCatalog.WindowStand(w.Anchor, w.Orientation, out int3 stand, out float facing);
                Entity opener = ColonySetup.SpawnVillager(em, "Janela", o, Profession.Worker, 24u);
                poses.Add((opener, PartCatalog.WindowStandPoint(w.Anchor, w.Orientation), facing, true, false, -1, Entity.Null));
                tasks[opener] = new VillagerTask { Kind = TaskKind.Shutter, Entity = window, Step = 1, Timer = 9999f };
            }
            // Someone in each doorway as they pass through, down its middle column (the way the
            // paths take): one half of the wide door, and the lone door.
            poses.Add((ColonySetup.SpawnVillager(em, "Porta", o, Profession.Farmer, 25u), o + new float3(30.5f, 0f, 25.5f), 0f, false, false, -1, Entity.Null));
            poses.Add((ColonySetup.SpawnVillager(em, "Porta2", o, Profession.Cook, 26u), o + new float3(38.5f, 0f, 25.5f), 0f, false, false, -1, Entity.Null));
            // Arte H4: o Druida e o Mago nas mesmas portas (o manto e a galhada recolhidos ao passar).
            // Em cada porta, um aldeão comum com o mesmo rosto: a medida do quanto se encosta nela hoje.
            var doorway = new Dictionary<string, (string door, bool robed, int most)>();
            foreach (var (door, x) in new[] { ("simples", 30.5f), ("reforçada", 38.5f) })
            foreach (Profession job in new[] { Profession.Worker, Profession.Druid, Profession.FireMage })
            {
                Entity passer = ColonySetup.SpawnVillager(em, $"Porta{job}{x:0}", o, job, 45u);
                Villager who = em.GetComponentData<Villager>(passer);
                who.Face = Appearance.Make(1, 2, 0, false, 0);
                em.SetComponentData(passer, who);
                poses.Add((passer, o + new float3(x, 0f, 25.5f), 0f, false, false, -1, Entity.Null));
                doorway[$"villager#{passer.Index}"] = (door, job != Profession.Worker, 0);
            }
            // As roupas do lote 3 nas portas (os ombros recolhidos) e na cadeira.
            var clothes = new[] { new Equipment { Coat = true }, new Equipment { ScaleVest = true }, new Equipment { Suit = true }, new Equipment { Scales = true } };
            for (int i = 0; i < clothes.Length; i++)
            {
                Entity Dressed(string name)
                {
                    Entity e = ColonySetup.SpawnVillager(em, name + i, o, Profession.Worker, 46u);
                    Villager who = em.GetComponentData<Villager>(e);
                    who.Face = Appearance.Make(1, 2, 0, false, 0);
                    em.SetComponentData(e, who);
                    em.AddComponentData(e, clothes[i]);
                    return e;
                }
                foreach (var (door, x) in new[] { ("simples", 30.5f), ("reforçada", 38.5f) })
                {
                    Entity passer = Dressed("PortaRoupa");
                    poses.Add((passer, o + new float3(x, 0f, 25.5f), 0f, false, false, -1, Entity.Null));
                    doorway[$"villager#{passer.Index}"] = (door, true, 0);
                }
                MechanicalPart seat = em.GetComponentData<MechanicalPart>(chair);
                PartCatalog.UseInWorld(seat.Kind, seat.Anchor, seat.Orientation, out float3 point, out float heading, out _);
                Entity sitting = Dressed("SentadoRoupa");
                poses.Add((sitting, point, heading, true, false, -1, Entity.Null));
                tasks[sitting] = new VillagerTask { Kind = TaskKind.Eat, Entity = chair, Index = 1, Step = 2, Timer = 9999f };
            }
            {
                // E o Druida na assembleia (de pé, virado para o estandarte).
                Entity gatherer = ColonySetup.SpawnVillager(em, "Assembleia", o, Profession.Druid, 47u);
                poses.Add((gatherer, o + new float3(21.5f, 0f, 8.5f), 0f, false, false, -1, Entity.Null));
                tasks[gatherer] = new VillagerTask { Kind = TaskKind.Govern, Index = 1, Step = 1, Timer = 9999f };
            }
            {
                Entity eater = ColonySetup.SpawnVillager(em, "ComeEmPe", o, Profession.Worker, 23u);
                poses.Add((eater, o + new float3(35.5f, 0, 5.5f), 0f, true, false, -1, Entity.Null));
                tasks[eater] = new VillagerTask { Kind = TaskKind.Eat, Index = 0, Step = 2, Timer = 9999f };
            }
            {
                // A hauler pushing a wheelbarrow with logs in it.
                Entity hauler = ColonySetup.SpawnVillager(em, "Carrinho", o, Profession.Worker, 27u);
                em.SetComponentData(hauler, new HaulGear { Cart = true });
                poses.Add((hauler, o + new float3(38.5f, 0, 5.5f), 0f, false, false, (int)Item.Log, Entity.Null));
            }
            {
                // Free time: sat on the ground by the fire, stretching, and two chatting face to face.
                Entity sitter = ColonySetup.SpawnVillager(em, "Fogueira", o, Profession.Farmer, 28u);
                poses.Add((sitter, o + new float3(20.5f, 0, 17.5f), 0f, true, false, -1, Entity.Null)); // clear of the bed's foot
                tasks[sitter] = new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.Campfire, Timer = 9999f };
                Entity stretcher = ColonySetup.SpawnVillager(em, "Espreguica", o, Profession.Weaver, 29u);
                poses.Add((stretcher, o + new float3(23.5f, 0, 17.5f), 0f, true, false, -1, Entity.Null));
                tasks[stretcher] = new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.Stretch, Step = 1, Timer = 9999f };
                Entity talkerA = ColonySetup.SpawnVillager(em, "Conversa", o, Profession.Cook, 30u);
                Entity talkerB = ColonySetup.SpawnVillager(em, "Conversa2", o, Profession.Worker, 31u);
                poses.Add((talkerA, o + new float3(26.5f, 0, 17.5f), math.PI / 2f, true, false, -1, Entity.Null));
                poses.Add((talkerB, o + new float3(28.5f, 0, 17.5f), -math.PI / 2f, true, false, -1, Entity.Null));
                tasks[talkerA] = new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.Chat, Entity = talkerB, Timer = 9999f };
                tasks[talkerB] = new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.Chat, Entity = talkerA, Step = 1, Timer = 9999f };
                // EXTRA-3: brincando com o mascote (a pose provisória, sentado no chão diante dele).
                Entity player = ColonySetup.SpawnVillager(em, "Brinca", o, Profession.Worker, 33u);
                poses.Add((player, o + new float3(38.5f, 0, 17.5f), 0f, true, false, -1, Entity.Null));
                tasks[player] = new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.PetPlay, Timer = 9999f };
            }
            // Cheering for a level up: hops with the arms up, a fist pumped, again and again.
            Entity cheerer = ColonySetup.SpawnVillager(em, "Festa", o, Profession.Farmer, 32u);
            poses.Add((cheerer, o + new float3(32.5f, 0, 17.5f), 0f, false, false, -1, Entity.Null));
            float cheered = -99f;
            void Pose()
            {
                if (Time.time - cheered >= VillagerModel.CheerSeconds) { VillagerModel.Cheer(cheerer, Time.time); cheered = Time.time; }
                foreach (var p in poses)
                {
                    VillagerBody b = em.GetComponentData<VillagerBody>(p.v);
                    b.Position = p.at;
                    b.Heading = p.heading;
                    b.Working = p.working;
                    b.Sleeping = p.sleeping;
                    em.SetComponentData(p.v, b);
                    em.SetComponentData(p.v, tasks.TryGetValue(p.v, out VillagerTask given) ? given
                        : p.station != Entity.Null ? new VillagerTask { Kind = TaskKind.Craft, Entity = p.station, Timer = 9999f }
                        : new VillagerTask { Kind = TaskKind.Wander, Timer = 9999f });
                    if (em.HasComponent<Carrying>(p.v))
                        em.SetComponentData(p.v, new Carrying { Item = p.carry < 0 ? Item.Log : (Item)p.carry, Count = p.carry < 0 ? 0 : 1 });
                }
            }

            // O chapéu do prefeito (um por vila) em quem está no suporte, onde a folga é menor.
            foreach (var p in poses)
                if (em.GetComponentData<Villager>(p.v).Name.ToString() == "Suporte19") Mayors.Appoint(em, em.GetComponentData<Villager>(p.v).Id);

            ObjectArtRenderSystem.ShowWork = true;
            // Doors stand open: in the game they open as someone comes within reach (2.4 blocks),
            // before they reach the doorway, and the test has people standing in two doorways.
            ObjectArtRenderSystem.DoorsOpen = true;
            Time.captureFramerate = 15;
            for (int i = 0; i < 10; i++) { Pose(); yield return null; }

            // Six seconds of animation (more than a turn of the axles and several work strokes).
            const int frames = 90;
            var worst = new Dictionary<string, (int voxels, int frames, string where)>();
            var dumped = new StringBuilder();
            ClipProbe.Frame.Clear();
            ClipProbe.Recording = true;
            for (int f = 0; f < frames; f++)
            {
                ObjectArtRenderSystem.ForceFeed = 2.4f * f / (frames - 1);
                em.SetComponentData(window, new Hinged { Open = f / 30 % 2 == 0 }); // swinging open and shut

                Pose();
                yield return null; // the frame is drawn after this point; read it on the next
                ClipProbe.Dump(dumped, "vila " + f, Outfit);
                // What the scene sets up is checked; the village below (its own villagers,
                // the banner, ...) and two villagers standing in one another are not animation.
                List<ClipProbe.Hit> hits = ClipProbe.Overlaps(ClipProbe.Frame, (a, b) =>
                    a.Owner != "other" && b.Owner != "other"
                    && !(Kind(a.Owner) == "villager" && Kind(b.Owner) == "villager" && a.Owner != b.Owner));
                // Every object's art inside its own footprint (the blocks it holds on the grid), and
                // nothing inside the ground.
                foreach (ClipProbe.Instance inst in ClipProbe.Frame)
                {
                    if (inst.Owner == "other") continue;
                    Vector3 at0 = inst.Matrix.GetColumn(3);  // only this scene, not the village
                    if (at0.x < o.x - 8 || at0.x > o.x + 44 || at0.z < o.z - 8 || at0.z > o.z + 39) continue;
                    if (parts.TryGetValue(inst.Owner, out HashSet<Vector3Int> own) && !OnTheWall(inst.Path))
                    {
                        int n = ClipProbe.Outside(inst, own.Contains, out Vector3Int at);
                        if (n > 0) Note(worst, $"{Kind(inst.Owner)} {inst.Path} outside its blocks", n, $"{inst.Path} {at}");
                    }
                    VoxelReader ground = reader;
                    int g = ClipProbe.Outside(inst, c => !ground.IsSolid(new int3(c.x, c.y, c.z)), out Vector3Int gat);
                    if (g > 0) Note(worst, $"{Kind(inst.Owner)} {inst.Path} in the ground", g, $"{inst.Path} {gat}");
                }
                var touching = new Dictionary<string, int>();
                foreach (ClipProbe.Hit h in hits)
                {
                    bool same = h.OwnerA == h.OwnerB;
                    string passer = doorway.ContainsKey(h.OwnerA) ? h.OwnerA : doorway.ContainsKey(h.OwnerB) ? h.OwnerB : null;
                    if (passer != null && !same) touching[passer] = (touching.TryGetValue(passer, out int sum) ? sum : 0) + h.Voxels;
                    if (passer != null && !same && doorway[passer].robed && f % 10 == 0) Debug.Log($"[AnimationClip] {Who(passer)}: {h}");
                    if (same && h.Voxels <= Allowed(h.PathA, h.PathB)) continue;
                    if (!same && h.Voxels <= Touch(h)) continue;
                    string key = (string.CompareOrdinal(h.PathA, h.PathB) <= 0
                        ? $"{Kind(h.OwnerA)} {h.PathA}  x  {Kind(h.OwnerB)} {h.PathB}"
                        : $"{Kind(h.OwnerB)} {h.PathB}  x  {Kind(h.OwnerA)} {h.PathA}") + (same ? " (same thing)" : "");
                    worst.TryGetValue(key, out var w);
                    worst[key] = (Mathf.Max(w.voxels, h.Voxels), w.frames + 1, w.where ?? $"{h.WhereModel} {h.Where} ({Who(h.OwnerA)} / {Who(h.OwnerB)})");
                }
                foreach (var pair in touching)
                    if (pair.Value > doorway[pair.Key].most) doorway[pair.Key] = (doorway[pair.Key].door, doorway[pair.Key].robed, pair.Value);
                ClipProbe.Frame.Clear();
            }
            ClipProbe.Recording = false;
            SavePoses("poses-vila.txt", dumped);
            // Quem veste o manto não encosta na porta mais que o aldeão comum.
            foreach (var robed in doorway.Values)
            {
                if (!robed.robed) continue;
                foreach (var plain in doorway.Values)
                    if (!plain.robed && plain.door == robed.door)
                    {
                        Debug.Log($"[AnimationClip] porta {robed.door}: aldeão comum {plain.most} voxels, de manto {robed.most}");
                        Assert.LessOrEqual(robed.most, plain.most, $"o manto na porta {robed.door}");
                    }
            }

            var report = new StringBuilder();
            string Who(string owner)
            {
                if (!owner.StartsWith("villager#") || !int.TryParse(owner.Substring(9), out int index)) return owner;
                foreach (var p in poses)
                    if (p.v.Index == index) return $"{em.GetComponentData<Villager>(p.v).Name} at {p.at - (float3)o}";
                return owner;
            }
            foreach (var pair in worst)
                report.AppendLine($"{pair.Key}: up to {pair.Value.voxels} voxels, in {pair.Value.frames} of {frames} frames, e.g. {pair.Value.where}");
            Debug.Log("[AnimationClip]\n" + report);
            Assert.AreEqual(0, worst.Count, "voxel art clipping through itself:\n" + report);
        }
    }
}
