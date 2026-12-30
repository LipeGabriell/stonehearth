using System;
using System.Collections.Generic;
using Hearth.Sheets;
using Hearth.Voxels.Construction;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>O que um bicho de criação dá, e o trabalho que isso pede.</summary>
    public enum AnimalYield : byte
    {
        None,
        /// <summary>A fêmea alimentada põe um ovo por manhã, no chão do cercado.</summary>
        Lays,
        /// <summary>Macho e fêmea crescem lã, e o pastor tosquia.</summary>
        Fleece,
        /// <summary>A fêmea alimentada tem leite, e o pastor ordenha.</summary>
        Milk,
    }

    /// <summary>A que zona o cercado do bicho pertence.</summary>
    public enum PenZone : byte { Pasture, Coop }

    /// <summary>Um dos nomes de um bicho: o da ficha, com o artigo, e como se conta.</summary>
    public struct AnimalNoun
    {
        /// <summary>"Vaca".</summary>
        public string Name;
        /// <summary>"uma vaca", para as frases.</summary>
        public string A;
        /// <summary>"vaca", "vacas": depois de um número.</summary>
        public string One, Many;

        /// <summary>"Uma vaca", no começo da frase.</summary>
        public string AtStart => char.ToUpperInvariant(A[0]) + A.Substring(1);

        public string Count(int n) => n == 1 ? "1 " + One : n + " " + Many;
    }

    /// <summary>A ficha de uma espécie de criação. Uma espécie nova é o nome em <see cref="AnimalKind"/>, a ficha e a
    /// arte: nenhum outro lugar pergunta "é ovelha?".</summary>
    public sealed class AnimalSpecies
    {
        public AnimalKind Kind;
        /// <summary>Ligada: pode ter cercado e ser comprada.</summary>
        public bool On;
        /// <summary>A espécie, a fêmea, o macho e o filhote.</summary>
        public AnimalNoun Noun, Female, Male, Young;
        /// <summary>"Vacas, bois e bezerros", "Gado" e o que ela rende, para as telas.</summary>
        public string Title, Group, Gives;

        public PenZone Zone;
        /// <summary>"Pasto de gado"; e o nome quando se escolhe o que fazer de uma cerca ("Pasto de ovelhas").</summary>
        public string PenName, PenChoice;
        public int CellsPerHead, SmallestSide;
        public Profession Keeper;

        public int DaysPerYoung, DaysToGrow;
        /// <summary>Só cria com o choco ligado no cercado.</summary>
        public bool NeedsBrood;

        /// <summary>Células de pasto por dia (0: só grão) e grãos por dia sem pasto.</summary>
        public int GrazeCells, Grain;
        public bool ColdGrass;

        public AnimalYield Yield;
        public Item Product;

        /// <summary>O macho adulto trabalha (arado, carroça), revida lobo e não é levado por ele.</summary>
        public bool MaleWorks;
        /// <summary>A vida de quem pode ser ferido (0: não se conta).</summary>
        public float Health;
        public int Coats;

        public int BuyPrice, SellPrice, Meat, Hides;

        /// <summary>A vila que vende, e quantos tem à venda.</summary>
        public TownKind Seller;
        public int TownStock;
        /// <summary>Vagas que ocupa ao lado da carroça; quantas cabem numa gaiola (0: anda na corda).</summary>
        public int RoadRoom, PerCage;
        /// <summary>O passo de quem o leva, e o Suprimento que vale para os orcs.</summary>
        public float LedPace, StolenSupply;

        public string Model, Portrait, Icon, Drawing;
        public float Scale;
        /// <summary>O modelo é emprestado de outro bicho: as telas usam o desenho.</summary>
        public bool BorrowedModel;

        public bool Caged => PerCage > 0;

        /// <summary>O nome deste animal: a fêmea, o macho ou o filhote.</summary>
        public AnimalNoun NounOf(bool female, bool adult) => !adult ? Young : female ? Female : Male;
        public AnimalNoun NounOf(in Animal a) => NounOf(a.Female, a.Adult);
    }

    /// <summary>
    /// As fichas dos animais (BASE-6, 4.6): os de criação, uma por <see cref="AnimalKind"/>, e os mascotes, uma por
    /// <see cref="PetSpeciesId"/>. O que cada bicho faz continua em código; aqui ficam os fatos.
    /// </summary>
    public static class AnimalSheets
    {
        public const string Farm = "animal de criação", Pet = "mascote";
        const string FarmFile = "animais/criacao.json", PetFile = "animais/mascotes.json";

        static readonly string[] s_kinds = Enum.GetNames(typeof(AnimalKind)), s_items = ItemNames(), s_towns = Enum.GetNames(typeof(TownKind)),
            s_pets = Array.FindAll(Enum.GetNames(typeof(PetSpeciesId)), n => n != nameof(PetSpeciesId.None)), s_wild = Enum.GetNames(typeof(WildAnimalKind));
        static readonly string[] s_yields = { "nada", "ovo", "tosquia", "ordenha" }, s_zones = { "pasto", "galinheiro" }, s_keepers = { nameof(Profession.Farmer), nameof(Profession.Shepherd) };
        static readonly string[] s_foods = { "vegetal", "carne" }, s_adopters = { "qualquer-adulto", "cacador" };
        static readonly string[] s_variants = { "normal", "neve", "gigante", "cabra", "qualquer", "nenhuma" };

        static string[] ItemNames()
        {
            var l = new List<string>();
            for (int i = 0; i < ItemCatalog.Count; i++) if (ItemCatalog.IsDefined((Item)i)) l.Add(((Item)i).ToString());
            return l.ToArray();
        }

        static SheetShape Noun(string which, string doc) => new SheetShape(which, doc)
            .Text("nome", "Na ficha dele: \"Vaca\".", required: true)
            .Text("um", "Com o artigo, no meio de uma frase: \"uma vaca\".", required: true)
            .Text("conta", "Depois do número 1: \"vaca\".", required: true)
            .Text("contas", "Depois dos outros números: \"vacas\".", required: true);

        static readonly SheetShape s_farm = new SheetShape(Farm, "Um bicho que mora num cercado, dá alguma coisa e cria.")
            .Bool("ligada", "Pode ter cercado e ser comprada. Desligada, espera a mecânica ou a arte.", true)
            .Object("especie", "Como se fala da espécie toda.", Noun("especie", "Um nome do bicho."), required: true)
            .Object("femea", "Como se fala da fêmea.", Noun("femea", "Um nome do bicho."), required: true)
            .Object("macho", "Como se fala do macho.", Noun("macho", "Um nome do bicho."), required: true)
            .Object("filhote", "Como se fala do filhote.", Noun("filhote", "Um nome do bicho."), required: true)
            .Text("titulo", "O título no cartão da zona.", required: true)
            .Text("grupo", "O botão que escolhe a espécie do pasto.", required: true)
            .Text("rende", "O que o jogador lê que ela dá.", required: true)
            .Object("cercado", "O cercado dela.", new SheetShape("cercado", "O cercado de uma espécie.")
                .Choice("zona", "De que zona ele é.", () => s_zones, required: true)
                .Text("nome", "O nome do cercado pronto.", required: true)
                .Text("escolha", "O nome quando se decide o que fazer de uma cerca.", required: true)
                .Whole("celulas", "Células por cabeça: é o teto do cercado.", required: true, min: 1)
                .Whole("lado", "O menor lado.", Pens.SmallestSide, min: Pens.SmallestSide, max: Pens.LongestSide)
                .Choice("cuida", "O ofício que enche o cocho.", () => s_keepers, required: true), required: true)
            .Object("cria", "A criação.", new SheetShape("cria", "De quanto em quanto tempo nasce um filhote.")
                .Whole("dias", "Dias alimentada entre uma cria e outra.", required: true, min: 1, max: 255)
                .Whole("cresce", "Dias do filhote até ser adulto.", required: true, min: 1, max: 255)
                .Bool("com_choco", "Só cria com o choco ligado no cercado."), required: true)
            .Object("come", "O que um adulto come num dia.", new SheetShape("come", "A comida de um dia.")
                .Whole("pasto", "Células de capim. Zero: só come grão.")
                .Whole("grao", "Grãos do cocho num dia sem pasto. É também a ração da estrada.", required: true, min: 1)
                .Bool("capim_frio", "Também pasta o capim do frio."), required: true)
            .Object("da", "O que ela dá.", new SheetShape("da", "O produto e o jeito de tirar.")
                .Choice("jeito", "Põe ovo sozinha, espera a tosquia ou espera a ordenha.", () => s_yields, "nada")
                .Choice("item", "O item. A cotação dele no dia vale para o preço do animal.", () => s_items, nameof(Item.Meat)))
            .Bool("macho_trabalha", "O macho adulto puxa arado e carroça e revida lobo.")
            .Number("vida", "A vida de quem pode ser ferido por lobo. Zero: não se conta.")
            .Whole("pelagens", "Quantas pelagens há para sortear e herdar.", max: 255)
            .Object("preco", "Em moedas.", new SheetShape("preco", "Os preços de um adulto.")
                .Whole("compra", "O que a vila paga por um, antes da cotação.", required: true, min: 1)
                .Whole("venda", "O que recebe por um excedente.", required: true, min: 1), required: true)
            .Object("abate", "O que dá abatida.", new SheetShape("abate", "O que um animal abatido dá.")
                .Whole("carne", "Carnes.").Whole("couro", "Peles."), required: true)
            .Object("vendida_por", "Quem a vende.", new SheetShape("vendida_por", "A vila que vende a espécie.")
                .Choice("vila", "O tipo da vila.", () => s_towns, required: true)
                .Whole("estoque", "Quantas a vila tem à venda.", required: true, min: 1), required: true)
            .Object("viaja", "Como vem pela estrada.", new SheetShape("viaja", "O animal comprado, na estrada.")
                .Whole("vagas", "Vagas que ocupa ao lado da carroça.", 1, min: 0)
                .Whole("gaiola", "Quantas cabem numa gaiola. Zero: anda na corda.")
                .Number("passo", "O passo de quem a leva, em fração do normal.", 1, min: 0.1, max: 1)
                .Number("suprimento", "O que vale para os orcs que a levam.", required: true), required: true)
            .Object("arte", "O desenho.", new SheetShape("arte", "O modelo e os desenhos.")
                .Text("modelo", "O modelo no mundo.", required: true)
                .Number("escala", "O tamanho do modelo.", 1, aboveMin: true)
                .Text("retrato", "O bicho do retrato.", required: true)
                .Text("icone", "O ícone pequeno.", required: true)
                .Text("desenho", "O desenho do menu de zonas.", required: true)
                .Bool("modelo_emprestado", "O modelo é de outro bicho: o cartão mostra o desenho."), required: true);

        static readonly SheetShape s_pet = new SheetShape(Pet, "Um bicho que um aldeão adota e que anda com ele.")
            .Bool("ligada", "Pode ser adotada. Desligada, espera a arte.")
            .Text("nome", "O nome do bicho.", required: true)
            .Text("um", "Com o artigo: \"um coelho\".", required: true)
            .Object("vem_de", "O bicho selvagem que é adotado.", new SheetShape("vem_de", "O bicho selvagem.")
                .Choice("bicho", "O tipo.", () => s_wild, required: true)
                .Choice("variante", "A variante dele.", () => s_variants, "normal"), required: true)
            .Choice("come", "A comida.", () => s_foods, required: true)
            .Whole("come_a_cada", "Dias entre uma refeição e outra.", required: true, min: 1)
            .Number("passo", "Blocos por segundo ao seguir.", required: true, aboveMin: true)
            .Number("distancia", "A distância que guarda do dono.", required: true, aboveMin: true)
            .Whole("brincar", "Centésimos de ânimo por brincar.", required: true, max: 100)
            .Number("sono", "O sono a mais com ele ao lado da cama.")
            .Number("luto", "Os dias a menos de luto.")
            .Object("adocao", "Como se adota.", new SheetShape("adocao", "As tentativas de adotar.")
                .Number("segundos", "Cada tentativa.", required: true, aboveMin: true)
                .Number("chance", "A chance de cada uma.", required: true, max: 1)
                .Whole("tentativas", "Quantas antes de o bicho fugir.", required: true, min: 1)
                .Choice("quem", "Quem pode.", () => s_adopters, "qualquer-adulto")
                .Whole("nivel", "O nível de ofício de quem adota.")
                .Whole("por_dono", "Quantos cada um pode ter.", 1, min: 1), required: true)
            .Bool("foge", "Foge de ameaça.")
            .Bool("e_presa", "O lobo selvagem o caça.")
            .Bool("luta", "Luta ao lado do dono.")
            .Bool("vai_a_caca", "Vai junto à caça.")
            .Bool("come_da_presa", "Come da presa abatida.")
            .Text("arte", "O retrato e o desenho.", required: true);

        public static SheetDomain Domain() => new SheetDomain
        {
            Name = "animais",
            About = "Uma espécie nova pede o nome no enum (`AnimalKind` na criação, `PetSpeciesId` nos mascotes), a ficha aqui e a arte. O `id` é o nome no código, e todo nome do código tem de ter a sua ficha.",
            Kinds = new[]
            {
                new SheetKind { Name = Farm, Paths = new[] { FarmFile }, Shape = s_farm, IdProblem = id => Known(id, s_kinds, Farm), Check = CheckFarm },
                new SheetKind { Name = Pet, Paths = new[] { PetFile }, Shape = s_pet, IdProblem = id => Known(id, s_pets, Pet) },
            },
            Build = Build,
        };

        static string Known(string id, string[] names, string what) =>
            Array.IndexOf(names, id) >= 0 ? null : $"o código não tem {what} \"{id}\".{SheetReport.Suggest(id, names)}";

        static void CheckFarm(SheetSet set, Sheet s, SheetReport report)
        {
            SheetView road = s.View.Sub("viaja"), gives = s.View.Sub("da");
            if (road.Int("gaiola") == 0 && road.Int("vagas") == 0) report.Error(s.Full, s.Id, "quem não vem em gaiola ocupa pelo menos uma vaga (\"viaja.vagas\")");
            if (gives.Str("jeito") != "nada" && !gives.Has("item")) report.Error(s.Full, s.Id, "falta o que ela dá (\"da.item\")");
            if (s.View.Flag("macho_trabalha") && s.View.Num("vida") <= 0f) report.Error(s.Full, s.Id, "o macho que trabalha pode ser ferido: falta \"vida\"");
        }

        // ------------------------------------------------------------------ em uso

        static AnimalSpecies[] s_farmRows;
        static PetSpecies[] s_petRows;

        static T Named<T>(string name) where T : struct, Enum => (T)Enum.Parse(typeof(T), name);

        static AnimalNoun NounOf(SheetView v) => new AnimalNoun { Name = v.Str("nome"), A = v.Str("um"), One = v.Str("conta"), Many = v.Str("contas") };

        static Action Build(SheetSet set, SheetReport report)
        {
            foreach (string id in s_kinds) if (set.Find(Farm, id) == null) report.Error(FarmFile, 0, id, $"falta a ficha de {Farm} deste nome do código");
            foreach (string id in s_pets) if (set.Find(Pet, id) == null) report.Error(PetFile, 0, id, $"falta a ficha de {Pet} deste nome do código");
            if (!report.Ok) return null;
            var farm = new AnimalSpecies[s_kinds.Length];
            foreach (Sheet s in set.All(Farm))
            {
                SheetView v = s.View, pen = v.Sub("cercado"), young = v.Sub("cria"), eats = v.Sub("come"), gives = v.Sub("da"), road = v.Sub("viaja"), art = v.Sub("arte");
                var a = new AnimalSpecies
                {
                    Kind = Named<AnimalKind>(s.Id), On = v.Flag("ligada"),
                    Noun = NounOf(v.Sub("especie")), Female = NounOf(v.Sub("femea")), Male = NounOf(v.Sub("macho")), Young = NounOf(v.Sub("filhote")),
                    Title = v.Str("titulo"), Group = v.Str("grupo"), Gives = v.Str("rende"),
                    Zone = (PenZone)Array.IndexOf(s_zones, pen.Str("zona")), PenName = pen.Str("nome"), PenChoice = pen.Str("escolha"),
                    CellsPerHead = pen.Int("celulas"), SmallestSide = pen.Int("lado"), Keeper = Named<Profession>(pen.Str("cuida")),
                    DaysPerYoung = young.Int("dias"), DaysToGrow = young.Int("cresce"), NeedsBrood = young.Flag("com_choco"),
                    GrazeCells = eats.Int("pasto"), Grain = eats.Int("grao"), ColdGrass = eats.Flag("capim_frio"),
                    Yield = (AnimalYield)Array.IndexOf(s_yields, gives.Str("jeito")), Product = Named<Item>(gives.Str("item")),
                    MaleWorks = v.Flag("macho_trabalha"), Health = v.Num("vida"), Coats = v.Int("pelagens"),
                    BuyPrice = v.Sub("preco").Int("compra"), SellPrice = v.Sub("preco").Int("venda"), Meat = v.Sub("abate").Int("carne"), Hides = v.Sub("abate").Int("couro"),
                    Seller = Named<TownKind>(v.Sub("vendida_por").Str("vila")), TownStock = v.Sub("vendida_por").Int("estoque"),
                    RoadRoom = road.Int("vagas"), PerCage = road.Int("gaiola"), LedPace = road.Num("passo"), StolenSupply = road.Num("suprimento"),
                    Model = art.Str("modelo"), Scale = art.Num("escala"), Portrait = art.Str("retrato"), Icon = art.Str("icone"), Drawing = art.Str("desenho"),
                    BorrowedModel = art.Flag("modelo_emprestado"),
                };
                farm[(int)a.Kind] = a;
            }
            var pets = new PetSpecies[s_pets.Length];
            foreach (Sheet s in set.All(Pet))
            {
                SheetView v = s.View, from = v.Sub("vem_de"), adopt = v.Sub("adocao");
                string variant = from.Str("variante");
                var p = new PetSpecies
                {
                    Id = Named<PetSpeciesId>(s.Id), Name = v.Str("nome"), OneOf = v.Str("um"), On = v.Flag("ligada"),
                    From = Named<WildAnimalKind>(from.Str("bicho")), AnyVariant = variant == "qualquer", Variant = VariantOf(variant),
                    Food = (PetFood)Array.IndexOf(s_foods, v.Str("come")), EatEveryDays = v.Int("come_a_cada"), Speed = v.Num("passo"), Gap = v.Num("distancia"),
                    PlayMood = (sbyte)v.Int("brincar"), SleepBonus = v.Num("sono"), MourningCutDays = v.Num("luto"),
                    AdoptSeconds = adopt.Num("segundos"), AdoptChance = adopt.Num("chance"), AdoptTries = adopt.Int("tentativas"),
                    Adopter = (PetAdopter)Array.IndexOf(s_adopters, adopt.Str("quem")), AdopterLevel = adopt.Int("nivel"), PerOwner = adopt.Int("por_dono"),
                    Flees = v.Flag("foge"), Prey = v.Flag("e_presa"), Fights = v.Flag("luta"), JoinsHunt = v.Flag("vai_a_caca"), EatsKill = v.Flag("come_da_presa"),
                    Art = v.Str("arte"),
                };
                pets[(int)p.Id - 1] = p;
            }
            return () => { s_farmRows = farm; s_petRows = pets; };
        }

        static byte VariantOf(string name) => name switch
        {
            "neve" => FaunaVariant.Snow,
            "gigante" => FaunaVariant.Giant,
            "cabra" => FaunaVariant.Goat,
            "nenhuma" => 255,
            _ => FaunaVariant.Normal,
        };

        static void Need()
        {
            if (!SheetLibrary.EnsureLoaded()) throw new InvalidOperationException("As fichas dos animais não carregaram:\n" + SheetLibrary.LastReport?.Text(10));
        }

        /// <summary>As espécies de criação, na ordem do enum.</summary>
        public static AnimalSpecies[] All { get { if (s_farmRows == null) Need(); return s_farmRows; } }
        /// <summary>Os mascotes, na ordem do enum (a linha N é o id N + 1).</summary>
        public static PetSpecies[] PetRows { get { if (s_petRows == null) Need(); return s_petRows; } }

        public static AnimalSpecies Of(AnimalKind kind) => All[(int)kind];

        /// <summary>As ligadas de uma zona, na ordem do enum.</summary>
        public static List<AnimalSpecies> OfZone(PenZone zone)
        {
            var l = new List<AnimalSpecies>();
            foreach (AnimalSpecies s in All) if (s.On && s.Zone == zone) l.Add(s);
            return l;
        }
    }
}
