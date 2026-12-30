using Hearth.Fighting;
using Hearth.Sheets;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>BASE-5: ninguém dentro de ninguém. A conta do espaço, sem vila: só corpos num chão plano.</summary>
    public class CorposTests
    {
        [OneTimeSetUp] public void Fichas() => Assert.IsTrue(SheetLibrary.EnsureLoaded(), SheetLibrary.LastReport?.Text());

        /// <summary>A menor folga entre dois corpos que lutam (negativa: um dentro do outro).</summary>
        internal static float Menor(BodySpaceSystem s) => Menor(s, out _);

        internal static float Menor(BodySpaceSystem s, out string quem)
        {
            NativeArray<SpaceBody>.ReadOnly b = s.Bodies;
            float menor = float.MaxValue;
            quem = "";
            for (int i = 0; i < b.Length; i++)
                for (int j = i + 1; j < b.Length; j++)
                {
                    SpaceBody p = b[i], q = b[j];
                    if (math.abs(p.At.y - q.At.y) > BodySpace.Tall || (p.Village && q.Village && !(p.Fights && q.Fights)) || (p.Loose && q.Loose)) continue;
                    float f = CombatBodies.Gap(p.At.xz, p.Heading, p.Shape, q.At.xz, q.Heading, q.Shape);
                    if (f < menor) { menor = f; quem = $"{p.Kind} {p.Id} em {p.At} rumo {p.Heading:0.0} e {q.Kind} {q.Id} em {q.At} rumo {q.Heading:0.0}"; }
                }
            return menor;
        }

        static readonly BodyShape Pessoa = BodyShape.Of(0.76f, 0f, 1.18f), Lobo = BodyShape.Of(0.5f, 1.55f, 0f);

        [Test]
        public void AFolga_ContaALarguraDeQuemAndaEmPe_EOComprimentoDoBicho()
        {
            // De frente um para o outro: a espessura. Lado a lado: as mãos.
            Assert.AreEqual(0f, CombatBodies.Gap(new float2(0f, 0f), 0f, Pessoa, new float2(0f, 1.52f), math.PI, Pessoa), 1e-4f);
            Assert.AreEqual(0f, CombatBodies.Gap(new float2(0f, 0f), 0f, Pessoa, new float2(2.36f, 0f), 0f, Pessoa), 1e-4f);
            // O focinho do lobo no peito da pessoa; e a pessoa no flanco dele.
            Assert.AreEqual(0f, CombatBodies.Gap(new float2(0f, 0f), 0f, Lobo, new float2(0f, 1.55f + 0.76f), math.PI, Pessoa), 1e-4f);
            Assert.AreEqual(0f, CombatBodies.Gap(new float2(0f, 0f), 0f, Lobo, new float2(0.5f + 0.76f, 0f), math.PI / 2f, Pessoa), 1e-4f);
            Assert.Less(CombatBodies.Gap(new float2(0f, 0f), 0f, Lobo, new float2(0.1f, 0.5f), 1f, Pessoa), -1f, "um dentro do outro");
            // Encostar pela conta do lugar dá folga zero, de qualquer lado.
            for (int k = 0; k < 16; k++)
            {
                float a = k * math.PI / 8f + 0.1f;
                var u = new float2(math.sin(a), math.cos(a));
                float r = CombatBodies.Contact(Pessoa, Lobo, 0.7f, u);
                Assert.AreEqual(0f, CombatBodies.Gap(u * r, a + math.PI, new BodyShape { Radius = Pessoa.Radius }, default, 0.7f, Lobo), 0.02f, $"ângulo {k}");
            }
            // Um golpe entre dois que andam em pé conta de meio a meio, como sempre; no bicho, até o focinho.
            Assert.AreEqual(1.5f, CombatBodies.Reach(new float3(0f, 0f, 1.5f), float3.zero, 0f, Pessoa), 1e-5f);
            Assert.AreEqual(2.31f - 1.05f, CombatBodies.Reach(new float3(0f, 0f, 2.31f), float3.zero, 0f, Lobo), 1e-4f);
        }

        [Test]
        public void QuarentaAmontoados_SeSeparamSemSaltar([Values(1u, 2u, 3u)] uint semente)
        {
            const float Dt = 1f / 30f;
            var sorte = new Random(semente);
            using var corpos = new NativeList<SpaceBody>(40, Allocator.TempJob);
            using var memoria = new NativeHashMap<Entity, BodyMemory>(64, Allocator.TempJob);
            using var mundo = new World("Corpos");
            using var terreno = new Vazio();
            for (int i = 0; i < 40; i++)
                corpos.Add(new SpaceBody
                {
                    Entity = new Entity { Index = i + 1, Version = 1 }, Id = i, Kind = i % 2 == 0 ? BodyKind.Villager : BodyKind.Raider, Fights = true, Shape = i % 5 == 0 ? Lobo : Pessoa,
                    At = new float3(sorte.NextFloat(-4f, 4f), 0f, sorte.NextFloat(-4f, 4f)), Heading = sorte.NextFloat(0f, 6.28f),
                });
            float maior = 0f;
            for (int q = 0; q < 240; q++)
            {
                using var antes = new NativeArray<SpaceBody>(corpos.AsArray(), Allocator.Temp);
                new BodySpaceJob { Bodies = corpos, Memory = memoria, Tuning = BodyTuning.Default, Terrain = terreno.View(mundo), Flat = true, Dt = Dt, Now = q * Dt }.Run();
                for (int i = 0; i < 40; i++) maior = math.max(maior, math.distance(antes[i].At, corpos[i].At));
            }
            Assert.LessOrEqual(maior, BodyTuning.Default.Unstick * Dt * 2.05f, "saem andando, sem saltar");
            float menor = float.MaxValue;
            for (int i = 0; i < 40; i++)
                for (int j = i + 1; j < 40; j++) menor = math.min(menor, CombatBodies.Gap(corpos[i].At.xz, corpos[i].Heading, corpos[i].Shape, corpos[j].At.xz, corpos[j].Heading, corpos[j].Shape));
            Assert.Greater(menor, -0.03f, "ninguém dentro de ninguém");
        }

        /// <summary>As coleções vazias que o job exige num mundo sem terreno.</summary>
        internal sealed class Vazio : System.IDisposable
        {
            NativeHashMap<int3, Entity> _mapa = new NativeHashMap<int3, Entity>(1, Allocator.Persistent);
            NativeHashSet<int3> _celulas = new NativeHashSet<int3>(1, Allocator.Persistent);
            partial class Leitor : SystemBase { protected override void OnUpdate() { } }
            public VoxelReader.JobView View(World w)
            {
                Leitor l = w.GetExistingSystemManaged<Leitor>() ?? w.CreateSystemManaged<Leitor>();
                return new VoxelReader.JobView { Loaded = _mapa, Objects = _mapa, Passable = _celulas, Barriers = _celulas, Cells = l.GetBufferLookup<VoxelCell>(true) };
            }
            public void Dispose() { _mapa.Dispose(); _celulas.Dispose(); }
        }
    }
}
