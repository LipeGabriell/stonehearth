using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        string _discoveryMessage;
        int3? _highlandLead;
        ulong? _discoverySeed;

        void AddRegionalDiscoveryPanel(VisualElement into)
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            using var config = Lookup.Of<VoxelWorldConfig>(em);
            ulong seed = config.GetSingleton<VoxelWorldConfig>().Seed;
            if (_discoverySeed != seed)
            {
                _discoverySeed = seed;
                _highlandLead = null;
                _discoveryMessage = null;
            }
            var panel = Cozy.Panel(Cozy.Column(), 10f);
            panel.style.marginTop = 10f;
            panel.Add(Cozy.Text("Diário de exploração", 14f, Cozy.WoodDark, bold: true));
            into.Add(panel);

            if (!string.IsNullOrEmpty(_discoveryMessage))
                DiscoveryText(panel, _discoveryMessage);

            if (!em.HasBuffer<RegionalSite>(colony) || em.GetBuffer<RegionalSite>(colony, true).Length == 0)
            {
                DiscoveryText(panel, "Leve um morador para dentro de uma caverna. Ordens de mineração e coleta ajudam a abrir o caminho.");
                int2 banner = em.GetComponentData<ColonyBanner>(colony).Cell.xz;
                if (CaveLead(em, config.GetSingleton<VoxelWorldConfig>(), banner, out int3 mouth, out float2 chamber, out bool skylight))
                {
                    panel.Add(Cozy.Button(skylight ? "Ver abertura no teto" : "Ver entrada na encosta",
                        () => ViewDiscovery(mouth, false), Cozy.Sage, 11f));
                    Entity scout = FindAvailableCartographer(em);
                    if (scout != Entity.Null)
                        panel.Add(Cozy.Button("Enviar cartógrafo à caverna", () =>
                        {
                            _discoveryMessage = RegionalDiscovery.Scout(Em, scout, mouth, chamber, out string why)
                                ? "Cartógrafo a caminho. A câmara entra no diário quando for alcançada." : why;
                            RenderWindow();
                        }, Cozy.CreamDark, 11f));
                }
                return;
            }

            DynamicBuffer<RegionalSite> sites = em.GetBuffer<RegionalSite>(colony, true);
            bool highlandMapped = false;
            for (int i = 0; i < sites.Length; i++)
            {
                RegionalSite site = sites[i];
                bool highland = site.Highland;
                highlandMapped |= highland;
                int2 chamber = site.Chamber;
                int3 point = site.Cultivated ? site.Bed : site.Entrance;
                int2 region = Regions.Of(point.xz) + 1;
                var card = Cozy.Column();
                card.style.marginTop = 6;
                string place = highland ? "Encosta gelada" : "Caverna";
                card.Add(Cozy.Text($"{place} · Região {region.x}, {region.y}", 12f, Cozy.WoodDark, bold: true));
                card.Add(Cozy.Button(highland ? "Ver encosta" : "Ver no subsolo", () => ViewDiscovery(point, !highland), Cozy.CreamDark, 11f));
                if (!site.Cultivated)
                {
                    if (highland)
                        DiscoveryText(card, "O horto fornece ervas para chás e ataduras inclusive no inverno.");
                    else
                        card.Add(Cozy.Button("Marcar cogumelos silvestres", () =>
                        {
                            int marked = RegionalDiscovery.MarkSamples(Em, Colony.Ensure(Em), chamber);
                            _discoveryMessage = marked > 0
                                ? "Coleta marcada. Os trabalhadores precisam de um caminho até os cogumelos."
                                : "Nenhum cogumelo disponível no trecho explorado. Procure mais fundo.";
                            RenderWindow();
                        }, Cozy.CreamDark, 11f));
                    card.Add(Cozy.Button(highland ? "Iniciar horto · 2 ervas" : "Iniciar cultivo · 2 cogumelos", () =>
                    {
                        _discoveryMessage = RegionalDiscovery.Plant(Em, Colony.Ensure(Em), chamber, out string why, highland)
                            ? "Cultivo iniciado. Mantenha o caminho aberto para a colheita." : why;
                        RenderWindow();
                    }, Cozy.Sage, 11f));
                    // H4-3: o horto de altitude também cultiva flor-da-neve (provisório até a tela própria).
                    if (highland)
                        card.Add(Cozy.Button($"Iniciar horto · {RegionalDiscovery.PlantCost} flores-da-neve", () =>
                        {
                            _discoveryMessage = RegionalDiscovery.Plant(Em, Colony.Ensure(Em), chamber, out string why, true, snowflower: true)
                                ? "Cultivo iniciado. Mantenha o caminho aberto para a colheita." : why;
                            RenderWindow();
                        }, Cozy.Sage, 11f));
                }
                else
                {
                    Label status = DiscoveryText(card, "");
                    Button harvest = Cozy.Button("Marcar colheita", () =>
                    {
                        _discoveryMessage = RegionalDiscovery.MarkCrop(Em, Colony.Ensure(Em), chamber, highland)
                            ? "Colheita marcada." : "A safra ainda não está pronta.";
                        RenderWindow();
                    }, Cozy.Sage, 11f);
                    card.Add(harvest);
                    Button abandon = Cozy.Button("Encerrar cultivo inundado", () =>
                    {
                        _discoveryMessage = RegionalDiscovery.AbandonFlooded(Em, Colony.Ensure(Em), chamber, highland)
                            ? "Cultivo encerrado. Você pode iniciar outro em chão seco." : "O cultivo já secou.";
                        RenderWindow();
                    }, Cozy.CreamDark, 11f);
                    card.Add(abandon);
                    void RefreshCrop()
                    {
                        EntityManager live = Em;
                        if (!live.Exists(colony) || !live.HasBuffer<RegionalSite>(colony)) return;
                        foreach (RegionalSite current in live.GetBuffer<RegionalSite>(colony, true))
                        {
                            if (current.Highland != highland || !current.Chamber.Equals(chamber)) continue;
                            VoxelReader world = VoxelReader.Create(live);
                            double now = live.GetComponentData<WorldTime>(colony).Seconds;
                            bool loaded = world.IsLoaded(current.Bed);
                            bool ready = loaded && !current.Flooded &&
                                world.Block(current.Bed) == RegionalDiscovery.CropOf(current) && world.Water(current.Bed) == 0;
                            status.text = !loaded ? "Cultivo fora da área ativa."
                                : current.Flooded ? "Cultivo inundado. Drene o piso para recuperar a safra."
                                : ready ? "Safra pronta."
                                : current.ReadyAt > now ? $"Crescendo · {math.ceil((current.ReadyAt - now) / WorldTime.DayLength * 24.0):0} h"
                                : highland ? "À espera de chão frio, seco e livre."
                                : "À espera de chão seco, livre e abrigado.";
                            harvest.SetEnabled(ready);
                            abandon.style.display = current.Flooded ? DisplayStyle.Flex : DisplayStyle.None;
                            break;
                        }
                    }
                    RefreshCrop();
                    card.schedule.Execute(RefreshCrop).Every(1000);
                }
                panel.Add(card);
            }
            if (!highlandMapped) AddHighlandLead(panel, em, colony);
        }

        (ulong Seed, int Version, int2 Size, byte Style, int2 Banner)? _caveLeadOf;
        (int3 Mouth, float2 Chamber, bool Skylight) _caveLead;

        /// <summary>The nearest cave opening, looked for once for each world and banner: it depends on nothing else,
        /// and the window is drawn again every few moments. Not finding one is not kept (the map may not be there yet).</summary>
        bool CaveLead(EntityManager em, in VoxelWorldConfig world, int2 banner, out int3 mouth, out float2 chamber, out bool skylight)
        {
            (ulong, int, int2, byte, int2) of = (world.Seed, world.GeneratorVersion, world.WorldSizeInColumns, world.TerrainStyle, banner);
            if (_caveLeadOf.HasValue && _caveLeadOf.Value.Equals(of))
            {
                (mouth, chamber, skylight) = _caveLead;
                return true;
            }
            if (!RegionalDiscovery.TryLead(VoxelWorldBootstrap.TerrainContextOf(em), banner, out mouth, out chamber, out skylight)) return false;
            _caveLeadOf = of;
            _caveLead = (mouth, chamber, skylight);
            return true;
        }

        void AddHighlandLead(VisualElement panel, EntityManager em, Entity colony)
        {
            if (!_highlandLead.HasValue)
            {
                panel.Add(Cozy.Button("Procurar uma encosta gelada", () =>
                {
                    EntityManager live = Em;
                    Entity home = Colony.Ensure(live);
                    TerrainContext terrain = VoxelWorldBootstrap.TerrainContextOf(live);
                    int2 origin = live.GetComponentData<ColonyBanner>(home).Cell.xz;
                    if (RegionalDiscovery.TryHighlandLead(terrain, origin, out int3 point))
                    {
                        _highlandLead = point;
                        _discoveryMessage = "O mapa indica uma encosta fria onde podem crescer ervas.";
                    }
                    else _discoveryMessage = "Nenhuma encosta fria adequada apareceu nesta região do mapa.";
                    RenderWindow();
                }, Cozy.CreamDark, 11f));
                return;
            }
            int3 lead = _highlandLead.Value;
            panel.Add(Cozy.Button("Ver a encosta gelada", () => ViewDiscovery(lead, false), Cozy.Sage, 11f));
            DiscoveryText(panel, "O frio pode causar resfriado. Proteja o cartógrafo com um colete ou prepare uma infusão.");
            Entity scout = FindAvailableCartographer(em);
            if (scout != Entity.Null)
            {
                if (!em.HasComponent<Equipment>(scout) || !em.GetComponentData<Equipment>(scout).Vest)
                {
                    if (Colony.Stock(em).Get(Item.Vest) == 0)
                        panel.Add(Cozy.Button("Como fazer o colete", () => ShowEquipmentGuide(Item.Vest), Cozy.CreamDark, 11f));
                    else panel.Add(Cozy.Button("Equipar colete · 1 do estoque", () =>
                    {
                        _discoveryMessage = RegionalDiscovery.EquipVest(Em, scout, out string why)
                            ? "O cartógrafo está protegido contra o frio." : why;
                        RenderWindow();
                    }, Cozy.CreamDark, 11f));
                }
                panel.Add(Cozy.Button("Enviar cartógrafo à encosta", () =>
                {
                    _discoveryMessage = RegionalDiscovery.ScoutHighland(Em, colony, scout, lead, out string why)
                        ? "Cartógrafo a caminho da encosta." : why;
                    RenderWindow();
                }, Cozy.CreamDark, 11f));
            }
        }

        static Label DiscoveryText(VisualElement into, string text)
        {
            Label label = Cozy.Text(text, 11f, Cozy.InkSoft);
            label.style.whiteSpace = WhiteSpace.Normal;
            into.Add(label);
            return label;
        }

        void ViewDiscovery(int3 point, bool underground)
        {
            CloseWindow();
            ViewSlice.Set(Em, underground ? point.y + 1 : ViewSlice.Off);
            Rig?.MoveTo(new Vector3(point.x + 0.5f, point.y, point.z + 0.5f));
        }
    }
}
