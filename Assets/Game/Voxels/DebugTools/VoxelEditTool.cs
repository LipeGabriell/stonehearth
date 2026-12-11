using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hearth.Voxels.DebugTools
{
    /// <summary>Debug editing: left click removes the voxel under the cursor, Ctrl+click places
    /// stone on the face under the cursor. Goes through VoxelEditRequest like any other edit.</summary>
    [RequireComponent(typeof(Camera))]
    public class VoxelEditTool : MonoBehaviour
    {
        [SerializeField] float maxDistance = 300f;
        [SerializeField] ushort placeBlock = BlockIds.Stone;

        Camera _camera;

        void Awake() => _camera = GetComponent<Camera>();

        void Update()
        {
            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
                return;

            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null)
                return;

            Ray ray = _camera.ScreenPointToRay(mouse.position.ReadValue());
            EntityManager em = world.EntityManager;
            if (!VoxelRaycast.Cast(em, ray.origin, ray.direction, maxDistance, out VoxelHit hit))
                return;

            bool place = keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
            if (place)
            {
                if (!hit.Normal.Equals(int3.zero))
                    VoxelWorldBootstrap.RequestEdit(em, hit.Voxel + hit.Normal, placeBlock);
            }
            else
            {
                VoxelWorldBootstrap.RequestEdit(em, hit.Voxel, BlockIds.Air);
            }
        }
    }
}
