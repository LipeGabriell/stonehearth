using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Quarta marca A (escolhida em 20/12): quem já guarda três e ganha mais uma escolhe qual sai,
    /// ou fica com as três de antes. A janela abre sozinha quando nenhuma outra está aberta.
    /// </summary>
    public partial class GameUI
    {
        Entity _markOf;
        VillagerMark _markLeaves;

        /// <summary>Alguém com uma marca esperando a escolha: a janela dele (só sem outra janela aberta).</summary>
        void OfferPendingMark()
        {
            if (WindowOpen) return;
            EntityManager em = Em;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerLife>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
                if (Marks.Pending(em, v) != VillagerMark.None) { OpenFourthMark(v); return; }
        }

        public void OpenFourthMark(Entity v)
        {
            _markOf = v;
            _markLeaves = VillagerMark.None;
            OpenWindow("marca");
        }

        void FourthMarkWindow()
        {
            EntityManager em = Em;
            VillagerMark pending = Marks.Pending(em, _markOf);
            if (pending == VillagerMark.None || !em.HasComponent<Villager>(_markOf)) { CloseWindow(); return; }
            Villager who = em.GetComponentData<Villager>(_markOf);
            _windowTitle.text = $"{who.Name} ganhou uma marca";

            VisualElement Mark(VillagerMark mark, string tag, Cozy.ChipKind tagKind, bool lit)
            {
                VisualElement box = Cozy.Inset(10f);
                box.style.borderTopWidth = box.style.borderBottomWidth = box.style.borderLeftWidth = box.style.borderRightWidth = lit ? 3 : 2;
                Color frame = lit ? (tagKind == Cozy.ChipKind.Alarm ? Cozy.AlarmeVivo : Cozy.Mel) : Cozy.Moldura;
                box.style.borderTopColor = box.style.borderBottomColor = box.style.borderLeftColor = box.style.borderRightColor = frame;
                var head = Cozy.Row(8);
                head.Add(Cozy.Icon("icons/estrela", Cozy.Mel, 18f));
                head.Add(Cozy.Txt(Marks.Name(mark), 14f, Cozy.Creme));
                if (tag != null) head.Add(Cozy.Chip(tag, tagKind));
                box.Add(head);
                Label effect = Cozy.Txt(Marks.Effect(mark), 11f, Cozy.CremeSuave, wrap: true);
                effect.style.marginTop = 4;
                box.Add(effect);
                return box;
            }

            Add(Mark(pending, "nova", Cozy.ChipKind.Honey, true));
            VisualElement section = Cozy.Section($"Só cabem {MarkRules.Most}", "icons/estrela");
            section.style.marginTop = 14;
            var three = Cozy.Row(0);
            three.style.alignItems = Align.Stretch;
            foreach (VillagerMark m in Marks.Of(who))
            {
                VillagerMark mark = m;
                bool leaving = _markLeaves == m;
                VisualElement box = Mark(m, leaving ? "sai" : null, Cozy.ChipKind.Alarm, leaving);
                box.name = "mark-" + m;
                box.style.flexGrow = 1;
                box.style.flexBasis = 0;
                box.style.marginRight = 10;
                box.RegisterCallback<ClickEvent>(_ => { _markLeaves = leaving ? VillagerMark.None : mark; Sounds.Ui("click", 0.3f); RenderWindow(); });
                three.Add(box);
            }
            section.Add(three);
            Add(section);

            Entity v = _markOf;
            Foot(Cozy.Btn("Ficar com as três de antes", () => { Marks.Resolve(Em, v, VillagerMark.None); CloseWindow(); }, small: false));
            Foot(Cozy.Grow());
            Button swap = Cozy.Btn(_markLeaves == VillagerMark.None ? $"Trocar por {Marks.Name(pending)}" : $"Trocar {Marks.Name(_markLeaves)} por {Marks.Name(pending)}", () =>
            {
                if (Marks.Resolve(Em, v, _markLeaves)) Sounds.Ui("confirm", 0.4f);
                CloseWindow();
            }, Cozy.BtnKind.Primary);
            swap.name = "mark-swap";
            swap.SetEnabled(_markLeaves != VillagerMark.None);
            Foot(swap);
        }
    }
}
