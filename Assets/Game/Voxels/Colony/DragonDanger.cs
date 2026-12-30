using Hearth.Fighting;
using Hearth.Sheets;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// As marcas do Rubro no índice do perigo (BASE-5, 3.15), só de leitura: enquanto ele não é ficha, a esquiva
    /// o vê por aqui. Cada área é a que a conta dele fere (<see cref="DragonFury"/>, <see cref="DragonSystem"/>).
    /// O rugido e as asas não entram: não ferem. Some quando ele virar ficha.
    /// </summary>
    public static class DragonDanger
    {
        public static bool Any(EntityManager em, Entity colony) =>
            (em.HasComponent<DragonFuryState>(colony) && em.GetComponentData<DragonFuryState>(colony).Special is DragonSpecial.Dive or DragonSpecial.Magma or DragonSpecial.Breath)
            || (em.HasBuffer<DragonFireTrail>(colony) && em.GetBuffer<DragonFireTrail>(colony, true).Length > 0);

        /// <param name="rate">Segundos do relógio do jogo por segundo de ficha.</param>
        public static void Read(EntityManager em, Entity colony, double rate, ref DangerField danger)
        {
            ushort side = CombatSheets.IndexOf(CombatSheets.Side, "dragao");
            if (side == SheetIds.None) return;
            if (em.HasBuffer<DragonFireTrail>(colony))
                foreach (DragonFireTrail t in em.GetBuffer<DragonFireTrail>(colony, true)) danger.Burning.Add(t.Cell);
            if (!em.HasComponent<DragonFuryState>(colony)) return;
            DragonFuryState f = em.GetComponentData<DragonFuryState>(colony);
            var area = new DangerArea { Lands = f.Ends / rate, Side = (byte)side, Strike = SheetIds.None };
            switch (f.Special)
            {
                case DragonSpecial.Dive:
                    area.Area = new StrikeArea { Kind = ShapeKind.Line, At = f.At, Dir = f.Dir, Length = f.Length, Width = 2f * f.Radius, Slack = 0.5f, Height = DragonFuryRules.HitHeight };
                    danger.Add(area);
                    break;
                case DragonSpecial.Breath when f.Air:
                    area.Area = new StrikeArea { Kind = ShapeKind.Line, At = f.At, Dir = f.Dir, Length = f.Length, Width = 2f * f.Radius, Slack = 0.5f, Height = 12f };
                    danger.Add(area);
                    break;
                case DragonSpecial.Breath:
                    area.Area = new StrikeArea { Kind = ShapeKind.Cone, At = f.At, Dir = f.Dir, Length = f.Length, ConeCos = 0.7f, Height = 12f };
                    danger.Add(area);
                    break;
                case DragonSpecial.Magma when em.HasBuffer<DragonMagmaMark>(colony):
                    foreach (DragonMagmaMark m in em.GetBuffer<DragonMagmaMark>(colony, true))
                    {
                        area.Area = new StrikeArea { Kind = ShapeKind.Circle, At = m.Centre, Radius = m.Radius, Height = DragonFuryRules.HitHeight };
                        area.Lands = m.LandsAt / rate;
                        danger.Add(area);
                    }
                    break;
            }
        }
    }
}
