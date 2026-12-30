using System.Collections;
using System.Collections.Generic;
using System.Text;
using Hearth.Fighting;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>BASE-5, 3.16: papéis, troca, chamados e esquadrões. O que se compara é sempre o mesmo grupo, com o mesmo
    /// equipamento e os mesmos atributos: só o nível e o entrosamento mudam.</summary>
    public partial class VillagerTests
    {
        /// <summary>O que uma luta deu.</summary>
        internal sealed class Conta
        {
            public float Segundos, VidaPerdida, NoLugar, Batendo, Tiros, TirosNoAliado;
            public int Feridos, Saques, Caidos, Inimigos, Vencidos, Areas, Trocas, Chamados, Desviados;
            public bool Venceu;
            /// <summary>De quem luta de perto: batendo, atrás de quem anda, chegando em quem está parado, sem alvo, assustado ou olhando em volta (em quadros).</summary>
            public float Bate, Persegue, Chega, SemAlvo, Parou;
            /// <summary>Vezes em que alguém trocou de alvo com o anterior ainda de pé.</summary>
            public int Mudou;
            public string Tempos { get { float t = math.max(1f, Bate + Persegue + Chega + SemAlvo + Parou); return $"{Bate / t * 100f:0}/{Persegue / t * 100f:0}/{Chega / t * 100f:0}/{SemAlvo / t * 100f:0}/{Parou / t * 100f:0}"; } }
            /// <summary>De dois em dois segundos: inimigos de pé, quantos dos nossos batem, atiram, andam e esperam, e a vida deles.</summary>
            public StringBuilder Linha = new StringBuilder();
            public override string ToString() => $"{(Venceu ? "venceu" : "não venceu")} em {Segundos:0} s, {VidaPerdida:0.0} vidas perdidas, {Feridos} feridos abaixo de 60%, {Caidos} caídos, {Vencidos}/{Inimigos} vencidos ({Saques} fugiram com saque), {NoLugar * 100f:0}% no lugar, {Batendo * 100f:0}% do tempo batendo, "
                + $"{(Tiros > 0f ? TirosNoAliado / Tiros * 100f : 0f):0}% dos tiros com aliado na linha, {Areas} golpes em área, {Desviados} desviados, {Trocas} trocas, {Chamados} chamados";
        }

        /// <summary>Dez: um Cavaleiro e dois Guardas de elmo, três Guardas, três Arqueiros e um Curandeiro.</summary>
        List<Entity> Dez(int nivel, float entrosamento, uint semente, int quantos = 10)
        {
            var sorte = new Random(semente * 7919u + 13u);
            Profession[] oficios = { Profession.Knight, Profession.Archer, Profession.Guard, Profession.Healer, Profession.Guard, Profession.Archer, Profession.Guard, Profession.Guard, Profession.Archer, Profession.Guard };
            var l = new List<Entity>();
            var ids = new List<int>();
            for (int i = 0; i < quantos; i++)
            {
                // Espalhados pela vila, como quando o alarme toca: chegar junto também conta.
                Entity v = Fighter(new int3(17 + sorte.NextInt(0, 10), Floor, 17 + i % 5 * 3 + i / 5), oficios[i]);
                Villager w = _em.GetComponentData<Villager>(v);
                w.Experience = TradeLevels.XpAt(nivel);
                w.Stats = new VillagerStats { Mind = 3, Body = 3, Spirit = 3 };
                w.Trait = default;
                _em.SetComponentData(v, w);
                var gear = new Equipment { Helmet = i is 0 or 2 or 4 };
                if (_em.HasComponent<Equipment>(v)) _em.SetComponentData(v, gear); else _em.AddComponentData(v, gear);
                VillagerBody b = _em.GetComponentData<VillagerBody>(v);
                b.Position.xz += sorte.NextFloat2(-0.4f, 0.4f);
                _em.SetComponentData(v, b);
                l.Add(v);
                ids.Add(w.Id);
            }
            int squad = Squads.Make(_em, ids);
            Squads.SetBond(_em, squad, entrosamento);
            return l;
        }

        /// <summary>Uma luta inteira. Os inimigos são orcs, ou um lutador de ficha.</summary>
        Conta Batalha(RaidSystem ataques, int nivel, float entrosamento, uint semente, int orcs, string ficha = null, int quantos = 10)
        {
            var c = new Conta();
            foreach (Squad s in Squads.All(_em).ToNativeArray(Allocator.Temp)) Squads.Disband(_em, s.Id);
            List<Entity> nos = Dez(nivel, entrosamento, semente, quantos);
            var sorte = new Random(semente * 104729u + 7u);
            var eles = new List<Entity>();
            for (int i = 0; i < orcs; i++)
            {
                Entity o = ataques.Spawn(new int3(42 + i / 5 * 2, Floor, 17 + i % 5 * 3), RaiderKind.Raider);
                Raider r = _em.GetComponentData<Raider>(o);
                r.Position.xz += sorte.NextFloat2(-0.4f, 0.4f);
                _em.SetComponentData(o, r);
                eles.Add(o);
            }
            if (ficha != null) eles.Add(Fera(ficha, new int3(32, Floor, 24)));
            c.Inimigos = eles.Count;
            CombatSystem luta = _world.GetExistingSystemManaged<CombatSystem>() ?? _world.CreateSystemManaged<CombatSystem>();
            int golpes = luta.AreaHits;
            float batendo = 0f, brigando = 0f, comeco = -1f;
            var vida = new float[nos.Count];
            for (int i = 0; i < vida.Length; i++) vida[i] = 1f;
            float certos = 0f, olhados = 0f;
            var posicoes = new NativeArray<float3>(nos.Count, Allocator.Temp);
            var dentro = new Dictionary<Entity, double>();
            var mirava = new Dictionary<Entity, Entity>();
            bool juntos = false;
            var feridos = new HashSet<Entity>();
            var ladroes = new HashSet<Entity>();
            var naArea = new Dictionary<Entity, double>();
            int vistos = luta.AreaHits;
            var porque = new StringBuilder();
            int limite = 15 * 180, k = 0;
            for (; k < limite; k++)
            {
                if (k % 300 == 299) Memoria("uma luta");
                foreach (Entity v in nos) if (_em.Exists(v)) { VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v); n.Food = n.Energy = 1f; _em.SetComponentData(v, n); }
                Tick();
                ataques.Update();
                luta.Update();
                Espaco.Update();
                int vivos = 0;
                float perto = float.MaxValue;
                foreach (Entity e in eles)
                {
                    if (!_em.Exists(e)) continue;
                    if (_em.HasComponent<Raider>(e)) { if (_em.GetComponentData<Raider>(e).LootCount > 0) ladroes.Add(e); if (_em.GetComponentData<Raider>(e).State != RaiderState.Approach) continue; }
                    vivos++;
                    foreach (Entity v in nos) if (_em.Exists(v)) perto = math.min(perto, math.distance(Lugar(v), Onde(e)));
                }
                c.Vencidos = c.Inimigos - vivos;
                int dePe = 0;
                for (int i = 0; i < nos.Count; i++)
                {
                    Entity v = nos[i];
                    bool there = _em.Exists(v);
                    posicoes[i] = there && !_em.HasComponent<KnockedOut>(v) ? Lugar(v) : new float3(1e6f);
                    float agora = there ? _em.GetComponentData<VillagerNeeds>(v).Health : 0f;
                    if (there && agora < 0.6f) feridos.Add(v);
                    if (agora < vida[i])
                    {
                        c.VidaPerdida += vida[i] - agora;
                    }
                    vida[i] = agora;
                    if (there && !_em.HasComponent<KnockedOut>(v)) dePe++;
                }
                Entity colony = Colony.Ensure(_em);
                if (_em.HasBuffer<BalloonCue>(colony))
                {
                    foreach (BalloonCue b in _em.GetBuffer<BalloonCue>(colony)) if (b.Kind == BalloonCueKind.Call) { c.Chamados++; if ((FightCall)b.Value == FightCall.Swap) c.Trocas++; }
                    _em.GetBuffer<BalloonCue>(colony).Clear();
                }
                else _em.AddBuffer<BalloonCue>(colony);
                // Os golpes em área: quem estava dentro na hora em que caiu, e quem entrou e saiu.
                double tela = CombatClock.Now(_em);
                if (luta.AreaHits != vistos)
                {
                    vistos = luta.AreaHits;
                    foreach (KeyValuePair<Entity, double> a in naArea) porque.Append($"{Faz(a.Key)}/{_em.GetComponentData<VillagerStatus>(a.Key).Text}/{tela - a.Value:0.0}s; ");
                }
                foreach (Entity v in nos)
                {
                    if (!_em.Exists(v) || _em.HasComponent<KnockedOut>(v)) { naArea.Remove(v); continue; }
                    bool la = false;
                    foreach (DangerArea a in luta.Dangers) la |= a.Area.Contains(Lugar(v));
                    if (!la) naArea.Remove(v); else if (!naArea.ContainsKey(v)) naArea[v] = tela;
                    bool em = false;
                    double cai = 0;
                    foreach (DangerArea a in luta.Dangers) if (a.Lands > tela && a.Area.Contains(Lugar(v))) { em = true; cai = a.Lands; }
                    if (em) dentro[v] = cai;
                    else if (dentro.TryGetValue(v, out double quando) && tela < quando) { c.Desviados++; dentro.Remove(v); }
                    if (dentro.TryGetValue(v, out double caiu) && tela >= caiu) dentro.Remove(v);
                }
                if (perto < 3f && !juntos) { juntos = true; comeco = k * Passo; }
                if (juntos && vivos > 0)
                    for (int i = 0; i < nos.Count; i++)
                    {
                        Entity v = nos[i];
                        if (!_em.Exists(v) || _em.HasComponent<KnockedOut>(v) || !_villagers.OrderOf(v, out SoldierMind o)) continue;
                        float3 at = Lugar(v);
                        float d = float.MaxValue;
                        float3 alvo = default;
                        foreach (Entity e in eles) if (_em.Exists(e) && math.distance(Onde(e), at) < d) { d = math.distance(Onde(e), at); alvo = Onde(e); }
                        // A linha de tiro é até quem ele mira, e não até o mais perto.
                        float3 mira = alvo;
                        VillagerTask tarefa = _em.GetComponentData<VillagerTask>(v);
                        if (tarefa.Entity != Entity.Null && _em.Exists(tarefa.Entity) && (_em.HasComponent<Raider>(tarefa.Entity) || _em.HasComponent<CombatBody>(tarefa.Entity))) mira = Onde(tarefa.Entity);
                        bool linha = !TacticsJob.Blocked(posicoes, i, at, mira, ficha == null ? 2.1f : 2.8f);
                        bool certo = o.Role switch
                        {
                            FightRole.Support => d >= 5f,
                            FightRole.Ranged => d >= 3.5f && d <= 9.5f && linha,
                            _ => d <= 3.2f || o.Move is FightMove.Wait or FightMove.Behind,
                        };
                        if (o.Role is FightRole.Front or FightRole.Attack && o.Move != FightMove.Behind) { brigando++; if (d <= (ficha == null ? 2.15f : 3f)) batendo++; }
                        olhados++;
                        if (o.Role is FightRole.Front or FightRole.Attack)
                        {
                            if (mirava.TryGetValue(v, out Entity era) && era != tarefa.Entity && era != Entity.Null && tarefa.Entity != Entity.Null && _em.Exists(era) && (!_em.HasComponent<Raider>(era) || _em.GetComponentData<Raider>(era).State == RaiderState.Approach)) c.Mudou++;
                            if (tarefa.Entity != Entity.Null) mirava[v] = tarefa.Entity;
                            if (d <= (ficha == null ? 2.15f : 3f)) c.Bate++;
                            else if (o.Move is FightMove.Flinch or FightMove.Behind || o.Looking) c.Parou++;
                            else if (tarefa.Kind != TaskKind.Defend || tarefa.Entity == Entity.Null || !_em.Exists(tarefa.Entity)) c.SemAlvo++;
                            else if (_em.HasComponent<Raider>(tarefa.Entity) && _em.GetComponentData<Raider>(tarefa.Entity).Moving) c.Persegue++;
                            else c.Chega++;
                        }
                        if (certo) certos++;
                        if (o.Role == FightRole.Ranged && d <= 7.5f && _em.GetComponentData<VillagerBody>(v).Working) { c.Tiros += Passo; if (!linha) c.TirosNoAliado += Passo; }
                    }
                if (juntos && k % 30 == 0)
                {
                    int bate = 0, atira = 0, anda = 0, parado = 0;
                    float pontos = 0f;
                    foreach (Entity e in eles) if (_em.Exists(e)) pontos += _em.HasComponent<Raider>(e) ? _em.GetComponentData<Raider>(e).Health : _em.GetComponentData<Vitals>(e).Health;
                    foreach (Entity v in nos)
                    {
                        if (!_em.Exists(v) || _em.HasComponent<KnockedOut>(v)) continue;
                        VillagerBody b = _em.GetComponentData<VillagerBody>(v);
                        bool longe = _em.GetComponentData<Villager>(v).Profession == Profession.Archer;
                        if (b.Working && Faz(v) == TaskKind.Defend) { if (longe) atira++; else bate++; } else if (b.Gait is VillagerGait.Waiting || !_em.GetComponentData<PathState>(v).Active && b.Gait != VillagerGait.Stepping) parado++; else anda++;
                    }
                    c.Linha.Append($" {k * Passo - comeco:0}s {vivos}i{pontos:0}p {bate}b{atira}t{anda}a{parado}e");
                }
                if (vivos == 0) { c.Venceu = true; break; }
                if (dePe <= 1) break;
            }
            if (nivel == TradeLevels.Master && porque.Length > 0) UnityEngine.Debug.Log($"[esquadrao] atingidos em área, semente {semente}: {porque}");
            c.Segundos = k * Passo - math.max(0f, comeco); // do primeiro contato ao fim
            c.Areas = luta.AreaHits - golpes;
            c.Feridos = feridos.Count;
            c.Saques = ladroes.Count;
            c.Batendo = brigando > 0f ? batendo / brigando : 0f;
            c.NoLugar = olhados > 0f ? certos / olhados : 0f;
            foreach (Entity v in nos) { if (!_em.Exists(v)) c.Caidos++; else { if (_em.HasComponent<KnockedOut>(v)) c.Caidos++; _em.DestroyEntity(v); } }
            foreach (Entity e in eles) if (_em.Exists(e)) _em.DestroyEntity(e);
            using (var q = _em.CreateEntityQuery(typeof(Raider))) _em.DestroyEntity(q);
            using (var q = _em.CreateEntityQuery(typeof(Fighter))) _em.DestroyEntity(q);
            using (var q = _em.CreateEntityQuery(typeof(GroundItem))) _em.DestroyEntity(q);
            for (int i = 0; i < 15 * 8; i++) PassoDaLuta(ataques);
            return c;
        }

        float3 Onde(Entity e) => _em.HasComponent<Raider>(e) ? _em.GetComponentData<Raider>(e).Position : _em.GetComponentData<CombatBody>(e).Position;

        static Conta Media(List<Conta> l)
        {
            var m = new Conta { Venceu = true };
            foreach (Conta c in l)
            {
                m.Segundos += c.Segundos / l.Count; m.VidaPerdida += c.VidaPerdida / l.Count; m.NoLugar += c.NoLugar / l.Count; m.Batendo += c.Batendo / l.Count; m.Tiros += c.Tiros; m.Mudou += c.Mudou; m.Bate += c.Bate; m.Persegue += c.Persegue; m.Chega += c.Chega; m.SemAlvo += c.SemAlvo; m.Parou += c.Parou; m.TirosNoAliado += c.TirosNoAliado;
                m.Caidos += c.Caidos; m.Feridos += c.Feridos; m.Saques += c.Saques; m.Inimigos += c.Inimigos; m.Vencidos += c.Vencidos; m.Areas += c.Areas; m.Desviados += c.Desviados; m.Trocas += c.Trocas; m.Chamados += c.Chamados; m.Venceu &= c.Venceu;
            }
            return m;
        }

        Conta _novatos, _veteranos;

        IEnumerator Compara(string nome, int orcs, string ficha, int quantos, int sementes)
        {
            RaidSystem ataques = Praca();
            _villagers.TacticsOn = true;
            var a = new List<Conta>();
            var b = new List<Conta>();
            var texto = new StringBuilder();
            for (uint s = 1; s <= sementes; s++)
            {
                a.Add(Batalha(ataques, TradeLevels.Apprentice, 5f, s, orcs, ficha, quantos));
                yield return null; // solta o Allocator.Temp do que passou
                b.Add(Batalha(ataques, TradeLevels.Master, 90f, s, orcs, ficha, quantos));
                yield return null;
                texto.AppendLine($"  {s}: novatos {a[a.Count - 1]}");
                texto.AppendLine($"  {s}: veteranos {b[b.Count - 1]}");
            }
            _novatos = Media(a);
            _veteranos = Media(b);
            UnityEngine.Debug.Log($"[esquadrao] {nome}, {sementes} sementes\nNOVATOS {_novatos}\nVETERANOS {_veteranos}\n{texto}");
        }

        [UnityTest]
        public IEnumerator Esquadrao_VeteranosContraOrcs_LutamVisivelmenteMelhor()
        {
            for (IEnumerator e = Compara("dez contra catorze orcs", 14, null, 10, 6); e.MoveNext();) yield return null;
            Conta n = _novatos, v = _veteranos;
            Assert.LessOrEqual(v.Segundos, n.Segundos * 0.75f, "em até três quartos do tempo");
            Assert.LessOrEqual(v.VidaPerdida, n.VidaPerdida * 0.5f, "com no máximo metade da vida perdida");
            Assert.GreaterOrEqual(v.NoLugar, 0.8f, "no lugar do papel");
            Assert.Less(n.NoLugar, v.NoLugar - 0.15f);
        }

        [UnityTest]
        public IEnumerator Esquadrao_VeteranosContraOJavaliRei_LutamVisivelmenteMelhor()
        {
            for (IEnumerator e = Compara("dez contra o javali-rei", 0, "javali-rei", 10, 6); e.MoveNext();) yield return null;
            Conta n = _novatos, v = _veteranos;
            Assert.LessOrEqual(v.VidaPerdida, n.VidaPerdida * 0.5f, "com no máximo metade da vida perdida");
            Assert.Less(v.Areas, math.max(1f, n.Areas * 0.5f), "sofrem menos da metade dos golpes em área");
        }

        [Test]
        public void Esquadrao_AFrenteSegura_OsArqueirosDeLonge_OCurandeiroNuncaPerto()
        {
            RaidSystem ataques = Praca();
            _villagers.TacticsOn = true;
            List<Entity> nos = Dez(TradeLevels.Experienced, 60f, 3u);
            CombatSystem luta = _world.CreateSystemManaged<CombatSystem>();
            Entity rei = Fera("javali-rei", new int3(33, Floor, 24));
            Entity curandeiro = nos[3];
            int curaPerto = 0, curaOlhado = 0;
            float maisPerto = float.MaxValue, arqueiro = 0f, arqueiroOlhado = 0f, naFrente = 0f, mirado = 0f;
            for (int i = 0; i < 15 * 60 && _em.Exists(rei); i++)
            {
                PassoDaLuta(ataques, nos);
                luta.Update();
                if (!_em.Exists(rei)) break;
                float3 la = Onde(rei);
                if (!_em.HasComponent<KnockedOut>(curandeiro)) { float d = math.distance(Lugar(curandeiro), la); maisPerto = math.min(maisPerto, d); curaOlhado++; if (d < 4.5f) curaPerto++; }
                bool perto = false;
                foreach (Entity v in nos) perto |= math.distance(Lugar(v), la) < 3.5f;
                if (!perto) continue;
                foreach (int k in new[] { 1, 5, 8 }) if (!_em.HasComponent<KnockedOut>(nos[k])) { arqueiroOlhado++; if (math.distance(Lugar(nos[k]), la) > 4f) arqueiro++; }
                int alvo = _em.GetComponentData<CombatIntent>(rei).Target;
                foreach (Entity v in nos)
                    if (_em.GetComponentData<Villager>(v).Id == alvo) { mirado++; if (_villagers.OrderOf(v, out SoldierMind o) && o.Role == FightRole.Front) naFrente++; }
            }
            UnityEngine.Debug.Log($"[esquadrao] frente mirada {naFrente / math.max(1f, mirado) * 100f:0}%, arqueiros longe {arqueiro / math.max(1f, arqueiroOlhado) * 100f:0}%, curandeiro a {maisPerto:0.0} no mínimo, {curaPerto * 100f / curaOlhado:0.0}% do tempo a menos de 4,5");
            Assert.Greater(maisPerto, 4.5f, "o curandeiro nunca entra no alcance");
            Assert.GreaterOrEqual(arqueiro / math.max(1f, arqueiroOlhado), 0.85f, "os arqueiros a mais de 4 blocos");
            Assert.GreaterOrEqual(naFrente / math.max(1f, mirado), 0.6f, "a frente recebe a maior parte");
        }

        [Test]
        public void Esquadrao_OPapelVemDoQueEleLeva_EOFixadoPeloJogadorVale()
        {
            Entity cavaleiro = Fighter(new int3(24, Floor, 22), Profession.Knight), guarda = Fighter(new int3(26, Floor, 22)), arqueiro = Fighter(new int3(28, Floor, 22), Profession.Archer), cura = Villager(new int3(30, Floor, 22), Profession.Healer);
            foreach (Entity v in new[] { cavaleiro, guarda, arqueiro, cura }) if (!_em.HasComponent<Equipment>(v)) _em.AddComponentData(v, new Equipment());
            _em.SetComponentData(cavaleiro, new Equipment { Helmet = true });
            Assert.AreEqual(FightRole.Front, VillagerSystem.RoleOf(_em, cavaleiro, out string porque));
            StringAssert.Contains("defesa", porque);
            Assert.AreEqual(FightRole.Attack, VillagerSystem.RoleOf(_em, guarda, out _));
            Assert.AreEqual(FightRole.Ranged, VillagerSystem.RoleOf(_em, arqueiro, out _));
            Assert.AreEqual(FightRole.Support, VillagerSystem.RoleOf(_em, cura, out _));
            _em.SetComponentData(guarda, new Equipment { Helmet = true, Vest = true, Scales = true });
            Assert.AreEqual(FightRole.Front, VillagerSystem.RoleOf(_em, guarda, out _), "de armadura, o Guarda também segura");
            int id = _em.GetComponentData<Villager>(guarda).Id;
            Squads.Pick(_em, id, FightRole.Attack);
            Assert.AreEqual(FightRole.Attack, VillagerSystem.RoleOf(_em, guarda, out _), "o que o jogador fixou vale");
            var ids = new List<int> { id, _em.GetComponentData<Villager>(cavaleiro).Id, _em.GetComponentData<Villager>(arqueiro).Id, _em.GetComponentData<Villager>(cura).Id };
            int squad = Squads.Make(_em, ids, "Lanças do Vale");
            Squads.SetBond(_em, squad, 62f);
            // Salvar e carregar.
            var save = UnityEngine.JsonUtility.FromJson<SquadSave>(UnityEngine.JsonUtility.ToJson(SquadSave.Capture(_em)));
            Squads.Disband(_em, squad);
            Squads.Pick(_em, id, FightRole.None);
            SquadSave.Restore(_em, save);
            Assert.AreEqual(4, Squads.Count(_em, squad));
            Assert.AreEqual(62f, Squads.Bond(_em, squad), 0.01f);
            Assert.AreEqual("Lanças do Vale", Squads.All(_em)[0].Name.ToString());
            Assert.AreEqual(FightRole.Attack, Squads.Picked(_em, id));
        }

        [Test]
        public void Esquadrao_OEntrosamentoSobeComVitoria_TrocarUmQuaseNaoMuda_TrocarMetadeMuda()
        {
            var ids = new List<int>();
            for (int i = 0; i < 12; i++) ids.Add(900 + i);
            int s = Squads.Make(_em, ids.GetRange(0, 10));
            Assert.AreEqual(10f, Squads.Bond(_em, s), 0.01f, "começa baixo");
            for (int i = 0; i < 12; i++) Squads.Won(_em, s, new HashSet<int>(ids.GetRange(0, 10)), 3);
            float antes = Squads.Bond(_em, s);
            Assert.Greater(antes, 60f, "doze vitórias juntos");
            Squads.Leave(_em, ids[0]);
            Squads.Join(_em, s, ids[10]);
            float um = Squads.Bond(_em, s);
            Assert.Less(antes - um, 8f, "trocar um quase não se sente");
            for (int i = 1; i < 5; i++) { Squads.Leave(_em, ids[i]); Squads.Join(_em, s, 950 + i); }
            Assert.Greater(antes - Squads.Bond(_em, s), 25f, "trocar metade se sente");
            var vivos = new HashSet<int>(ids);
            for (int i = 1; i < 5; i++) vivos.Add(950 + i);
            float parado = Squads.Bond(_em, s);
            for (int d = 4; d < 100; d++) Squads.Day(_em, d, vivos);
            Assert.Less(Squads.Bond(_em, s), parado - 10f, "e some devagar sem lutar");
        }

        [Test]
        public void Esquadrao_OJogoSugereGruposEquilibrados()
        {
            for (int i = 0; i < 20; i++) Fighter(new int3(19 + i % 10 * 2, Floor, 20 + i / 10 * 3), i % 10 < 3 ? Profession.Archer : i % 10 == 3 ? Profession.Knight : Profession.Guard);
            Villager(new int3(40, Floor, 26), Profession.Healer);
            Villager(new int3(42, Floor, 26), Profession.Healer);
            Assert.AreEqual(2, Squads.Suggest(_em));
            foreach (Squad s in Squads.All(_em).ToNativeArray(Allocator.Temp))
            {
                Assert.AreEqual(11, Squads.Count(_em, s.Id));
                int longe = 0, cura = 0;
                foreach (SquadMember m in Squads.Members(_em))
                {
                    if (m.Squad != s.Id) continue;
                    Profession p = _em.GetComponentData<Villager>(ColonyLog.Find(_em, m.Villager)).Profession;
                    if (p == Profession.Archer) longe++;
                    if (p == Profession.Healer) cura++;
                }
                Assert.AreEqual((3, 1), (longe, cura), "os que atiram e os curandeiros, divididos");
            }
            Assert.AreEqual(0, Squads.Suggest(_em), "ninguém sobrou");
        }

        /// <summary>Cem aldeões, trinta lutando contra quarenta: o tempo de cada parte, na média e no pior de cada cem quadros.</summary>
        [Test]
        public void Esquadrao_CemAldeoes_TrintaContraQuarenta_CabeNoQuadro()
        {
            RaidSystem ataques = Praca();
            _villagers.TacticsOn = true;
            for (int i = 0; i < 70; i++) FeedAndRest(Villager(new int3(17 + i % 14 * 2, Floor, 17 + i / 14)));
            for (int i = 0; i < 30; i++) { Entity v = Fighter(new int3(18 + i % 5 * 2, Floor, 18 + i / 5 * 2), i % 10 < 3 ? Profession.Archer : Profession.Guard); Nivel(v, i % 5); }
            Squads.Suggest(_em);
            for (int i = 0; i < 40; i++)
            {
                Entity o = ataques.Spawn(new int3(34 + i % 7 * 2, Floor, 17 + i / 7 * 2), RaiderKind.Raider);
                Raider r = _em.GetComponentData<Raider>(o);
                r.Health = r.MaxHealth = 5000f; // a luta não acaba no meio da medida
                _em.SetComponentData(o, r);
            }
            CombatSystem luta = _world.CreateSystemManaged<CombatSystem>();
            var tempos = new Dictionary<string, List<double>>();
            void Mede(string nome, System.Action faz)
            {
                long t = System.Diagnostics.Stopwatch.GetTimestamp();
                faz();
                if (!tempos.TryGetValue(nome, out var l)) tempos[nome] = l = new List<double>();
                l.Add((System.Diagnostics.Stopwatch.GetTimestamp() - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            }
            BodySpaceSystem espaco = Espaco;
            for (int i = 0; i < 500; i++)
            {
                using (var q = _em.CreateEntityQuery(typeof(VillagerNeeds)))
                using (var todos = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity v in todos) _em.SetComponentData(v, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = 1f });
                Mede("aldeões", () => _villagers.Update());
                Mede("orcs", () => ataques.Update());
                Mede("fichas", () => luta.Update());
                Mede("corpos", () => espaco.Update());
                Tick();
                if (!tempos.TryGetValue("tática", out var l)) tempos["tática"] = l = new List<double>();
                l.Add(_villagers.TacticsMs);
                if (!tempos.TryGetValue("tática, só o job", out var j)) tempos["tática, só o job"] = j = new List<double>();
                j.Add(_villagers.TacticsJobMs);
            }
            var texto = new StringBuilder();
            double pior = 0;
            foreach (KeyValuePair<string, List<double>> t in tempos)
            {
                List<double> l = t.Value.GetRange(100, t.Value.Count - 100); // os primeiros compilam
                l.Sort();
                double soma = 0;
                foreach (double d in l) soma += d;
                texto.Append($"{t.Key} {l[l.Count / 2]:0.00} ms (média {soma / l.Count:0.00}, p95 {l[l.Count * 95 / 100]:0.00}); ");
                if (t.Key is "tática" or "corpos") pior = System.Math.Max(pior, l[l.Count / 2]); // a mediana: a média pega as paradas da máquina cheia
            }
            UnityEngine.Debug.Log("[esquadrao] 100 aldeões, 30 contra 40: " + texto);
            Assert.Less(pior, 2.5, "a tática e os corpos, no editor");
        }

        [Test]
        public void Esquadrao_QuemLutaDecideEmDoisQuadros_ComCemNaVila()
        {
            RaidSystem ataques = Praca();
            _villagers.TacticsOn = true;
            var gente = new List<Entity>();
            for (int i = 0; i < 70; i++) { Entity v = Villager(new int3(17 + i % 14 * 2, Floor, 17 + i / 14 * 2)); FeedAndRest(v); gente.Add(v); }
            var nos = new List<Entity>();
            for (int i = 0; i < 30; i++) { Entity v = Fighter(new int3(17 + i % 15 * 2, Floor, 28 + i / 15 * 2)); Nivel(v, TradeLevels.Experienced); nos.Add(v); }
            for (int i = 0; i < 5; i++) PassoDaLuta(ataques);
            for (int i = 0; i < 40; i++) ataques.Spawn(new int3(18 + i % 14 * 2, Floor, 18 + i / 14 * 4), RaiderKind.Raider);
            int tarde = 0;
            for (int q = 1; q <= 2; q++) PassoDaLuta(ataques);
            foreach (Entity v in nos) if (!(Faz(v) == TaskKind.Defend && _em.GetComponentData<VillagerTask>(v).Entity != Entity.Null)) tarde++;
            Assert.AreEqual(0, tarde, "em até dois quadros todos têm quem enfrentar");
        }
    }
}
