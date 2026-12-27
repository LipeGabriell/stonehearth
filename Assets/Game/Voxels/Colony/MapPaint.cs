using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Village
{
    /// <summary>
    /// Pinta colunas de 16 × 16 do mapa (EXTRA-4): em cada célula de 4 × 4, o bloco de cima e a altura.
    /// A coluna carregada é lida do mundo; a que alguém pisou sem carregar (quem viaja), do gerador com
    /// as edições por cima.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    struct PaintColumnsJob : IJob
    {
        public VoxelWorldConfig Config;
        public TerrainContext Context;
        [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
        [ReadOnly] public NativeHashMap<VoxelDeltaKey, ushort> Edits;
        [ReadOnly] public BufferLookup<VoxelCell> Cells;
        [ReadOnly] public BufferLookup<WaterCell> Water;
        [ReadOnly] public BlobAssetReference<BlockDefinitionsBlob> Blocks;
        [ReadOnly] public NativeArray<int2> Columns;
        /// <summary>O mapa inteiro, linha a linha.</summary>
        public NativeArray<ushort> Map;
        public int Width;
        /// <summary>Quantas células mudaram.</summary>
        public NativeArray<int> Changed;

        public void Execute()
        {
            int per = Config.SubchunkSize.x / MapRules.PaintCell;
            for (int c = 0; c < Columns.Length; c++)
            {
                int2 column = Columns[c];
                bool loaded = Any(column);
                for (int cz = 0; cz < per; cz++)
                for (int cx = 0; cx < per; cx++)
                {
                    int2 cell = column * per + new int2(cx, cz);
                    int2 xz = cell * MapRules.PaintCell + MapRules.PaintCell / 2;
                    ushort paint = loaded ? FromWorld(column, xz) : FromGenerator(xz);
                    int at = cell.x + cell.y * Width;
                    if (paint == 0 || Map[at] == paint) continue;
                    Map[at] = paint;
                    Changed[0]++;
                }
            }
        }

        bool Any(int2 column)
        {
            int3 size = Config.SubchunkSize;
            for (int y = Config.MinY / size.y; y < Config.MaxY / size.y; y++) if (Loaded.ContainsKey(new int3(column.x, y, column.y))) return true;
            return false;
        }

        /// <summary>Conta para o mapa: o que tem corpo (chão, obra, copa) e a água. Moita, flor e escada, não.</summary>
        bool Shows(ushort block) => block == BlockIds.Water || (block != BlockIds.Air && (block >= Blocks.Value.Blocks.Length || Blocks.Value.Blocks[block].IsSolid));

        ushort FromWorld(int2 column, int2 xz)
        {
            int3 size = Config.SubchunkSize;
            for (int sy = Config.MaxY / size.y - 1; sy >= Config.MinY / size.y; sy--)
            {
                if (!Loaded.TryGetValue(new int3(column.x, sy, column.y), out Entity e) || !Cells.TryGetBuffer(e, out DynamicBuffer<VoxelCell> cells)) continue;
                bool wet = Water.TryGetBuffer(e, out DynamicBuffer<WaterCell> water) && water.Length > 0;
                int2 local = xz - column * size.xz;
                for (int ly = size.y - 1; ly >= 0; ly--)
                {
                    int i = VoxelMath.LocalIndex(new int3(local.x, ly, local.y), size);
                    ushort block = cells[i].Block;
                    if (!Shows(block))
                    {
                        if (!wet || water[i].Amount == 0) continue;
                        block = BlockIds.Water;
                    }
                    return MapPaintSystem.Pack(block, sy * size.y + ly);
                }
            }
            return 0;
        }

        /// <summary>Até tantos blocos acima e abaixo do chão gerado se procura o que foi feito ou cavado.</summary>
        const int EditReach = 24;

        ushort FromGenerator(int2 xz)
        {
            TerrainColumn made = TerrainGenerator.Column(xz.x, xz.y, Context);
            int top = made.TopHeight;
            ushort block = made.HasWater ? BlockIds.Water : TerrainGenerator.TopBlock(made);
            int3 size = Config.SubchunkSize;
            for (int y = top + EditReach; y >= top - EditReach; y--)
            {
                int3 v = new int3(xz.x, y, xz.y);
                int3 sub = VoxelMath.WorldToSubchunk(v, size);
                ushort here;
                if (Edits.TryGetValue(new VoxelDeltaKey(sub, VoxelMath.LocalIndex(v - sub * size, size)), out ushort edited)) here = edited;
                else here = y > top ? BlockIds.Air : y == top ? block : made.HasWater && y > made.Surface ? BlockIds.Water : BlockIds.Stone;
                if (Shows(here)) return MapPaintSystem.Pack(here, y);
            }
            return MapPaintSystem.Pack(block, top);
        }
    }

    /// <summary>
    /// A pintura do mapa (EXTRA-4, a parte de H3-5 Parte D): só a coluna que a câmera já desenhou ou onde
    /// um morador já pisou. Quem desenha o terreno (SubchunkRenderSystem) põe na fila a coluna cuja malha
    /// refez, e os pés dos moradores são olhados duas vezes por segundo; daí até PaintPerFrame colunas por
    /// quadro. Sem coluna na fila, nada roda. A coluna que muda longe da vista fica com a pintura antiga.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(SubchunkRenderSystem))]
    public partial class MapPaintSystem : SystemBase
    {
        NativeArray<ushort> _cells;
        int2 _size, _columns;
        readonly Queue<int2> _queue = new Queue<int2>();
        readonly HashSet<int2> _queued = new HashSet<int2>();
        BufferLookup<VoxelCell> _voxels;
        BufferLookup<WaterCell> _water;
        EntityQuery _config, _state, _blocks, _people;
        double _lookAt;
        MapPaintSave _pending;

        /// <summary>Sobe a cada pintura que mudou alguma célula: quem mostra o mapa sabe que há o que refazer.</summary>
        public int Version { get; private set; }
        /// <summary>O mapa inteiro, linha a linha (0: coberto). Não criado antes de haver mundo.</summary>
        public NativeArray<ushort> Cells => _cells;
        /// <summary>O tamanho do mapa em células.</summary>
        public int2 Size => _size;
        /// <summary>Colunas esperando a vez.</summary>
        public int Waiting => _queue.Count;
        /// <summary>Testes: olha os pés dos moradores a cada atualização, sem esperar o relógio de parede.</summary>
        public bool LookAtOnce;
        /// <summary>Medidas: milissegundos da última atualização.</summary>
        public double LastMs { get; private set; }

        public static ushort Pack(ushort block, int y) => (ushort)((math.min((int)block, 255)) | (math.clamp((y + 256) / 2, 0, 255) << 8));
        public static ushort BlockOf(ushort paint) => (ushort)(paint & 255);
        public static int HeightOf(ushort paint) => (paint >> 8) * 2 - 256;

        protected override void OnCreate()
        {
            _config = GetEntityQuery(ComponentType.ReadOnly<VoxelWorldConfig>(), ComponentType.ReadOnly<WorldMapData>());
            _state = GetEntityQuery(ComponentType.ReadOnly<VoxelWorldState>());
            _blocks = GetEntityQuery(ComponentType.ReadOnly<BlockRegistry>());
            _people = GetEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(),
                ComponentType.Exclude<Captive>(), ComponentType.Exclude<NeighbourFolk>());
            _voxels = GetBufferLookup<VoxelCell>(true);
            _water = GetBufferLookup<WaterCell>(true);
        }

        protected override void OnDestroy()
        {
            if (_cells.IsCreated) _cells.Dispose();
        }

        /// <summary>A coluna foi desenhada (ou mudou à vista): pintar na sua vez.</summary>
        public void Seen(int2 column)
        {
            if (_queued.Add(column)) _queue.Enqueue(column);
        }

        /// <summary>A coluna já foi pintada?</summary>
        public bool Painted(int2 column)
        {
            if (!_cells.IsCreated || math.any(column < 0) || math.any(column >= _columns)) return false;
            int per = _size.x / math.max(1, _columns.x);
            int2 cell = column * per;
            return _cells[cell.x + cell.y * _size.x] != 0;
        }

        /// <summary>A pintura num ponto do mundo (0: coberto, ou fora do mundo).</summary>
        public ushort At(int2 xz)
        {
            int2 cell = (int2)math.floor((float2)xz / MapRules.PaintCell);
            if (!_cells.IsCreated || math.any(cell < 0) || math.any(cell >= _size)) return 0;
            return _cells[cell.x + cell.y * _size.x];
        }

        bool Ready()
        {
            if (_config.IsEmpty || _state.IsEmpty || _blocks.IsEmpty) return false;
            VoxelWorldConfig config = _config.GetSingleton<VoxelWorldConfig>();
            if (_cells.IsCreated && _columns.Equals(config.WorldSizeInColumns)) return true;
            if (_cells.IsCreated) _cells.Dispose();
            _columns = config.WorldSizeInColumns;
            _size = _columns * config.SubchunkSize.xz / MapRules.PaintCell;
            _cells = new NativeArray<ushort>(_size.x * _size.y, Allocator.Persistent);
            Version++;
            if (_pending != null) { MapPaintSave saved = _pending; _pending = null; Restore(saved); }
            return true;
        }

        protected override void OnUpdate()
        {
            if (!Ready()) return;
            double now = UnityEngine.Time.realtimeSinceStartupAsDouble;
            if (LookAtOnce || now >= _lookAt || _lookAt - now > MapRules.FeetRefresh * 2f)
            {
                _lookAt = now + MapRules.FeetRefresh;
                Feet();
            }
            if (_queue.Count == 0) { LastMs = 0; return; }
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            var columns = new NativeList<int2>(MapRules.PaintPerFrame, Allocator.TempJob);
            while (columns.Length < MapRules.PaintPerFrame && _queue.Count > 0)
            {
                int2 column = _queue.Dequeue();
                _queued.Remove(column);
                if (math.all(column >= 0) && math.all(column < _columns)) columns.Add(column);
            }
            if (columns.Length > 0)
            {
                CompleteDependency();
                _voxels.Update(this);
                _water.Update(this);
                VoxelWorldConfig config = _config.GetSingleton<VoxelWorldConfig>();
                VoxelWorldState world = _state.GetSingleton<VoxelWorldState>();
                using var changed = new NativeArray<int>(1, Allocator.TempJob);
                // Todo recipiente de um job tem de existir: uma tabela vazia, e os lugares são calculados na hora
                // (são poucas amostras, e as colunas de uma vez podem ser de cantos distantes).
                using var sites = new NativeArray<FeatureSite>(0, Allocator.TempJob);
                TerrainContext context = TerrainContext.For(config.Seed, _config.GetSingleton<WorldMapData>().Map);
                context.Sites = new FeatureSiteGrid { Sites = sites };
                new PaintColumnsJob
                {
                    Config = config, Context = context,
                    Loaded = world.LoadedSubchunks, Edits = world.Deltas, Cells = _voxels, Water = _water,
                    Blocks = _blocks.GetSingleton<BlockRegistry>().Value, Columns = columns.AsArray(), Map = _cells, Width = _size.x, Changed = changed,
                }.Run();
                if (changed[0] > 0) Version++;
            }
            columns.Dispose();
            LastMs = (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        /// <summary>A coluna em que cada morador pisa (no mundo ou viajando), se ainda está coberta.</summary>
        void Feet()
        {
            if (_people.IsEmpty) return;
            int2 size = _config.GetSingleton<VoxelWorldConfig>().SubchunkSize.xz;
            using var people = _people.ToComponentDataArray<Villager>(Allocator.Temp);
            using var bodies = _people.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            for (int i = 0; i < bodies.Length; i++)
            {
                if (people[i].IsTrader) continue;
                int2 column = (int2)math.floor(bodies[i].Position.xz / size);
                if (!Painted(column)) Seen(column);
            }
        }

        // ------------------------------------------------------------------ o desenho

        /// <summary>
        /// Desenha um recorte do mapa: o canto de baixo à esquerda em blocos, tantos blocos por ponto; o que
        /// ninguém viu, nas duas cores de coberto (xadrez de regiões). Falso antes de haver mundo.
        /// </summary>
        public bool Draw(NativeArray<Color32> into, int width, int height, float2 origin, float blocksPerPoint, Color32 covered, Color32 other, Color32 outside)
        {
            if (!Ready()) return false;
            ref BlockDefinitionsBlob blocks = ref _blocks.GetSingleton<BlockRegistry>().Value.Value;
            using var colours = new NativeArray<float3>(blocks.Blocks.Length, Allocator.TempJob);
            NativeArray<float3> write = colours;
            for (int b = 0; b < colours.Length; b++)
            {
                Color32 c = blocks.Blocks[b].Top;
                write[b] = new float3(c.r, c.g, c.b) / 255f;
            }
            new MapPictureJob
            {
                Cells = _cells, Size = _size, Colours = colours, Origin = origin, BlocksPerPoint = blocksPerPoint, Width = width, Height = height,
                Covered = covered, CoveredOther = other, Outside = outside, Picture = into,
            }.Run();
            return true;
        }

        /// <summary>Desenha a grade de regiões (a visão mais afastada): conhecida, de casa ou ainda não vista.</summary>
        /// <param name="regions">Uma por região, linha a linha: 0 não vista, 1 conhecida, 2 a da vila.</param>
        public static void DrawRegions(NativeArray<Color32> into, int width, int height, float2 origin, float blocksPerPoint, NativeArray<byte> regions, int2 count,
            Color32 unknown, Color32 known, Color32 home, Color32 line)
        {
            new MapRegionsJob
            {
                Regions = regions, Count = count, Origin = origin, BlocksPerPoint = blocksPerPoint, Width = width, Height = height,
                Unknown = unknown, Known = known, Home = home, Line = line, Picture = into,
            }.Run();
        }

        // ------------------------------------------------------------------ save

        /// <summary>As colunas vistas e, na mesma ordem, as células de cada uma: comprimidas, em base 64.</summary>
        public MapPaintSave Capture()
        {
            if (!Ready()) return null;
            var save = new MapPaintSave { width = _columns.x, depth = _columns.y };
            int per = _size.x / _columns.x;
            var seen = new byte[(_columns.x * _columns.y + 7) / 8];
            using var cells = new MemoryStream();
            for (int z = 0; z < _columns.y; z++)
            for (int x = 0; x < _columns.x; x++)
            {
                if (!Painted(new int2(x, z))) continue;
                int bit = x + z * _columns.x;
                seen[bit >> 3] |= (byte)(1 << (bit & 7));
                for (int cz = 0; cz < per; cz++)
                for (int cx = 0; cx < per; cx++)
                {
                    ushort paint = _cells[x * per + cx + (z * per + cz) * _size.x];
                    cells.WriteByte((byte)paint);
                    cells.WriteByte((byte)(paint >> 8));
                }
            }
            save.columns = Packed(seen);
            save.cells = Packed(cells.ToArray());
            return save;
        }

        public void Restore(MapPaintSave save)
        {
            if (save == null || string.IsNullOrEmpty(save.columns)) return;
            if (_config.IsEmpty) { _pending = save; return; }
            if (!Ready() || save.width != _columns.x || save.depth != _columns.y) return;
            byte[] seen = Unpacked(save.columns), cells = Unpacked(save.cells);
            int per = _size.x / _columns.x, at = 0;
            for (int z = 0; z < _columns.y; z++)
            for (int x = 0; x < _columns.x; x++)
            {
                int bit = x + z * _columns.x;
                if ((bit >> 3) >= seen.Length || (seen[bit >> 3] & (1 << (bit & 7))) == 0) continue;
                for (int cz = 0; cz < per; cz++)
                for (int cx = 0; cx < per; cx++, at += 2)
                    if (at + 1 < cells.Length) _cells[x * per + cx + (z * per + cz) * _size.x] = (ushort)(cells[at] | (cells[at + 1] << 8));
            }
            Version++;
        }

        static string Packed(byte[] bytes)
        {
            using var into = new MemoryStream();
            using (var deflate = new DeflateStream(into, System.IO.Compression.CompressionLevel.Fastest, true)) deflate.Write(bytes, 0, bytes.Length);
            return Convert.ToBase64String(into.ToArray());
        }

        static byte[] Unpacked(string text)
        {
            if (string.IsNullOrEmpty(text)) return Array.Empty<byte>();
            using var from = new DeflateStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            using var into = new MemoryStream();
            from.CopyTo(into);
            return into.ToArray();
        }
    }

    [Serializable]
    public sealed class MapPaintSave
    {
        /// <summary>O tamanho do mundo em colunas (a pintura de outro tamanho não serve).</summary>
        public int width, depth;
        public string columns, cells;
    }

    /// <summary>A grade de regiões, cada uma um quadrado com um fio em volta.</summary>
    [BurstCompile(CompileSynchronously = true)]
    struct MapRegionsJob : IJob
    {
        [ReadOnly] public NativeArray<byte> Regions;
        public int2 Count;
        public float2 Origin;
        public float BlocksPerPoint;
        public int Width, Height;
        public Color32 Unknown, Known, Home, Line;
        [WriteOnly] public NativeArray<Color32> Picture;

        public void Execute()
        {
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                float2 at = (Origin + new float2(x, y) * BlocksPerPoint) / Hearth.Voxels.Regions.Size;
                float2 next = (Origin + new float2(x + 1, y + 1) * BlocksPerPoint) / Hearth.Voxels.Regions.Size;
                int2 region = (int2)math.floor(at);
                Color32 colour = Line;
                if (math.all(region >= 0) && math.all(region < Count) && math.all((int2)math.floor(next) == region))
                {
                    byte kind = Regions[region.x + region.y * Count.x];
                    colour = kind == 2 ? Home : kind == 1 ? Known : Unknown;
                }
                Picture[x + y * Width] = colour;
            }
        }
    }

    /// <summary>
    /// O recorte do mapa que uma tela mostra: de um canto do mundo, tantos blocos por ponto, em cores. A cor é
    /// a do bloco de cima, mais clara nas alturas; o que ninguém viu fica coberto.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct MapPictureJob : IJob
    {
        [ReadOnly] public NativeArray<ushort> Cells;
        public int2 Size;
        /// <summary>A cor de cima de cada bloco (0 a 1).</summary>
        [ReadOnly] public NativeArray<float3> Colours;
        /// <summary>O bloco do canto de baixo à esquerda do recorte, e blocos por ponto.</summary>
        public float2 Origin;
        public float BlocksPerPoint;
        public int Width, Height;
        public Color32 Covered, CoveredOther, Outside;
        public NativeArray<Color32> Picture;

        public void Execute()
        {
            float cells = BlocksPerPoint / MapRules.PaintCell;
            int span = math.max(1, (int)math.round(cells));
            int rowBefore = int.MinValue;
            for (int y = 0; y < Height; y++)
            {
                int row = (int)math.floor((Origin.y + y * BlocksPerPoint) / MapRules.PaintCell + 1e-3f);
                // De perto, uma célula ocupa vários pontos: a linha igual à de baixo é copiada, e a célula repetida, também.
                if (row == rowBefore)
                {
                    NativeArray<Color32>.Copy(Picture, (y - 1) * Width, Picture, y * Width, Width);
                    continue;
                }
                rowBefore = row;
                int columnBefore = int.MinValue;
                Color32 last = default;
                for (int x = 0; x < Width; x++)
                {
                    int column = (int)math.floor((Origin.x + x * BlocksPerPoint) / MapRules.PaintCell + 1e-3f);
                    if (column != columnBefore) { columnBefore = column; last = Colour(new int2(column, row), span); }
                    Picture[x + y * Width] = last;
                }
            }
        }

        /// <summary>A cor de um quadrado de células: a média das vistas; nenhuma vista, a de coberto.</summary>
        Color32 Colour(int2 first, int span)
        {
            float3 sum = 0f;
            int seen = 0;
            for (int dz = 0; dz < span; dz++)
            for (int dx = 0; dx < span; dx++)
            {
                int2 c = first + new int2(dx, dz);
                if (math.any(c < 0) || math.any(c >= Size)) continue;
                ushort paint = Cells[c.x + c.y * Size.x];
                if (paint == 0) continue;
                int block = paint & 255;
                float height = (paint >> 8) * 2 - 256;
                float light = block == BlockIds.Water ? 0.92f : 0.74f + 0.4f * math.saturate((height - WorldMap.SeaLevel) / 90f);
                sum += (block < Colours.Length ? Colours[block] : new float3(0.5f)) * light;
                seen++;
            }
            if (seen > 0)
            {
                float3 c = math.saturate(sum / seen) * 255f;
                return new Color32((byte)c.x, (byte)c.y, (byte)c.z, 255);
            }
            if (math.any(first < 0) || math.any(first >= Size)) return Outside;
            int2 region = first * MapRules.PaintCell / Regions.Size;
            return ((region.x + region.y) & 1) == 0 ? Covered : CoveredOther;
        }
    }
}
