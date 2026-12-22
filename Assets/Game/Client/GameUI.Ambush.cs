using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// H2-3: a escolta da carroça e o "Mandar ajuda" de um encontro na estrada. PROVISÓRIO até o
    /// mockup da ficha da carroça (H2-2): linhas na janela Postos, na do vizinho e na faixa de Defesa.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>Escolta: quem vai (clique tira) e "+ escolta" (o lutador livre mais perto da carroça entra).</summary>
        VisualElement EscortRow(Entity cart)
        {
            EntityManager em = Em;
            var row = Cozy.Row(4);
            row.style.flexWrap = Wrap.Wrap;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 6;
            if (cart == Entity.Null || !em.Exists(cart)) return row;
            List<Entity> escort = Ambushes.Escort(em, cart);
            row.Add(Cozy.Txt($"Escolta {escort.Count}/{CartRules.EscortMost}", 12f, Cozy.CremeSuave));
            foreach (Entity v in escort)
            {
                Entity who = v;
                Button b = Cozy.Button(em.GetComponentData<Villager>(v).Name.ToString(), () => { Ambushes.SetEscort(Em, cart, who, false); RenderWindow(); }, Cozy.CreamDark, 11f);
                b.tooltip = "Tirar da escolta";
                row.Add(b);
            }
            Entity next = NextEscort(cart);
            Button add = Cozy.Button("+ escolta", () => { if (next != Entity.Null) Ambushes.SetEscort(Em, cart, next, true); RenderWindow(); }, Cozy.Sage, 11f);
            add.SetEnabled(next != Entity.Null && escort.Count < CartRules.EscortMost);
            add.tooltip = next != Entity.Null ? $"{em.GetComponentData<Villager>(next).Name} · fora da defesa da vila enquanto viaja" : "Sem lutador livre";
            row.Add(add);
            return row;
        }

        /// <summary>O lutador livre mais perto da carroça que ainda não escolta nenhuma.</summary>
        Entity NextEscort(Entity cart)
        {
            EntityManager em = Em;
            float3 at = VillagerBody.Centre(em.GetComponentData<Cart>(cart).Cell);
            Entity best = Entity.Null;
            float d = float.MaxValue;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (!Ambushes.CanEscort(em, v) || Ambushes.EscortOf(em, v) != Entity.Null) continue;
                float here = math.distancesq(em.GetComponentData<VillagerBody>(v).Position, at);
                if (here >= d) continue;
                d = here;
                best = v;
            }
            return best;
        }

        /// <summary>Mandar ajuda: um botão por assentamento com lutadores livres (vão todos os de lá).</summary>
        VisualElement HelpRow(int3 spot)
        {
            EntityManager em = Em;
            var row = Cozy.Row(4);
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = 4;
            var places = new List<Entity> { Settlements.Village(em) };
            foreach (Entity post in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.Phase == OutpostPhase.Founded && p.Place != Entity.Null) places.Add(p.Place);
            }
            foreach (Entity place in places)
            {
                List<Entity> fighters = Ambushes.Helpers(em, place);
                if (fighters.Count == 0) continue;
                string name = place == Settlements.Village(em) ? "da vila" : "do posto";
                Button b = Cozy.Button($"Mandar ajuda {name} · {fighters.Count}", () =>
                {
                    string why = null;
                    // EXTRA-2: pelo caminho traçado, se houver.
                    if (!WithWay("ajuda", () => Ambushes.SendHelp(Em, spot, fighters, out why))) ToolController.Instance.Message = "Não deu: " + why + ".";
                    else _wayDrafts.Remove("ajuda");
                    RenderWindow();
                }, Cozy.Terracotta, 11f);
                b.tooltip = "Viajam até lá e entram na luta ao chegar";
                row.Add(b);
            }
            if (row.childCount == 0) row.Add(Cozy.Txt("Sem lutador livre para mandar.", 11f, Cozy.CremeSuave));
            else row.Add(WayButton("ajuda", "a emboscada", Defense.RallyPoint(em), spot, false, RenderWindow)); // EXTRA-2
            return row;
        }

        /// <summary>Os encontros na estrada com orcs (faixa de Defesa): quem está de pé, ver o lugar e mandar ajuda.</summary>
        void AmbushLines(VisualElement box, EntityManager em)
        {
            var sides = new List<Entity>();
            foreach (Entity m in Ambushes.Meetings(em))
            {
                Ambushes.Sides(em, m, sides);
                int orcs = 0, ours = 0;
                bool village = false, neighbour = false;
                foreach (Entity g in sides)
                {
                    TravelGroup t = em.GetComponentData<TravelGroup>(g);
                    if (t.Faction == TravelFaction.Village) village = true;
                    if (t.Faction == TravelFaction.Neighbour) neighbour = true;
                    foreach (TravelMember x in em.GetBuffer<TravelMember>(g, true))
                    {
                        if (!Travel.Standing(em, x.Member)) continue;
                        if (t.Faction == TravelFaction.Orcs) orcs++;
                        else ours++;
                    }
                }
                if (!village && !neighbour) continue;
                int3 spot = em.GetComponentData<TravelMeeting>(m).Cell;
                if (neighbour && !village && Ambushes.SettlementDistance(em, VillagerBody.Centre(spot)) > CartRules.NeighbourHelpReach) continue;
                string who = neighbour && !village ? "Caravana vizinha em apuros" : "Emboscada na estrada";
                box.Add(Cozy.Txt($"{who}: {orcs} {(orcs == 1 ? "orc" : "orcs")} de pé, {ours} dos nossos.", 12f, Cozy.Creme, wrap: true));
                var row = Cozy.Row(4);
                row.Add(Cozy.Button("Ver", () => { CloseSubmenu(); Rig?.MoveTo(new Vector3(spot.x + 0.5f, spot.y + 1f, spot.z + 0.5f)); }, Cozy.CreamDark, 11f));
                box.Add(row);
                box.Add(HelpRow(spot));
            }
        }
    }
}
