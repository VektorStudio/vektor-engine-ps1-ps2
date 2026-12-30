using System.Globalization;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Scripting;

/// <summary>O resultado da prova: se o jogo termina, os finais alcançáveis, os becos sem saída e o caminho mais curto.</summary>
public sealed record ProvaResultado(bool Termina, IReadOnlyList<string> Finais, IReadOnlyList<string> Becos, int Estados, bool Cortada,
    IReadOnlyList<string> Caminho, IReadOnlyList<string> Avisos)
{
    /// <summary>Aprovado: o final é alcançável, nenhum estado alcançável fica sem caminho até ele e a busca não foi cortada.</summary>
    public bool Ok => Termina && Becos.Count == 0 && !Cortada;
}

/// <summary>
/// H8 (27/10): a prova de que o jogo pode ser terminado. Anda por todos os estados que o jogador pode alcançar (a sala, as
/// flags dos scripts, os itens na mão e os itens já pegos) executando o próprio bytecode dos scripts (o mesmo que o
/// script_vm.c roda), com as portas trancadas do rooms.json, as interações de cada sala e o final do game_flow.json.
/// Depois procura os becos sem saída: um estado alcançável de onde o final não dá mais para alcançar (um item gasto antes
/// da hora, uma porta que trancou para sempre). Cada beco vem com o caminho de jogadas que leva até ele.
/// <para>O que fica de fora (a prova é da lógica, não do mapa): se dá para andar até a interação dentro da sala (a
/// colisão e as entidades escondidas), a munição que acaba e a vida. O robô do gate cobre o andar.</para>
/// </summary>
public static class ProvaDoFinal
{
    public const int MaxEstados = 400_000;

    /// <summary>Pend: os eventos parados num "esperar" (os endereços onde cada um continua, em ordem, separados por vírgula).</summary>
    private readonly record struct Estado(uint Sala, uint Flags, uint Itens, byte Final, bool Fim, string Pend = "");

    private sealed record Jogada(string Texto, uint Sala, Func<Estado, Estado?> Fazer);

