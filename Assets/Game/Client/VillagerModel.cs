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
        static readonly Color[] Hairs = { Cozy.Hex(0x3B2A1E), Cozy.Hex(0x6B4426), Cozy.Hex(0xA8683A), Cozy.Hex(0xD9B26A), Cozy.Hex(0x8A8A8A), Cozy.Hex(0x2C2C34), Cozy.Hex(0xB5523B) };

        public static Color Skin(uint look) => Skins[look % (uint)Skins.Length];
        public static Color Hair(uint look) => Hairs[(look >> 4) % (uint)Hairs.Length];
        /// <summary>0 short, 1 long, 2 bun, 3 ponytail, 4 cropped.</summary>
        public static int HairStyle(uint look) => (int)((look >> 8) % HairStyles);
        /// <summary>About one in four has a beard.</summary>
        public static bool Beard(uint look) => (look >> 12) % 4u == 0u;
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
            Profession.Miner => Cozy.Hex(0x8C8F94),
            Profession.Woodcutter => Cozy.Hex(0xB2483C),
            Profession.Carpenter => Cozy.Hex(0x8A6239),
            Profession.Cook => Cozy.Hex(0xFAF6EE),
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
        const float BootY = 1.5f, TorsoY = 5.5f, HandY = 8.5f, HeadY = 15.5f;
        /// <summary>Lying in bed: the body's axis this high above the floor.</summary>
        const float LieHeight = 1.75f;
        /// <summary>Seated on a chair: the torso's bottom voxel on the cushion (its top 0.7 up).</summary>
        const float SeatTorsoY = 7.5f;
        /// <summary>How far back from a station's edge a villager stands, past the cell's middle.</summary>
        const float StationGap = 0.5f;

        enum Use { None, Push, Lie, Nap, Sit, Eat, Station, Window }

        static readonly string[] HairNames = { "short", "long", "bun", "ponytail", "cropped" };

        public static string HairName(int style) => HairNames[Mathf.Clamp(style, 0, HairNames.Length - 1)];
        public static string OutfitName(Profession p, bool trader) => Outfit(p, trader);
        public static string HatName(Profession p, bool trader) => HatOf(p, trader);

        static string Outfit(Profession p, bool trader) => trader ? "trader" : p switch
        {
            Profession.Farmer => "farmer",
            Profession.Carpenter => "carpenter",
            Profession.Cook => "cook",
            Profession.Miner => "miner",
            Profession.Woodcutter => "woodcutter",
            _ => "worker",
        };

        static string HatOf(Profession p, bool trader) => trader ? "trader" : p switch
        {
            Profession.Farmer => "farmer",
            Profession.Carpenter => "carpenter",
            Profession.Cook => "cook",
            Profession.Miner => "miner",
            Profession.Woodcutter => "woodcutter",
            _ => null,
        };

        static string ToolOf(Profession p) => p switch
        {
            Profession.Woodcutter => "axe",
            Profession.Miner => "pickaxe",
            Profession.Farmer => "hoe",
            Profession.Carpenter => "saw",
            Profession.Cook => "ladle",
            _ => "mallet",
        };

        static readonly Color[] Accents = { Cozy.Terracotta, Cozy.Honey, Cozy.Sky, Cozy.Berry, Cozy.Sage };
        static readonly Color[] Eyes = { Cozy.Ink, Cozy.Ink, Cozy.Hex(0x3E4E66), Cozy.Hex(0x4A5A3A) };

        static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        /// <summary>The villager's palette: their skin, hair, clothes and accent colour.</summary>
        public static Texture2D PaletteOf(uint look, Profession job, bool trader)
        {
            string key = $"{look}:{(int)job}:{trader}";
            Color skin = VillagerLooks.Skin(look);
            Color hair = VillagerLooks.Hair(look);
            Color shirt = VillagerLooks.Shirt(job, trader);
            Color pants = job == Profession.Farmer && !trader ? VillagerLooks.Denim : VillagerLooks.Trousers;
            Color accent = Accents[(look >> 17) % (uint)Accents.Length];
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

        public static void Draw(EntityManager em, Entity v, float time, bool selected)
        {
            ClipProbe.Owner = $"villager#{v.Index}";
            Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            Carrying carrying = em.HasComponent<Carrying>(v) ? em.GetComponentData<Carrying>(v) : default;
            bool walking = em.HasComponent<PathState>(v) && em.GetComponentData<PathState>(v).Active;
            uint look = villager.Look;
            bool trader = villager.IsTrader;
            Profession job = villager.Profession;
            Texture2D palette = PaletteOf(look, job, trader);
            float seed = villager.Id * 1.37f;
            bool holding = carrying.Count > 0;
            bool working = body.Working && !holding;

            // ---- where the body is, and how it is used: each piece of furniture or station has its
            // pose (PartCatalog.UseOf / Workplaces), and the body takes it there.
            Quaternion facing = Quaternion.Euler(0, body.Heading * Mathf.Rad2Deg, 0);
            Matrix4x4 root = Matrix4x4.TRS(body.Position, facing, Vector3.one);
            VillagerTask task = em.HasComponent<VillagerTask>(v) ? em.GetComponentData<VillagerTask>(v) : default;
            bool Placed(Entity e) => e != Entity.Null && em.Exists(e) && em.HasComponent<MechanicalPart>(e);
            Use use = Use.None;
            bool contact = false;
            if (working && task.Kind == TaskKind.Craft && ObjectArtRenderSystem.Sawyers.TryGetValue(task.Entity, out ObjectArtRenderSystem.Sawyer sawyer))
            {
                // Sawing: behind the sawmill's log, pushing it through, stepping as it goes.
                use = Use.Push;
                root = sawyer.Spot;
                contact = sawyer.Contact;
                walking = true;
                body.Walk = sawyer.Fed * 9f;
            }
            else if (body.Sleeping)
                use = task.Kind == TaskKind.Sleep && Placed(task.Entity) ? Use.Lie : Use.Nap;
            else if (task.Kind == TaskKind.Eat && body.Working)
                use = task.Index == 1 && Placed(task.Entity) ? Use.Sit : Use.Eat;
            else if (working && (task.Kind == TaskKind.Craft || task.Kind == TaskKind.BuildObject) && Placed(task.Entity))
                use = Use.Station;
            else if (body.Working && task.Kind == TaskKind.Shutter)
                use = Use.Window;
            if (use != Use.None) working = false; // a pose of its own: no tool swinging

            float torsoY = TorsoY;
            switch (use)
            {
                case Use.Lie:
                    // On the back along the bed, head to the headboard: the body's axis 1.75 above
                    // the floor rests the head on the mattress (top 0.8); the body, a little above
                    // it, is inside the thick blanket (its top from 2.3), hands and boots too.
                    root = Matrix4x4.TRS((Vector3)body.Position + new Vector3(0f, LieHeight, 0f), facing * Quaternion.Euler(-90f, 0f, 0f), Vector3.one);
                    break;
                case Use.Sit:
                    torsoY = SeatTorsoY; // on the chair's cushion (top 0.7)
                    break;
                case Use.Nap:
                    torsoY = 0.5f;       // sat on the floor, nodding off
                    break;
                case Use.Station:
                case Use.Eat:
                case Use.Window:
                    // A step back from the station's edge: the beard reaches 0.85 ahead.
                    root = Matrix4x4.TRS((Vector3)body.Position - facing * Vector3.forward * StationGap, facing, Vector3.one);
                    break;
            }
            bool pushing = use == Use.Push;
            bool seated = use == Use.Sit || use == Use.Nap;

            float w = body.Walk;
            float bounce = walking ? Mathf.Abs(Mathf.Sin(w)) * 0.9f : 0f;
            float breathe = Mathf.Sin(time * 2.1f + seed) * (body.Sleeping ? 0.035f : 0.018f);
            float sway = walking ? Mathf.Sin(w) * 4f : 0f;

            // Working: the tool hand rises beside the head, then comes down in a quick strike.
            float strike = 0f;
            if (working)
            {
                float cycle = Mathf.Repeat(time * 1.3f + seed, 1f);
                strike = cycle < 0.72f ? 1f - Mathf.SmoothStep(0f, 1f, cycle / 0.72f) : Mathf.SmoothStep(0f, 1f, (cycle - 0.72f) / 0.28f);
                strike = 1f - strike; // 0 raised .. 1 struck
            }
            float lean = pushing || use != Use.None ? 0f : working ? Mathf.Lerp(-5f, 12f, strike) : walking ? 5f : 0f;

            // Standing about: look around now and then, blink.
            bool still = !walking && !working && !body.Sleeping && use == Use.None;
            float lookYaw = still ? Mathf.Sin(time * 0.37f + seed) * 16f + Mathf.Sin(time * 0.91f + seed * 2f) * 6f : 0f;
            // Small enough that the head's edges never dip into the shoulders (3° is under half a
            // voxel at the head's edge).
            float lookTilt = still ? Mathf.Sin(time * 0.53f + seed) * 3f : 0f;
            float nod = working ? Mathf.Lerp(-3f, 3f, strike) : use == Use.Nap ? 3f : walking ? Mathf.Sin(w * 2f) * 2f : 0f;
            bool blink = body.Sleeping || Mathf.Repeat(time / 3.7f + seed * 0.21f, 1f) < 0.035f;

            // ---- boots: stepping, each lifted as it swings forward; seated, set down in front
            for (int side = -1; side <= 1; side += 2)
            {
                float phase = side > 0 ? w : w + Mathf.PI;
                float forward = seated ? 9f : walking ? Mathf.Sin(phase) * 2.6f : 0f;
                // Lifted, and tipped, no more than keeps the boot clear of a leaning torso's bottom
                // edge and its toe out of the ground.
                float lift = walking ? Mathf.Max(0f, Mathf.Cos(phase)) * 0.8f : 0f;
                float pitch = walking ? -Mathf.Cos(phase) * 8f : 0f;
                if (use == Use.Lie) continue; // under the covers
                DrawPart(side > 0 ? "villager/boot" : "villager/boot_left",
                    At(root, side * 3f, BootY + lift, forward, Quaternion.Euler(pitch, 0, 0)), palette);
            }

            // ---- torso: bounces, breathes, leans into the work, sways with the walk
            Matrix4x4 m = root * Matrix4x4.Translate(new Vector3(0, bounce * V, 0));
            float slim = VillagerLooks.Slim(look) ? 0.92f : 1f;
            Matrix4x4 torso = m * Matrix4x4.TRS(new Vector3(0, torsoY, 0) * V, Quaternion.Euler(lean, sway, 0), Vector3.one);
            DrawPart("villager/torso_" + Outfit(job, trader), torso * Matrix4x4.Scale(new Vector3(slim, 1f + breathe, 1f)), palette);

            // ---- hands, floating at the sides (in the torso's frame, from its bottom)
            float handY = HandY - TorsoY;
            // Hands keep their thumbs (3 voxels in from the hand's centre) clear of the torso.
            float handX = 9.5f * slim;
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
            else if (use == Use.Nap)
            {
                right = new Vector3(8.5f, 2.5f, 4f);   // beside the knees, clear of the boots in front
                left = new Vector3(-8.5f, 2.5f, 4f);
            }
            else if (use == Use.Sit || use == Use.Eat)
            {
                // Eating: the right hand goes out from the lap, then up to in front of the beard
                // (keeping its back 11.5 out, past the beard and moustache) and back.
                float bite = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(time * 0.9f + seed, 1f));
                right = bite < 0.4f
                    ? Vector3.Lerp(new Vector3(7.5f, 3f, 8f), new Vector3(7.5f, 6f, 11.5f), bite / 0.4f)
                    : Vector3.Lerp(new Vector3(7.5f, 6f, 11.5f), new Vector3(3f, 13f, 11.5f), (bite - 0.4f) / 0.6f);
                left = new Vector3(-7.5f, 3f, 8f);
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
                right = new Vector3(7f, 4.8f + busy * 0.5f, 7f);
                left = new Vector3(-7f, 4.8f - busy * 0.5f, 7f);
            }
            else if (holding)
            {
                // Out in front of the apron, below the beard.
                right = new Vector3(7.5f, handY - 1.5f, 8f);
                left = new Vector3(-7.5f, handY - 1.5f, 8f);
            }
            else if (working)
            {
                // Raised beside the head (the tool beyond the hair, x 10 and out), swung down in
                // front of the body; out wide until the end so the tool clears head and shoulder.
                right = new Vector3(Mathf.Lerp(11f, 8.5f, strike * strike * strike), Mathf.Lerp(handY + 4f, handY, strike), Mathf.Lerp(-1f, 8.5f, strike));
                rightTurn = Quaternion.Euler(Mathf.Lerp(-130f, 5f, strike), 0, 0);
                left = new Vector3(-9.5f, handY + 1.5f, 4f);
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
            if (use != Use.Lie) // in bed the hands are under the covers
            {
                DrawPart("villager/hand", rightHand, palette);
                DrawPart("villager/hand_left", At(torso, left.x, left.y, left.z, leftTurn), palette);
            }
            if (working && !trader)
                DrawPart("villager/tool_" + ToolOf(job), rightHand, palette);
            if (holding && use == Use.None)
            {
                Matrix4x4 item = At(torso, 0, handY - 1f, 9f, Quaternion.identity);
                if (!ItemArt.Draw(carrying.Item, item))
                    Cubes.Box(item, Vector3.zero, new Vector3(0.6f, 0.5f, 0.5f), ItemCatalog.Color(carrying.Item));
            }

            // ---- head, with hair, beard and hat stacked on the neck (hat off in bed)
            Matrix4x4 head = At(torso, 0, HeadY - TorsoY, 0, Quaternion.Euler(nod, lookYaw, lookTilt));
            DrawPart(blink ? "villager/head_closed" : "villager/head", head, palette);
            string hat = use == Use.Lie ? null : HatOf(job, trader);
            int style = VillagerLooks.HairStyle(look);
            DrawPart("villager/hair_" + HairNames[style] + (hat != null ? "_hat" : ""), head, palette);
            if (VillagerLooks.Beard(look)) DrawPart("villager/beard", head, palette);
            if (hat != null) DrawPart("villager/hat_" + hat, head, palette);

            if (body.Sleeping)
            {
                // Little sleepy bubbles floating up.
                for (int i = 0; i < 3; i++)
                {
                    float t = Mathf.Repeat(time * 0.4f + i / 3f + seed, 1f);
                    Vector3 p = (Vector3)body.Position + new Vector3(0.3f + t * 0.4f, 1.0f + t * 1.4f, 0);
                    float sz = 0.06f + 0.06f * Mathf.Sin(t * Mathf.PI);
                    Cubes.Draw(Matrix4x4.TRS(p, Quaternion.Euler(0, time * 50f, 0), new Vector3(sz, sz, sz)), Cozy.Paper, false);
                }
            }

            if (selected)
            {
                Vector3 p = (Vector3)body.Position + new Vector3(0, 0.03f, 0);
                float pulse = 1.35f + Mathf.Sin(time * 4f) * 0.06f;
                Cubes.Draw(Matrix4x4.TRS(p, Quaternion.Euler(0, time * 40f, 0), new Vector3(pulse, 0.03f, pulse)), Cozy.Honey, false);
            }
        }

        static void DrawPart(string path, Matrix4x4 matrix, Texture2D palette) => VoxArt.Draw(path, matrix, palette);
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
                case Item.Axe: path = "villager/tool_axe"; pose = Matrix4x4.TRS(new Vector3(0, 0.05f, 0), Quaternion.Euler(0, 0, 90f), Vector3.one); break;
                case Item.Pickaxe: path = "villager/tool_pickaxe"; pose = Matrix4x4.TRS(new Vector3(0, 0.05f, 0), Quaternion.Euler(0, 0, 90f), Vector3.one); break;
                case Item.Hoe: path = "villager/tool_hoe"; pose = Matrix4x4.TRS(new Vector3(0, 0.05f, 0), Quaternion.Euler(0, 0, 90f), Vector3.one); break;
                case Item.Saw: path = "villager/tool_saw"; pose = Matrix4x4.TRS(new Vector3(0, 0.05f, 0), Quaternion.Euler(0, 0, 90f), Vector3.one); break;
                case Item.Ladle: path = "villager/tool_ladle"; pose = Matrix4x4.TRS(new Vector3(0, 0.05f, 0), Quaternion.Euler(0, 0, 90f), Vector3.one); break;
                case Item.Bed: path = "furniture/bed"; pose = Matrix4x4.TRS(new Vector3(-0.15f, 0, 0), Quaternion.identity, Vector3.one * 0.3f); break;
                case Item.Table: path = "furniture/table"; pose = Matrix4x4.Scale(Vector3.one * 0.4f); break;
                case Item.Chair: path = "furniture/chair"; pose = Matrix4x4.Scale(Vector3.one * 0.45f); break;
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

        /// <summary>
        /// A small heap of an item on a cell: one model for every few, side by side and then in
        /// layers, each turned a little so the heap looks handmade.
        /// </summary>
        public static void DrawHeap(Vector3 feet, Item item, int count, int seed)
        {
            Art art = ArtOf(item);
            if (art.Mesh == null) return;
            int shown = Mathf.Clamp((count + 2) / 3, 1, 8);
            bool tall = art.Height > 0.7f;
            for (int k = 0; k < shown; k++)
            {
                int layer = tall ? 0 : k / 4;
                if (tall && k >= 4) break;
                int spot = k % 4;
                Vector3 offset = shown == 1 ? Vector3.zero : new Vector3((spot & 1) * 0.44f - 0.22f, layer * art.Height, (spot >> 1) * 0.44f - 0.22f);
                float turn = ((k * 37 + seed * 13) % 7 - 3) * 9f + (layer % 2) * 90f;
                VoxArt.Draw(art.Mesh, Matrix4x4.TRS(feet + offset, Quaternion.Euler(0, turn, 0), Vector3.one) * art.Pose);
            }
        }
    }
}
