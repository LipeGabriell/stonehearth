using System.Collections.Generic;
using System.Diagnostics;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using L = Hearth.Voxels.Tests.LegacyCombat;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Quanto custa a fauna com a caça e as brigas de território ligadas, com 40 e com 100 aldeões: o mesmo quadro
    /// com elas desligadas é a medida de antes. Presas, duas matilhas caçando, um urso e um bando de orcs.
    /// </summary>
    public class FaunaPerformanceTests
    {
        [TestCase(40)]
        [TestCase(100)]
        public void ComACacaLigada(int aldeoes)
        {
            (double media, double p99) sem = Medir(aldeoes, false), com = Medir(aldeoes, true);
            UnityEngine.Debug.Log($"[Fauna] {aldeoes} aldeões, 12 presas, 10 lobos, 1 urso, 8 orcs: sem a caça, média {sem.media:0.000} ms, p99 {sem.p99:0.000}; com ela, média {com.media:0.000} ms, p99 {com.p99:0.000}");
            Assert.Less(com.media - sem.media, 0.5, "a caça e o território custam pouco por quadro");
        }

        static (double, double) Medir(int aldeoes, bool caca)
        {
            const float Dt = 1f / 60f;
            using var a = new ArenaDeCombate("Fauna", Dt);
            EntityManager em = a.Em;
            Entity colony = Colony.Ensure(em);
            a.Hora(2, 7f);
            var fauna = a.World.CreateSystemManaged<WildFaunaSystem>();
            var ataques = a.World.CreateSystemManaged<RaidSystem>();
            fauna.HuntsOn = caca;
            const int F = ArenaDeCombate.Floor;
            for (int i = 0; i < aldeoes; i++) a.Gente($"g{i}", new int3(16 + i % 16, F, 16 + i / 16), L.Person.Of(L.Trade.Worker));
            Entity Bicho(WildAnimalKind k, int3 at, int lair)
            {
                Entity e = WildFaunaSystem.Spawn(em, Regions.Of(at.xz), k, VillagerBody.Centre(at), 0f);
                WildAnimal w = em.GetComponentData<WildAnimal>(e);
                w.Marked = true;
                w.Lair = lair;
                w.Health = w.MaxHealth = 1e6f; // ninguém cai: a carga é a mesma do começo ao fim
                em.SetComponentData(e, w);
                return e;
            }
            var presas = new List<Entity>();
            for (int i = 0; i < 12; i++) presas.Add(Bicho(i % 3 == 0 ? WildAnimalKind.Deer : WildAnimalKind.Rabbit, new int3(34 + i, F, 26 + i % 5), 0));
            var tocas = new int[2];
            for (int t = 0; t < 2; t++)
            {
                tocas[t] = Lairs.Add(em, colony, WildAnimalKind.Wolf, new int3(30 + t * 14, F, 30), 5, a.Now);
                for (int i = 0; i < 5; i++) Bicho(WildAnimalKind.Wolf, new int3(30 + t * 12 + i, F, 24 + t), tocas[t]);
            }
            Bicho(WildAnimalKind.Bear, new int3(44, F, 20), 0);
            for (int i = 0; i < 8; i++)
            {
                Entity o = ataques.Spawn(new int3(38 + i, F, 18), RaiderKind.Raider);
                Raider r = em.GetComponentData<Raider>(o);
                r.Health = r.MaxHealth = 1e6f;
                em.SetComponentData(o, r);
            }
            var ms = new List<double>();
            for (int q = 0; q < 360; q++)
            {
                if (caca) for (int t = 0; t < 2; t++) if (!fauna.HuntOf(tocas[t], out _, out _)) fauna.Send(tocas[t], presas[t]);
                long antes = Stopwatch.GetTimestamp();
                fauna.Update();
                if (q >= 60) ms.Add((Stopwatch.GetTimestamp() - antes) * 1000.0 / Stopwatch.Frequency);
                WorldTime w = em.GetComponentData<WorldTime>(colony);
                w.Seconds += Dt * WorldTime.DefaultCalendarRate;
                em.SetComponentData(colony, w);
            }
            ms.Sort();
            double soma = 0;
            foreach (double m in ms) soma += m;
            return (soma / ms.Count, ms[ms.Count * 99 / 100]);
        }
    }
}
