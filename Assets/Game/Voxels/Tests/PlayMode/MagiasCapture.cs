using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// EXTRA-13: cada magia no jogo de verdade, no palco e no ângulo da prévia aprovada, nos mesmos instantes,
    /// para pôr as duas lado a lado; e o custo com seis magias ao mesmo tempo (seção 6 da spec).
    /// </summary>
    public class MagiasCapture
    {
        RenderTexture _scene;
        GameObject _camera;
        EntityManager _em;
        int3 _o;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameBootstrap.AutoStartSeed = null;
            Time.captureFramerate = 0;
            if (_camera != null) Object.Destroy(_camera);
            if (_scene != null) _scene.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        IEnumerator Stage(float hour)
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "o jogo começou");
            _em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(_em);
            DevControls.SetHour(hour);
            WeatherSystem.Set(_em, WeatherKind.Clear, 72f);
            DebugBench.AfterSkyHook?.Invoke();
            _o = Object.FindAnyObjectByType<GameBootstrap>().Banner + new int3(0, 12, 26);
            // Dois chãos lado a lado: basalto para o Mago, grama para o Druida.
            for (int x = 0; x <= 40; x++)
            for (int z = 0; z <= 22; z++)
            {
                VoxelWorldBootstrap.RequestEdit(_em, _o + new int3(x, -1, z), x < 21 ? BlockIds.Stone : BlockIds.Grass);
                VoxelWorldBootstrap.RequestEdit(_em, _o + new int3(x, -2, z), BlockIds.Stone);
                for (int y = 0; y <= 9; y++) VoxelWorldBootstrap.RequestEdit(_em, _o + new int3(x, y, z), BlockIds.Air);
            }
            VoxelReader w = default;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                w = VoxelReader.Create(_em);
                if (w.IsSolid(_o + new int3(40, -1, 22)) && w.Block(_o + new int3(0, 9, 0)) == BlockIds.Air) break;
            }
            Assert.IsTrue(w.IsSolid(_o + new int3(40, -1, 22)), "o palco");
            Camera main = Camera.main;
            _scene = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGBHalf); // HDR, como na tela do jogo
            _camera = Object.Instantiate(main.gameObject);
            foreach (MonoBehaviour mb in _camera.GetComponents<MonoBehaviour>())
                if (!(mb is UnityEngine.Rendering.Universal.UniversalAdditionalCameraData)) mb.enabled = false;
            if (_camera.GetComponent<AudioListener>() != null) Object.Destroy(_camera.GetComponent<AudioListener>());
            Camera cam = _camera.GetComponent<Camera>();
            cam.targetTexture = _scene;
            cam.fieldOfView = 12f;
            main.enabled = false;
        }

        Entity Caster(bool mage, Vector3 at)
        {
            // Sem barba e de cabelo curto, como na prévia.
            uint look = 1;
            for (uint k = 1; k < 4000; k++) if (!VillagerLooks.Beard(k * 7919u) && VillagerLooks.HairStyle(k * 7919u) == 0) { look = k * 7919u; break; }
            Entity v = ColonySetup.SpawnVillager(_em, mage ? "Mago" : "Druida", _o, Profession.Worker, look);
            if (mage)
            {
                Hearth.Village.Villager who = _em.GetComponentData<Hearth.Village.Villager>(v);
                who.Profession = Profession.FireMage;
                who.Experience = TradeLevels.MasterAt;
                _em.SetComponentData(v, who);
                _em.AddComponentData(v, new FireMage { Brasa = 100f });
            }
            else Druids.Make(_em, v);
            VillagerBody b = _em.GetComponentData<VillagerBody>(v);
            b.Position = at;
            b.Heading = 0f;
            _em.SetComponentData(v, b);
            _em.SetComponentData(v, new VillagerTask());
            _em.SetComponentData(v, new PathState());
            return v;
        }

        /// <summary>O ângulo da prévia (59 graus de lado, 17 de cima), do lado do cajado: a prévia sai espelhada.</summary>
        void Aim(Vector3 focus, float tall)
        {
            Quaternion turn = Quaternion.Euler(17f, 180f - 59f, 0f);
            float distance = tall * 0.5f / Mathf.Tan(6f * Mathf.Deg2Rad);
            _camera.transform.SetPositionAndRotation(focus - turn * Vector3.forward * distance, turn);
        }

        IEnumerator Save(string name)
        {
            // Em modo batch o WaitForEndOfFrame não volta: a câmera já desenhou na textura quando o quadro seguinte começa.
            yield return null;
            RenderTexture before = RenderTexture.active;
            RenderTexture eight = RenderTexture.GetTemporary(_scene.width, _scene.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(_scene, eight);
            RenderTexture.active = eight;
            var image = new Texture2D(_scene.width, _scene.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, _scene.width, _scene.height), 0, 0);
            image.Apply();
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(eight);
            string dir = System.Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), image.EncodeToPNG());
            Object.Destroy(image);
        }

        /// <summary>Os mesmos instantes das folhas da prévia (de 5/12 em 5/12 de segundo, os oito do meio).</summary>
        static readonly float[] Moments = { 0.8f, 1.35f, 1.75f, 2.15f, 2.55f, 2.95f, 3.5f, 4.4f };

        int _mostParticles, _mostCubes, _mostLights;
        double _mostMs;

        IEnumerator Play(string slug, Spell spell, Entity caster, int3 cell, Entity target, System.Action strike, System.Action<float> each = null, float[] moments = null)
        {
            moments ??= Moments;
            float prep = Spells.Def(spell).Prep;
            SpellTraces.Begin(_em, caster, spell, cell, target, prep);
            float age = 0f;
            bool struck = false;
            int next = 0;
            _mostParticles = _mostCubes = _mostLights = 0;
            _mostMs = 0;
            const float dt = 1f / 60f;
            int most = (int)((prep + moments[moments.Length - 1] + 2f) * 60f);
            while (next < moments.Length)
            {
                Assert.Greater(most--, 0, $"{slug}: a cena não chegou ao instante {moments[next]} (idade {age:0.00} s)");
                SpellTraces.Tick(_em, dt);
                age += dt;
                if (!struck && age >= prep) { struck = true; SpellTraces.Strike(_em, caster); strike?.Invoke(); }
                float t = MagicRenderSystem.SceneTime(MagicRenderSystem.SceneOf(spell), age, prep, false);
                each?.Invoke(t);
                yield return null;
                _mostParticles = math.max(_mostParticles, MagicFx.Particles);
                _mostCubes = math.max(_mostCubes, MagicFx.Cubes);
                _mostLights = math.max(_mostLights, MagicFx.Lights);
                _mostMs = math.max(_mostMs, MagicRenderSystem.Milliseconds);
                if (t >= moments[next]) { yield return Save($"magia-{slug}-{next}"); next++; }
            }
            Debug.Log($"[magias] {slug}: {_mostParticles} partículas, {_mostCubes} cubos, {_mostLights} luzes, {_mostMs:0.00} ms no pior quadro");
            Assert.LessOrEqual(_mostParticles, MagicFx.MostParticles);
            Assert.LessOrEqual(_mostLights, MagicFx.MostLights);
            Assert.Greater(_mostCubes, 0, slug + ": as formas");
            for (int i = 0; i < 300; i++) { SpellTraces.Tick(_em, dt); if (i > 260) yield return null; }
        }

        Vector3 At(float x, float z) => new Vector3(_o.x + x, _o.y, _o.z + z);
        int3 Cell(Vector3 p) => (int3)math.floor((float3)p + new float3(0f, 0.05f, 0f));

        /// <summary>Só a bola de fogo: a rodada curta, para conferir a captura antes das outras.</summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator Uma() => Scenes(ballOnly: true);

        [UnityTest, Timeout(600000)]
        public IEnumerator Nove() => Scenes(ballOnly: false);

        IEnumerator Scenes(bool ballOnly)
        {
            yield return Stage(22f);
            Time.captureFramerate = 60;
            for (int i = 0; i < 60; i++) yield return null;

            // ---------------- o Mago, no basalto
            Vector3 at = At(8.5f, 4.5f);
            Entity mage = Caster(true, at);
            Vector3 there = At(8.5f, 12.2f);
            Aim(at + new Vector3(0f, 1.4f, 3.6f), 8.6f);
            Entity orc = _em.CreateEntity(typeof(Raider));
            _em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = there, Heading = math.PI, Health = 60f, MaxHealth = 60f });
            yield return Play("bola-de-fogo", Spell.Fireball, mage, Cell(there), orc, null);
            if (ballOnly) yield break;
            yield return Play("lanca-de-fogo", Spell.FireLance, mage, Cell(there), orc, null);
            _em.DestroyEntity(orc);
            for (int i = 0; i < 60; i++) yield return null;

            Vector3 mid = At(8.5f, 10.9f);
            yield return Play("muro-de-chamas", Spell.FireWall, mage, Cell(mid), Entity.Null, null);

            // A lava num raio de 3, rente ao chão; ao esfriar, basalto.
            Assert.IsTrue(Lava.TryState(_em, out LavaState lava), "a simulação da lava");
            int3 pool = Cell(At(8.5f, 11.5f)) - new int3(0, 1, 0);
            var cells = new List<int3>();
            for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++)
                if (x * x + z * z <= 10) cells.Add(pool + new int3(x, 0, z));
            foreach (int3 c in cells)
            {
                VoxelWorldBootstrap.RequestEdit(_em, c, BlockIds.Air);
                lava.Cells[c] = new LavaCell { Amount = LavaRules.Max };
                lava.Changed.Add(VoxelMath.WorldToSubchunk(c, new int3(16)));
            }
            for (int i = 0; i < 90; i++) yield return null;
            yield return Play("esfriar-a-lava", Spell.CoolLava, mage, pool, Entity.Null, () =>
            {
                foreach (int3 c in cells)
                {
                    lava.Cells.Remove(c);
                    lava.Changed.Add(VoxelMath.WorldToSubchunk(c, new int3(16)));
                    VoxelWorldBootstrap.RequestEdit(_em, c, BlockIds.Basalt);
                }
            });
            foreach (int3 c in cells) VoxelWorldBootstrap.RequestEdit(_em, c, BlockIds.Stone);
            for (int i = 0; i < 30; i++) yield return null;
            Aim(at + new Vector3(0f, 1.9f, 3.6f), 9.6f);
            yield return Play("chamar-a-lava", Spell.CallLava, mage, Cell(At(8.5f, 11f)), Entity.Null, null);

            // O dragão acordado diante dele.
            DragonData d = Dragon.State(_em), was = d;
            d.Set = d.Seen = true;
            d.State = DragonState.Awake;
            d.Health = DragonRules.Health;
            d.Fury = false;
            d.Position = At(8.5f, 16.5f);
            d.Heading = math.PI;
            Dragon.Save(_em, d);
            Aim(at + new Vector3(0f, 2.4f, 5.2f), 13f);
            yield return Play("acalmar-o-dragao", Spell.CalmDragon, mage, Cell(at), Entity.Null, null);
            Dragon.Save(_em, was);

            // ---------------- o Druida, na grama
            Vector3 home = At(31.5f, 4.5f);
            Entity druid = Caster(false, home);
            Aim(home + new Vector3(0f, 1.4f, 3.4f), 8f);
            int3 min = Cell(At(29f, 9f)) - new int3(0, 1, 0);
            for (int x = 0; x < 5; x++) for (int z = 0; z < 5; z++) VoxelWorldBootstrap.RequestEdit(_em, min + new int3(x, 0, z), BlockIds.Farmland);
            Entity field = _em.CreateEntity(typeof(Field), typeof(FieldCell));
            _em.SetComponentData(field, new Field { Min = min, Size = new int2(5, 5), Crop = Crop.Wheat });
            for (int i = 0; i < 25; i++)
            {
                int x = i % 5, z = i / 5;
                bool inside = x >= 1 && x <= 3 && z >= 1 && z <= 3;
                _em.GetBuffer<FieldCell>(field).Add(new FieldCell { Stage = inside ? CropStage.Growing : CropStage.Outside, Growth = 0.66f });
            }
            for (int i = 0; i < 30; i++) yield return null;
            yield return Play("fazer-crescer", Spell.Grow, druid, min + new int3(2, 1, 2), field, () => Druids.GrowField(_em, field));
            _em.DestroyEntity(field);
            for (int x = 0; x < 5; x++) for (int z = 0; z < 5; z++) VoxelWorldBootstrap.RequestEdit(_em, min + new int3(x, 0, z), BlockIds.Grass);
            for (int i = 0; i < 30; i++) yield return null;

            // O lobo escolhido para domar: acalmado, chega perto e senta.
            Entity wolf = _em.CreateEntity(typeof(WildAnimal));
            Vector3 lair = At(31.5f, 9.9f);
            _em.SetComponentData(wolf, new WildAnimal { Kind = WildAnimalKind.Wolf, State = WildAnimalState.Hunt, Position = lair, Den = lair, WanderTarget = lair, Heading = math.PI, Health = 20f, MaxHealth = 20f, Taming = true, NextDecision = double.MaxValue });
            Aim(home + new Vector3(0f, 1.3f, 2.4f), 6.3f);
            yield return Play("acalmar-fera", Spell.Calm, druid, Cell(lair), wolf, () =>
            {
                double now = _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds;
                Druids.Calm(_em, wolf, now, home);
                Assert.AreEqual(3.8f, math.distance(_em.GetComponentData<WildAnimal>(wolf).CalmAt, (float3)home), 0.01f, "chega perto de quem o acalmou");
            }, t =>
            {
                // A fauna está parada com a vila: aqui ele anda no passo dela até onde a regra mandou, com o relógio correndo.
                Entity clockNow = Colony.Ensure(_em);
                WorldTime world = _em.GetComponentData<WorldTime>(clockNow);
                world.Seconds += Hearth.Fighting.CombatClock.Rate(_em) / 60.0;
                _em.SetComponentData(clockNow, world);
                WildAnimal a = _em.GetComponentData<WildAnimal>(wolf);
                float3 left = a.CalmAt - a.Position;
                a.Moving = t > 1.93f && math.length(left) > 0.05f;
                if (a.Moving) { a.Position += math.normalize(left) * math.min(math.length(left), 1.6f / 60f); a.Stride += 13f / 60f; }
                _em.SetComponentData(wolf, a);
            });
            _em.DestroyEntity(wolf);

            // O que não vai ser domado: investe, para, abaixa a cabeça, vira e sai.
            wolf = _em.CreateEntity(typeof(WildAnimal));
            Vector3 from = At(31.2f, 12.5f), stop = At(31.2f, 9.8f);
            _em.SetComponentData(wolf, new WildAnimal { Kind = WildAnimalKind.Wolf, State = WildAnimalState.Hunt, Position = from, Heading = math.PI, Health = 20f, MaxHealth = 20f, NextDecision = double.MaxValue });
            Entity clock = Colony.Ensure(_em);
            yield return Play("acalmar-fera-vai-embora", Spell.Calm, druid, Cell(from), wolf, () => Druids.Calm(_em, wolf, _em.GetComponentData<WorldTime>(clock).Seconds, home), t =>
            {
                WorldTime now = _em.GetComponentData<WorldTime>(clock);
                now.Seconds += 1.0 / 60.0;
                _em.SetComponentData(clock, now);
                // Os mesmos passos da regra (WildFauna): parado, a meia-volta, a saída.
                WildAnimal a = _em.GetComponentData<WildAnimal>(wolf);
                float since = t - 1.93f, left = math.distance(a.Position, (float3)stop);
                a.Moving = since < 0f ? left > 0.05f : since >= ForestRules.CalmLeaveAt;
                if (since >= ForestRules.CalmTurnAt && since < ForestRules.CalmLeaveAt) a.Heading += math.PI / (ForestRules.CalmLeaveAt - ForestRules.CalmTurnAt) / 60f;
                if (a.Moving) { a.Position.z += since < 0f ? -math.min(left, 3f / 60f) : 1.3f / 60f; a.Stride += (since < 0f ? 15f : 6.5f) / 60f; }
                _em.SetComponentData(wolf, a);
            });
            _em.DestroyEntity(wolf);

            Aim(home + new Vector3(0f, 1.6f, 4.6f), 11f);
            yield return Play("curar-a-terra", Spell.HealLand, druid, Cell(At(31.5f, 11.5f)), Entity.Null, null);

            // De dia, a cor não pode estourar.
            DevControls.SetHour(12f);
            for (int i = 0; i < 60; i++) yield return null;
            Aim(at + new Vector3(0f, 1.9f, 3.6f), 9.6f);
            yield return Play("chamar-a-lava-dia", Spell.CallLava, mage, Cell(At(8.5f, 11f)), Entity.Null, null);
        }

        /// <summary>EXTRA-13, lote 2: a Lança num bando em linha e o Passo de brasa.</summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator LancaEPasso()
        {
            yield return Stage(22f);
            Time.captureFramerate = 60;
            for (int i = 0; i < 60; i++) yield return null;
            Vector3 at = At(8.5f, 4.5f), there = At(8.5f, 12.2f);
            Entity mage = Caster(true, at);
            Aim(at + new Vector3(0f, 1.4f, 3.6f), 8.6f);
            Entity orc = _em.CreateEntity(typeof(Raider));
            _em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = there, Heading = math.PI, Health = 60f, MaxHealth = 60f });
            yield return Play("lanca-de-fogo", Spell.FireLance, mage, Cell(there), orc, () => FireSpells.Lance(_em, mage, at, Cell(there)));
            Assert.AreEqual(60f - SpellTargets.Power * FireSpells.LanceWeight, _em.GetComponentData<Raider>(orc).Health, 1e-3f);
            _em.DestroyEntity(orc);
            Vector3 to = At(8.5f, 10.9f);
            yield return Play("passo-de-brasa", Spell.EmberStep, mage, Cell(to), Entity.Null, () => FireSpells.Step(_em, mage, Cell(to)));
            Assert.Less(math.distance(_em.GetComponentData<VillagerBody>(mage).Position, (float3)to), 0.8f, "do outro lado");
        }

        /// <summary>EXTRA-13, lote 3: Raízes, Revoada, Pele de carvalho e Espinheiros, com o fim de cada uma.</summary>
        [UnityTest, Timeout(480000)]
        public IEnumerator Bosque()
        {
            yield return Stage(22f);
            Time.captureFramerate = 60;
            for (int i = 0; i < 60; i++) yield return null;
            Vector3 home = At(31.5f, 4.5f), there = At(31.5f, 11.2f);
            Entity druid = Caster(false, home), clock = Colony.Ensure(_em);
            double Now() => _em.GetComponentData<WorldTime>(clock).Seconds;
            void Pass(float t)
            {
                WorldTime now = _em.GetComponentData<WorldTime>(clock);
                now.Seconds += Hearth.Fighting.CombatClock.Rate(_em) / 60.0;
                _em.SetComponentData(clock, now);
            }
            Entity orc = _em.CreateEntity(typeof(Raider));
            _em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = there, Heading = math.PI, Health = 600f, MaxHealth = 600f });
            Aim(home + new Vector3(0f, 1.4f, 3.6f), 8.6f);
            yield return Play("raizes-aprisionadoras", Spell.Roots, druid, Cell(there), orc, () => DruidSpells.Cast(_em, druid, Spell.Roots, orc, Cell(there), there, Now()), Pass,
                new[] { 1.35f, 1.75f, 2.15f, 2.55f, 2.95f, 4.4f, 6.6f, 7.1f });
            DruidSpells.Clear(_em);
            Aim(home + new Vector3(0f, 1.9f, 3.6f), 9.6f);
            yield return Play("revoada", Spell.Flock, druid, Cell(there), orc, () => DruidSpells.Cast(_em, druid, Spell.Flock, orc, Cell(there), there, Now()), Pass,
                new[] { 0.8f, 1.35f, 1.75f, 2.15f, 2.95f, 5f, 7.2f, 7.6f });
            DruidSpells.Clear(_em);
            _em.DestroyEntity(orc);

            Entity friend = ColonySetup.SpawnVillager(_em, "Amigo", _o, Profession.Worker, 7919u);
            VillagerBody b = _em.GetComponentData<VillagerBody>(friend);
            b.Position = there;
            b.Heading = math.PI + 1.1f;
            _em.SetComponentData(friend, b);
            _em.SetComponentData(friend, new VillagerTask());
            _em.SetComponentData(friend, new PathState());
            Aim(home + new Vector3(0f, 1.4f, 3.6f), 8.6f);
            yield return Play("pele-de-carvalho", Spell.OakSkin, druid, Cell(there), friend, () => DruidSpells.Cast(_em, druid, Spell.OakSkin, friend, default, there, Now()), Pass,
                new[] { 0.8f, 1.35f, 1.75f, 2.15f, 2.55f, 2.95f, 3.5f, 4.4f });
            _em.RemoveComponent<OakSkin>(friend); // o fim: a casca racha
            yield return Ending("pele-de-carvalho-fim", new[] { 0.2f, 0.45f, 0.7f, 1f });
            _em.DestroyEntity(friend);

            yield return Play("espinheiros", Spell.Thorns, druid, Cell(there), Entity.Null, () => DruidSpells.Cast(_em, druid, Spell.Thorns, Entity.Null, Cell(there), there, Now()), Pass,
                new[] { 0.8f, 1.35f, 1.75f, 2.15f, 2.55f, 2.95f, 3.5f, 4.4f });
            DruidSpells.Clear(_em);
            yield return Ending("espinheiros-fim", new[] { 0.3f, 0.9f, 1.3f, 1.8f });
        }

        /// <summary>EXTRA-13, lotes 4 e 5: Égide (três tiros), Coração da forja, Alcateia e Tempestade.</summary>
        [UnityTest, Timeout(480000)]
        public IEnumerator Fortes()
        {
            yield return Stage(22f);
            Time.captureFramerate = 60;
            for (int i = 0; i < 60; i++) yield return null;
            Entity clock = Colony.Ensure(_em);
            double Now() => _em.GetComponentData<WorldTime>(clock).Seconds;
            void Pass(float t)
            {
                WorldTime now = _em.GetComponentData<WorldTime>(clock);
                now.Seconds += Hearth.Fighting.CombatClock.Rate(_em) / 60.0;
                _em.SetComponentData(clock, now);
            }
            Vector3 at = At(8.5f, 4.5f), there = At(8.5f, 12.2f);
            Entity mage = Caster(true, at);
            Aim(at + new Vector3(0f, 1.4f, 2.6f), 7.6f);
            Entity orc = _em.CreateEntity(typeof(Raider));
            _em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = there, Heading = math.PI, Health = 600f, MaxHealth = 600f });
            int shots = 0;
            yield return Play("egide-de-cinzas", Spell.AshAegis, mage, Cell(at), mage, () => FireSpells.Aegis(_em, mage, Now()), t =>
            {
                Pass(t);
                if (shots < 3 && t > 1.69f + 0.87f * shots) { shots++; FireSpells.AegisStops(_em, at, false); }
                if (shots == 3 && _em.HasComponent<AshAegis>(mage)) _em.RemoveComponent<AshAegis>(mage);
            }, new[] { 0.8f, 1.35f, 1.6f, 1.9f, 2.3f, 2.8f, 3.6f, 3.9f });
            _em.DestroyEntity(orc);

            Hearth.Voxels.Mechanics.MechanicsApi.TryPlace(_em, Hearth.Voxels.Mechanics.PartKind.Forge, Cell(At(8.5f, 10f)), 0, out Entity forge, built: true, check: false);
            for (int i = 0; i < 60; i++) yield return null;
            Aim(at + new Vector3(0f, 1.9f, 3f), 9f);
            yield return Play("coracao-da-forja", Spell.ForgeHeart, mage, Cell(At(8.5f, 10f)), Entity.Null, () => FireSpells.Heart(_em, Cell(At(8.5f, 10f)), Now()), Pass,
                new[] { 0.8f, 1.35f, 1.75f, 2.15f, 2.95f, 3.5f, 4.4f, 6f });

            Vector3 home = At(31.5f, 4.5f);
            Entity druid = Caster(false, home);
            orc = _em.CreateEntity(typeof(Raider));
            _em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = At(31.5f, 14.5f), Heading = math.PI, Health = 600f, MaxHealth = 600f });
            Aim(home + new Vector3(0f, 1.4f, 4.4f), 9.6f);
            using var wolves = _em.CreateEntityQuery(typeof(SpiritWolf));
            yield return Play("chamado-da-alcateia", Spell.SpiritPack, druid, Cell(At(31.5f, 7.5f)), Entity.Null, () => WildSpells.Pack(_em, druid, Cell(At(31.5f, 7.5f)), Now()), t =>
            {
                Pass(t);
                if (!wolves.IsEmpty) WildSpells.Prowl(_em, wolves, 1f / 60f, Now());
            }, new[] { 1.35f, 1.85f, 2.15f, 2.55f, 2.95f, 3.5f, 4.4f, 5f });
            DruidSpells.Clear(_em);

            using var clouds = _em.CreateEntityQuery(typeof(StormCloud));
            Aim(home + new Vector3(0f, 4.2f, 5f), 19f);
            yield return Play("tempestade", Spell.Tempest, druid, Cell(At(31.5f, 11.5f)), Entity.Null, () => WildSpells.Storm(_em, druid, At(31.5f, 11.5f), Now()), t =>
            {
                Pass(t);
                if (!clouds.IsEmpty) WildSpells.Rain(_em, clouds, Now());
            }, new[] { 0.8f, 1.35f, 1.8f, 2.3f, 2.63f, 2.8f, 4.2f, 5.7f });
            DruidSpells.Clear(_em);
            yield return Ending("tempestade-fim", new[] { 0.3f, 0.7f, 1f, 1.4f });
            Assert.IsTrue(_em.Exists(forge));
        }

        /// <summary>EXTRA-13, lote 4: o Voo da Fênix, da canalização à cura onde ela se desfaz.</summary>
        [UnityTest, Timeout(480000)]
        public IEnumerator Fenix()
        {
            yield return Stage(22f);
            Time.captureFramerate = 60;
            for (int i = 0; i < 60; i++) yield return null;
            Entity clock = Colony.Ensure(_em);
            void Pass(float t)
            {
                WorldTime now = _em.GetComponentData<WorldTime>(clock);
                now.Seconds += Hearth.Fighting.CombatClock.Rate(_em) / 60.0;
                _em.SetComponentData(clock, now);
            }
            Vector3 at = At(31.5f, 4.5f), there = At(31.5f, 14.5f), rest = At(26.5f, 8.5f);
            Entity mage = Caster(true, at);
            for (int i = 0; i < 3; i++)
            {
                Entity orc = _em.CreateEntity(typeof(Raider));
                _em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = At(30.5f + i, 12f + 2f * i), Heading = math.PI, Health = 600f, MaxHealth = 600f });
            }
            FireSpells.SetRest(_em, mage, Cell(rest));
            Aim(at + new Vector3(0f, 4.2f, 5f), 17f);
            yield return Play("voo-da-fenix", Spell.Phoenix, mage, Cell(there), Entity.Null, () => FireSpells.Phoenix(_em, mage, at, Cell(there), _em.GetComponentData<WorldTime>(clock).Seconds), Pass,
                new[] { 1.4f, 2.6f, 3.0f, 3.3f, 4.2f, 4.7f, 5.0f, 5.3f, 5.8f, 7.0f, 7.9f, 8.6f, 9.2f, 10.2f, 11.5f });
        }

        IEnumerator Ending(string slug, float[] moments)
        {
            int next = 0;
            for (int f = 1; next < moments.Length && f < 600; f++)
            {
                yield return null;
                if (f / 60f >= moments[next]) { yield return Save($"magia-{slug}-{next}"); next++; }
            }
        }

        /// <summary>As poses aprovadas, no corpo do jogo (cabelo, barba, coroa e cajado): o que entra no quê.</summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator Poses()
        {
            yield return Stage(12f);
            var worst = new SortedDictionary<string, (int Voxels, int Frames, string Where)>();
            Entity mage = Caster(true, At(5.5f, 5.5f)), druid = Caster(false, At(30.5f, 5.5f));
            for (int i = 0; i < 10; i++) yield return null;
            ClipProbe.Recording = true;
            const int frames = 75;
            foreach (MagicScene scene in System.Enum.GetValues(typeof(MagicScene)))
                for (int f = 0; f < frames; f++)
                {
                    float t = f / 15f;
                    Entity who = scene <= MagicScene.HealLand ? druid : mage;
                    SpellPose pose = SpellPoses.Of(scene, t);
                    pose.Id = int.MaxValue;
                    SpellPoses.Clear();
                    SpellPoses.Set(who, pose);
                    ClipProbe.Frame.Clear();
                    VillagerModel.Draw(_em, who, t, false);
                    foreach (ClipProbe.Hit h in ClipProbe.Overlaps(ClipProbe.Frame, (a, b) => a.Owner == b.Owner))
                    {
                        string key = $"{scene}: {h.PathA} x {h.PathB}";
                        worst.TryGetValue(key, out var was);
                        worst[key] = (math.max(was.Voxels, h.Voxels), was.Frames + 1, h.Voxels >= was.Voxels ? $"t={t:0.00}" : was.Where);
                    }
                }
            ClipProbe.Recording = false;
            ClipProbe.Frame.Clear();
            var report = new System.Text.StringBuilder("[magias] poses, voxel dentro de voxel:\n");
            foreach (var pair in worst) report.AppendLine($"{pair.Key}: até {pair.Value.Voxels} voxels, em {pair.Value.Frames} de {frames} quadros, {pair.Value.Where}");
            Debug.Log(report);
        }

        /// <summary>Seis magias visíveis ao mesmo tempo, na vila de noite: o teto de partículas, o de luzes e o custo.</summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator SeisAoMesmoTempo()
        {
            yield return Stage(22f);
            var casters = new List<Entity>();
            for (int i = 0; i < 8; i++) casters.Add(Caster(true, At(3.5f + (i % 4) * 9f, 2.5f + i / 4 * 10f)));
            _camera.GetComponent<Camera>().fieldOfView = 40f;
            Quaternion turn = Quaternion.Euler(45f, 30f, 0f);
            _camera.transform.SetPositionAndRotation(At(18f, 10f) - turn * Vector3.forward * 38f, turn);
            for (int i = 0; i < 90; i++) yield return null;
            double Frame() => Time.unscaledDeltaTime * 1000.0;
            var quiet = new List<double>();
            for (int i = 0; i < 120; i++) { yield return null; quiet.Add(Frame()); }

            Spell[] all = { Spell.CallLava, Spell.FireWall, Spell.Fireball, Spell.CalmDragon, Spell.CallLava, Spell.FireWall, Spell.CallLava, Spell.CallLava };
            var ms = new List<double>();
            var frames = new List<double>();
            int particles = 0, cubes = 0, lights = 0, scenes = 0;
            for (int round = 0; round < 2; round++)
            {
                int count = round == 0 ? 6 : 8; // e duas a mais, para ver a queda das camadas extras
                for (int i = 0; i < count; i++)
                    SpellTraces.Begin(_em, casters[i], all[i], Cell((Vector3)_em.GetComponentData<VillagerBody>(casters[i]).Position + new Vector3(0f, 0f, 6f)), Entity.Null, 1f);
                float age = 0f;
                bool struck = false;
                float limit = Time.realtimeSinceStartup + 40f;
                while (age < 5.2f)
                {
                    Assert.Less(Time.realtimeSinceStartup, limit, $"seis magias: a cena parou na idade {age:0.00} s");
                    float dt = Time.deltaTime;
                    SpellTraces.Tick(_em, dt);
                    age += dt;
                    if (!struck && age >= 1f) { struck = true; for (int i = 0; i < count; i++) SpellTraces.Strike(_em, casters[i]); }
                    yield return null;
                    particles = math.max(particles, MagicFx.Particles);
                    cubes = math.max(cubes, MagicFx.Cubes);
                    lights = math.max(lights, MagicFx.Lights);
                    scenes = math.max(scenes, MagicRenderSystem.Scenes);
                    if (round == 0 && age > 1f && age < 4.5f) { ms.Add(MagicRenderSystem.Milliseconds); frames.Add(Frame()); }
                }
                if (round == 0) yield return Save("magias-seis");
                SpellTraces.All(_em).Clear();
                for (int i = 0; i < 60; i++) yield return null;
            }
            double Median(List<double> l) { l.Sort(); return l[l.Count / 2]; }
            double P95(List<double> l) { l.Sort(); return l[(int)(l.Count * 0.95)]; }
            string report = $"[magias] seis ao mesmo tempo: {Median(ms):0.00} ms (mediana) e {P95(ms):0.00} ms (95%) no sistema das magias; quadro {Median(quiet):0.00} -> {Median(frames):0.00} ms; até {particles} partículas, {cubes} cubos, {lights} luzes, {scenes} cenas";
            Debug.Log(report);
            Assert.LessOrEqual(particles, MagicFx.MostParticles, report);
            Assert.LessOrEqual(lights, MagicFx.MostLights, report);
            Assert.AreEqual(8, scenes);
            Assert.Less(Median(ms), 1.0, report);
        }
    }
}
