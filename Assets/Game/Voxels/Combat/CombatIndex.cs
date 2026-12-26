using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>Alguém no índice: um lutador de ficha ou um aldeão. A posição na lista vale só neste quadro.</summary>
    public struct CombatContact
    {
        public int Id;
        public Entity Entity;
        public float3 Position;
        public float Radius, Heading;
        /// <summary>Pontos (lutador) ou de 0 a 1 (aldeão).</summary>
        public float Health;
        /// <summary>O alcance de quem bate sem golpe marcado (aldeão que luta; 0: não bate).</summary>
        public float Reach;
        public byte Side;
        public bool Person, Ranged, Stopped, Fell;
        /// <summary>Foi atingido neste quadro; por quem (id e posição na lista, −1 se não está nela).</summary>
        public bool Struck, Moved;
        public int StruckBy, StruckByIndex;
        public CombatNumbers Numbers;

        public bool Up => !Fell && Health > 0f;
    }

    /// <summary>
    /// A grade única da luta: quem está onde, em células de 12 blocos (a mesma medida da grade da fauna).
    /// Refeita num job no começo de cada quadro, então a decisão deste quadro já vê quem está aqui agora.
    /// A lista fica em ordem de id, e quem percorre a grade desempata por ele.
    /// </summary>
    public static class CombatIndex
    {
        public const float Cell = 12f;
        public static int2 CellOf(float3 at) => (int2)math.floor(at.xz / Cell);

        struct ById : System.Collections.Generic.IComparer<CombatContact>
        {
            public int Compare(CombatContact a, CombatContact b) => a.Id.CompareTo(b.Id);
        }

        [BurstCompile]
        public struct BuildJob : IJob
        {
            public NativeList<CombatContact> Contacts;
            public NativeParallelMultiHashMap<int2, int> Grid;
            public NativeParallelHashMap<int, int> Index;

            public void Execute()
            {
                Contacts.Sort(new ById());
                Grid.Clear();
                Index.Clear();
                if (Grid.Capacity < Contacts.Length) Grid.Capacity = Contacts.Length * 2;
                if (Index.Capacity < Contacts.Length) Index.Capacity = Contacts.Length * 2;
                for (int i = 0; i < Contacts.Length; i++)
                {
                    Grid.Add(CellOf(Contacts[i].Position), i);
                    Index.TryAdd(Contacts[i].Id, i);
                }
            }
        }
    }

    /// <summary>Uma área marcada: a forma, quando cai, de que lado é.</summary>
    public struct DangerArea
    {
        public StrikeArea Area;
        public double Lands;
        public int Owner;
        public ushort Strike;
        public byte Side;
        /// <summary>Fere também o próprio lado.</summary>
        public bool Everyone;
    }

    /// <summary>A resposta a "este ponto está em perigo, e por onde se sai?".</summary>
    public struct DangerAnswer
    {
        /// <summary>Está dentro de alguma área marcada que o fere.</summary>
        public bool Inside;
        /// <summary>A área que cai primeiro entre as que o pegam: a posição na lista, quando cai, de que lado é, de quem.</summary>
        public int Area;
        public double Lands;
        public byte Side;
        public int Owner;
        /// <summary>Para longe do meio dela, em linha reta.</summary>
        public float2 Away;
        /// <summary>A saída mais perto, a pé: a célula, e quantos blocos de caminho.</summary>
        public bool HasExit;
        public int3 Exit;
        public float Steps;
    }

    /// <summary>
    /// Onde o chão está marcado agora, na mesma grade do índice (BASE-5, 3.15). Responde em Burst se um
    /// ponto está dentro de uma área, quando ela cai, de que lado é, e qual a saída mais perto a pé que
    /// não caia em outra área nem numa célula já reservada. Nenhum aldeão usa ainda: a esquiva vem depois
    /// da fase 2. Quem pergunta em paralelo usa <see cref="Inside"/>; a saída reserva célula, e por isso
    /// se pergunta uma de cada vez, em ordem de id.
    /// </summary>
    public struct DangerField
    {
        /// <summary>A pergunta só vale para quem está a até tanto de um aviso.</summary>
        public const float Near = 12f;
        /// <summary>Quantas células a busca da saída olha, no máximo.</summary>
        public const int MostCells = 900;

        public NativeList<DangerArea> Areas;
        public NativeParallelMultiHashMap<int2, int> Grid;
        /// <summary>Células que queimam agora (as áreas que ficaram no chão): ninguém sai para cima delas.</summary>
        public NativeHashSet<int3> Burning;
        /// <summary>Quem reservou cada célula de saída.</summary>
        public NativeHashMap<int3, int> Reserved;
        /// <summary>Até quando cada reserva vale.</summary>
        public NativeHashMap<int, DangerHold> Holds;

        public struct DangerHold
        {
            public int3 Cell;
            public double Until;
        }

        public static DangerField Create(Allocator a) => new DangerField
        {
            Areas = new NativeList<DangerArea>(16, a), Grid = new NativeParallelMultiHashMap<int2, int>(64, a), Burning = new NativeHashSet<int3>(64, a),
            Reserved = new NativeHashMap<int3, int>(32, a), Holds = new NativeHashMap<int, DangerHold>(32, a),
        };

        public void Dispose()
        {
            Areas.Dispose();
            Grid.Dispose();
            Burning.Dispose();
            Reserved.Dispose();
            Holds.Dispose();
        }

        public void Clear()
        {
            Areas.Clear();
            Grid.Clear();
            Burning.Clear();
        }

        public void Add(in DangerArea a)
        {
            int index = Areas.Length;
            Areas.Add(a);
            float reach = a.Area.Reach;
            int2 lo = CombatIndex.CellOf(a.Area.At - reach), hi = CombatIndex.CellOf(a.Area.At + reach);
            int need = Grid.Count() + (hi.x - lo.x + 1) * (hi.y - lo.y + 1);
            if (Grid.Capacity < need) Grid.Capacity = need * 2;
            for (int z = lo.y; z <= hi.y; z++) for (int x = lo.x; x <= hi.x; x++) Grid.Add(new int2(x, z), index);
        }

        /// <summary>As reservas vencidas saem; as outras continuam: quem já escolheu a saída não a perde.</summary>
        public void Expire(double now)
        {
            if (Holds.Count == 0) return;
            NativeArray<int> who = Holds.GetKeyArray(Allocator.Temp);
            for (int i = 0; i < who.Length; i++)
                if (Holds[who[i]].Until < now) { Reserved.Remove(Holds[who[i]].Cell); Holds.Remove(who[i]); }
        }

        static bool Hurts(in DangerArea a, byte side, ref CombatBlob db) => a.Everyone || db.Hostile(a.Side, side);

        /// <summary>A área marcada que pega este ponto e cai primeiro (−1: nenhuma).</summary>
        public int Inside(float3 at, byte side, ref CombatBlob db)
        {
            int best = -1;
            if (Areas.Length == 0 || !Grid.TryGetFirstValue(CombatIndex.CellOf(at), out int i, out NativeParallelMultiHashMapIterator<int2> it)) return -1;
            do
            {
                DangerArea a = Areas[i];
                if (!Hurts(a, side, ref db) || !a.Area.Contains(at)) continue;
                if (best < 0 || a.Lands < Areas[best].Lands || (a.Lands == Areas[best].Lands && i < best)) best = i;
            } while (Grid.TryGetNextValue(out i, ref it));
            return best;
        }

        bool Clear(int3 cell, byte side, ref CombatBlob db) => !Burning.Contains(cell) && Inside(CombatGround.Centre(cell), side, ref db) < 0;

        /// <summary>
        /// A pergunta inteira, para uma pessoa (ou lutador) só. A saída é a célula mais perto andando,
        /// fora de toda área que o fere, sem ninguém parado e sem reserva de outro; ela fica reservada para
        /// ele até um segundo depois de a área cair. Perguntar de novo devolve a mesma, enquanto servir.
        /// </summary>
        public DangerAnswer Ask(ref CombatGround ground, float3 at, byte side, int who, double now, ref CombatBlob db, in NativeHashSet<int3> taken)
        {
            var answer = new DangerAnswer { Area = Inside(at, side, ref db) };
            if (answer.Area < 0) { Release(who); return answer; }
            DangerArea area = Areas[answer.Area];
            answer.Inside = true;
            answer.Lands = area.Lands;
            answer.Side = area.Side;
            answer.Owner = area.Owner;
            answer.Away = area.Area.AwayFrom(at);
            int3 from = CombatGround.Feet(at);
            if (Holds.TryGetValue(who, out DangerHold held) && Clear(held.Cell, side, ref db))
            {
                answer.HasExit = true;
                answer.Exit = held.Cell;
                answer.Steps = math.distance(at.xz, CombatGround.Centre(held.Cell).xz);
                Hold(who, held.Cell, area.Lands);
                return answer;
            }
            Release(who);

            // Dijkstra curto a pé, a partir de onde está: a primeira célula limpa que sai da fila é a mais perto.
            var cost = new NativeHashMap<int3, float>(256, Allocator.Temp);
            var open = new NativeList<float4>(256, Allocator.Temp);
            var walk = new NativeList<Hearth.Village.NavStep>(16, Allocator.Temp);
            var none = new NativeArray<int3>(0, Allocator.Temp);
            cost[from] = 0f;
            Push(ref open, new float4(from, 0f));
            int looked = 0;
            while (open.Length > 0 && looked < MostCells)
            {
                float4 top = Pop(ref open);
                var cell = (int3)top.xyz;
                if (top.w > cost[cell]) continue;
                looked++;
                if (!cell.Equals(from) && !taken.Contains(cell) && !Reserved.ContainsKey(cell) && Clear(cell, side, ref db))
                {
                    answer.HasExit = true;
                    answer.Exit = cell;
                    answer.Steps = top.w;
                    Hold(who, cell, area.Lands);
                    return answer;
                }
                ground.Steps(cell, ref walk, none);
                for (int i = 0; i < walk.Length; i++)
                {
                    float c = top.w + walk[i].Cost;
                    if (cost.TryGetValue(walk[i].Cell, out float old) && old <= c) continue;
                    cost[walk[i].Cell] = c;
                    Push(ref open, new float4(walk[i].Cell, c));
                }
            }
            return answer;
        }

        void Hold(int who, int3 cell, double lands)
        {
            Holds[who] = new DangerHold { Cell = cell, Until = lands + 1.0 };
            Reserved[cell] = who;
        }

        public void Release(int who)
        {
            if (!Holds.TryGetValue(who, out DangerHold h)) return;
            Reserved.Remove(h.Cell);
            Holds.Remove(who);
        }

        // Um montinho pelo custo; empate pela célula, para a resposta não depender da ordem de entrada.
        static bool Less(float4 a, float4 b) => a.w != b.w ? a.w < b.w : a.x != b.x ? a.x < b.x : a.z != b.z ? a.z < b.z : a.y < b.y;

        static void Push(ref NativeList<float4> heap, float4 v)
        {
            heap.Add(v);
            int i = heap.Length - 1;
            while (i > 0 && Less(heap[i], heap[(i - 1) / 2])) { float4 t = heap[i]; heap[i] = heap[(i - 1) / 2]; heap[(i - 1) / 2] = t; i = (i - 1) / 2; }
        }

        static float4 Pop(ref NativeList<float4> heap)
        {
            float4 top = heap[0];
            heap[0] = heap[heap.Length - 1];
            heap.RemoveAt(heap.Length - 1);
            for (int i = 0; ;)
            {
                int l = 2 * i + 1, r = l + 1, best = i;
                if (l < heap.Length && Less(heap[l], heap[best])) best = l;
                if (r < heap.Length && Less(heap[r], heap[best])) best = r;
                if (best == i) return top;
                float4 t = heap[i]; heap[i] = heap[best]; heap[best] = t;
                i = best;
            }
        }
    }

    /// <summary>
    /// O lugar de cada um em volta de um alvo: uma célula de pé, dentro do alcance, que ninguém mais tem.
    /// Dez no mesmo inimigo se espalham em roda em vez de se empilhar.
    /// </summary>
    public static class CombatPlaces
    {
        /// <summary>A célula livre mais perto de quem chega, a até <paramref name="reach"/> do alvo (o alcance já com o raio do corpo).</summary>
        public static bool Around(ref CombatGround ground, float3 target, float radius, float reach, float3 from, in NativeHashSet<int3> taken, out int3 place)
        {
            place = default;
            int3 centre = CombatGround.Feet(target);
            int r = (int)math.ceil(reach);
            float best = float.MaxValue;
            for (int z = -r; z <= r; z++)
            for (int x = -r; x <= r; x++)
            {
                float2 middle = new float2(centre.x + x + 0.5f, centre.z + z + 0.5f);
                float d = math.distance(middle, target.xz);
                // Não em cima dele; e um pouco para dentro do alcance, para o golpe pegar.
                if (d > reach - 0.05f || d < math.max(0.9f, radius)) continue;
                float walk = math.distance(middle, from.xz);
                if (walk > best || (walk == best && (x > place.x - centre.x || (x == place.x - centre.x && z > place.z - centre.z)))) continue;
                if (!ground.Stand(centre.xz + new int2(x, z), centre.y, 1, out int3 feet) || taken.Contains(feet)) continue;
                if (math.distance(CombatGround.Centre(feet), target) > reach || !ground.Sees(CombatGround.Centre(feet), target)) continue;
                best = walk;
                place = feet;
            }
            return best < float.MaxValue;
        }
    }
}
