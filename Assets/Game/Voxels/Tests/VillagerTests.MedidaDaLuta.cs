using System.Collections.Generic;
using System.Text;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// O custo de uma luta grande: 100 aldeões, 30 lutando contra 40 orcs. Usa só o que existe também na base, para a
    /// mesma medida rodar nos dois lados, uma depois da outra, e comparar com o mesmo peso no PC. Só roda pedida pelo nome.
    /// </summary>
    public partial class VillagerTests
    {
        [Test, Explicit("medida")]
        public void MedidaDaLuta_CemAldeoes_TrintaContraQuarenta()
        {
            RaidSystem ataques = RaidWorld(new int3(20, Floor, 24));
            Entity colony = Colony.Ensure(_em);
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = 1f / 30f, TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
            Defense.SetRules(_em, new DefenseRules { Difficulty = Difficulty.Normal, Stance = Stance.Aggressive });
            for (int i = 0; i < 70; i++) FeedAndRest(Villager(new int3(17 + i % 14 * 2, Floor, 17 + i / 14)));
            for (int i = 0; i < 30; i++) FeedAndRest(Villager(new int3(18 + i % 5 * 2, Floor, 18 + i / 5 * 2), i % 10 < 3 ? Profession.Archer : Profession.Guard));
            for (int i = 0; i < 40; i++)
            {
                Entity o = ataques.Spawn(new int3(34 + i % 7 * 2, Floor, 17 + i / 7 * 2), RaiderKind.Raider);
                Raider r = _em.GetComponentData<Raider>(o);
                r.Health = r.MaxHealth = 5000f; // a luta não acaba no meio da medida
                _em.SetComponentData(o, r);
            }
            // Na base não há separação de corpos: só mede se o sistema existir.
            System.Type corpos = typeof(RaidSystem).Assembly.GetType("Hearth.Fighting.BodySpaceSystem");
            var espaco = corpos != null ? (SystemBase)_world.GetOrCreateSystemManaged(corpos) : null;
            var tempos = new Dictionary<string, List<double>>();
            void Mede(string nome, System.Action faz)
            {
                long t = System.Diagnostics.Stopwatch.GetTimestamp();
                faz();
                if (!tempos.TryGetValue(nome, out var l)) tempos[nome] = l = new List<double>();
                l.Add((System.Diagnostics.Stopwatch.GetTimestamp() - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            }
            long buscas = 0;
            for (int i = 0; i < 700; i++)
            {
                if (i == 200) buscas = Nav.Searches;
                using (var q = _em.CreateEntityQuery(typeof(VillagerNeeds)))
                using (var todos = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity v in todos) _em.SetComponentData(v, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = 1f });
                WorldTime t = _em.GetComponentData<WorldTime>(colony);
                t.Seconds += WorldTime.DefaultCalendarRate / 30.0;
                _em.SetComponentData(colony, t);
                Mede("total", () =>
                {
                    Mede("aldeões", () => _villagers.Update());
                    Mede("orcs", () => ataques.Update());
                    if (espaco != null) Mede("corpos", () => espaco.Update());
                });
            }
            var s = new StringBuilder($"{(Nav.Searches - buscas) / 500.0:0.0} buscas de caminho por quadro; ");
            foreach (KeyValuePair<string, List<double>> p in tempos)
            {
                List<double> l = p.Value.GetRange(200, p.Value.Count - 200);
                double soma = 0;
                foreach (double d in l) soma += d;
                l.Sort();
                s.Append($"{p.Key}: mediana {l[l.Count / 2]:0.00}, média {soma / l.Count:0.00}, p95 {l[l.Count * 95 / 100]:0.00} ms; ");
            }
            UnityEngine.Debug.Log($"[medida] {(espaco != null ? "com corpos separados" : "base")}: {s}");
        }

        /// <summary>Quatro guardas contra cinco lobos, em três arrumações, na base e com os corpos separados: quem ganha não pode mudar por causa do espaço.</summary>
        [Test, Explicit("medida")]
        public void MedidaDaLuta_QuatroGuardasContraCincoLobos([Values(0, 1, 2)] int arrumacao)
        {
            Manha(12f);
            RaidSystem ataques = _world.GetExistingSystemManaged<RaidSystem>();
            for (int x = HallMin.x; x <= HallMax.x; x++)
            for (int z = HallMin.z; z <= HallMax.z; z++) VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - 1, z), BlockIds.Stone);
            Tick(2);
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = 1f / 15f, TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
            System.Type corpos = typeof(RaidSystem).Assembly.GetType("Hearth.Fighting.BodySpaceSystem");
            var espaco = corpos != null ? (SystemBase)_world.GetOrCreateSystemManaged(corpos) : null;
            var guardas = new List<Entity>();
            var lobos = new List<Entity>();
            for (int i = 0; i < 4; i++) { Entity v = Villager(new int3(24 + (arrumacao == 1 ? i % 2 * 2 : 0), Floor, 19 + (arrumacao == 2 ? 2 : 3) * i), Profession.Guard); FeedAndRest(v); guardas.Add(v); }
            for (int i = 0; i < 5; i++) lobos.Add(Bicho(WildAnimalKind.Wolf, new int3(33 + (arrumacao == 1 ? i % 2 * 2 : 0), Floor, 18 + (arrumacao == 2 ? 2 : 3) * i)));
            float perdida = 0f;
            var vida = new float[4];
            for (int i = 0; i < 4; i++) vida[i] = 1f;
            int k = 0, deTe = 5;
            for (; k < 15 * 60 && deTe > 0; k++)
            {
                foreach (Entity v in guardas) if (_em.Exists(v)) { VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v); n.Food = n.Energy = 1f; _em.SetComponentData(v, n); }
                Tick();
                ataques?.Update();
                _bichos.Update();
                espaco?.Update();
                for (int i = 0; i < 4; i++)
                {
                    float agora = _em.Exists(guardas[i]) ? _em.GetComponentData<VillagerNeeds>(guardas[i]).Health : 0f;
                    if (agora < vida[i]) perdida += vida[i] - agora;
                    vida[i] = agora;
                }
                deTe = 0;
                foreach (Entity l in lobos) if (_em.Exists(l) && _em.GetComponentData<WildAnimal>(l).Health > 0f) deTe++;
            }
            UnityEngine.Debug.Log($"[medida] matilha, arrumação {arrumacao}, {(espaco != null ? "com corpos separados" : "base")}: {k / 15f:0} s, {perdida:0.0} de 4 vidas perdidas, {deTe} lobos de pé");
        }
    }
}
