using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// A carroça que não partiu porque falta rampa (ou ponte): um alerta só por carroça, com para onde
    /// ela ia e o botão que leva a câmera ao lugar com a ferramenta já na mão. O alerta sai sozinho
    /// quando o caminho abre (TravelSystem.WatchBarriers tira a marca).
    /// </summary>
    public partial class GameUI
    {
        readonly Dictionary<string, Entity> _barrierAlerts = new Dictionary<string, Entity>();
        readonly List<string> _barrierGone = new List<string>();

        void RefreshCartBarriers()
        {
            EntityManager em = Em;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<CartBarrier>());
            if (q.IsEmpty && _barrierAlerts.Count == 0) return;
            using var all = q.ToEntityArray(Allocator.Temp);
            _barrierGone.Clear();
            foreach (var shown in _barrierAlerts)
                if (!em.Exists(shown.Value) || !em.HasComponent<CartBarrier>(shown.Value)) _barrierGone.Add(shown.Key);
            foreach (string key in _barrierGone)
            {
                _barrierAlerts.Remove(key);
                TirarAlerta(key);
            }
            foreach (Entity e in all)
            {
                CartBarrier b = em.GetComponentData<CartBarrier>(e);
                string key = $"carroca-{b.Cart.Index}-{e.Index}-{e.Version}";
                if (_barrierAlerts.ContainsKey(key)) continue;
                _barrierAlerts[key] = e;
                int3 at = b.Cell;
                bool bridge = b.Bridge;
                Alertar(key, "aviso", bridge ? $"A carroça para {b.Destination} espera uma ponte: há água funda no caminho."
                    : $"A carroça para {b.Destination} espera uma rampa: ela não sobe o desnível do caminho.",
                    false, double.MaxValue, () => GoToBarrier(at, bridge), bridge ? "Ver o lugar e fazer a ponte" : "Ver o lugar e fazer a rampa");
            }
        }

        static bool BarrierOf(EntityManager em, Entity cart, out CartBarrier barrier)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<CartBarrier>());
            using var all = q.ToComponentDataArray<CartBarrier>(Allocator.Temp);
            foreach (CartBarrier b in all) if (b.Cart == cart) { barrier = b; return true; }
            barrier = default;
            return false;
        }

        /// <summary>A câmera no lugar, com a ferramenta da rampa (ou da ponte) na mão.</summary>
        public void GoToBarrier(int3 at, bool bridge)
        {
            CloseWindow();
            Rig?.ToSurface();
            Rig?.JumpTo(new Vector3(at.x + 0.5f, at.y, at.z + 0.5f));
            PickTool(bridge ? Tool.Bridge : Tool.Ramp);
            _refresh = 0f;
        }
    }
}
