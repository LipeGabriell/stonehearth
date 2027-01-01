using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Hearth.Sheets;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Fighting
{
    /// <summary>
    /// Bancada, família Combate (BASE-5, 7.2): listar, ler, conferir e recarregar fichas; criar qualquer
    /// lutador; mandar um golpe, uma fase ou um estado; o duelo sem desenho; a conta aberta; e onde o chão
    /// está marcado, com a saída de cada um.
    /// </summary>
    public static class CombatBench
    {
        const string F = "combate";

        /// <summary>O desenhista mostra as saídas das áreas marcadas (comando perigo mostrar).</summary>
        public static bool ShowDanger;

        public static void Register()
        {
            DebugBench.Register(F, "fichas", "[filtro=]", "Lista as fichas carregadas.", List, changes: false);
            DebugBench.Register(F, "fichas conferir", "", "Confere os arquivos das fichas sem trocar nada: erros e avisos com arquivo, linha e id, e a arte que falta.", Check, changes: false);
            DebugBench.Register(F, "fichas recarregar", "", "Confere e troca as fichas com o jogo aberto. Com erro, ficam as que estavam.", Reload, changes: false);
            DebugBench.Register(F, "ficha", "id=javali-rei", "Uma ficha inteira (lutador, golpe, pensamento...), com a herança resolvida e de onde veio cada valor.", Show, changes: false);
            DebugBench.Register(F, "golpe", "id=javali-rei.investida [quem=perto] [em=]", "Um lutador de ficha usa aquele golpe agora, com o aviso. quem= o número dele, o id da ficha ou perto. Sem em=, vai no alvo dele.", Strike);
            DebugBench.Register(F, "golpes livres", "[sim|nao]", "Os lutadores de ficha escolhem golpe sem recarga nem distância.", c => { bool on = c.Positional(0, "sim") != "nao"; Entity w = CombatFighters.World(c.Em); CombatWorld s = c.Em.GetComponentData<CombatWorld>(w); s.FreeStrikes = on; c.Em.SetComponentData(w, s); return on ? "Golpes livres: sem recarga nem distância." : "Golpes com as regras da ficha."; });
            DebugBench.Register(F, "fase", "id=ferido [quem=perto]", "Põe um lutador de ficha numa fase: a vida dele desce até o gatilho.", Phase);
            DebugBench.Register(F, "duelo", "a=javali-rei b=guarda [na=1] [nb=1] [n=20]", "Luta sem desenho, num mundo à parte e plano: na de um lado contra nb do outro, n vezes. Diz quem ganha, em quanto tempo e com que vida. Vale ficha, ou guarda, arqueiro e cavaleiro.", Duel, changes: false);
            DebugBench.Register(F, "conta", "de=javali-rei em=1 [golpe=]", "A conta aberta de um golpe, passo por passo. de= e em=: uma ficha, ou um aldeão (o número ou o nome).", Account, changes: false);
            DebugBench.Register(F, "perigo", "[quem=todos]", "As áreas marcadas no chão agora e, de quem está dentro de uma, quando ela cai e a saída reservada.", Danger, changes: false);
            DebugBench.Register(F, "perigo mostrar", "[sim|nao]", "Desenha no chão a saída de cada aldeão que está numa área marcada.", c => { ShowDanger = c.Positional(0, "sim") != "nao"; return ShowDanger ? "As saídas aparecem em cubos verdes." : "As saídas não aparecem."; }, changes: false);
        }

        static SheetSet Sheets
        {
            get
            {
                if (!CombatSheets.Ready) throw new BenchError("As fichas não carregaram:\n" + SheetLibrary.LastReport?.Text(10));
                return CombatSheets.Set;
            }
        }

        static ushort Known(string kind, string id)
        {
            ushort i = Sheets.IndexOf(kind, id ?? "");
            if (i == SheetIds.None) throw new BenchError($"Não existe {kind} \"{id}\".{SheetReport.Suggest(id ?? "", Sheets.Ids(kind))} (fichas lista todas)");
            return i;
        }

        static string N(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ fichas

        static string List(BenchCall c)
        {
            string filter = c.Str("filtro", c.Positional(0, ""));
            var sb = new StringBuilder();
            foreach (SheetDomain d in SheetLibrary.Domains)
                foreach (SheetKind k in d.Kinds)
                {
                    var ids = new List<string>();
                    foreach (Sheet s in Sheets.All(k.Name)) if (s.Id.Contains(filter)) ids.Add(s.Id);
                    if (ids.Count > 0) sb.Append(sb.Length > 0 ? "\n" : "").Append('[').Append(k.Name).Append("] ").Append(string.Join(", ", ids));
                }
            return sb.Length > 0 ? sb.ToString() : $"Nenhuma ficha com \"{filter}\".";
        }

        static string Check(BenchCall c)
        {
            SheetReport r = SheetLibrary.Check(SheetLibrary.ReadFolder(SheetLibrary.Folder), out SheetSet set);
            if (!r.Ok) return r.Text(40);
            var sb = new StringBuilder("Nenhum erro. ").Append(r.Text(40));
            foreach (SheetDomain d in SheetLibrary.Domains) if (d.Lacks != null) sb.Append('\n').Append(d.Lacks(set));
            return sb.ToString();
        }

        static string Reload(BenchCall c)
        {
            if (!SheetLibrary.Reload(out SheetReport r)) throw new BenchError("As fichas em uso continuam. " + r.Text(20));
            return "Fichas trocadas. " + r.Text(20);
        }

        static string Show(BenchCall c)
        {
            string id = c.Word("id");
            Sheet s = null;
            foreach (SheetDomain d in SheetLibrary.Domains) foreach (SheetKind k in d.Kinds) s ??= Sheets.Find(k.Name, id);
            if (s == null)
            {
                var all = new List<string>();
                foreach (SheetDomain d in SheetLibrary.Domains) foreach (SheetKind k in d.Kinds) all.AddRange(Sheets.Ids(k.Name));
                throw new BenchError($"Não existe a ficha \"{id}\".{SheetReport.Suggest(id ?? "", all)}");
            }
            var sb = new StringBuilder($"{s.Kind.Name} {s.Id}, em {s.File}, linha {s.Line}");
            for (Sheet b = s.Base; b != null; b = b.Base) sb.Append(", sobre ").Append(b.Id);
            void Write(SheetNode n, SheetShape shape, string indent)
            {
                foreach (KeyValuePair<string, SheetNode> p in n.Fields)
                {
                    if (p.Key == "definicoes" || p.Key == "id" || p.Key == "base") continue;
                    sb.Append('\n').Append(indent).Append(p.Key).Append(": ");
                    if (p.Value.Kind == SheetNodeKind.Object) { sb.Append('{'); Write(p.Value, null, indent + "  "); sb.Append(" }"); }
                    else sb.Append(p.Value);
                    if (p.Value.Kind != SheetNodeKind.Object) sb.Append("   (").Append(p.Value.File == s.File ? "" : p.Value.File + ", ").Append("linha ").Append(p.Value.Line).Append(')');
                }
                if (shape == null) return;
                var other = new List<string>();
                foreach (SheetField f in shape.Fields) if (!n.Has(f.Name) && f.DefaultText.Length > 0) other.Add($"{f.Name} {f.DefaultText}");
                if (other.Count > 0) sb.Append('\n').Append(indent).Append("pelo padrão: ").Append(string.Join(", ", other));
            }
            Write(s.Full, s.Kind.Shape, "  ");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ lutadores

        /// <summary>criar ficha=… (o comando criar passa para cá).</summary>
        public static string Create(BenchCall c)
        {
            string id = c.Str("ficha");
            Known(CombatSheets.Fighter, id);
            int n = math.clamp(c.Int("n", 1), 1, 100);
            int3 at = c.Pos("em", "aqui");
            var layers = new List<string>();
            foreach (string l in c.Str("camadas", "").Split(',')) if (l.Trim().Length > 0) layers.Add(l.Trim());
            var ids = new List<string>();
            var used = new HashSet<int3>();
            for (int i = 0, ring = 0; i < n && ring < 400; ring++)
            {
                // Em espiral quadrada a partir do ponto, um por célula.
                int side = (int)math.ceil((math.sqrt(ring + 1f) - 1f) / 2f);
                int2 off = side == 0 ? int2.zero : new int2(ring % (2 * side + 1) - side, ring / (2 * side + 1) % (2 * side + 1) - side) * 2;
                int3 feet = c.Ground(at.xz + off, at.y);
                if (!used.Add(feet)) continue;
                Entity e = CombatFighters.Spawn(c.Em, id, VillagerBody.Centre(feet), 0f, out string why, layers);
                if (e == Entity.Null) throw new BenchError(why);
                ids.Add(c.Em.GetComponentData<Fighter>(e).Id.ToString());
                i++;
            }
            DebugBench.LastSpot = at;
            return $"{ids.Count} {CombatSheets.Name(CombatSheets.Fighter, Known(CombatSheets.Fighter, id))} em {at} (número {string.Join(", ", ids)}).";
        }

        /// <summary>quem=: o número, o id da ficha (o mais perto dela) ou perto.</summary>
        static Entity Who(BenchCall c)
        {
            string who = c.Str("quem", "perto");
            float3 here = c.Here ?? float3.zero;
            Entity best = Entity.Null;
            float nearest = float.MaxValue;
            foreach (Entity e in BenchCall.All<Fighter>(c.Em))
            {
                Fighter f = c.Em.GetComponentData<Fighter>(e);
                if (who == f.Id.ToString()) return e;
                if (who != "perto" && Sheets.IdOf(CombatSheets.Fighter, f.Sheet) != who) continue;
                float d = math.distance(c.Em.GetComponentData<CombatBody>(e).Position, here);
                if (d < nearest) { nearest = d; best = e; }
            }
            return best != Entity.Null ? best : throw new BenchError(who == "perto" ? "Não há lutador de ficha no mundo (criar ficha=boneco)." : $"Nenhum lutador \"{who}\" no mundo.");
        }

        static string Strike(BenchCall c)
        {
            ushort strike = Known(CombatSheets.Strike, c.Word("id"));
            Entity e = Who(c);
            float3? at = c.Has("em") ? VillagerBody.Centre(c.Pos("em")) : (float3?)null;
            CombatFighters.Order(c.Em, e, strike, at);
            return $"{CombatFighters.Name(c.Em, e)} prepara {CombatSheets.Name(CombatSheets.Strike, strike)}{(at.HasValue ? $" em {math.floor(at.Value)}" : "")}.";
        }

        static string Phase(BenchCall c)
        {
            Entity e = Who(c);
            string id = c.Word("id");
            var names = new List<string>();
            foreach (SheetView p in CombatSheets.Of(CombatSheets.Fighter, c.Em.GetComponentData<Fighter>(e).Sheet).View.List("fases"))
            {
                names.Add(p.Str("id"));
                if (p.Str("id") != id) continue;
                Vitals v = c.Em.GetComponentData<Vitals>(e);
                v.Health = math.min(v.Health, v.MaxHealth * p.Sub("gatilho").Num("vida_ate"));
                c.Em.SetComponentData(e, v);
                return $"{CombatFighters.Name(c.Em, e)} com {N(v.Health)} de vida: a fase \"{id}\" começa no próximo passo.";
            }
            throw new BenchError($"{CombatFighters.Name(c.Em, e)} não tem a fase \"{id}\"." + (names.Count > 0 ? " Fases: " + string.Join(", ", names) + "." : " A ficha dele não tem fases."));
        }

        /// <summary>estado id=… em=… (o comando estado passa para cá quando tem id=).</summary>
        public static string State(BenchCall c)
        {
            ushort state = Known(CombatSheets.State, c.Str("id"));
            float seconds = c.Float("seg", CombatSheets.Blob.Value.States[state].Seconds);
            string em = c.Str("em", "perto");
            var who = new List<Entity>();
            var names = new List<string>();
            float3 here = c.Here ?? float3.zero;
            if (em == "perto" || em == "lutadores-de-ficha" || Sheets.IndexOf(CombatSheets.Fighter, em) != SheetIds.None)
            {
                Entity best = Entity.Null;
                foreach (Entity e in BenchCall.All<Fighter>(c.Em))
                {
                    if (em != "perto" && em != "lutadores-de-ficha" && Sheets.IdOf(CombatSheets.Fighter, c.Em.GetComponentData<Fighter>(e).Sheet) != em) continue;
                    if (em == "lutadores-de-ficha") { who.Add(e); continue; }
                    if (best == Entity.Null || math.distance(PositionOf(c.Em, e), here) < math.distance(PositionOf(c.Em, best), here)) best = e;
                }
                if (best != Entity.Null) who.Add(best);
                if (who.Count == 0) throw new BenchError("Não há lutador de ficha no mundo.");
                foreach (Entity e in who) names.Add(CombatFighters.Name(c.Em, e));
            }
            else
            {
                foreach (Entity v in c.Villagers()) if (em == c.Em.GetComponentData<Villager>(v).Id.ToString() || DebugBench.Normalize(c.Em.GetComponentData<Villager>(v).Name.ToString()).StartsWith(DebugBench.Normalize(em))) { who.Add(v); break; }
                if (who.Count == 0) throw new BenchError($"em= perto, uma ficha ou o nome de um aldeão (veio \"{em}\").");
                names.Add(c.Names(who));
            }
            foreach (Entity e in who) CombatFighters.AddState(c.Em, e, state, CombatClock.Now(c.Em) + seconds);
            DebugBench.Mark(c.Em);
            return $"{CombatSheets.Name(CombatSheets.State, state)} em {string.Join(", ", names)} por {N(seconds)} s.";
        }

        // ------------------------------------------------------------------ duelo

        /// <summary>O resultado de uma leva de lutas.</summary>
        public struct DuelResult
        {
            public int WinsA, WinsB, Draws;
            public float Seconds, LifeLeft;
        }

        static string Duel(BenchCall c)
        {
            string a = c.Str("a", "javali-rei"), b = c.Str("b", "guarda");
            int na = math.clamp(c.Int("na", 1), 1, 60), nb = math.clamp(c.Int("nb", 1), 1, 60), n = math.clamp(c.Int("n", 20), 1, 200);
            _ = Sheets;
            // Quem é da vila luta sempre pelo primeiro lado.
            if (IsTrade(b) && !IsTrade(a)) { (a, b) = (b, a); (na, nb) = (nb, na); }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            DuelResult r = Fight(a, na, b, nb, n);
            return $"{na} {a} contra {nb} {b}, {n} lutas: {a} venceu {r.WinsA}, {b} venceu {r.WinsB}{(r.Draws > 0 ? $", {r.Draws} sem fim em 5 minutos" : "")}. Em média {N(r.Seconds)} s, e quem venceu ficou com {r.LifeLeft * 100f:0}% da vida ({clock.Elapsed.TotalSeconds:0.0} s para calcular).";
        }

        /// <summary>Luta sem desenho nem terreno, com o mesmo CombatSystem do jogo, num mundo à parte. O relógio anda
        /// como no jogo em 1× (dois segundos do dia por segundo), porque avisos, recargas e estados contam por ele.</summary>
        public static DuelResult Fight(string a, int na, string b, int nb, int times, float dt = 1f / 30f)
        {
            var result = new DuelResult();
            for (int k = 0; k < times; k++)
            {
                using var world = new World("Duelo");
                EntityManager em = world.EntityManager;
                Entity colony = Colony.Ensure(em);
                Colony.SetClock(em, new ColonyClock { FixedDeltaTime = dt, TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
                CombatSystem combat = world.CreateSystemManaged<CombatSystem>();
                BodySpaceSystem space = world.CreateSystemManaged<BodySpaceSystem>();
                Entity w = CombatFighters.World(em);
                // O sorteio de cada luta sai do número de quem luta: outra luta, outros números.
                em.SetComponentData(w, new CombatWorld { NextId = Fighter.FirstId + k * 10007 });
                var sideA = new List<Entity>();
                var sideB = new List<Entity>();
                for (int i = 0; i < na; i++) sideA.Add(Enter(em, a, i, na, -3f, "vila", 1 + i));
                for (int i = 0; i < nb; i++) sideB.Add(Enter(em, b, i, nb, 3f, "feras", 101 + i));
                double time = 0;
                float leftA = 0f, leftB = 0f;
                for (; time < 300.0; time += dt)
                {
                    combat.Update();
                    space.Update();
                    em.SetComponentData(colony, new WorldTime { Seconds = 1000.0 + (time + dt) * WorldTime.DefaultCalendarRate });
                    leftA = Life(em, sideA);
                    leftB = Life(em, sideB);
                    if (leftA <= 0f || leftB <= 0f) break;
                }
                if (leftA > 0f && leftB > 0f) { result.Draws++; continue; }
                if (leftA > 0f) result.WinsA++; else result.WinsB++;
                result.Seconds += (float)time;
                result.LifeLeft += math.max(leftA, leftB);
            }
            int ended = math.max(1, times - result.Draws);
            result.Seconds /= ended;
            result.LifeLeft /= ended;
            return result;
        }

        static Entity Enter(EntityManager em, string who, int i, int of, float z, string side, int id)
        {
            float wide = math.ceil(math.sqrt(of * 2f));
            var at = new float3((i % wide - (wide - 1f) / 2f) * 1.5f, 0f, z + math.sign(z) * math.floor(i / wide) * 1.5f);
            if (IsTrade(who) && TryTrade(who, out Profession p))
            {
                if (side != "vila") throw new BenchError("Guarda, arqueiro e cavaleiro são do mesmo lado: ponha uma ficha num dos dois.");
                Entity v = ColonySetup.SpawnVillager(em, who, (int3)math.floor(at), p, 7);
                Villager me = em.GetComponentData<Villager>(v);
                me.Id = id;
                em.SetComponentData(v, me);
                return v;
            }
            Entity e = CombatFighters.Spawn(em, who, at, z > 0f ? math.PI : 0f, out string why);
            if (e == Entity.Null) throw new BenchError(why);
            Fighter f = em.GetComponentData<Fighter>(e);
            f.Side = (byte)CombatSheets.IndexOf(CombatSheets.Side, side);
            em.SetComponentData(e, f);
            CombatBody b = em.GetComponentData<CombatBody>(e);
            b.Home = float3.zero;
            em.SetComponentData(e, b);
            return e;
        }

        static bool IsTrade(string who) => CombatSheets.IndexOf(CombatSheets.Fighter, who) == SheetIds.None && TryTrade(who, out _);

        static bool TryTrade(string who, out Profession p)
        {
            try { p = BenchCall.ProfessionNamed(who); }
            catch (BenchError) { p = default; return false; }
            return Professions.Fights(p);
        }

        /// <summary>A parte da vida que resta ao lado inteiro.</summary>
        static float Life(EntityManager em, List<Entity> side)
        {
            float left = 0f;
            foreach (Entity e in side)
            {
                if (!em.Exists(e)) continue;
                if (em.HasComponent<Vitals>(e)) left += em.GetComponentData<Vitals>(e).Share;
                else if (!em.HasComponent<KnockedOut>(e)) left += em.GetComponentData<VillagerNeeds>(e).Health;
            }
            return left / side.Count;
        }

        // ------------------------------------------------------------------ a conta aberta

        static CombatNumbers Numbers(BenchCall c, string who, out string name)
        {
            ushort sheet = Sheets.IndexOf(CombatSheets.Fighter, who ?? "");
            if (sheet != SheetIds.None)
            {
                name = CombatSheets.Name(CombatSheets.Fighter, sheet);
                CombatFighters.Read(ref CombatSheets.Blob.Value, new Fighter { Sheet = sheet, Layer0 = SheetIds.None, Layer1 = SheetIds.None, Layer2 = SheetIds.None }, out CombatNumbers n, out _);
                return n;
            }
            List<Entity> all = c.Villagers();
            for (int i = 0; i < all.Count; i++)
            {
                name = c.Em.GetComponentData<Villager>(all[i]).Name.ToString();
                if (who != (i + 1).ToString() && !DebugBench.Normalize(name).StartsWith(DebugBench.Normalize(who ?? "")) && who != "aldeao") continue;
                CombatNumbers n = CombatVillagers.NumbersOf(c.Em, all[i]);
                n.Exposure = c.Em.GetComponentData<VillagerBody>(all[i]).GuardUntil > c.Now ? 0.5f : 1f;
                return n;
            }
            throw new BenchError($"\"{who}\" não é uma ficha nem um aldeão.{SheetReport.Suggest(who ?? "", Sheets.Ids(CombatSheets.Fighter))}");
        }

        static string Account(BenchCall c)
        {
            CombatNumbers who = Numbers(c, c.Str("de", "javali-rei"), out string from), to = Numbers(c, c.Str("em", "1"), out string into);
            string strikeId = c.Str("golpe");
            var blow = new Blow { Weight = 1f };
            string with = "a mão, 1 s de golpe";
            if (strikeId == null && Sheets.Find(CombatSheets.Fighter, c.Str("de", "javali-rei")) is Sheet f) foreach (string g in f.View.Strs("golpes")) { strikeId = g; break; }
            float falls = 0.1f;
            if (strikeId != null)
            {
                StrikeBlob s = CombatSheets.Blob.Value.Strikes[Known(CombatSheets.Strike, strikeId)];
                with = CombatSheets.Name(CombatSheets.Strike, Known(CombatSheets.Strike, strikeId));
                bool any = false;
                for (int i = 0; i < s.Effects.Count && !any; i++)
                {
                    EffectBlob e = CombatSheets.Blob.Value.Effects[s.Effects.Start + i];
                    if (e.Kind != EffectKind.Damage) continue;
                    any = true;
                    blow = Blow.Of(e);
                    falls = e.FallsAt;
                }
                if (!any) return $"{with} não tira vida.";
            }
            BlowResult r = CombatMath.Resolve(who, to, blow);
            var sb = new StringBuilder($"{from} em {into}: {with}\n");
            sb.Append($"  ataque: base {N(who.Attack)}{(who.AttackStep != 0f ? $" + degrau {N(who.AttackStep)}" : "")}, × qualidade {N(who.WeaponFactor)}, + flecha {N(who.Ammo)}, + contra orcs {N(who.AttackOnOrcs)}, + óleo {N(who.Oil)}, + estados {N(who.AttackPlus)} × {N(who.AttackTimes)} = {N(r.Attack)}\n");
            sb.Append($"  defesa: base {N(to.Defense)}, × qualidade {N(to.ArmorFactor)}, + cicatriz {N(to.Scar)}, + pele de pedra {N(to.Stoneskin)}, + estados {N(to.DefensePlus)} × {N(to.DefenseTimes)} = {N(r.Defense)}\n");
            sb.Append(blow.Share > 0f ? $"  dano: {N(blow.Share * 100f)}% da vida" : $"  dano: {N(r.Attack)} × 2 ÷ (1 + {N(r.Defense)}) = {N(CombatMath.PerSecond(r.Attack, r.Defense))} por segundo, × peso {N(blow.Weight)}");
            sb.Append($", × \"Defender-se\" {N(to.Exposure)}, × resistência {N(to.Resist[(int)blow.Element])}\n");
            sb.Append($"  tira {N(r.Points)} de {N(to.Points)} pontos ({N(r.Share * 100f)}% da vida)");
            if (to.Is(CombatTraits.Person)) sb.Append($"; aldeão cai em {N(falls * 100f)}%");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ perigo

        public static float3 PositionOf(EntityManager em, Entity e) => em.HasComponent<CombatBody>(e) ? em.GetComponentData<CombatBody>(e).Position : em.GetComponentData<VillagerBody>(e).Position;

        /// <summary>Os aldeões de pé a até 12 blocos de uma área marcada (os únicos para quem a pergunta vale).</summary>
        public static void InDanger(EntityManager em, CombatSystem combat, List<Entity> into)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(), ComponentType.Exclude<KnockedOut>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                float3 at = em.GetComponentData<VillagerBody>(v).Position;
                foreach (DangerArea a in combat.Dangers)
                    if (math.distance(a.Area.At, at) <= a.Area.Reach + DangerField.Near) { into.Add(v); break; }
            }
        }

        static string Danger(BenchCall c)
        {
            CombatSystem combat = c.Em.World.GetExistingSystemManaged<CombatSystem>();
            if (combat == null) throw new BenchError("Este mundo não tem o sistema de combate das fichas.");
            if (combat.Dangers.Length == 0) return "Nenhuma área marcada agora.";
            var sb = new StringBuilder($"Áreas marcadas: {combat.Dangers.Length}");
            foreach (DangerArea a in combat.Dangers)
                sb.Append($"\n  {CombatSheets.Name(CombatSheets.Strike, a.Strike)} de {a.Owner} ({Sheets.IdOf(CombatSheets.Side, a.Side)}), em {math.round(a.Area.At)}, cai em {N((float)(a.Lands - CombatClock.Now(c.Em)))} s");
            var who = new List<Entity>();
            InDanger(c.Em, combat, who);
            var answers = new List<DangerAnswer>();
            combat.Ask(who, answers);
            int inside = 0;
            for (int i = 0; i < who.Count; i++)
            {
                if (!answers[i].Inside) continue;
                inside++;
                sb.Append($"\n  {c.Em.GetComponentData<Villager>(who[i]).Name}: dentro, {N((float)(answers[i].Lands - CombatClock.Now(c.Em)))} s; ").Append(answers[i].HasExit ? $"sai por {answers[i].Exit}, {N(answers[i].Steps)} blocos" : "sem saída a pé");
            }
            if (inside == 0) sb.Append("\n  Nenhum aldeão dentro.");
            return sb.ToString();
        }
    }
}
