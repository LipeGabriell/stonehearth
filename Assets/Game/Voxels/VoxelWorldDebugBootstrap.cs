using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels
{
    /// <summary>
    /// Temporary scene adapter: creates the voxel world in the default ECS world and loads a block
    /// of subchunks around a column, so the foundation can be inspected in the Entities Hierarchy.
    /// Holds no game state of its own. Replaced by the real new-game flow later.
    /// </summary>
    public class VoxelWorldDebugBootstrap : MonoBehaviour
    {
        [SerializeField] long seed = 12345;
        [SerializeField] Vector2Int centerColumn = new Vector2Int(16, 16);
        [SerializeField, Min(0)] int columnRadius = 2;
        [Tooltip("Subchunk layers to load, in subchunk y. With 16-voxel subchunks, -2..1 covers y -32..31, around the surface.")]
        [SerializeField] Vector2Int subchunkLayers = new Vector2Int(-2, 1);

        void Start()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null)
            {
                Debug.LogError("No default ECS world.");
                return;
            }

            var em = world.EntityManager;
            VoxelWorldBootstrap.CreateWorld(em, VoxelWorldBootstrap.DefaultConfig((ulong)seed));

            int requested = 0;
            for (int x = centerColumn.x - columnRadius; x <= centerColumn.x + columnRadius; x++)
            for (int z = centerColumn.y - columnRadius; z <= centerColumn.y + columnRadius; z++)
            for (int y = subchunkLayers.x; y <= subchunkLayers.y; y++)
            {
                VoxelWorldBootstrap.RequestLoad(em, new int3(x, y, z));
                requested++;
            }
            Debug.Log($"Voxel world created (seed {seed}); requested {requested} subchunks.");
        }
    }
}
