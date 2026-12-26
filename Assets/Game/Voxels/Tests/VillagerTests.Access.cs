using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>O que se faz tem efeito (H4-6): o aço negro, a flecha de obsidiana, a cinza; e o que a
    /// madeira ancestral abre (H4-5): a porta e o portão, pedidos, pagos e montados.</summary>
    public partial class VillagerTests
    {
        /// <summary>No estoque, no chão ou na mão de alguém.</summary>
        int Around(Item item)
        {
            int n = InStock(item);
            using (var q = _em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
            using (var q = _em.CreateEntityQuery(typeof(Carrying)))
            using (var all = q.ToComponentDataArray<Carrying>(Allocator.Temp))
                foreach (Carrying c in all) if (c.Item == item) n += c.Count;
            return n;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Access_ABlackSteelTool_ReplacesTheIronOne_AndWorksFaster(bool pick)
        {
            Item black = pick ? Item.BlackPickaxe : Item.BlackAxe, iron = pick ? Item.IronPickaxe : Item.IronAxe;
            TaskKind work = pick ? TaskKind.Mine : TaskKind.Chop;
            Entity v = Villager(new int3(26, Floor, 24));
            _em.SetComponentData(v, new ToolGrade { IronPickaxe = pick, IronAxe = !pick });
            Stock(black, 1);
            for (int i = 0; i < 600 && !_em.GetComponentData<ToolGrade>(v).Has(black); i++) { FeedAndRest(v); Tick(); }
            ToolGrade tools = _em.GetComponentData<ToolGrade>(v);
            Assert.IsTrue(tools.Has(black), "pegou a de aço negro");
            Assert.IsFalse(tools.Has(iron), "no lugar da de ferro");
            Assert.AreEqual(1, Around(iron), "que fica para outro");
            Assert.AreEqual(0, Around(black));
            if (pick) Assert.IsTrue(tools.HardPick, "a de aço negro também tira cristal e obsidiana");
            for (int i = 0; i < 400; i++) { FeedAndRest(v); Tick(); }
            Assert.IsFalse(_em.GetComponentData<ToolGrade>(v).Has(iron), "e não volta à de ferro");
            float Speed(ToolGrade grade)
            {
                _em.SetComponentData(v, new VillagerTask { Kind = work });
                _em.SetComponentData(v, grade);
                return _villagers.WorkSpeedNow(v);
            }
            float bare = Speed(default);
            Assert.AreEqual(bare * 1.5f, Speed(tools), 1e-3f, "trabalha a 1,5");
            Assert.AreEqual(bare * 1.3f, Speed(new ToolGrade { IronPickaxe = pick, IronAxe = !pick }), 1e-3f, "a de ferro, 1,3");
            Assert.AreEqual(bare * 1.15f, Speed(new ToolGrade { Pickaxe = pick, Axe = !pick }), 1e-3f, "a comum, 1,15");
        }

        /// <summary>A comum ajuda e não é obrigatória: quem a acha a leva, troca pela de ferro, e a comum fica
        /// para outro; a qualidade multiplica.</summary>
        [Test]
        public void Access_TheCommonPickaxe_IsTakenThenChangedForTheIronOne_AndQualityMultiplies()
        {
            Entity v = Villager(new int3(26, Floor, 24));
            Stock(Item.Pickaxe, 1);
            Pieces.Add(_em, Settlements.Village(_em), Pieces.Made(Smith(), Item.Pickaxe, CraftQuality.Epic));
            for (int i = 0; i < 600 && !_em.GetComponentData<ToolGrade>(v).Pickaxe; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<ToolGrade>(v).Pickaxe, "pegou a comum");
            Assert.AreEqual(1, Pieces.Count(_em, v, Item.Pickaxe), "com o registro");
            VillagerTask doing = _em.GetComponentData<VillagerTask>(v);
            _em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Mine });
            float with = _villagers.WorkSpeedNow(v);
            // No mesmo instante, sem a ferramenta (o humor e a luz são os mesmos).
            Piece piece = Pieces.Of(_em, v)[0];
            _em.SetComponentData(v, new ToolGrade());
            _em.GetBuffer<Piece>(v).Clear();
            float bare = _villagers.WorkSpeedNow(v);
            Assert.Greater(bare, 0f, "sem ferramenta, trabalha");
            Assert.AreEqual(1.15f * CraftQualities.ToolEffect(CraftQuality.Epic), with / bare, 1e-3f, "1,15 vezes a qualidade");
            _em.SetComponentData(v, new ToolGrade { Pickaxe = true });
            Pieces.Add(_em, v, piece);
            _em.SetComponentData(v, doing);
            Stock(Item.IronPickaxe, 1);
            for (int i = 0; i < 600 && !_em.GetComponentData<ToolGrade>(v).IronPickaxe; i++) { FeedAndRest(v); Tick(); }
            ToolGrade tools = _em.GetComponentData<ToolGrade>(v);
            Assert.IsTrue(tools.IronPickaxe && !tools.Pickaxe, "a de ferro no lugar da comum");
            Assert.AreEqual(1, Around(Item.Pickaxe), "que fica para outro");
            Assert.AreEqual(1, Pieces.Count(_em, Settlements.Village(_em), Item.Pickaxe), "com o registro dela");
            Assert.AreEqual(0, Pieces.Reconcile(_em));
        }

        static Villager Smith()
        {
            var smith = new Villager { Id = 900, Profession = Profession.Smith, Experience = TradeLevels.MasterAt };
            smith.Name = "Brita";
            return smith;
        }

        /// <summary>A conta de toda luta: a base da arma, vezes a qualidade dela, mais os bônus.</summary>
        [Test]
        public void Access_TheAttack_IsTheWeaponTimesItsQuality_PlusTheBonuses()
        {
            Entity guard = Villager(new int3(26, Floor, 24), Profession.Guard);
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            _em.AddComponentData(guard, new Equipment { BlackSword = true });
            float plain = DamageOn(raids, guard, 1);
            Pieces.Add(_em, guard, Pieces.Made(Smith(), Item.BlackSword, CraftQuality.Rare));
            Assert.AreEqual(1.2f, DamageOn(raids, guard, 1) / plain, 1e-2f, "aço negro de qualidade rara");
            Assert.AreEqual(0, Pieces.Reconcile(_em), "a espada de aço negro conta como peça em uso");
            // A lâmina estelar na mão, a espada épica guardada: só a lâmina conta.
            Villager who = _em.GetComponentData<Villager>(guard);
            who.IronSword = true;
            _em.SetComponentData(guard, who);
            _em.SetComponentData(guard, new Equipment { StarBlade = true });
            _em.GetBuffer<Piece>(guard).Clear();
            float star = DamageOn(raids, guard, 1);
            Pieces.Add(_em, guard, Pieces.Made(Smith(), Item.Sword, CraftQuality.Epic));
            Assert.AreEqual(star, DamageOn(raids, guard, 1), 1e-4f);
            _em.DestroyEntity(guard);
            // A flecha soma depois da qualidade do arco: 2 × 1,2 + 1.
            Entity archer = Villager(new int3(26, Floor, 24), Profession.Archer);
            float bow = DamageOn(raids, archer, 4);
            Pieces.Add(_em, archer, Pieces.Made(Smith(), Item.Bow, CraftQuality.Rare));
            _em.AddComponentData(archer, new Equipment { ObsidianArrow = true });
            Assert.AreEqual((2f * 1.2f + 1f) / 2f, DamageOn(raids, archer, 4) / bow, 1e-2f);
        }

        /// <summary>O que cai com a morte leva a qualidade e o autor, e quem o pega de novo os recebe.</summary>
        [Test]
        public void Access_WhatTheDeadLeave_KeepsItsQualityAndMaker()
        {
            Entity village = Settlements.Village(_em);
            Entity guard = Villager(new int3(36, Floor, 24), Profession.Guard);
            _em.AddComponentData(guard, new Equipment { Helmet = true, BlackSword = true, Mask = true, MaskLeft = 1f });
            Pieces.Add(_em, guard, Pieces.Made(Smith(), Item.BlackSword, CraftQuality.Epic));
            Pieces.Add(_em, guard, Pieces.Made(Smith(), Item.Helmet, CraftQuality.Rare));
            Defense.Die(_em, guard, "não resistiu aos ferimentos, sem tratamento");
            Assert.AreEqual(1, Around(Item.HerbMask), "a máscara em uso também cai");
            Assert.AreEqual(1, Pieces.Count(_em, village, Item.BlackSword));
            Assert.AreEqual(1, Pieces.Count(_em, village, Item.Helmet));
            Assert.AreEqual(0, Pieces.Reconcile(_em), "cada registro com a sua unidade no chão");
            Entity other = Villager(new int3(26, Floor, 24), Profession.Guard);
            for (int i = 0; i < 1500 && !Gear(other).BlackSword; i++) { FeedAndRest(other); Tick(); }
            Assert.IsTrue(Gear(other).BlackSword, "outro Guarda a pegou");
            Piece sword = Pieces.Of(_em, other).Find(p => p.Item == Item.BlackSword);
            Assert.AreEqual(CraftQuality.Epic, sword.Quality);
            Assert.AreEqual("Brita", sword.MakerName.ToString());
        }

        /// <summary>O que um lutador tira, num passo, da vida de um orc posto ali (o ataque de verdade).</summary>
        float DamageOn(RaidSystem raids, Entity fighter, int away)
        {
            Entity orc = raids.Spawn(_em.GetComponentData<VillagerBody>(fighter).Feet + new int3(away, 0, 0), RaiderKind.Raider);
            float before = _em.GetComponentData<Raider>(orc).Health;
            raids.Update();
            float after = _em.GetComponentData<Raider>(orc).Health;
            _em.DestroyEntity(orc);
            return before - after;
        }

        Equipment Gear(Entity v) => _em.HasComponent<Equipment>(v) ? _em.GetComponentData<Equipment>(v) : default;

        [Test]
        public void Access_ABlackSteelSword_GivesTheGuardItsAttack_AndGoesBackWhenHeLeaves()
        {
            Entity v = Villager(new int3(26, Floor, 24), Profession.Guard);
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Villager who = _em.GetComponentData<Villager>(v);
            who.IronSword = true;
            _em.SetComponentData(v, who);
            float iron = DamageOn(raids, v, 1);
            Assert.Greater(iron, 0f);
            Stock(Item.BlackSword, 1);
            for (int i = 0; i < 600 && !Gear(v).BlackSword; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(Gear(v).BlackSword, "o Guarda pegou a espada");
            Assert.IsFalse(_em.GetComponentData<Villager>(v).IronSword);
            Assert.AreEqual(1, Around(Item.Sword), "a de ferro fica para outro");
            Assert.AreEqual(5.5f, Combat.AttackOf(_em, v, Profession.Guard, false), 1e-4f, "ataque 5,5");
            float black = DamageOn(raids, v, 1);
            Assert.AreEqual(5.5f / 4.5f, black / iron, 1e-2f, "o orc perde na proporção do ataque");
            for (int i = 0; i < 400; i++) { FeedAndRest(v); Tick(); }
            Assert.IsFalse(_em.GetComponentData<Villager>(v).IronSword, "não troca a de aço negro pela de ferro");
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Worker, Pending = true });
            for (int i = 0; i < 400 && Around(Item.BlackSword) == 0; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(1, Around(Item.BlackSword), "deixou o ofício: a espada volta");
            Assert.IsFalse(Gear(v).BlackSword);
        }

        [Test]
        public void Access_AnObsidianArrow_AddsOneToTheArcher_AndIsSpentInTheRaidHeFought()
        {
            Entity v = Villager(new int3(26, Floor, 24), Profession.Archer);
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            float plain = DamageOn(raids, v, 4);
            Assert.Greater(plain, 0f);
            Stock(Item.ObsidianArrow, 3);
            for (int i = 0; i < 600 && !Gear(v).ObsidianArrow; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(Gear(v).ObsidianArrow, "o Arqueiro pegou a flecha");
            Assert.AreEqual(2, Around(Item.ObsidianArrow), "uma só");
            float obsidian = DamageOn(raids, v, 4);
            Assert.AreEqual(3f / 2f, obsidian / plain, 1e-2f, "ataque 2 + 1");
            LivesSystem.EndRaid(_em, won: true);
            Assert.IsTrue(Gear(v).ObsidianArrow, "não lutou: não gastou");
            Lives.SetFlag(_em, v, LifeFlags.FoughtThisRaid, true);
            LivesSystem.EndRaid(_em, won: true);
            Assert.IsFalse(Gear(v).ObsidianArrow, "lutou no ataque: gastou uma");
            for (int i = 0; i < 600 && !Gear(v).ObsidianArrow; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(Gear(v).ObsidianArrow, "e pega outra do estoque");
            Assert.AreEqual(1, Around(Item.ObsidianArrow));
        }

        [Test]
        public void Access_Ash_FertilizesAMarkedField_NineBlocksEach_AndTheHarvestGrowsAQuarterFaster()
        {
            Entity field = _em.CreateEntity(typeof(Field), typeof(FieldCell));
            _em.SetComponentData(field, new Field { Min = new int3(30, Floor - 1, 20), Size = new int2(3, 6), Crop = Crop.Wheat });
            DynamicBuffer<FieldCell> cells = _em.GetBuffer<FieldCell>(field);
            for (int i = 0; i < 18; i++) cells.Add(new FieldCell { Stage = CropStage.Growing });
            Stock(Item.Ash, 2);
            Entity v = Villager(new int3(28, Floor, 22), Profession.Farmer);
            for (int i = 0; i < 200; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(2, Around(Item.Ash), "sem a marca do jogador, ninguém aduba");
            int Ashen()
            {
                int n = 0;
                foreach (FieldCell c in _em.GetBuffer<FieldCell>(field)) if (c.Ashen) n++;
                return n;
            }
            Alchemy.MarkField(_em, field, true);
            for (int i = 0; i < 1200 && Ashen() < 9; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(9, Ashen(), "uma cinza, nove blocos");
            Assert.AreEqual(1, Around(Item.Ash));
            Alchemy.MarkField(_em, field, false);
            cells = _em.GetBuffer<FieldCell>(field);
            for (int i = 0; i < cells.Length; i++)
            {
                FieldCell c = cells[i];
                c.Stage = CropStage.Growing;
                c.Growth = 0f;
                cells[i] = c;
            }
            Tick(20);
            cells = _em.GetBuffer<FieldCell>(field);
            FieldCell ashed = default, plain = default;
            foreach (FieldCell c in cells) if (c.Ashen) ashed = c; else plain = c;
            Assert.Greater(plain.Growth, 0f);
            Assert.AreEqual(1.25f, ashed.Growth / plain.Growth, 1e-3f, "25% mais rápido");
            Alchemy.MarkField(_em, field, true);
            for (int i = 0; i < 1200 && Ashen() < 18; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(18, Ashen(), "a segunda, os outros nove");
            Assert.AreEqual(0, Around(Item.Ash));
            Assert.IsFalse(Alchemy.NeedsAsh(_em, field), "canteiro coberto não pede mais");
        }

        /// <summary>Cinza e adubo alquímico no mesmo canteiro: vale o maior (50%), não os dois.</summary>
        [Test]
        public void Access_AshAndFertilizerTogether_CountOnlyTheBetterOfTheTwo()
        {
            Entity field = _em.CreateEntity(typeof(Field), typeof(FieldCell));
            _em.SetComponentData(field, new Field { Min = new int3(30, Floor - 1, 20), Size = new int2(4, 1), Crop = Crop.Wheat });
            DynamicBuffer<FieldCell> cells = _em.GetBuffer<FieldCell>(field);
            cells.Add(new FieldCell { Stage = CropStage.Growing });
            cells.Add(new FieldCell { Stage = CropStage.Growing, Ashen = true });
            cells.Add(new FieldCell { Stage = CropStage.Growing, Fertilized = true });
            cells.Add(new FieldCell { Stage = CropStage.Growing, Ashen = true, Fertilized = true });
            FeedAndRest(Villager(new int3(40, Floor, 28)));
            Tick(20);
            cells = _em.GetBuffer<FieldCell>(field);
            Assert.Greater(cells[0].Growth, 0f);
            Assert.AreEqual(1.25f, cells[1].Growth / cells[0].Growth, 1e-3f, "cinza");
            Assert.AreEqual(1.5f, cells[2].Growth / cells[0].Growth, 1e-3f, "adubo");
            Assert.AreEqual(1.5f, cells[3].Growth / cells[0].Growth, 1e-3f, "os dois: só o maior");
        }

        /// <summary>Morre o único carpinteiro: o serrote fica no chão, alguém o guarda, e outro vira carpinteiro.</summary>
        [Test]
        public void Access_TheOnlyCarpenterDies_TheSawIsPickedUp_AndAnotherTakesTheTrade()
        {
            Entity carpenter = Villager(new int3(36, Floor, 24), Profession.Carpenter);
            Entity other = Villager(new int3(26, Floor, 24));
            int3 feet = _em.GetComponentData<VillagerBody>(carpenter).Feet;
            Assert.AreEqual(0, Around(Item.Saw));
            Defense.Die(_em, carpenter, "de febre, sem tratamento");
            bool there = false;
            using (var q = _em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in all) there |= g.Item == Item.Saw && math.distance((float3)g.Cell, (float3)feet) < 3f;
            Assert.IsTrue(there, "o serrote no chão, onde ele morreu");
            for (int i = 0; i < 800 && InStock(Item.Saw) == 0; i++) { FeedAndRest(other); Tick(); }
            Assert.AreEqual(1, InStock(Item.Saw), "recolhido");
            _em.SetComponentData(other, new ProfessionRequest { Wanted = Profession.Carpenter, Pending = true });
            for (int i = 0; i < 600 && _em.GetComponentData<Villager>(other).Profession != Profession.Carpenter; i++) { FeedAndRest(other); Tick(); }
            Assert.AreEqual(Profession.Carpenter, _em.GetComponentData<Villager>(other).Profession);
        }

        /// <summary>O equipamento também fica: a melhor arma no lugar da de ofício, a armadura, as ferramentas.</summary>
        [Test]
        public void Access_AFallenGuard_LeavesTheWeaponsTheArmourAndTheTools()
        {
            Entity guard = Villager(new int3(36, Floor, 24), Profession.Guard);
            Villager who = _em.GetComponentData<Villager>(guard);
            who.IronSword = true;
            who.Lantern = true;
            _em.SetComponentData(guard, who);
            _em.AddComponentData(guard, new Equipment { Helmet = true, Scales = true, StarBlade = true });
            _em.SetComponentData(guard, new ToolGrade { IronAxe = true, BlackPickaxe = true });
            Defense.Die(_em, guard, "não resistiu aos ferimentos, sem tratamento");
            foreach (Item item in new[] { Item.Sword, Item.Helmet, Item.ScaleArmor, Item.StarBlade, Item.IronAxe, Item.BlackPickaxe, Item.Lantern })
                Assert.AreEqual(1, Around(item), ItemCatalog.Name(item));
            Assert.AreEqual(0, Around(Item.WoodenSword), "trocou a de madeira pela de ferro: só uma volta");
        }

        /// <summary>Pedidos no menu, a porta na parede e o portão no chão, de madeira ancestral, só ficam
        /// prontos com as 2 toras de cada um; aguentam o dobro e a lava não os queima.</summary>
        [Test]
        public void Access_AnAncientDoorAndGate_TakeTheirLogs_AndHoldTwiceAsLong()
        {
            Stock(Item.Log, 300);
            Stock(Item.Stone, 150);
            var spec = RoomSpec.Cottage(new int3(26, Floor, 20));
            spec.Size = new int2(7, 7);
            Entity owner = Colony.Ensure(_em);
            ColonyRules rules = _em.GetComponentData<ColonyRules>(owner);
            _em.SetComponentData(owner, new ColonyRules { VillagersDoTheWork = false });
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, spec, out Entity site, builders: 4).Ok);
            for (int tick = 0; tick < 6000 && _em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; tick++) Tick();
            _em.SetComponentData(owner, rules);
            Tick(2);
            RoomSpec house = _em.GetComponentData<BuildingSpec>(site).Room;
            // A porta de frente sai; no lugar da parede de trás, sem janela, entra a ancestral.
            byte style = PartStyles.Ancient(PartStyles.Door(1, 2));
            Entity opening = Entity.Null;
            int3 wall = default;
            for (int side = 0; side < 3 && opening == Entity.Null; side++)
            {
                wall = side == 0 ? new int3(house.Corner.x + house.Size.x - 1, house.Corner.y + 1, house.Corner.z + house.Size.y / 2)
                    : side == 1 ? new int3(house.Corner.x, house.Corner.y + 1, house.Corner.z + house.Size.y / 2)
                    : new int3(house.Corner.x + house.Size.x / 2, house.Corner.y + 1, house.Corner.z + house.Size.y - 1);
                ConstructionApi.SubmitOpening(_em, house, wall, true, out opening, style);
            }
            Assert.AreNotEqual(Entity.Null, opening, "cabe uma porta numa das paredes");
            Entity v = Villager(new int3(36, Floor, 28));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Gate, new int3(40, Floor, 20), 0, out Entity gate, built: false, style: PartStyles.Ancient(0)));
            for (int tick = 0; tick < 3000 && _em.Exists(opening) && _em.GetComponentData<ConstructionSite>(opening).Status != SiteStatus.Complete; tick++) { FeedAndRest(v); Tick(); }
            Tick(2);
            Entity door = Entity.Null;
            using (var q = _em.CreateEntityQuery(typeof(MechanicalPart)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    MechanicalPart p = _em.GetComponentData<MechanicalPart>(e);
                    if (p.Kind == PartKind.Door && p.OpeningStyle == style) door = e;
                }
            Assert.AreNotEqual(Entity.Null, door, "a porta no vão, no estilo pedido");
            for (int i = 0; i < 200; i++) { FeedAndRest(v); Tick(); }
            Assert.IsFalse(MechanicsSystem.IsBuilt(_em, door), "sem as toras, por montar");
            Assert.IsFalse(MechanicsSystem.IsBuilt(_em, gate));
            Stock(Item.AncientLog, 4);
            for (int i = 0; i < 2000 && !(MechanicsSystem.IsBuilt(_em, door) && MechanicsSystem.IsBuilt(_em, gate)); i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(MechanicsSystem.IsBuilt(_em, door) && MechanicsSystem.IsBuilt(_em, gate), "montados");
            Assert.AreEqual(0, Around(Item.AncientLog), "2 toras cada");
            Assert.AreEqual(PartCatalog.ForceSeconds(PartKind.Gate) * 2f, PartCatalog.ForceSeconds(PartKind.Gate, PartStyles.Ancient(0)), 1e-4f, "aguenta o dobro");
            Assert.IsTrue(Fire.Wooden(PartKind.Gate));
            Assert.IsFalse(Fire.Wooden(_em.GetComponentData<MechanicalPart>(gate)) || Fire.Wooden(_em.GetComponentData<MechanicalPart>(door)), "a lava não queima");
        }

        [Test]
        public void Access_BlackSteelAndTheArrow_SurviveSaveAndLoad()
        {
            Entity v = Villager(new int3(26, Floor, 24), Profession.Archer);
            _em.AddComponentData(v, new Equipment { ObsidianArrow = true, BlackSword = true });
            _em.SetComponentData(v, new ToolGrade { BlackAxe = true, Pickaxe = true });
            // O que traz de um companheiro morto, com o registro da peça.
            _em.AddBuffer<ComradeGear>(v).Add(new ComradeGear { Item = Item.Sword, Count = 1, Record = Pieces.Made(Smith(), Item.Sword, CraftQuality.Epic) });
            _em.GetBuffer<ComradeGear>(v).Add(new ComradeGear { Item = Item.Lantern, Count = 1 });
            int id = _em.GetComponentData<Villager>(v).Id;
            var dto = UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(UnityEngine.JsonUtility.ToJson(GameSave.Capture(_em)));
            _em.DestroyEntity(v);
            TearDown();
            SetUp();
            GameSave.RestoreColony(_em, dto);
            Entity back = ColonyLog.Find(_em, id);
            Assert.IsTrue(Gear(back).ObsidianArrow && Gear(back).BlackSword);
            ToolGrade tools = _em.GetComponentData<ToolGrade>(back);
            Assert.IsTrue(tools.BlackAxe && tools.Pickaxe && !tools.BlackPickaxe);
            DynamicBuffer<ComradeGear> load = _em.GetBuffer<ComradeGear>(back);
            Assert.AreEqual(2, load.Length);
            Assert.AreEqual(CraftQuality.Epic, load[0].Record.Quality);
            Assert.AreEqual("Brita", load[0].Record.MakerName.ToString());
            Assert.AreEqual(0, load[1].Record.Count, "a lanterna não tem registro");
        }
    }
}
