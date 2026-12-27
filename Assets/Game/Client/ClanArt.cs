using System.Collections.Generic;
using Hearth.Village;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A cor de cada clã orc (EXTRA-11): no pano dos modelos (a túnica do orc, as listras da tenda, os
    /// trapos do totem) e ao lado do nome na tela. Nunca no rosto nem na pele.
    /// </summary>
    public static class ClanArt
    {
        /// <summary>Quanto a sombra do pano escurece.</summary>
        const float Shade = 0.8f;
        /// <summary>A peça de um modelo que é pano.</summary>
        enum Part { Tunic, Tent, Totem }

        static readonly Dictionary<int, ClanId> s_clans = new Dictionary<int, ClanId>();
        static ClanId s_front;

        public static Color Cloth(ClanId clan)
        {
            float3 c = ClanRules.Of(clan).Cloth;
            return new Color(c.x, c.y, c.z);
        }

        /// <summary>Uma vez por quadro, antes de desenhar: de que clã é cada acampamento.</summary>
        public static void Refresh(EntityManager em)
        {
            s_clans.Clear();
            s_front = ClanId.None;
            foreach (Entity e in OrcCamps.All(em, cleared: true))
            {
                OrcCamp c = em.GetComponentData<OrcCamp>(e);
                s_clans[c.CampId] = c.Clan;
                if (c.Front) s_front = c.Clan;
            }
        }

        /// <summary>O clã de quem guarda o número de um acampamento (0: o de frente).</summary>
        public static ClanId Of(int campId) => campId == 0 ? s_front : s_clans.TryGetValue(campId, out ClanId c) ? c : ClanId.None;

        /// <summary>O clã de um orc: o do acampamento dele ou, na migração, o do clã em viagem.</summary>
        public static ClanId Of(EntityManager em, Entity orc, int campId) =>
            em.HasComponent<EventOrc>(orc) && Migration.OfClan(em.GetComponentData<EventOrc>(orc).Kind) ? Migration.Of(em).Who : Of(campId);

        public static Texture2D Tunic(ClanId clan) => Paint(clan, Part.Tunic);
        public static Texture2D Tent(ClanId clan) => Paint(clan, Part.Tent);
        public static Texture2D Totem(ClanId clan) => Paint(clan, Part.Totem);

        static Texture2D Paint(ClanId clan, Part part)
        {
            if (clan == ClanId.None) return null;
            Color c = Cloth(clan), dark = new Color(c.r * Shade, c.g * Shade, c.b * Shade);
            return part switch
            {
                Part.Tunic => VoxArt.Palette("cla-tunica-" + (int)clan, new Dictionary<string, Color> { ["LEATHER"] = c, ["LEATHER_SHADE"] = dark }),
                Part.Tent => VoxArt.Palette("cla-tenda-" + (int)clan, new Dictionary<string, Color> { ["LEATHER_SHADE"] = c }),
                _ => VoxArt.Palette("cla-totem-" + (int)clan, new Dictionary<string, Color> { ["TERRACOTTA_DARK"] = c }),
            };
        }

        /// <summary>O nome do clã com um quadrado do pano dele.</summary>
        public static VisualElement Tag(ClanId clan)
        {
            var row = Cozy.Row(0);
            row.name = "clan-tag";
            row.style.alignItems = Align.Center;
            row.style.marginRight = 8;
            var square = new VisualElement();
            square.style.width = square.style.height = 14;
            square.style.marginRight = 6;
            square.style.backgroundColor = Cloth(clan);
            Cozy.Border(square, Cozy.Contorno, 2f);
            row.Add(square);
            row.Add(Cozy.Txt(ClanRules.Name(clan), 14f, Cozy.Creme));
            return row;
        }
    }
}
