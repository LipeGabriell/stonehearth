using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// O que o passo de um fluido (água, lava) precisa de um mundo: onde ele pode estar, quanto há
    /// em cada célula, o mar, e o que fazer quando o fluido cai no mar ou desce de uma célula.
    /// Implementado por structs (sem boxing no Burst: o passo é genérico sobre elas).
    /// </summary>
    public interface IFluidCells
    {
        /// <summary>Carregado e não sólido: o fluido pode estar ali.</summary>
        bool IsOpen(int3 voxel);
        /// <summary>O mar: sempre cheio, engole o que cai nele.</summary>
        bool IsSea(int3 voxel);
        byte Get(int3 voxel);
        void Set(int3 voxel, byte amount);
        /// <summary>Tanto caiu da célula p para a de baixo (as rodas d'água contam).</summary>
        void Fell(int3 p, int amount);
        /// <summary>O que havia em p caiu no mar (a água some; a lava vira basalto).</summary>
        void IntoSea(int3 p, int amount);
    }

    /// <summary>Os parâmetros de um fluido no passo comum (H4-6, Parte A): a mesma rotina para os dois.</summary>
    public struct FluidRules
    {
        /// <summary>Unidades numa célula cheia.</summary>
        public byte Max;
        /// <summary>A diferença mínima para andar de lado: 2 na água (escorre fina), 12 na lava (deixa camada grossa).</summary>
        public int MinSideDiff;

        public static FluidRules Water => new FluidRules { Max = Hearth.Voxels.Water.Max, MinSideDiff = 2 };
        public static FluidRules Lava => new FluidRules { Max = LavaRules.Max, MinSideDiff = LavaRules.MinSideDiff };
    }

    /// <summary>
    /// O passo de um fluido por células (antes só da água, em WaterSimulationSystem): cada célula
    /// ativa primeiro deixa cair o que cabe na de baixo, depois divide com os vizinhos de lado que
    /// têm ao menos MinSideDiff a menos. Unidades passam de uma célula a outra, nunca se criam nem
    /// somem (salvo no mar). Só as células ativas são processadas, de baixo para cima, até um
    /// orçamento por passo; o resto espera o passo seguinte.
    /// </summary>
    public static class FluidStep
    {
        struct BottomUp : System.Collections.Generic.IComparer<int3>
        {
            public int Compare(int3 a, int3 b) =>
                a.y != b.y ? a.y.CompareTo(b.y) : a.z != b.z ? a.z.CompareTo(b.z) : a.x.CompareTo(b.x);
        }

        /// <summary>Um passo: as ativas em ordem fixa de baixo para cima, até maxCells (o resto fica ativo).</summary>
        public static void Run<T>(ref T cells, NativeParallelHashSet<int3> active, long step, int maxCells, in FluidRules rules) where T : struct, IFluidCells
        {
            NativeArray<int3> list = active.ToNativeArray(Allocator.Temp);
            list.Sort(new BottomUp());
            active.Clear();
            int count = math.min(list.Length, maxCells);
            for (int i = count; i < list.Length; i++)
                active.Add(list[i]); // acima do orçamento: espera o próximo passo
            for (int i = 0; i < count; i++)
                Process(ref cells, active, list[i], step, rules);
            list.Dispose();
        }

        public static void Process<T>(ref T cells, NativeParallelHashSet<int3> active, int3 p, long step, in FluidRules rules) where T : struct, IFluidCells
        {
            if (cells.IsSea(p)) return; // o mar fica como está
            int a = cells.Get(p);
            if (a == 0) return;
            bool moved = false;

            // 1. Cair.
            int3 below = p + new int3(0, -1, 0);
            if (cells.IsOpen(below))
            {
                if (cells.IsSea(below))
                {
                    cells.IntoSea(p, a);
                    a = 0;
                    moved = true;
                }
                else
                {
                    int b = cells.Get(below);
                    int fall = math.min(a, rules.Max - b);
                    if (fall > 0)
                    {
                        cells.Fell(p, fall);
                        cells.Set(below, (byte)(b + fall));
                        Wake(active, below);
                        a -= fall;
                        moved = true;
                    }
                }
            }

            // 2. Espalhar para os vizinhos de lado com ao menos MinSideDiff a menos, dividindo a
            // diferença com todos; a ordem gira a cada passo para não haver viés.
            if (a > rules.MinSideDiff - 1)
            {
                var sides = new FixedList64Bytes<int3>();
                int start = (int)(step & 3);
                for (int k = 0; k < 4; k++)
                {
                    int d = (start + k) & 3;
                    int3 n = p + (d == 0 ? new int3(1, 0, 0) : d == 1 ? new int3(0, 0, 1) : d == 2 ? new int3(-1, 0, 0) : new int3(0, 0, -1));
                    if (!cells.IsOpen(n) || cells.IsSea(n)) continue; // o mar está cheio
                    if (cells.Get(n) <= a - rules.MinSideDiff) sides.Add(n);
                }
                int before = a;
                int lowest = -1, lowestAmount = int.MaxValue;
                for (int k = 0; k < sides.Length; k++)
                {
                    int3 n = sides[k];
                    int nb = cells.Get(n);
                    if (nb < lowestAmount) { lowestAmount = nb; lowest = k; }
                    int share = (before - nb) / (sides.Length + 1);
                    if (share <= 0) continue;
                    cells.Set(n, (byte)(nb + share));
                    Wake(active, n);
                    a -= share;
                    moved = true;
                }
                // As partes inteiras podem todas arredondar para zero numa diferença pequena: então o
                // vizinho mais baixo ainda recebe uma unidade, para o assentado não guardar um degrau.
                if (a == before && lowest >= 0)
                {
                    int3 n = sides[lowest];
                    cells.Set(n, (byte)(lowestAmount + 1));
                    Wake(active, n);
                    a -= 1;
                    moved = true;
                }
            }

            if (moved)
            {
                cells.Set(p, (byte)a);
                Wake(active, p);
            }
        }

        /// <summary>A célula e as seis vizinhas passam a ser processadas.</summary>
        public static void Wake(NativeParallelHashSet<int3> active, int3 voxel)
        {
            active.Add(voxel);
            active.Add(voxel + new int3(1, 0, 0));
            active.Add(voxel + new int3(-1, 0, 0));
            active.Add(voxel + new int3(0, 1, 0));
            active.Add(voxel + new int3(0, -1, 0));
            active.Add(voxel + new int3(0, 0, 1));
            active.Add(voxel + new int3(0, 0, -1));
        }
    }
}
