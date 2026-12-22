using Hearth.Village;
using Unity.Entities;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        /// <summary>H3-3: o painel de governo é provisório (GameUI.Governo.cs) até o Felipe escolher o mockup Governo-A.</summary>
        VisualElement GovernmentPanel(EntityManager em) => GovernoPanel(em);
    }
}
