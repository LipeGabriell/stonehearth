using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>
    /// O chão como a luta o vê, dentro de um job: onde se fica de pé, o que tapa a vista, o teto, um passo.
    /// Num mundo sem terreno (o duelo da bancada, os testes de conta) o chão é plano e sem parede.
    /// </summary>
    public struct CombatGround
    {
        public VoxelReader World;
        public bool Flat;

        public static int3 Feet(float3 p) => (int3)math.floor(p + new float3(0f, 0.01f, 0f));
        public static float3 Centre(int3 feet) => new float3(feet.x + 0.5f, feet.y, feet.z + 0.5f);

        public bool Stand(int2 column, int y, int range, out int3 feet)
        {
            if (Flat) { feet = new int3(column.x, y, column.y); return true; }
            return Nav.TryStandNear(ref World, column, y, range, out feet);
        }

        /// <summary>Linha livre dos olhos de um ao peito do outro (a mesma conta da vila com os orcs).</summary>
        public bool Sees(float3 from, float3 to) => Flat || Combat.Sees(ref World, from, to);

        /// <summary>Tem teto por cima.</summary>
        public bool Sheltered(float3 at) => !Flat && Nav.IsSheltered(ref World, Feet(at));

        /// <summary>As células para onde se pode dar um passo daqui, pelas regras de andar do jogo.</summary>
        public void Steps(int3 from, ref NativeList<NavStep> steps, NativeArray<int3> none)
        {
            if (!Flat) { NavCore.Neighbours(ref World, from, ref steps, none); return; }
            steps.Clear();
            for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
                if (x != 0 || z != 0) steps.Add(new NavStep { Cell = from + new int3(x, 0, z), Cost = x != 0 && z != 0 ? 1.414f : 1f });
        }

        /// <summary>
        /// Até tantos passos num sentido, pelas regras de andar: sem subir, sem cortar quina, para em
        /// parede (o empurrão das asas do Rubro, BASE-5 3.10).
        /// </summary>
        public int3 Shove(int3 feet, float2 dir, int cells, ref NativeList<NavStep> steps, NativeArray<int3> none)
        {
            int3 cur = feet;
            for (int k = 0; k < cells; k++)
            {
                Steps(cur, ref steps, none);
                int3 next = cur;
                float best = 0.5f;
                for (int i = 0; i < steps.Length; i++)
                {
                    int3 delta = steps[i].Cell - cur;
                    if (delta.y > 0 || (delta.x == 0 && delta.z == 0)) continue;
                    float along = math.dot(math.normalize(new float2(delta.x, delta.z)), dir);
                    if (along > best) { best = along; next = steps[i].Cell; }
                }
                if (next.Equals(cur)) break;
                cur = next;
            }
            return cur;
        }

        /// <summary>
        /// Um passo em linha reta até <paramref name="length"/> blocos na direção dada. Falso se um bloco
        /// (degrau alto, parede, beira) não deixa; então fica onde estava.
        /// </summary>
        public bool Walk(ref float3 position, float2 dir, float length, int climb)
        {
            if (!Flat) return Step(ref World, ref position, dir, length, climb);
            position += new float3(dir.x, 0f, dir.y) * length;
            return true;
        }

        public static bool Step(ref VoxelReader world, ref float3 position, float2 dir, float length, int climb)
        {
            float3 next = position + new float3(dir.x, 0f, dir.y) * length;
            int y = (int)math.floor(position.y + 0.01f);
            int2 column = (int2)math.floor(next.xz);
            if (math.all(column == (int2)math.floor(position.xz))) { position = next; return true; }
            if (!Nav.TryStandNear(ref world, column, y, climb, out int3 feet) || math.abs(feet.y - y) > climb) return false;
            next.y = feet.y;
            position = next;
            return true;
        }
    }
}