    public static ProvaResultado Analisar(string projectDir)
    {
        var avisos = new List<string>();
        WorldFile? mundo = WorldFile.TryLoad(projectDir);
        if (mundo == null || mundo.Rooms.Count == 0)
            return new ProvaResultado(false, [], [], 0, false, [], ["sem rooms.json: nada para provar"]);
        GameFlowDef fluxo = GameFlowDef.Load(projectDir);
        string arq = Path.Combine(projectDir, ScriptCompiler.FileName);
        CompiledScript script = File.Exists(arq) ? ScriptCompiler.Compile(File.ReadAllText(arq)) : ScriptCompiler.Compile(string.Empty);
        if (!script.Ok) return new ProvaResultado(false, [], [], 0, false, [], [.. script.Errors.Select(e => "script: " + e)]);
        int arma = fluxo.WeaponItem;
        // só entra no estado o que alguma coisa lê: as flags dos "se_flag"; os itens dos "se_item", das portas e a arma
        // (uma flag que ninguém lê, como "já vi esta mensagem", não muda o que o jogador consegue fazer)
        uint itensLidos = mundo.Portals.Aggregate(0u, (a, p) => a | Bit(p.RequiresItem)) | Bit((uint)Math.Max(0, arma));
        var vm = new Vm(script, itensLidos);

        // as jogadas de cada sala: as portas e as interações
        var jogadas = new Dictionary<uint, List<Jogada>>();
        foreach (WorldRoomDef r in mundo.Rooms) jogadas[r.Id] = [];
        foreach (WorldPortalDef p in mundo.Portals)
        {
            if (!jogadas.TryGetValue(p.From, out var l) || !jogadas.ContainsKey(p.To)) continue;
            uint para = p.To, item = p.RequiresItem;
            l.Add(new Jogada($"porta da sala {p.From} para a {para}" + (item > 0 ? $" (com o item {item})" : ""), p.From, s =>
            {
                if (item > 0 && (s.Itens & Bit(item)) == 0) return null;
                return vm.Disparar(s with { Sala = para }, ScriptEvent.EntrarSala, (int)para);
            }));
        }
        foreach (WorldRoomDef r in mundo.Rooms)
        {
            for (int k = 0; k < r.Interactions.Count; k++)
            {
                WorldInteractionDef it = r.Interactions[k];
                int n = k + 1, codigo = (int)(r.Id << 4) | n;
                uint sala = r.Id, item = it.ItemId;
                string nome = it.Lines.Count > 0 && !string.IsNullOrWhiteSpace(it.Lines[0]) ? it.Lines[0] : $"interação {n}";
                switch (it.Kind)
                {
                    case InteractionKind.Item when item is >= 1 and <= 32:
                        jogadas[sala].Add(new Jogada($"pegar \"{nome}\" (item {item}) na sala {sala}", sala, s =>
                        {
                            if ((s.Itens & Bit(item)) != 0) return null; // já está na mão: a área fica vazia
                            Estado? e = vm.Disparar(s with { Itens = s.Itens | (Bit(item) & vm.ItensLidos) }, ScriptEvent.PegarItem, (int)item);
                            return e == null ? null : vm.Disparar(e.Value, ScriptEvent.Interagir, codigo);
                        }));
                        break;
                    case InteractionKind.Alvo:
                        jogadas[sala].Add(new Jogada($"atirar em \"{nome}\" na sala {sala}", sala, s =>
                            arma > 0 && (s.Itens & Bit((uint)arma)) == 0 ? null : vm.Disparar(s, ScriptEvent.Interagir, codigo)));
                        break;
                    case InteractionKind.Item:
                        break;
                    default: // mensagem e esconderijo: o "Interagir" posta o evento
                        jogadas[sala].Add(new Jogada($"examinar \"{nome}\" na sala {sala}", sala, s => vm.Disparar(s, ScriptEvent.Interagir, codigo)));
                        break;
                }
            }
        }
        // os sinais que vêm de fora do eventos.ps1s (as IAs, ia/*.ps1ia: "emitir N"): o personagem pode mandar a qualquer hora
        var sinaisIa = new SortedSet<int>();
        string pastaIa = Path.Combine(projectDir, "ia");
        if (Directory.Exists(pastaIa))
            foreach (string f in Directory.GetFiles(pastaIa, "*" + AiCompiler.Extension))
                foreach (string linha in File.ReadLines(f))
                {
                    string t = linha.Split('#')[0].Trim();
                    if (t.StartsWith("emitir ", StringComparison.Ordinal) && int.TryParse(t[7..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sn))
                        sinaisIa.Add(sn);
                }
        if (sinaisIa.Count > 0)
        {
            avisos.Add($"os sinais das IAs ({string.Join(", ", sinaisIa)}): a prova supõe que o personagem pode mandar em qualquer sala e a qualquer hora");
            foreach (var (sala, l) in jogadas)
                foreach (int sn in sinaisIa)
                    l.Add(new Jogada($"a IA manda o sinal {sn} (sala {sala})", sala, s => vm.Disparar(s, ScriptEvent.Sinal, sn)));
        }
        if (vm.Usa(ScriptEvent.InimigoMorto))
        {
            avisos.Add("\"quando inimigo_morto\": a prova supõe que dá para matar um inimigo em qualquer sala");
            foreach (var (sala, l) in jogadas) l.Add(new Jogada($"matar um inimigo na sala {sala}", sala, s => vm.Disparar(s, ScriptEvent.InimigoMorto, 0)));
        }

        // o começo: a sala inicial, o "quando inicio" e o "quando entrar_sala" dela
        uint inicio = fluxo.StartRoom != 0 && jogadas.ContainsKey(fluxo.StartRoom) ? fluxo.StartRoom : mundo.Rooms[0].Id;
        Estado? s0 = vm.Disparar(new Estado(inicio, 0, 0, 0, false), ScriptEvent.Inicio, 0);
        s0 = s0 == null ? null : vm.Disparar(s0.Value, ScriptEvent.EntrarSala, (int)inicio);
        if (s0 == null) return new ProvaResultado(false, [], [], 0, false, [], [.. avisos, "o começo do jogo não termina (um laço de sinais)"]);

        // a busca em largura: cada estado guarda de onde veio e a jogada
        var pai = new Dictionary<Estado, (Estado De, string Jogada)>();
        var vistos = new HashSet<Estado> { s0.Value };
        var fila = new Queue<Estado>();
        var arestas = new Dictionary<Estado, List<Estado>>();
        fila.Enqueue(s0.Value);
        bool cortada = false;
        while (fila.Count > 0)
        {
            Estado s = fila.Dequeue();
            var saidas = arestas[s] = [];
            if (s.Fim) continue;
            // o tempo passa: todos os eventos parados num "esperar" andam juntos até a espera seguinte (como no console,
            // o relógio é um só; entre um passo e outro o jogador pode fazer qualquer jogada)
            Jogada[] doTempo = s.Pend.Length == 0 ? [] : [new Jogada("o tempo passa", s.Sala, e =>
            {
                Estado? x = e with { Pend = "" };
                foreach (string pc in e.Pend.Split(','))
                    if (x != null) x = vm.Continuar(x.Value with { Pend = x.Value.Pend.Length == 0 ? pc : x.Value.Pend + "," + pc }, int.Parse(pc, CultureInfo.InvariantCulture));
                return x;
            })];
            foreach (Jogada j in (jogadas.TryGetValue(s.Sala, out var l) ? l : []).Concat(doTempo))
            {
                Estado? t = j.Fazer(s);
                if (t == null) continue;
                // chegar à sala do final é terminar (a área do final fica dentro dela: o robô confere o andar)
                Estado u = t.Value.Sala == fluxo.EndingRoom && fluxo.EndingRoom != 0 ? t.Value with { Fim = true } : t.Value;
                if (u == s) continue;
                saidas.Add(u);
                if (vistos.Add(u))
                {
                    pai[u] = (s, j.Texto);
                    if (vistos.Count >= MaxEstados)
                    {
                        cortada = true;
                        fila.Clear();
                        break;
                    }
                    fila.Enqueue(u);
                }
            }
        }

        // de onde dá para chegar a um fim (para trás, a partir dos estados finais)
        var volta = new Dictionary<Estado, List<Estado>>();
        foreach (var (de, ps) in arestas)
            foreach (Estado p in ps)
            {
                if (!volta.TryGetValue(p, out var lst)) volta[p] = lst = [];
                lst.Add(de);
            }
        var chega = new HashSet<Estado>(vistos.Where(e => e.Fim));
        var pilha = new Stack<Estado>(chega);
        while (pilha.Count > 0)
            foreach (Estado d in volta.TryGetValue(pilha.Pop(), out var l) ? l : [])
                if (chega.Add(d)) pilha.Push(d);

        List<string> Caminho(Estado e)
        {
            var c = new List<string>();
            while (pai.TryGetValue(e, out var p))
            {
                c.Add(p.Jogada);
                e = p.De;
            }
            c.Reverse();
            return c;
        }

        string[] nomesFinais = ["o final do roteiro (a área do final)", "o final 1", "o final 2", "o final 3"];
        var finais = vistos.Where(e => e.Fim).Select(e => e.Final < nomesFinais.Length ? nomesFinais[e.Final] : $"o final {e.Final}")
            .Distinct().Order(StringComparer.Ordinal).ToList();
        var becos = new List<string>();
        if (!cortada)
        {
            // os becos: a jogada fatal (de um estado que ainda chegava ao fim para um que não chega mais), uma vez por
            // jogada, com o caminho mais curto até ela
            foreach (var (de, para, jogada) in arestas.Where(kv => chega.Contains(kv.Key))
                         .SelectMany(kv => kv.Value.Where(u => !chega.Contains(u)).Select(u => (kv.Key, u, pai.TryGetValue(u, out var p) && p.De == kv.Key ? p.Jogada : null)))
                         .Where(x => x.Item3 != null).OrderBy(x => Caminho(x.Item2).Count).GroupBy(x => x.Item3).Select(g => g.First()).Take(5))
            {
                var c = Caminho(para);
                becos.Add(string.Create(CultureInfo.InvariantCulture,
                    $"\"{jogada}\" deixa o jogo sem saída (sala {para.Sala}, itens [{Lista(para.Itens)}], flags [{Lista(para.Flags)}]); o caminho: {string.Join(" → ", c.TakeLast(8))}"));
            }
            if (becos.Count == 0 && vistos.Any(e => !chega.Contains(e)))
                becos.Add("há estados sem saída, mas a jogada que leva a eles não ficou no caminho mais curto (veja o caminho do começo)");
        }
        Estado? melhor = vistos.Where(e => e.Fim).OrderBy(e => Caminho(e).Count).Cast<Estado?>().FirstOrDefault();
        if (finais.Count == 0)
        {
            // para achar a causa: as salas alcançadas e os itens das portas que nunca chegam à mão
            var salas = vistos.Select(e => e.Sala).Distinct().Order().ToList();
            uint todos = vistos.Aggregate(0u, (a, e) => a | e.Itens), flags = vistos.Aggregate(0u, (a, e) => a | e.Flags);
            var faltam = mundo.Portals.Where(p => p.RequiresItem > 0 && (todos & Bit(p.RequiresItem)) == 0 && salas.Contains(p.From))
                .Select(p => $"a porta {p.From}→{p.To} pede o item {p.RequiresItem}").Distinct().ToList();
            avisos.Add($"salas alcançadas: {string.Join(" ", salas)}; itens que chegam à mão: [{Lista(todos)}]; flags ligadas: [{Lista(flags)}]" +
                       (faltam.Count > 0 ? "; " + string.Join("; ", faltam) + " (nenhuma jogada dá esse item)" : ""));
        }
        return new ProvaResultado(finais.Count > 0, finais, becos, vistos.Count, cortada, melhor is { } m ? Caminho(m) : [], avisos);
    }

    private static uint Bit(uint n) => n is >= 1 and <= 32 ? 1u << (int)(n - 1) : 0u;

    private static string Lista(uint bits) =>
        string.Join(" ", Enumerable.Range(1, 32).Where(i => (bits & (1u << (i - 1))) != 0).Select(i => i.ToString(CultureInfo.InvariantCulture)));

    /// <summary>As linhas do log do build (PROVA).</summary>
    public static List<string> Linhas(ProvaResultado r)
    {
        var l = new List<string>();
        string estados = r.Estados.ToString(CultureInfo.InvariantCulture);
        if (r.Cortada) l.Add($"Prova do final (H8): a busca parou em {estados} estados (o limite): o resultado não vale como prova.");
        else if (r.Ok) l.Add($"Prova do final (H8): o jogo pode ser terminado de qualquer ponto ({estados} estados; finais: {string.Join(", ", r.Finais)}); o caminho mais curto tem {r.Caminho.Count} jogadas.");
        else if (!r.Termina) l.Add($"Prova do final (H8): NENHUM final é alcançável ({estados} estados).");
        else l.Add($"Prova do final (H8): {r.Becos.Count} beco(s) sem saída ({estados} estados; finais: {string.Join(", ", r.Finais)}).");
        l.AddRange(r.Becos.Select(b => "Prova do final (H8): " + b));
        l.AddRange(r.Avisos.Select(a => "Prova do final (H8): aviso: " + a));
        return l;
    }

    /// <summary>A VM do script_vm.c sem o tempo: roda cada "quando" até o fim, com os sinais emitidos na fila.</summary>
    private sealed class Vm
    {
        private readonly CompiledScript s;
        private readonly byte[] _c;
        private readonly uint _flagsLidas, _itensLidos;

        public Vm(CompiledScript script, uint itensLidos)
        {
            s = script;
            _c = script.Code;
            for (int pc = 0; pc + 3 < _c.Length; pc++)
            {
                // os saltos condicionais (op, n, destino de 2 bytes) com o destino dentro do código
                if ((ScriptOp)_c[pc] == ScriptOp.PularSeNaoFlag && U16(pc + 2) <= _c.Length) _flagsLidas |= Bit(_c[pc + 1]);
                if ((ScriptOp)_c[pc] == ScriptOp.PularSeNaoItem && U16(pc + 2) <= _c.Length) itensLidos |= Bit(_c[pc + 1]);
            }
            _itensLidos = itensLidos;
        }

        /// <summary>As flags e os itens que entram no estado da prova.</summary>
        public uint FlagsLidas => _flagsLidas;
        public uint ItensLidos => _itensLidos;

        public bool Usa(ScriptEvent ev) => s.Handlers.Any(h => h.Event == ev);

        /// <summary>Um evento parado num "esperar" continua de pc (sai da lista dos parados).</summary>
        public Estado? Continuar(Estado e, int pc)
        {
            var l = e.Pend.Split(',').ToList();
            l.Remove(pc.ToString(CultureInfo.InvariantCulture));
            var fila = new Queue<(ScriptEvent, int)>();
            e = Rodar(e with { Pend = string.Join(",", l) }, pc, fila);
            return Fila(e, fila);
        }

        /// <summary>O evento e os sinais que ele emite; null se a fila não acaba (um laço de sinais).</summary>
        public Estado? Disparar(Estado e, ScriptEvent ev, int arg)
        {
            var fila = new Queue<(ScriptEvent, int)>();
            fila.Enqueue((ev, arg));
            return Fila(e, fila);
        }

        private Estado? Fila(Estado e, Queue<(ScriptEvent, int)> fila)
        {
            for (int passos = 0; fila.Count > 0; passos++)
            {
                if (passos > 256) return null;
                var (qual, a) = fila.Dequeue();
                foreach (ScriptHandler h in s.Handlers)
                {
                    bool casa = h.Event == qual && (h.Arg == 0 || h.Arg == a || (qual == ScriptEvent.Interagir && h.Arg < 16 && (a & 15) == h.Arg));
                    if (casa && !e.Fim) e = Rodar(e, h.Offset, fila);
                }
            }
            return e;
        }

        private int U16(int pc) => _c[pc] | (_c[pc + 1] << 8);

        private readonly Dictionary<int, bool> _muda = [];

        /// <summary>Do pc até o fim do evento (pelos dois lados de cada se), alguma instrução muda o estado da prova?</summary>
        private bool MudaDepois(int inicio)
        {
            if (_muda.TryGetValue(inicio, out bool m)) return m;
            var vistos = new HashSet<int>();
            var pilha = new Stack<int>([inicio]);
            bool muda = false;
            while (pilha.Count > 0 && !muda)
            {
                int pc = pilha.Pop();
                while (pc < _c.Length && vistos.Add(pc) && !muda)
                {
                    var op = (ScriptOp)_c[pc];
                    if (op is ScriptOp.LigarFlag or ScriptOp.DesligarFlag or ScriptOp.Escolha or ScriptOp.DarItem or ScriptOp.SomarItem or ScriptOp.TirarItem
                        or ScriptOp.Emitir or ScriptOp.Final or ScriptOp.Terminar)
                        muda = true;
                    else if (op == ScriptOp.Fim)
                        break;
                    else if (op is ScriptOp.PularSeNaoFlag or ScriptOp.PularSeNaoItem)
                    {
                        pilha.Push(U16(pc + 2));
                        pc += 4;
                    }
                    else if (op == ScriptOp.Pular)
                        pc = U16(pc + 1);
                    else if (Tamanho(pc) is int t and > 0)
                        pc += t;
                    else
                        muda = true; // instrução desconhecida: na dúvida, para
                }
            }
            return _muda[inicio] = muda;
        }

        private int Tamanho(int pc) => (ScriptOp)_c[pc] switch
        {
            ScriptOp.Mensagem => 2 + _c[pc + 1] * 2,
            ScriptOp.Escolha => 3 + _c[pc + 2] * 2,
            ScriptOp.Esperar or ScriptOp.Som or ScriptOp.Escurecer or ScriptOp.Cena or ScriptOp.Tremer or ScriptOp.Expressao or ScriptOp.Rastro
                or ScriptOp.Clima or ScriptOp.Relampago => 3,
            ScriptOp.Musica or ScriptOp.Ferir or ScriptOp.Curar => 2,
            ScriptOp.MatarInimigos or ScriptOp.Salvar => 1,
            ScriptOp.Queimar => 2,
            ScriptOp.Retrato => 3,
            ScriptOp.Pele => 5,
            ScriptOp.Teleportar => 9,
            ScriptOp.Objeto => 8,
            ScriptOp.Girar => 11,
            ScriptOp.Luz => 5,
            ScriptOp.VirarSprite or ScriptOp.Distorcer or ScriptOp.Raio => 4,
            _ => 0,
        };

        private Estado Rodar(Estado e, int pc, Queue<(ScriptEvent, int)> fila)
        {
            for (int n = 0; n < 100_000 && pc < _c.Length; n++)
            {
                switch ((ScriptOp)_c[pc])
                {
                    case ScriptOp.Fim: return e;
                    case ScriptOp.LigarFlag: e = e with { Flags = e.Flags | (Bit(_c[pc + 1]) & _flagsLidas) }; pc += 2; break;
                    case ScriptOp.DesligarFlag: e = e with { Flags = e.Flags & ~Bit(_c[pc + 1]) }; pc += 2; break;
                    case ScriptOp.PularSeNaoFlag: pc = (e.Flags & Bit(_c[pc + 1])) != 0 ? pc + 4 : U16(pc + 2); break;
                    case ScriptOp.PularSeNaoItem: pc = (e.Itens & Bit(_c[pc + 1])) != 0 ? pc + 4 : U16(pc + 2); break;
                    case ScriptOp.Pular: pc = U16(pc + 1); break;
                    case ScriptOp.DarItem: e = e with { Itens = e.Itens | (Bit(_c[pc + 1]) & _itensLidos) }; pc += 2; break;
                    case ScriptOp.SomarItem: e = e with { Itens = e.Itens | (Bit(_c[pc + 1]) & _itensLidos) }; pc += 3; break;
                    case ScriptOp.TirarItem: e = e with { Itens = e.Itens & ~Bit(_c[pc + 1]) }; pc += 2; break;
                    case ScriptOp.Emitir: fila.Enqueue((ScriptEvent.Sinal, U16(pc + 1))); pc += 3; break;
                    case ScriptOp.Final: e = e with { Final = _c[pc + 1] }; pc += 2; break;
                    case ScriptOp.Terminar: return e with { Fim = true };
                    case ScriptOp.Mensagem: pc += 2 + _c[pc + 1] * 2; break;
                    case ScriptOp.Escolha:
                    {
                        // EF59: a prova não se divide em ramos; as flags de todas as opções ligam juntas (o que alguma
                        // escolha alcança conta como alcançável)
                        for (int k = 0; k < _c[pc + 2]; k++) e = e with { Flags = e.Flags | (Bit((uint)(_c[pc + 1] + k)) & _flagsLidas) };
                        pc += 3 + _c[pc + 2] * 2;
                        break;
                    }
                    case ScriptOp.Esperar:
                    {
                        // o evento para aqui; o resto roda quando "o tempo passa" (até 6 parados ao mesmo tempo). Se o
                        // resto não muda nada (só mensagem, som, tela), não há o que esperar: segue direto
                        if (!MudaDepois(pc + 3))
                        {
                            pc += 3;
                            break;
                        }
                        var l = e.Pend.Length == 0 ? new List<string>() : [.. e.Pend.Split(',')];
                        // o mesmo ponto de espera duas vezes conta uma (o segundo faria o mesmo que o primeiro)
                        string onde = (pc + 3).ToString(CultureInfo.InvariantCulture);
                        if (l.Contains(onde) || l.Count >= 6) return e;
                        l.Add(onde);
                        l.Sort(StringComparer.Ordinal);
                        return e with { Pend = string.Join(",", l) };
                    }
                    case ScriptOp.Som or ScriptOp.Escurecer or ScriptOp.Cena or ScriptOp.Tremer
                        or ScriptOp.Expressao or ScriptOp.Rastro or ScriptOp.Clima or ScriptOp.Relampago: pc += 3; break;
                    case ScriptOp.Musica or ScriptOp.Ferir or ScriptOp.Curar: pc += 2; break;
                    case ScriptOp.MatarInimigos or ScriptOp.Salvar: pc += 1; break;
                    case ScriptOp.Queimar: pc += 2; break; // 11/11 (H1): a prova parava aqui e o Hollow parecia sem final
                    case ScriptOp.Retrato: pc += 3; break; // EF59 (04/12)
                    case ScriptOp.Pele: pc += 5; break;
                    case ScriptOp.Teleportar: pc += 9; break;
                    case ScriptOp.Objeto: pc += 8; break;
                    case ScriptOp.Girar: pc += 11; break;
                    case ScriptOp.Luz: pc += 5; break;
                    case ScriptOp.VirarSprite or ScriptOp.Distorcer or ScriptOp.Raio: pc += 4; break;
                    default: return e; // instrução que a prova não conhece: para o evento ali (o teste da VM pega)
                }
            }
            return e;
        }
    }
}
