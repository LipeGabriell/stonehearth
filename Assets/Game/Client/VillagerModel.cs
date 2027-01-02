using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// What a villager looks like, read from their looks seed: skin, hair colour and style, a
    /// beard or not, and build. The same numbers drive the 3D body and the pixel bust.
    /// </summary>
    public static class VillagerLooks
    {
        public const int HairStyles = 5; // short, long, bun, ponytail, cropped

        static readonly Color[] Skins = { Cozy.Hex(0xF2CDA8), Cozy.Hex(0xE3B48C), Cozy.Hex(0xC48D64), Cozy.Hex(0x9C6B48), Cozy.Hex(0x75502F) };
        // The first seven are the old colours; then three reds: copper, ginger, strawberry.
        static readonly Color[] Hairs = { Cozy.Hex(0x3B2A1E), Cozy.Hex(0x6B4426), Cozy.Hex(0xA8683A), Cozy.Hex(0xD9B26A), Cozy.Hex(0x8A8A8A), Cozy.Hex(0x2C2C34), Cozy.Hex(0xB5523B),
            Cozy.Hex(0xA34A26), Cozy.Hex(0xC9692E), Cozy.Hex(0xC98466) };

        // A villager's "look" here is their face (Villager.VisualLook): chosen fields, or derived
        // from the look as before (Appearance).
        public static Color Skin(uint look) => Skins[Appearance.Skin(look)];
        public static Color Hair(uint look) => Hairs[Appearance.Hair(look)];
        /// <summary>0 short, 1 long, 2 bun, 3 ponytail, 4 cropped.</summary>
        public static int HairStyle(uint look) => Appearance.Style(look);
        /// <summary>About one in four has a beard.</summary>
        public static bool Beard(uint look) => Appearance.Beard(look);
        public static int AccentIndex(uint look) => Appearance.Accent(look);
        /// <summary>A slimmer torso for some.</summary>
        public static bool Slim(uint look) => ((look >> 15) & 1u) == 1u;

        public static readonly Color Trousers = Cozy.Hex(0x5E5446);
        public static readonly Color Denim = Cozy.Hex(0x5B7393);
        public static readonly Color Boots = Cozy.Hex(0x4A3826);
        public static readonly Color Mouth = Cozy.Hex(0xB86E5E);
        public static readonly Color TraderRobe = Cozy.Hex(0x7E5E9C);
        public static readonly Color TraderHat = Cozy.Hex(0x5C4474);

        public static Color Shirt(Profession p, bool trader) => trader ? TraderRobe : (Color)(Color32)Professions.Shirt(p);

        /// <summary>Hat of a profession (clear for none).</summary>
        public static Color Hat(Profession p) => p switch
        {
            Profession.Farmer => Cozy.Hex(0xE3C77E),
            Profession.Carpenter => Cozy.Hex(0x8A6239),
            Profession.Cook => Cozy.Hex(0xFAF6EE),
            Profession.Smith => Cozy.Hex(0x5E5446),
            Profession.Mason => Cozy.Hex(0xB0B6BF),
            Profession.Fisher => Cozy.Hex(0x5C86A0),
            Profession.Shepherd => Cozy.Hex(0xA08460),
            Profession.Trapper => Cozy.Hex(0x6C7E54),
            Profession.Guard => Cozy.Hex(0x96403A),
            Profession.Archer => Cozy.Hex(0x567046),
            Profession.Knight => Cozy.Hex(0x788096),
            Profession.Healer => Cozy.Hex(0xECE6D6),
            Profession.Cartographer => Cozy.Hex(0x806896),
            Profession.Weaver => Cozy.Hex(0x9678AA),
            Profession.Bard => Cozy.Hex(0xB0486C),
            Profession.Tanner => Cozy.Hex(0x7A5638),
            Profession.Engineer => Cozy.Hex(0x70645A),
            Profession.Alchemist => Cozy.Hex(0x5C7896),
            Profession.FireMage => Cozy.Hex(0xB04028), // H4-6: o vermelho do traje do Mago (marfim e cobre)
            Profession.Druid => Cozy.Hex(0x547850), // H4-5: o verde do traje do Druida
            _ => Color.clear,
        };
    }

    /// <summary>
    /// The villager, drawn from voxel-art parts (Resources/Vox/villager) in the floating-limbs
    /// style: boots and mitten hands are not joined to the body, so they move freely. A torso per
    /// outfit, a big head (with a closed-eyes variant) with hair, beard and hat stacked on it, and
    /// the tool in the working hand. Animated: walking (steps and swinging hands), standing
    /// (breathing, looking about, blinking), working (a raise-and-strike with the tool),
    /// carrying (both hands in front) and sleeping.
    ///
    /// Heights in model voxels (a tenth of a block) from the feet: boots 0..4, torso 5..15,
    /// hands around 6..11, head 15..28, hair to 30.
    /// </summary>
    public static class VillagerModel
    {
        const float V = 0.1f;
        // Pivot heights in model voxels from the feet: boots' centre, torso bottom, hands' centre, neck.
        const float BootY = 1.5f, TorsoY = 5.5f, HandY = 8.5f, HeadY = 14.5f;
        /// <summary>Lying in bed: the body's axis this high above the floor.</summary>
        const float LieHeight = 1.7f;
        /// <summary>Lying in bed: the body drawn this far on from the use point (in the bed's foot
        /// cell) towards the foot, so the head rests by the headboard of a three-block bed.</summary>
        const float LieAlong = 0.5f;
        /// <summary>Seated on a chair: the torso's bottom voxel on the cushion (its top 0.9 up).</summary>
        const float SeatTorsoY = 9.5f;
        /// <summary>How far back from a station's edge a villager stands, past the cell's middle.</summary>
        const float StationGap = 0.5f;

        enum Use { None, Push, Lie, Nap, Sit, Eat, Station, Window, Cart, Pull, SitGround, Stretch, Chat, Cheer }

        /// <summary>Who is cheering (better at their trade) and since when (Time.time).</summary>
        static readonly System.Collections.Generic.Dictionary<Entity, float> s_cheers = new System.Collections.Generic.Dictionary<Entity, float>();
        /// <summary>How long a cheer lasts: two hops with the arms up, then a fist pumped.</summary>
        public const float CheerSeconds = 1.8f;

        /// <summary>A little celebration now: a hop or two, an arm up, a happy face.</summary>
        public static void Cheer(Entity v, float now) => s_cheers[v] = now;

        /// <summary>Seconds into their cheer, or -1 if they are not cheering.</summary>
        static float CheerAge(Entity v)
        {
            if (!s_cheers.TryGetValue(v, out float since)) return -1f;
            float age = Time.time - since;
            if (age >= 0f && age < CheerSeconds) return age;
            s_cheers.Remove(v);
            return -1f;
        }

        /// <summary>How far ahead of the feet a wheelbarrow stands while pushed (its handles in
        /// the hands), in blocks.</summary>
        const float CartAhead = 1.8f;
        /// <summary>A estocada da lança: a mão de trás (x, acima da mão parada, de onde a onde em z), o
        /// ângulo da haste para o meio e a distância da outra mão na haste (voxels).</summary>
        const float ThrustX = 8.5f, ThrustUp = 2f, ThrustBack = 3f, ThrustOut = 8f, ThrustYaw = 12f, ThrustReach = 9f;

        static readonly string[] HairNames = { "short", "long", "bun", "ponytail", "cropped" };

        static readonly string[] Hairs = System.Array.ConvertAll(HairNames, n => "villager/hair_" + n), HairsUnderHat = System.Array.ConvertAll(HairNames, n => "villager/hair_" + n + "_hat");

        public static string HairName(int style) => HairNames[Mathf.Clamp(style, 0, HairNames.Length - 1)];
        public static string OutfitName(Profession p, bool trader) => Outfit(p, trader);
        public static string HatName(Profession p, bool trader) => HatOf(p, trader);

        static string Outfit(Profession p, bool trader) => trader ? "trader" : p switch
        {
            Profession.Farmer => "farmer",
            Profession.Carpenter => "carpenter",
            Profession.Cook => "cook",
            Profession.Smith => "carpenter",  // a leather apron
            Profession.Mason => "carpenter",
            _ => "worker",
        };

        /// <summary>Druida e Mago de fogo vestem o traje aprovado (arte H4, Tools/voxart/h4.py): o
        /// manto no lugar do torso, o cajado na mão e, no Druida, a galhada com a coroa de folhas.</summary>
        static bool Robed(Profession p, bool trader) => !trader && (p == Profession.Druid || p == Profession.FireMage);

        /// <summary>No traje, as mãos ficam tanto (voxels) mais longe do corpo, de cada lado: passam
        /// por fora do manto e embaixo das mangas e ombreiras, nos mesmos movimentos.</summary>
        public const float RobeHands = 2f;

        public const string DruidStaff = "villager/tool_druidstaff", FireStaff = "villager/tool_firestaff";

        /// <summary>O torso desenhado: o do traje (com a barba, o peito livre para ela; com o rabo de
        /// cavalo, a fenda nas costas; na cadeira, sem a capa que passaria pelo encosto) ou o da roupa
        /// do ofício.</summary>
        public static string TorsoPath(Profession p, bool trader, uint look, bool seated = false, bool door = false)
        {
            if (!Robed(p, trader)) return PlainTorso(p, trader);
            int style = HairStyleOf(look, p, trader);
            return "villager/torso_" + (p == Profession.Druid ? "druid" : "firemage")
                + (VillagerLooks.Beard(look) ? "_beard" : "") + (style == 3 ? "_tail" : "") + (seated ? "_seat" : door ? "_door" : "");
        }

        /// <summary>O cabelo de quem veste o traje: o comprido vai preso em rabo de cavalo (solto, ele
        /// entraria no manto quando a cabeça vira).</summary>
        public static int HairStyleOf(uint look, Profession p, bool trader)
        {
            int style = VillagerLooks.HairStyle(look);
            return Robed(p, trader) && style == 1 ? 3 : style;
        }

        static string PlainTorso(Profession p, bool trader) => Outfit(p, trader) switch
        {
            "trader" => "villager/torso_trader", "farmer" => "villager/torso_farmer", "carpenter" => "villager/torso_carpenter", "cook" => "villager/torso_cook",
            _ => "villager/torso_worker",
        };

        static string HatPath(string hat) => hat switch
        {
            "trader" => "villager/hat_trader", "farmer" => "villager/hat_farmer", "carpenter" => "villager/hat_carpenter", "cook" => "villager/hat_cook",
            _ => "villager/hat_mayor",
        };

        static string HatOf(Profession p, bool trader) => trader ? "trader" : p switch
        {
            Profession.Farmer => "farmer",
            Profession.Carpenter => "carpenter",
            Profession.Cook => "cook",
            _ => null,
        };

        static int s_mayorFrame = -1, s_mayorId;

        /// <summary>The mayor's id, looked up once a frame.</summary>
        static int MayorIdNow(EntityManager em)
        {
            if (s_mayorFrame != Time.frameCount)
            {
                s_mayorFrame = Time.frameCount;
                s_mayorId = Mayors.MayorId(em);
                Origin = ColonyOrigin.Of(em);
            }
            return s_mayorId;
        }

        /// <summary>
        /// What a villager shows they carry and wear, socket by socket: models under
        /// Resources/Vox/villager, null for nothing. For now it comes from Equipment (helmet, vest)
        /// and the trade (a fighter's sword and shield, the archer's bow and quiver); equipment
        /// slots will fill it later without the drawing changing.
        /// </summary>
        public struct Gear
        {
            /// <summary>Over the head instead of the hat; the hair is hidden under it.</summary>
            public string Head;
            /// <summary>The torso drawn instead of the outfit's: armour over the clothes.</summary>
            public string Body;
            /// <summary>No rosto, por cima da barba (a máscara de ervas).</summary>
            public string Face;
            /// <summary>In the right hand while working (the trade's tool or weapon).</summary>
            public string MainHand;
            /// <summary>In the left hand whenever the hands are free (a shield).</summary>
            public string OffHand;
            /// <summary>On the back, standing (a quiver).</summary>
            public string Back;
            /// <summary>Boots drawn instead of the plain ones.</summary>
            public string Feet;
            /// <summary>Held in both hands (the bow): no off-hand, a pose of its own.</summary>
            public bool TwoHanded;
        }

        /// <summary>A lança da milícia na mão (lote 1, lança B): golpeia em estocada, não de cima.</summary>
        public const string Spear = "villager/tool_spear";

        public static Gear GearOf(EntityManager em, Entity v, Profession job, bool trader)
        {
            var gear = new Gear { MainHand = trader ? null : ToolOf(job) };
            if (!trader && (job == Profession.Guard || job == Profession.Knight))
                gear.OffHand = "villager/tool_shield";
            if (!trader && job == Profession.Archer)
            {
                gear.TwoHanded = true;
                gear.Back = "villager/back_quiver";
            }
            // H2-6: a arma de milícia na mão (a lança B do lote 1, com a estocada; a funda).
            if (!trader && em.HasComponent<Hearth.Village.Militiaman>(v))
            {
                Hearth.Village.MilitiaWeapon w = em.GetComponentData<Hearth.Village.Militiaman>(v).Weapon;
                if (w == Hearth.Village.MilitiaWeapon.Spear) gear.MainHand = VoxArt.Has(Spear) ? Spear : "villager/tool_sword";
                else if (w == Hearth.Village.MilitiaWeapon.Sling) gear.MainHand = "villager/tool_sling";
            }
            if (em.HasComponent<Equipment>(v)) Dress(ref gear, em.GetComponentData<Equipment>(v));
            return gear;
        }

        public const string StarBlade = "villager/tool_starblade", DragonHelm = "villager/hat_dragon", SalamanderHood = "villager/hood_salamander";
        const string DragonBody = "villager/torso_dragon";
        /// <summary>Quanto os braços de quem veste a armadura de dragão abrem a mais na luta (voxels de cada lado).</summary>
        const float DragonArms = 3f;
        const string PaddedVest = "villager/torso_vest";

        /// <summary>As roupas do lote 3 (Tools/voxart/roupas.py) são largas como o traje do Druida: as mãos vão mais por
        /// fora, o cabelo comprido vai preso e o torso tem os mesmos recortes.</summary>
        static bool Broad(in Gear gear) => gear.Body != null && gear.Body != PaddedVest;

        public static bool BroadBody(in Gear gear) => Broad(gear);

        /// <summary>O torso da roupa vestida, recortado para quem a veste: livre para a barba (ou a máscara), para o rabo de
        /// cavalo, para o encosto da cadeira, ou estreito na porta.</summary>
        public static string BodyPath(in Gear gear, uint look, bool seated = false, bool door = false)
        {
            if (!Broad(gear)) return gear.Body;
            int style = VillagerLooks.HairStyle(look);
            return gear.Body + (VillagerLooks.Beard(look) || gear.Face != null ? "_beard" : "")
                + (gear.Head != DragonHelm && gear.Head != SalamanderHood && (style == 1 || style == 3) ? "_tail" : "") + (seated ? "_seat" : door ? "_door" : "");
        }

        /// <summary>As peças de vestir, por cima do que o ofício já mostra (a prévia da ficha experimenta outras).</summary>
        public static void Dress(ref Gear gear, in Equipment worn)
        {
            gear.Head = worn.Scales ? DragonHelm : worn.Suit ? SalamanderHood : worn.Helmet ? "villager/hat_helmet" : null;
            gear.Body = worn.Scales ? DragonBody : worn.Suit ? "villager/torso_salamander" : worn.Coat ? "villager/torso_furcoat"
                : worn.ScaleVest ? "villager/torso_scalevest" : worn.Vest ? PaddedVest : null;
            // O capuz de salamandra já tem o respirador dele.
            gear.Face = !worn.Mask || worn.Suit ? null : worn.Scales ? "villager/mask_herbs_dragon" : worn.Helmet ? "villager/mask_herbs_helmet" : "villager/mask_herbs";
            if (gear.MainHand == "villager/tool_sword" && worn.StarBlade) gear.MainHand = StarBlade;
        }

        static string ToolOf(Profession p) => p switch
        {
            Profession.Farmer => "villager/tool_hoe",
            Profession.Carpenter => "villager/tool_saw",
            Profession.Cook => "villager/tool_ladle",
            Profession.Fisher => "villager/tool_rod",
            Profession.Shepherd => "villager/tool_crook",
            Profession.Trapper => "villager/tool_snare",
            Profession.Guard or Profession.Knight => "villager/tool_sword",
            Profession.Archer => "villager/tool_bow",
            Profession.Healer => "villager/tool_ladle",
            Profession.Weaver => "villager/tool_spindle",
            Profession.Bard => "villager/tool_lute",
            Profession.Druid => "villager/tool_druidstaff",
            Profession.FireMage => "villager/tool_firestaff",
            _ => "villager/tool_mallet",
        };

        static readonly Color[] Accents = { Cozy.Terracotta, Cozy.Honey, Cozy.Sky, Cozy.Berry, Cozy.Sage };
        static readonly Color[] Eyes = { Cozy.Hex(0x4B3B2C), Cozy.Hex(0x4B3B2C), Cozy.Hex(0x3E4E66), Cozy.Hex(0x4A5A3A) };

        static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        /// <summary>The villager's palette: their skin, hair, clothes and accent colour.</summary>
        /// <summary>The village's origin colours the trousers (set once a frame by the drawing).</summary>
        public static ColonySetup.Origin Origin;

        static Color OriginTrousers(ColonySetup.Origin o) => o switch
        {
            ColonySetup.Origin.Mountain => Cozy.Hex(0x5A6270),
            ColonySetup.Origin.Coast => Cozy.Hex(0x3F5674),
            _ => VillagerLooks.Trousers,
        };

        static readonly Dictionary<(uint, Profession, bool, ColonySetup.Origin), Texture2D> s_palettes = new Dictionary<(uint, Profession, bool, ColonySetup.Origin), Texture2D>();

        public static Texture2D PaletteOf(uint look, Profession job, bool trader)
        {
            if (!s_palettes.TryGetValue((look, job, trader, Origin), out Texture2D palette) || palette == null)
                s_palettes[(look, job, trader, Origin)] = palette = MakePalette(look, job, trader);
            return palette;
        }

        static Texture2D MakePalette(uint look, Profession job, bool trader)
        {
            string key = $"{look}:{(int)job}:{trader}:{(int)Origin}";
            Color skin = VillagerLooks.Skin(look);
            Color hair = VillagerLooks.Hair(look);
            Color shirt = VillagerLooks.Shirt(job, trader);
            Color pants = job == Profession.Farmer && !trader ? VillagerLooks.Denim : trader ? VillagerLooks.Trousers : OriginTrousers(Origin);
            Color accent = Accents[VillagerLooks.AccentIndex(look) % Accents.Length];
            var slots = new Dictionary<string, Color>
            {
                ["SKIN"] = skin, ["SKIN_SHADE"] = Shade(skin, 0.86f), ["SKIN_BLUSH"] = Color.Lerp(skin, Cozy.Berry, 0.35f),
                ["HAIR"] = hair, ["HAIR_SHADE"] = Shade(hair, 0.8f), ["HAIR_LIGHT"] = Color.Lerp(hair, Color.white, 0.18f),
                ["SHIRT"] = shirt, ["SHIRT_SHADE"] = Shade(shirt, 0.82f), ["SHIRT_LIGHT"] = Color.Lerp(shirt, Color.white, 0.15f),
                ["PANTS"] = pants, ["PANTS_SHADE"] = Shade(pants, 0.82f),
                ["CLOTH"] = accent, ["CLOTH_SHADE"] = Shade(accent, 0.85f), ["CLOTH_LIGHT"] = Color.Lerp(accent, Color.white, 0.2f),
                ["EYE"] = Eyes[(look >> 20) % (uint)Eyes.Length],
            };
            return VoxArt.Palette(key, slots);
        }

        static Matrix4x4 At(Matrix4x4 parent, float x, float y, float z, Quaternion rotation) =>
            parent * Matrix4x4.TRS(new Vector3(x, y, z) * V, rotation, Vector3.one);

        public static void Draw(EntityManager em, Entity v, float time, bool selected) =>
            Draw(em, v, time, selected, null);

        internal static void Draw(EntityManager em, Entity v, float time, bool selected, FoundationArrival.Pose? entrance)
        {
            if (ClipProbe.Recording) ClipProbe.Owner = $"villager#{v.Index}";
            Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            bool pulling = !entrance.HasValue && OutpostRenderSystem.PlaceTraveller(em, v, ref body);
            if (!entrance.HasValue) DragonArt.Toss(em, villager.Id, ref body);
            Carrying carrying = em.HasComponent<Carrying>(v) ? em.GetComponentData<Carrying>(v) : default;
            bool walking = em.HasComponent<PathState>(v) && em.GetComponentData<PathState>(v).Active;
            if (entrance.HasValue)
            {
                var pose = entrance.Value;
                body.Position = pose.Position;
                body.Heading = pose.Heading;
                body.Walk = pose.Step;
                body.Sleeping = body.Working = false;
                walking = pose.Walking;
                carrying = pose.Carrying;
            }
            else
            {
                // Na luta: o passo direto junto do inimigo, ou parado atrás de alguém.
                walking = body.Gait != VillagerGait.Waiting && (walking || body.Gait == VillagerGait.Stepping);
                body.Position.y += body.Rise;
            }
            uint look = villager.VisualLook;
            bool trader = villager.IsTrader;
            Profession job = villager.Profession;
            Texture2D palette = PaletteOf(look, job, trader);
            float seed = villager.Id * 1.37f;
            bool holding = carrying.Count > 0;
            VillagerTask task = em.HasComponent<VillagerTask>(v) ? em.GetComponentData<VillagerTask>(v) : default;
            // F-003: tirar água do poço e pegar arma no suporte não têm o golpe da ferramenta do ofício: de pé ali.
            bool atEase = task.Kind == TaskKind.Militia || (task.Kind == TaskKind.WaterField && task.Block == 1 && task.Step == 1);
            bool working = body.Working && !holding && !atEase;
            Gear gear = GearOf(em, v, job, trader);

            // ---- where the body is, and how it is used: each piece of furniture or station has its
            // pose (PartCatalog.UseOf / Workplaces), and the body takes it there.
            Quaternion facing = Quaternion.Euler(0, body.Heading * Mathf.Rad2Deg, 0);
            // Children are drawn smaller (the same model, scaled: no new overlaps).
            Matrix4x4 root = Matrix4x4.TRS(body.Position, facing, Vector3.one * (em.HasComponent<Child>(v) ? Families.ChildScale : 1f));
            bool Placed(Entity e) => e != Entity.Null && em.Exists(e) && em.HasComponent<MechanicalPart>(e);
            Use use = Use.None;
            bool contact = false;
            if (body.Sleeping)
                use = (task.Kind == TaskKind.Sleep || task.Kind == TaskKind.Visit) && Placed(task.Entity) ? Use.Lie : Use.Nap;
            else if (task.Kind == TaskKind.DrinkPotion && body.Working)
                use = Use.Eat; // H4-2, provisório: o gesto de comer até o de beber
            else if (task.Kind == TaskKind.Eat && body.Working)
                use = task.Index == 1 && Placed(task.Entity) ? Use.Sit : Use.Eat;
            else if (working && (task.Kind == TaskKind.Craft || task.Kind == TaskKind.BuildObject || task.Kind == TaskKind.BuildFire
                         || (task.Kind == TaskKind.Train && Placed(task.Entity) && em.GetComponentData<MechanicalPart>(task.Entity).Kind == PartKind.ApprenticeBench))
                     && Placed(task.Entity))
                use = Use.Station;
            else if (body.Working && task.Kind == TaskKind.Shutter)
                use = Use.Window;
            else if (body.Working && task.Kind == TaskKind.Leisure)
                // EXTRA-3, provisório até a arte: brincar com o mascote é sentar no chão diante dele.
                use = task.Index == Leisure.Campfire || task.Index == Leisure.PetPlay ? Use.SitGround : task.Index == Leisure.Stretch ? Use.Stretch : Use.Chat;
            else if (body.Working && task.Kind is TaskKind.TendStall or TaskKind.GiveRing)
                use = Use.Chat; // selling behind the counter: talking with whoever comes by
            // A hauler with a wheelbarrow pushes it everywhere (put aside while working).
            if (use == Use.None && !working && !body.Sleeping && em.HasComponent<HaulGear>(v) && em.GetComponentData<HaulGear>(v).Cart)
                use = Use.Cart;
            // Cheering (a level up): over standing about, chatting or stretching, hands free.
            float cheer = CheerAge(v);
            if (cheer >= 0f && !body.Sleeping && !holding && (use == Use.None || use == Use.Chat || use == Use.Stretch)) use = Use.Cheer;
            if (pulling)
            {
                use = Use.Pull;
                walking = true;
                holding = false;
            }
            // EXTRA-13: quem lança uma magia segue a pose dela, parado (o corpo todo vem da tabela aprovada).
            bool casting = SpellPoses.TryGet(v, out SpellPose spell) && !entrance.HasValue && use == Use.None && !walking && !holding;
            if (casting)
            {
                working = false;
                root = Matrix4x4.TRS(body.Position, Quaternion.Euler(0f, spell.Heading * Mathf.Rad2Deg, 0f), new Vector3(spell.Wide, 1f, spell.Wide));
                if (spell.Wide < 0.02f) return; // sumiu na brasa
            }
            if (use != Use.None) working = false; // a pose of its own: no tool swinging
            else if (working && task.Kind == TaskKind.Train)
                // Practising at the dummy: half a block back from it, so the swing meets it, not the face.
                root = Matrix4x4.TRS((Vector3)body.Position - facing * Vector3.forward * StationGap, facing, Vector3.one);

            float torsoY = TorsoY;
            switch (use)
            {
                case Use.Lie:
                    // On the back along the bed, head to the headboard: the body's axis 1.75 above
                    // the floor rests the head on the mattress (top 0.8); the body, a little above
                    // it, is inside the thick blanket (its top from 2.3), hands and boots too.
                    root = Matrix4x4.TRS((Vector3)body.Position + facing * Vector3.forward * LieAlong + new Vector3(0f, LieHeight, 0f), facing * Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
                    break;
                case Use.Sit:
                    torsoY = SeatTorsoY; // on the chair's cushion (top 0.9, a villager's hip)
                    break;
                case Use.Nap:
                case Use.SitGround:
                    torsoY = 0.5f;       // sat on the floor (nodding off, or by the fire)
                    break;
                case Use.Station:
                case Use.Eat:
                case Use.Window:
                    // A step back from the station's edge: the beard reaches 0.85 ahead.
                    root = Matrix4x4.TRS((Vector3)body.Position - facing * Vector3.forward * StationGap, facing, Vector3.one);
                    break;
            }
            // Uma pose inteira dada de fora: o gesto do Druida, as poses de combate do lote 3.
            BodyPose stance = entrance.HasValue || casting ? default : PoseGiven(em, v, villager, task, body, gear, holding, time);
            if (stance.On)
            {
                // O passo já foi aplicado pela simulação. No contato, preserve o golpe
                // dos braços sem avançar o tronco para dentro do adversário.
                if (task.Kind == TaskKind.Defend && !gear.TwoHanded)
                {
                    stance.Shift.xz = float2.zero;
                    stance.Torso = new float3x3(math.nlerp(quaternion.identity, new quaternion(stance.Torso), 0.22f));
                    stance.Head = new float3x3(math.nlerp(quaternion.identity, new quaternion(stance.Head), 0.3f));
                    stance.RightHand.xz = math.clamp(stance.RightHand.xz, new float2(-7f, -4f), new float2(8.7f, 4.2f));
                    stance.LeftHand.xz = math.clamp(stance.LeftHand.xz, new float2(-8.7f, -4f), new float2(7f, 4.2f));
                }
                use = Use.None;
                working = walking = holding = false;
                torsoY = TorsoY;
                root = Matrix4x4.TRS(body.Position, facing, root.lossyScale) * Matrix4x4.Translate((Vector3)stance.Shift * V);
            }
            bool pushing = use == Use.Push;
            bool seated = use == Use.Sit || use == Use.Nap || use == Use.SitGround;

            if (body.Dodge != Hearth.Fighting.DodgePose.None) DodgePoses.Apply(body, time, ref root); // a esquiva: as poses aprovadas entram por aqui
            // Na luta, encostado no inimigo e nos seus, o corpo fica reto: o golpe é do braço, e a cabeça de um não entra na do outro.
            bool fights = (working || walking) && (body.Gait == VillagerGait.Stepping || (em.HasComponent<VillagerTask>(v) && em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Defend));
            float w = body.Walk;
            float bounce = walking ? Mathf.Abs(Mathf.Sin(w)) * 0.9f : 0f;
            if (use == Use.Cheer)
            {
                // Two hops for joy (the whole villager off the ground, boots and all), then down.
                float hop = cheer / 0.55f;
                float up = hop < 2f ? Mathf.Sin(Mathf.Repeat(hop, 1f) * Mathf.PI) * 3.2f : 0f;
                root = root * Matrix4x4.Translate(new Vector3(0f, up * V, 0f));
            }
            float breathe = Mathf.Sin(time * 2.1f + seed) * (body.Sleeping ? 0.035f : 0.018f);
            float sway = walking && !fights ? Mathf.Sin(w) * 4f : 0f;

            // Working: the tool hand rises beside the head, then comes down in a quick strike.
            float strike = 0f;
            if (working)
            {
                float cycle = Mathf.Repeat(time * 1.3f + seed, 1f);
                strike = cycle < 0.72f ? 1f - Mathf.SmoothStep(0f, 1f, cycle / 0.72f) : Mathf.SmoothStep(0f, 1f, (cycle - 0.72f) / 0.28f);
                strike = 1f - strike; // 0 raised .. 1 struck
            }
            bool aiming = working && gear.TwoHanded;
            // A lança vai em estocada (lote 1, `lote1-milicia.png`): as duas mãos nela, na altura do
            // peito, ela recua e sai reta para a frente; o corpo acompanha um pouco.
            // O cajado do Druida e do Mago vai do mesmo jeito: apontado para a frente.
            bool thrusting = working && (gear.MainHand == Spear || gear.MainHand == DruidStaff || gear.MainHand == FireStaff);
            float lean = fights ? 0f : use == Use.Cart ? 6f : pushing || use != Use.None ? 0f : aiming ? 2f : thrusting ? Mathf.Lerp(-3f, 6f, strike) : working ? Mathf.Lerp(-5f, 12f, strike) : walking ? 5f : 0f;

            if (entrance.HasValue)
            {
                torsoY -= entrance.Value.Bend * 2.3f;
                lean += entrance.Value.Bend * 20f;
            }

            // Standing about: look around now and then, blink.
            bool still = !walking && !working && !body.Sleeping && use == Use.None;
            float lookYaw = still ? Mathf.Sin(time * 0.37f + seed) * 16f + Mathf.Sin(time * 0.91f + seed * 2f) * 6f : 0f;
            // Small enough that the head's edges never dip into the shoulders (3° is under half a
            // voxel at the head's edge).
            float lookTilt = still ? Mathf.Sin(time * 0.53f + seed) * 3f : 0f;
            float nod = fights ? 0f : working ? Mathf.Lerp(-3f, 3f, strike) : use == Use.Nap ? 3f : use == Use.Chat ? Mathf.Sin(time * 3.3f + seed) * 2f : walking ? Mathf.Sin(w * 2f) * 2f : 0f;
            bool blink = body.Sleeping || Mathf.Repeat(time / 3.7f + seed * 0.21f, 1f) < 0.035f;

            if (use == Use.Pull)
            {
                bounce = sway = breathe = nod = 0f;
            }

            // ---- boots: stepping, each lifted as it swings forward; seated, set down in front
            for (int side = -1; side <= 1; side += 2)
            {
                float phase = side > 0 ? w : w + Mathf.PI;
                float forward = seated ? 9f : walking ? Mathf.Sin(phase) * 2.6f : 0f;
                // Lifted, and tipped, no more than keeps the boot clear of a leaning torso's bottom
                // edge and its toe out of the ground.
                float lift = walking ? Mathf.Max(0f, Mathf.Cos(phase)) * 0.8f : 0f;
                float pitch = walking ? -Mathf.Cos(phase) * 8f : 0f;
                if (use == Use.Pull)
                {
                    forward = -1f + Mathf.Sin(phase) * 3f;
                    pitch = 0f;
                }
                if (use == Use.Lie) continue; // under the covers
                if (stance.On)
                {
                    float3 foot = side > 0 ? stance.RightFoot : stance.LeftFoot;
                    DrawPart(side > 0 ? "villager/boot" : "villager/boot_left", At(root, foot.x, foot.y, foot.z, Quaternion.identity), palette);
                    continue;
                }
                if (casting) { forward = side > 0 ? spell.Boot : spell.BootLeft; lift = pitch = 0f; }
                DrawPart(side > 0 ? "villager/boot" : "villager/boot_left",
                    At(root, side * 3f, BootY + lift, forward, Quaternion.Euler(pitch, 0, 0)), palette);
            }

            // ---- torso: bounces, breathes, leans into the work, sways with the walk
            Matrix4x4 m = root * Matrix4x4.Translate(new Vector3(0, bounce * V, 0));
            float slim = VillagerLooks.Slim(look) ? 0.92f : 1f;
            Matrix4x4 torso = m * Matrix4x4.TRS(new Vector3(0, torsoY, 0) * V, Quaternion.Euler(lean, sway, 0), Vector3.one);
            if (stance.On) torso = m * Matrix4x4.TRS(new Vector3(0f, TorsoY - stance.Drop, 0f) * V, Turned(stance.Torso), Vector3.one);
            if (casting) torso = root * Matrix4x4.TRS(spell.Torso * V, spell.TorsoTurn, Vector3.one);
            // O traje do Druida e do Mago sai na cama (o manto não cabe debaixo das cobertas).
            bool robe = Robed(job, trader) && gear.Body == null && use != Use.Lie;
            // Na porta o manto se recolhe (só a largura do torso de sempre) e as mãos vêm para junto do
            // corpo como as de todo aldeão: ninguém de manto atravessa os batentes mais que os outros.
            bool atDoor = !casting && ByADoor(em, body.Feet);
            bool broad = Broad(gear) && use != Use.Lie; // na cama a roupa larga também sai
            string torsoPath = broad ? BodyPath(gear, look, use == Use.Sit, atDoor) : gear.Body != null && !Broad(gear) ? gear.Body : (robe ? TorsoPath(job, trader, look, use == Use.Sit, atDoor) : PlainTorso(job, trader));
            DrawPart(torsoPath, torso * Matrix4x4.Scale(new Vector3(slim, 1f + breathe, 1f)), palette);
            float wide = (robe || broad) && !atDoor ? RobeHands : 0f;
            // Na luta e no trabalho, os braços passam por fora das ombreiras do dragão e, com a máscara ou a roupa larga, um
            // pouco mais à frente do corpo (Tools/voxart/atravessa.py mede).
            bool snout = gear.Face != null || gear.Head == SalamanderHood;
            float arms = wide + (broad && gear.Body == DragonBody ? DragonArms : 0f);
            float ahead = snout ? 4f : broad ? 2f : 0f;

            // ---- hands, floating at the sides (in the torso's frame, from its bottom)
            float handY = HandY - TorsoY;
            // Hands keep their thumbs (3 voxels in from the hand's centre) clear of the torso.
            float handX = 9f * slim + wide;
            // Going through a doorway (or right by one) the hands come in to the body, so the
            // villager passes between the jambs and the leaves folded back by them.
            if (atDoor) handX = 8f * slim;
            Vector3 right, left;
            Quaternion rightTurn = Quaternion.identity, leftTurn = Quaternion.identity;
            float busy = Mathf.Sin(time * 4.1f + seed); // small working motions
            if (pushing)
            {
                // Both hands on the log's end, out past the beard, giving it a little shove now
                // and then (the sawmill places the sawyer so they just meet it).
                float shove = contact ? Mathf.Max(0f, Mathf.Sin(time * 3.2f + seed)) * 0.8f : 0f;
                right = new Vector3(4f, handY + 4.5f, 10.5f + shove);
                left = new Vector3(-4f, handY + 4.5f, 10.5f + shove);
            }
            else if (use == Use.Cart)
            {
                // Both hands down and forward, closed over the handles' grips from above (not
                // through them), out past the beard.
                right = new Vector3(5.5f, handY + 0.5f, 10.5f);
                left = new Vector3(-5.5f, handY + 0.5f, 10.5f);
            }
            else if (use == Use.Stretch)
            {
                // Arms up and out, above the sideburns and clear of the hat's brim, a slow stretch.
                float reach = Mathf.Sin(time * 1.6f + seed) * 0.6f;
                right = new Vector3(12.5f + wide, HeadY - TorsoY + 7f + reach, 0f);   // wide of the hair and sideburns
                left = new Vector3(-12.5f - wide, HeadY - TorsoY + 7f + reach, 0f);
            }
            else if (use == Use.Cheer)
            {
                // Arms up in a V through the hops (wide of the hair and the hat's brim, as the
                // stretch), then the left comes down and the right pumps its fist.
                bool both = cheer < 1.15f;
                float pump = both ? 0f : Mathf.Abs(Mathf.Sin((cheer - 1.15f) * 9f)) * 1.2f;
                right = new Vector3(12.5f + wide, HeadY - TorsoY + 7f + pump, 0f);
                left = both ? new Vector3(-12.5f - wide, HeadY - TorsoY + 7f, 0f) : new Vector3(-handX, handY, 1f);
            }
            else if (use == Use.Chat)
            {
                // Talking with the hands, a little in front (behind the beard's line).
                right = new Vector3(8.5f + wide, handY + 1f + busy * 0.8f, 4f);
                left = new Vector3(-8.5f - wide, handY + 0.5f - busy * 0.4f, 3f);
            }
            else if (use == Use.Nap || use == Use.SitGround)
            {
                right = new Vector3(8.5f + wide, 2.5f, 4f);   // beside the knees, clear of the boots in front
                left = new Vector3(-8.5f - wide, 2.5f, 4f);
            }
            else if (use == Use.Sit || use == Use.Eat)
            {
                // Eating: the right hand goes out from the lap, then up to in front of the beard
                // (keeping its back 11.5 out, past the beard and moustache) and back.
                float mouth = snout ? 14f : 11.5f; // a máscara e o capuz vão mais à frente que a barba
                float bite = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(time * 0.9f + seed, 1f));
                right = bite < 0.4f
                    ? Vector3.Lerp(new Vector3(7.5f + wide, 3f, 8f), new Vector3(7.5f + wide, 6f, mouth), bite / 0.4f)
                    : Vector3.Lerp(new Vector3(7.5f + wide, 6f, mouth), new Vector3(3f + wide, 13f, mouth), (bite - 0.4f) / 0.6f);
                left = new Vector3(-7.5f - wide, 3f, 8f);
            }
            else if (use == Use.Window)
            {
                // Reaching out through the opening to the shutters (back past the beard).
                float reach = Mathf.Sin(time * 2.2f + seed) * 0.4f;
                right = new Vector3(2.5f, 8f, 11f + reach);   // inside the opening's width,
                left = new Vector3(-2.5f, 8f, 11f + reach);   // thumbs up so they keep apart
                rightTurn = Quaternion.Euler(0f, 0f, -90f);
                leftTurn = Quaternion.Euler(0f, 0f, 90f);
            }
            else if (use == Use.Station)
            {
                // Hands at work on the station's front (reaching just to its edge), below the
                // beard, the tool put away.
                right = new Vector3(7f + wide, 4.8f + busy * 0.5f, 7f);
                left = new Vector3(-7f - wide, 4.8f - busy * 0.5f, 7f);
            }
            else if (holding)
            {
                // Out in front of the apron, below the beard.
                float reach = entrance.HasValue ? entrance.Value.Bend * 3f : 0f;
                right = new Vector3(7.5f + wide, handY - 1.5f - reach, 8f + reach);
                left = new Vector3(-7.5f - wide, handY - 1.5f - reach, 8f + reach);
            }
            else if (aiming)
            {
                // Two hands on the bow, one behind the other: the left holds it upright out in
                // front, the right on the string draws it a little (both out past the beard).
                float draw = (Mathf.Sin(time * 2.4f + seed) * 0.5f + 0.5f) * 0.3f;
                left = new Vector3(-0.5f, handY + 5f, 14.5f);
                right = new Vector3(-0.5f, handY + 5f, 9.3f - draw);
            }
            else if (thrusting)
            {
                // A mão direita atrás, a esquerda 9 adiante na haste, as duas fora do tronco e abaixo
                // da barba; a haste entra um pouco para o meio (12°), como na prancha aprovada.
                right = new Vector3(ThrustX + wide, handY + ThrustUp, Mathf.Lerp(ThrustBack, ThrustOut, strike));
                rightTurn = Quaternion.Euler(0f, -ThrustYaw, 0f);
                left = right + rightTurn * new Vector3(0f, 0f, ThrustReach);
            }
            else if (working)
            {
                // Raised beside the head (the tool beyond the hair, x 10 and out), swung down in
                // front of the body; out wide until the end so the tool clears head and shoulder.
                right = new Vector3(Mathf.Lerp(11f, 8.5f, strike * strike * strike) + arms, Mathf.Lerp(handY + 4f, handY, strike), Mathf.Lerp(-1f, 8.5f, strike));
                rightTurn = Quaternion.Euler(Mathf.Lerp(-130f, 5f, strike), 0, 0);
                left = new Vector3(-9.5f - arms, handY + 1.5f, 4f);
                if (gear.MainHand == StarBlade)
                {
                    // A guarda dela é larga: mais para fora do cabelo no alto e mais longe do chão embaixo.
                    right.x += 1f;
                    right.y += 3f * strike;
                }
                if (fights)
                {
                    right.x = Mathf.Lerp(9.7f, 8.5f, strike) + arms;
                    right.z = Mathf.Lerp(-1f, 6f, strike);
                    left = new Vector3(-9.2f - arms, handY + 1.5f, 2f);
                }
            }
            else
            {
                float swing = walking ? Mathf.Sin(w) * 2.8f : 0f;
                float drift = Mathf.Sin(time * 1.7f + seed) * 0.35f;
                right = new Vector3(handX, handY + drift + (walking ? Mathf.Abs(Mathf.Cos(w)) * 0.8f : 0f), 1f - swing);
                left = new Vector3(-handX, handY - drift + (walking ? Mathf.Abs(Mathf.Cos(w)) * 0.8f : 0f), 1f + swing);
                rightTurn = Quaternion.Euler(walking ? -swing * 6f : 0f, 0, 0);
                leftTurn = Quaternion.Euler(walking ? swing * 6f : 0f, 0, 0);
            }
            Matrix4x4 rightHand = At(torso, right.x, right.y, right.z, rightTurn);
            Matrix4x4 leftHand = At(torso, left.x, left.y, left.z, leftTurn);
            if (stance.On)
            {
                rightHand = At(root, stance.RightHand.x + arms, stance.RightHand.y, stance.RightHand.z + ahead, Turned(stance.RightTurn));
                leftHand = At(root, stance.LeftHand.x - arms, stance.LeftHand.y, stance.LeftHand.z + ahead, Turned(stance.LeftTurn));
                // A lâmina estelar é mais comprida: empunhada mais perto da guarda, a ponta não risca o chão.
                if (stance.RightTool != null) DrawPart(stance.RightTool, stance.RightTool == StarBlade ? rightHand * Matrix4x4.Translate(new Vector3(0f, 0f, -4f) * V) : rightHand, palette);
                if (stance.LeftTool != null) DrawPart(stance.LeftTool, leftHand, palette);
                for (int i = 0; i < stance.Loose; i++)
                {
                    BodyPose.Piece p = stance.Pieces[i];
                    // De manto, o que está na mão vai com ela.
                    float apart = Mathf.Abs(p.At.x) > 1f ? Mathf.Sign(p.At.x) * arms : 0f;
                    DrawPart(p.Path, At(root, p.At.x + apart, p.At.y, p.At.z + ahead, Turned(p.Turn)) * Matrix4x4.Scale(new Vector3(1f, 1f, p.Stretch)), palette);
                }
            }
            if (casting)
            {
                rightHand = root * Matrix4x4.TRS(spell.Hand * V, spell.HandTurn, Vector3.one);
                leftHand = root * Matrix4x4.TRS(spell.Staff * V, spell.StaffTurn, Vector3.one);
            }
            if (use == Use.Pull)
            {
                DrawPart("villager/hand_cart", At(root, 7f, 9.5f, -6f, Quaternion.identity), palette);
                DrawPart("villager/hand_cart_left", At(root, -7f, 9.5f, -6f, Quaternion.identity), palette);
            }
            else if (use != Use.Lie) // in bed the hands are under the covers
            {
                DrawPart("villager/hand", rightHand, palette);
                DrawPart("villager/hand_left", leftHand, palette);
            }
            // ---- gear: the tool or weapon while working (a bow in the left hand), a shield on the
            // left whenever the hands are free, a quiver on the back while standing.
            if (working && gear.MainHand != null)
                DrawPart(gear.MainHand, gear.TwoHanded ? leftHand : rightHand, palette);
            if (working && gear.MainHand == FireStaff && VoxArt.Mesh(FireStaff) != null)
            {
                // A brasa na ponta do cajado do Mago.
                Bounds staff = VoxArt.Mesh(FireStaff).bounds;
                FireLights.Magic((int)seed * 31 + 23, rightHand.MultiplyPoint3x4(new Vector3(staff.center.x, staff.max.y + 0.1f, staff.center.z)), FireLights.Ember, 1f, 4.6f);
            }
            if (casting && gear.MainHand != null) DrawPart(gear.MainHand, leftHand, palette); // o cajado vai na esquerda
            bool free = (use == Use.None || use == Use.Chat) && !holding && !casting;
            if (free && gear.OffHand != null && !gear.TwoHanded && !stance.On)
                DrawPart(gear.OffHand, leftHand, palette);
            if (gear.Back != null && (!stance.On || stance.Back) && (use == Use.None || use == Use.Chat || use == Use.Stretch || use == Use.Station || use == Use.Cheer))
                DrawPart(gear.Back, broad ? torso * Matrix4x4.Translate(new Vector3(0f, 0f, -6f) * V) : torso, palette); // por fora da roupa larga
            if (use == Use.Cart)
            {
                // The wheelbarrow on the ground ahead, what is carried riding in its tray.
                Matrix4x4 barrow = root * Matrix4x4.Translate(new Vector3(0f, 0f, CartAhead));
                Mesh mesh = VoxArt.Mesh("items/wheelbarrow");
                if (mesh != null) VoxArt.Draw(mesh, barrow);
                if (holding)
                {
                    Matrix4x4 load = barrow * Matrix4x4.Translate(new Vector3(0f, 0.35f, 0.05f));
                    ItemArt.DrawHeap(load.GetPosition(), carrying.Item, carrying.Count, villager.Id);
                }
            }
            if (holding && use == Use.None)
            {
                float reach = entrance.HasValue ? entrance.Value.Bend * 3f : 0f;
                Matrix4x4 item = At(torso, 0, handY - 1f - reach, 9f + reach, Quaternion.identity);
                if (!ItemArt.Draw(carrying.Item, item))
                    Cubes.Box(item, Vector3.zero, new Vector3(0.6f, 0.5f, 0.5f), ItemCatalog.Color(carrying.Item));
            }

            // ---- head, with hair, beard and hat stacked on the neck (hat off in bed)
            Matrix4x4 head = At(torso, 0, HeadY - TorsoY, 0, Quaternion.Euler(nod, lookYaw, lookTilt));
            if (use == Use.Pull) head = At(root, 0f, 15.5f, 1f, Quaternion.identity);
            if (stance.On)
            {
                Vector3 neck = torso.MultiplyPoint3x4(new Vector3(0f, HeadY - TorsoY + stance.NeckUp, 0f) * V);
                head = Matrix4x4.TRS(neck, facing * Turned(stance.Head), root.lossyScale);
            }
            if (casting) head = root * Matrix4x4.TRS(spell.Head * V, spell.HeadTurn, Vector3.one);
            // Cheering: a happy face (its own model when there is one; else the eyes screwed up shut).
            string face = use == Use.Cheer ? (VoxArt.Has("villager/head_happy") ? "villager/head_happy" : "villager/head_closed")
                : blink ? "villager/head_closed" : "villager/head";
            DrawPart(face, head, palette);
            string hat = use == Use.Lie ? null : villager.Id == MayorIdNow(em) && !trader ? "mayor" : HatOf(job, trader);
            string helmet = use == Use.Lie ? null : gear.Head; // a helmet hides the hair (off in bed)
            int style = robe ? HairStyleOf(look, job, trader) : VillagerLooks.HairStyle(look);
            if (broad && style == 1) style = 3;
            if (helmet == null)
                DrawPart((hat != null ? HairsUnderHat : Hairs)[style], head, palette);
            string mask = use == Use.Lie ? null : gear.Face;
            if (mask != null) DrawPart(mask, head, palette);
            else if (VillagerLooks.Beard(look)) DrawPart(style == 1 ? "villager/beard_long" : "villager/beard", head, palette); // long locks cover the sideburns
            if (helmet != null) DrawPart(!atDoor ? helmet : helmet == DragonHelm ? "villager/hat_dragon_door" : helmet == SalamanderHood ? "villager/hood_salamander_door" : helmet, head, palette); // na porta, sem os chifres
            else if (hat != null) DrawPart(HatPath(hat), head, palette);
            else if (robe && job == Profession.Druid) DrawPart(atDoor ? "villager/crown_druid_door" : "villager/crown_druid", head, palette);

            if (body.Sleeping && GameSettings.Particles > 0)
            {
                // Little sleepy squares floating up.
                for (int i = 0; i < 3; i++)
                {
                    float t = Mathf.Repeat(time * 0.4f + i / 3f + seed, 1f);
                    Vector3 p = (Vector3)body.Position + new Vector3(0.3f + t * 0.4f, 1.0f + t * 1.4f, 0);
                    // Squares that grow and shrink in steps.
                    float sz = t < 0.2f || t > 0.8f ? 0.06f : 0.1f;
                    CubeFx.Add(p, sz, Cozy.Paper, false);
                }
            }

            if (selected)
            {
                Vector3 p = (Vector3)body.Position + new Vector3(0, 0.03f, 0);
                float pulse = 1.35f + Mathf.Sin(time * 4f) * 0.06f;
                Cubes.Draw(Matrix4x4.TRS(p, Quaternion.Euler(0, time * 40f, 0), new Vector3(pulse, 0.03f, pulse)), Cozy.Honey, false);
            }
        }

        static Quaternion Turned(in float3x3 r) => new quaternion(r);

        /// <summary>A pose inteira que manda agora (On falso: nenhuma).</summary>
        static BodyPose PoseGiven(EntityManager em, Entity v, in Hearth.Village.Villager villager, in VillagerTask task, in VillagerBody body, in Gear gear, bool holding, float time)
        {
            if (villager.Profession == Profession.Druid)
            {
                float cast = BeastArt.CastOf(villager.Id, time);
                if (cast >= 0f) return BodyPose.Casting(cast);
            }
            return CombatArt.Of(em, v, villager, task, body, gear, holding, time);
        }

        static void DrawPart(string path, Matrix4x4 matrix, Texture2D palette) => VoxArt.Draw(path, matrix, palette);

        /// <summary>Does a door hold this cell or one beside it (the doorway and the steps into it)?</summary>
        static bool ByADoor(EntityManager em, int3 feet)
        {
            var occupied = MechanicsApi.State(em).Occupancy;
            for (int i = 0; i < 5; i++)
            {
                int3 c = feet + (i == 0 ? int3.zero : i == 1 ? new int3(1, 0, 0) : i == 2 ? new int3(-1, 0, 0) : i == 3 ? new int3(0, 0, 1) : new int3(0, 0, -1));
                if (occupied.TryGetValue(c, out Entity e) && em.Exists(e) && em.HasComponent<MechanicalPart>(e)
                    && em.GetComponentData<MechanicalPart>(e).Kind == PartKind.Door) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Voxel-art models of items: the goods (Resources/Vox/items), tools (the villagers' own
    /// tool models, lying down) and furniture (a small model of the piece). Drawn in hands, on
    /// the ground and stacked in stockpiles.
    /// </summary>
    public static class ItemArt
    {
        struct Art
        {
            public Mesh Mesh;
            public Matrix4x4 Pose;  // scale and rotation of the model as an item
            public float Height;    // for stacking, in blocks
        }

        static readonly Dictionary<Item, Art> s_art = new Dictionary<Item, Art>();

        static Art ArtOf(Item item)
        {
            if (s_art.TryGetValue(item, out Art art)) return art;
            string path;
            Matrix4x4 pose = Matrix4x4.identity;
            switch (item)
            {
                // Tools lie on their side (items/axe ... are the villagers' tools laid down).
                case Item.Bed: path = "furniture/bed"; pose = Matrix4x4.TRS(new Vector3(-0.28f, 0, 0), Quaternion.identity, Vector3.one * 0.3f); break;
                case Item.Table: path = "furniture/table"; pose = Matrix4x4.Scale(Vector3.one * 0.4f); break;
                case Item.Chair: path = "furniture/chair"; pose = Matrix4x4.Scale(Vector3.one * 0.45f); break;
                case Item.Chest: path = "furniture/chest_whole"; pose = Matrix4x4.Scale(Vector3.one * 0.55f); break;
                case Item.Crate: path = "furniture/crate"; pose = Matrix4x4.Scale(Vector3.one * 0.5f); break;
                // A lança B (lote 1) tem 4 blocos: deitada e reduzida, cabe na pilha e na mão.
                case Item.MilitiaSpear: path = "items/militiaspear"; pose = Matrix4x4.Scale(Vector3.one * 0.2f); break;
                default: path = "items/" + item.ToString().ToLowerInvariant(); break;
            }
            Mesh mesh = Resources.Load<Mesh>("Vox/" + path);
            float height = mesh != null ? (pose * new Vector4(0, mesh.bounds.size.y, 0, 0)).magnitude : 0.4f;
            if (item <= Item.Ladle && item >= Item.Axe) height = 0.12f;
            art = new Art { Mesh = mesh, Pose = pose, Height = Mathf.Max(0.1f, height) };
            s_art[item] = art;
            return art;
        }

        public static bool Has(Item item) => ArtOf(item).Mesh != null;

        /// <summary>One item, its model's bottom centre at the matrix's origin.</summary>
        public static bool Draw(Item item, Matrix4x4 matrix)
        {
            Art art = ArtOf(item);
            if (art.Mesh == null) return false;
            VoxArt.Draw(art.Mesh, matrix * art.Pose);
            return true;
        }

        static readonly List<StackPlace> s_places = new List<StackPlace>();

        /// <summary>
        /// An item's pile on a cell, shaped by its kind (StackLayout): logs in rows of 3-2-1,
        /// plank bundles crossing layer over layer, produce in a mound, the rest in a heap. It
        /// grows with the count up to a full cell.
        /// </summary>
        public static void DrawHeap(Vector3 feet, Item item, int count, int seed)
        {
            // A single apple or orange (one that fell from its tree): the fallen fruit's own model,
            // lying on the ground, turned its own way.
            if (count == 1 && (item == Item.Apple || item == Item.Orange))
            {
                string fallen = item == Item.Apple ? "flora/apple_fruit_fallen" : "flora/orange_fruit_fallen";
                if (VoxArt.Has(fallen))
                {
                    VoxArt.Draw(fallen, Matrix4x4.TRS(feet, Quaternion.Euler(0f, (seed & 3) * 90f + (seed >> 2 & 7) * 11f, 0f), Vector3.one * 1.5f));
                    return;
                }
            }
            Art art = ArtOf(item);
            if (art.Mesh == null) return;
            StackStyle style = StackLayout.StyleOf(item);
            StackLayout.Layout(style, count, s_places, seed);
            bool tall = art.Height > 0.7f;
            float scale = StackLayout.ModelScale(style);
            float layerHeight = style switch
            {
                StackStyle.Pyramid => art.Height * scale * 0.8f,   // each row nests between the logs below
                StackStyle.Mound => art.Height * 0.9f,
                _ => art.Height,
            };
            foreach (StackPlace p in s_places)
            {
                if (tall && p.Layer > 0) continue; // tall things stand side by side only
                var offset = new Vector3(p.Offset.x, p.Layer * layerHeight, p.Offset.y);
                VoxArt.Draw(art.Mesh, Matrix4x4.TRS(feet + offset, Quaternion.Euler(0, p.TurnDegrees, 0), Vector3.one * scale) * art.Pose);
            }
        }
    }
}
