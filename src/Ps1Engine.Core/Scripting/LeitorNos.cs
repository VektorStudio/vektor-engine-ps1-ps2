using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Scripting;

/// <summary>
/// O resultado de ler um texto de volta para os nós (DT-210): o grafo, quantos nós saíram, quantos são "texto livre"
/// (o que nenhum nó gera), se o texto gerado de novo é igual ao lido letra por letra (<see cref="Exato"/>) e os erros
/// (com erro, o grafo não serve).
/// </summary>
public sealed record LeituraTexto(GrafoScript Grafo, int Nos, int Livres, bool Exato, List<string> Erros)
{
    public bool Ok => Erros.Count == 0;
}

/// <summary>
/// Lê o texto de um script (eventos.ps1s, ia/&lt;nome&gt;.ps1ia ou scripts/jogo.lua) de volta para os nós (DT-210). Cada
/// linha que um nó do catálogo escreve exatamente igual vira aquele nó (o nó é gerado de novo e comparado com a linha:
/// se não der a mesma linha, não vale); o resto — comentários, linhas escritas de outro jeito, blocos que nenhum nó faz
/// — vira um nó "texto livre", que guarda as linhas como estão e as devolve iguais. Assim, o texto que o grafo gerou,
/// lido e gerado de novo, dá o mesmo texto; e um texto mudado à mão não perde nenhuma linha. As linhas em branco não
/// são guardadas (o gerador põe as dele) e o recuo dos nós é o do gerador.
/// <para>Conferência: depois de ler, o grafo é gerado de novo e as linhas (sem o recuo e sem as em branco) têm de ser
/// as mesmas do texto lido; se alguma sumir ou aparecer, a leitura volta com erro (nada é trocado).</para>
/// </summary>
public static class LeitorNos
{
    private sealed record Molde(TipoNo Tipo, Regex Re, (string Chave, bool Lua)[] Grupos, Dictionary<string, string> Fixos, int Literais);

    private static readonly ConcurrentDictionary<AlvoGrafo, List<Molde>> Cache = new();

    /// <summary>Lê o texto do alvo. <paramref name="personagem"/>: na IA, o nome se o texto não tiver o "personagem".</summary>
    public static LeituraTexto Ler(AlvoGrafo alvo, string texto, string personagem = "")
    {
        string[] linhas = texto.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        if (linhas.Length > 0 && linhas[^1].Length == 0) linhas = linhas[..^1];
        // a 1ª linha do gerador (o comentário "Gerado pelo editor de nós") volta sozinha
        int primeira = Array.FindIndex(linhas, l => l.Trim().Length > 0);
        if (primeira >= 0 && linhas[primeira].Trim() == GeradorNos.Cabecalho(alvo)) linhas[primeira] = "";
        var leitor = new Leitor(alvo, linhas);
        List<string> erros = [];
        try
        {
            leitor.Ler();
        }
        catch (InvalidDataException e)
        {
            erros.Add(e.Message);
        }
        GrafoScript g = leitor.G;
        if (alvo == AlvoGrafo.Ps1Ia && g.Nome.Length == 0) g.Nome = personagem;
        int livres = g.Nos.Count(n => n.Tipo is CatalogoNos.IdLivre or CatalogoNos.IdLivreFora);
        if (erros.Count > 0) return new LeituraTexto(g, g.Nos.Count, livres, false, erros);
        TextoGerado r = g.Gerar();
        if (!r.Ok) return new LeituraTexto(g, g.Nos.Count, livres, false, r.Erros.Select(e => "o grafo lido não gera texto: " + e).ToList());
        // nenhuma linha se perde nem aparece (sem o recuo, sem as em branco e sem o cabeçalho do gerador)
        string cab = GeradorNos.Cabecalho(alvo);
        List<string> Conteudo(IEnumerable<string> ls) => ls.Select(l => l.Trim()).Where(l => l.Length > 0 && l != cab).OrderBy(l => l, StringComparer.Ordinal).ToList();
        List<string> lidas = Conteudo(linhas);
        List<string> geradas = Conteudo(r.Texto.Split('\n'));
        if (alvo == AlvoGrafo.Ps1Ia && !leitor.TinhaPersonagem) geradas.Remove(Leitor.LinhaPersonagem(g.Nome));
        if (!lidas.SequenceEqual(geradas, StringComparer.Ordinal))
        {
            string? falta = lidas.Except(geradas, StringComparer.Ordinal).FirstOrDefault();
            string? sobra = geradas.Except(lidas, StringComparer.Ordinal).FirstOrDefault();
            erros.Add("a leitura não devolve as mesmas linhas" + (falta != null ? $" (some: \"{falta}\")" : "") + (sobra != null ? $" (aparece: \"{sobra}\")" : ""));
            return new LeituraTexto(g, g.Nos.Count, livres, false, erros);
        }
        string norm = texto.Replace("\r\n", "\n", StringComparison.Ordinal);
        return new LeituraTexto(g, g.Nos.Count, livres, r.Texto == norm, erros);
    }

    // ------------------------------------------------------------------ os moldes: a linha que cada nó escreve

    /// <summary>Os moldes do alvo: cada nó (e cada escolha dele) gerado com marcas no lugar dos valores vira uma expressão.</summary>
    private static List<Molde> Moldes(AlvoGrafo alvo) => Cache.GetOrAdd(alvo, a =>
    {
        var lista = new List<Molde>();
        foreach (TipoNo t in CatalogoNos.Tipos(a))
        {
            if (t.Id is CatalogoNos.IdLivre or CatalogoNos.IdLivreFora) continue;
            var combos = new List<Dictionary<string, string>> { new(StringComparer.Ordinal) };
            for (int k = 0; k < t.Valores.Count; k++)
            {
                ValorNo v = t.Valores[k];
                string marca = "\u0001" + k.ToString(CultureInfo.InvariantCulture) + "\u0002";
                IReadOnlyList<string> opcoes = v.Tipo == TipoValor.Escolha ? v.Opcoes ?? [] : v.Opcional ? [marca, ""] : [marca];
                combos = combos.SelectMany(c => opcoes.Select(o => new Dictionary<string, string>(c, StringComparer.Ordinal) { [v.Chave] = o })).ToList();
            }
            foreach (Dictionary<string, string> c in combos)
            {
                string tpl = t.Linha(c);
                if (tpl.Length == 0 || tpl.Contains('\n', StringComparison.Ordinal)) continue;
                var re = new StringBuilder("^");
                var grupos = new List<(string, bool)>();
                int lit = 0, i = 0;
                while (i < tpl.Length)
                {
                    int ini = tpl.IndexOf('\u0001', i);
                    if (ini < 0)
                    {
                        re.Append(Regex.Escape(tpl[i..]));
                        lit += tpl.Length - i;
                        break;
                    }
                    re.Append(Regex.Escape(tpl[i..ini]));
                    lit += ini - i;
                    int fim = tpl.IndexOf('\u0002', ini);
                    ValorNo v = t.Valores[int.Parse(tpl[(ini + 1)..fim], CultureInfo.InvariantCulture)];
                    bool aspas = ini > 0 && tpl[ini - 1] == '"' && fim + 1 < tpl.Length && tpl[fim + 1] == '"';
                    string pat = aspas
                        ? (a == AlvoGrafo.Ps2Lua ? @"(?:[^""\\]|\\.)*" : @"[^""]*")
                        : v.Tipo switch
                        {
                            TipoValor.Inteiro => "-?[0-9]+",
                            TipoValor.Numero => @"-?[0-9]+(?:\.[0-9]+)?",
                            TipoValor.Nome => "[A-Za-z_][A-Za-z0-9_]*",
                            _ => ".+?",
                        };
                    re.Append('(').Append(pat).Append(')');
                    grupos.Add((v.Chave, aspas && a == AlvoGrafo.Ps2Lua));
                    i = fim + 1;
                }
                re.Append('$');
                var fixos = c.Where(kv => !kv.Value.StartsWith('\u0001')).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
                lista.Add(new Molde(t, new Regex(re.ToString(), RegexOptions.CultureInvariant), [.. grupos], fixos, lit));
            }
        }
        // o mais específico primeiro (mais letras fixas, menos valores): "se ve" antes de "se <expressão>"
        return lista.OrderByDescending(m => m.Literais).ThenBy(m => m.Grupos.Length).ToList();
    });

    /// <summary>Um texto do Lua entre aspas de volta ao valor (null = um escape que o gerador não escreve).</summary>
    private static string? DesfazerLua(string s)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\')
            {
                sb.Append(s[i]);
                continue;
            }
            if (++i >= s.Length) return null;
            switch (s[i])
            {
                case '\\': sb.Append('\\'); break;
                case '"': sb.Append('"'); break;
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                default: return null;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// O nó (de um dos tipos aceitos) que escreve exatamente esta linha, com os valores conferidos; null se nenhum.
    /// </summary>
    private static (TipoNo Tipo, Dictionary<string, string> Valores)? Reconhecer(AlvoGrafo alvo, string linha, Func<TipoNo, bool> aceita)
    {
        foreach (Molde m in Moldes(alvo))
        {
            if (!aceita(m.Tipo)) continue;
            Match x = m.Re.Match(linha);
            if (!x.Success) continue;
            var v = new SortedDictionary<string, string>(m.Fixos, StringComparer.Ordinal);
            bool ok = true;
            for (int i = 0; i < m.Grupos.Length && ok; i++)
            {
                string s = x.Groups[i + 1].Value;
                if (m.Grupos[i].Lua && DesfazerLua(s) is not { } d) ok = false;
                else v[m.Grupos[i].Chave] = m.Grupos[i].Lua ? DesfazerLua(s)! : s;
            }
            if (!ok) continue;
            var erros = new List<string>();
            Dictionary<string, string> conf = GeradorNos.Conferir(new NoGrafo { Id = "?", Tipo = m.Tipo.Id, Valores = v }, m.Tipo, alvo, erros);
            if (erros.Count == 0 && m.Tipo.Linha(conf) == linha) return (m.Tipo, conf);
        }
        return null;
    }

    // ------------------------------------------------------------------ a leitura

    private sealed class Leitor
    {
        private readonly AlvoGrafo _alvo;
        private readonly string[] _l;
        private readonly int[] _delta;      // quantos blocos a linha abre (+) ou fecha (-)
        private readonly bool[] _dentro;    // no Lua: a linha começa dentro de um [[texto longo]] ou --[[comentário]]
        private readonly bool[] _terminaDentro;
        private readonly string[] _palavra; // a 1ª palavra da linha (minúscula)
        private int _y;

        public GrafoScript G { get; }
        public bool TinhaPersonagem { get; private set; }

        public Leitor(AlvoGrafo alvo, string[] linhas)
        {
            _alvo = alvo;
            _l = linhas;
            G = new GrafoScript { Alvo = alvo };
            int n = linhas.Length;
            _delta = new int[n];
            _dentro = new bool[n];
            _terminaDentro = new bool[n];
            _palavra = new string[n];
            if (alvo == AlvoGrafo.Ps2Lua) MedirLua();
            else MedirPs1();
        }

        public static string LinhaPersonagem(string nome) =>
            "personagem \"" + nome.Replace("\"", "", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim() + "\"";

        private void MedirPs1()
        {
            for (int i = 0; i < _l.Length; i++)
            {
                string t = _l[i].Trim();
                int esp = t.IndexOfAny([' ', '\t']);
                string w = t.StartsWith('#') ? "#" : (esp < 0 ? t : t[..esp]).ToLowerInvariant();
                _palavra[i] = w;
                bool abre = _alvo == AlvoGrafo.Ps1Eventos ? w is "se_flag" or "se_item" : w == "se";
                _delta[i] = abre ? 1 : w == "fim" ? -1 : 0;
            }
        }

        /// <summary>No Lua: conta as palavras que abrem (function, if, do, repeat) e fecham (end, until) os blocos, fora dos
        /// textos e comentários (o [[texto longo]] pode passar de uma linha para outra).</summary>
        private void MedirLua()
        {
            int longo = -1; // dentro de um [[ ]] (o número de "=" do colchete), -1 = fora
            for (int i = 0; i < _l.Length; i++)
            {
                string s = _l[i];
                _dentro[i] = longo >= 0;
                int d = 0, p = 0;
                string? primeira = null;
                while (p < s.Length)
                {
                    if (longo >= 0)
                    {
                        string fecha = "]" + new string('=', longo) + "]";
                        int f = s.IndexOf(fecha, p, StringComparison.Ordinal);
                        if (f < 0)
                        {
                            p = s.Length;
                            break;
                        }
                        p = f + fecha.Length;
                        longo = -1;
                        continue;
                    }
                    char c = s[p];
                    if (c == '-' && p + 1 < s.Length && s[p + 1] == '-')
                    {
                        int nivel = Colchete(s, p + 2);
                        if (nivel >= 0)
                        {
                            longo = nivel;
                            p += 4 + nivel;
                            continue;
                        }
                        break; // comentário até o fim da linha
                    }
                    if (c is '"' or '\'')
                    {
                        p++;
                        while (p < s.Length && s[p] != c) p += s[p] == '\\' ? 2 : 1;
                        p++;
                        continue;
                    }
                    if (c == '[')
                    {
                        int nivel = Colchete(s, p);
                        if (nivel >= 0)
                        {
                            longo = nivel;
                            p += 2 + nivel;
                            continue;
                        }
                    }
                    if (char.IsLetter(c) || c == '_')
                    {
                        int ini = p;
                        while (p < s.Length && (char.IsLetterOrDigit(s[p]) || s[p] == '_')) p++;
                        string w = s[ini..p];
                        bool campo = ini > 0 && s[ini - 1] is '.' or ':';
                        primeira ??= w;
                        if (!campo)
                        {
                            if (w is "function" or "if" or "do" or "repeat") d++;
                            else if (w is "end" or "until") d--;
                        }
                        continue;
                    }
                    if (char.IsDigit(c))
                    {
                        while (p < s.Length && (char.IsLetterOrDigit(s[p]) || s[p] == '.')) p++;
                        continue;
                    }
                    p++;
                }
                _delta[i] = d;
                _terminaDentro[i] = longo >= 0;
                _palavra[i] = _dentro[i] ? "" : (primeira != null && s.TrimStart().StartsWith(primeira, StringComparison.Ordinal) ? primeira : "");
            }
        }

        /// <summary>Um "[[" ou "[==[" em p: o número de "=" (−1 se não for).</summary>
        private static int Colchete(string s, int p)
        {
            if (p >= s.Length || s[p] != '[') return -1;
            int q = p + 1;
            while (q < s.Length && s[q] == '=') q++;
            return q < s.Length && s[q] == '[' ? q - p - 1 : -1;
        }

        /// <summary>O nó da linha (já sem o recuo); com um comentário no fim ("esperar 30  # meio segundo"), o nó da parte
        /// de antes, com o comentário guardado nele (volta igual ao gerar).</summary>
        private (TipoNo Tipo, Dictionary<string, string> Valores)? Achar(string t, Func<TipoNo, bool> aceita)
        {
            if (Reconhecer(_alvo, t, aceita) is { } r) return r;
            (string cod, string suf) = Separar(t);
            if (suf.Length == 0 || cod.Length == 0 || !GeradorNos.ComentarioOk(_alvo, suf)) return null;
            if (Reconhecer(_alvo, cod, aceita) is not { } c) return null;
            return (c.Tipo, new Dictionary<string, string>(c.Valores, StringComparer.Ordinal) { [CatalogoNos.ChaveComentario] = suf });
        }

        /// <summary>A linha cortada no começo do comentário (fora das aspas): o código e o resto (com os espaços de antes).</summary>
        private (string Codigo, string Resto) Separar(string s)
        {
            bool lua = _alvo == AlvoGrafo.Ps2Lua;
            char aspa = '\0';
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (aspa != '\0')
                {
                    if (lua && c == '\\') i++;
                    else if (c == aspa) aspa = '\0';
                    continue;
                }
                if (c == '"' || (lua && c == '\''))
                {
                    aspa = c;
                    continue;
                }
                if (lua ? c == '-' && i + 1 < s.Length && s[i + 1] == '-' : c == '#')
                {
                    string cod = s[..i].TrimEnd();
                    return (cod, s[cod.Length..]);
                }
            }
            return (s, "");
        }

        private bool Branca(int i) => !_dentro[i] && _l[i].Trim().Length == 0;

        private bool Meio(int i) => !_dentro[i] && (_alvo == AlvoGrafo.Ps2Lua ? _palavra[i] is "else" or "elseif" : _palavra[i] == "senao");

        private string Senao => _alvo == AlvoGrafo.Ps2Lua ? "else" : "senao";
        private string Fim => _alvo == AlvoGrafo.Ps2Lua ? "end" : "fim";

        /// <summary>O bloco que começa em i (até antes de limite): a linha que fecha (−1 = não fecha), a do "senão" e se
        /// é do jeito que o gerador escreve (um "senão" sozinho na linha, no máximo um, e o "fim" sozinho).</summary>
        private (int Fim, int Meio, bool Valido) Bloco(int i, int limite)
        {
            int d = _delta[i], meio = -1;
            bool ok = true;
            for (int j = i + 1; j < limite; j++)
            {
                if (d == 1 && Meio(j))
                {
                    if (meio >= 0 || _l[j].Trim() != Senao) ok = false;
                    else meio = j;
                }
                d += _delta[j];
                if (d <= 0) return (j, meio, ok && d == 0 && _delta[j] == -1 && !_dentro[j] && _l[j].Trim() == Fim);
            }
            return (-1, meio, false);
        }

        private NoGrafo Novo(string tipo, IReadOnlyDictionary<string, string>? valores, int prof)
        {
            NoGrafo n = G.Adicionar(tipo, 30 + 240 * prof, 30 + 70 * _y++);
            if (valores != null) foreach (var (k, v) in valores) n.Valores[k] = v;
            return n;
        }

        private NoGrafo NovoLivre(string tipo, List<string> linhas, int prof, string? lugar = null)
        {
            var v = new Dictionary<string, string>(StringComparer.Ordinal) { ["texto"] = string.Join("\n", linhas) };
            if (lugar != null) v["lugar"] = lugar;
            return Novo(tipo, v, prof);
        }

        private void Ligar(string de, string saida, string? para)
        {
            if (para != null) G.Ligacoes.Add(new LigacaoGrafo { De = de, Saida = saida, Para = para });
        }

        /// <summary>A corrente de nós das linhas [a, b): ações, condições (com os ramos) e o texto livre. Devolve o 1º.</summary>
        private string? Corrente(int a, int b, int prof)
        {
            var ids = new List<string>();
            var livre = new List<string>();
            void Soltar()
            {
                if (livre.Count == 0) return;
                ids.Add(NovoLivre(CatalogoNos.IdLivre, livre, prof).Id);
                livre.Clear();
            }
            int i = a;
            while (i < b)
            {
                string t = _l[i].Trim();
                if (Branca(i))
                {
                    Soltar();
                    i++;
                    continue;
                }
                if (!_dentro[i] && _delta[i] > 0)
                {
                    (int fim, int meio, bool valido) = Bloco(i, b);
                    if (fim >= 0 && valido && _delta[i] == 1 && !_terminaDentro[i] &&
                        Achar(t, x => x.Categoria == CategoriaNo.Condicao) is { } c)
                    {
                        Soltar();
                        NoGrafo se = Novo(c.Tipo.Id, c.Valores, prof);
                        ids.Add(se.Id);
                        Ligar(se.Id, GrafoScript.Sim, Corrente(i + 1, meio >= 0 ? meio : fim, prof + 1));
                        if (meio >= 0) Ligar(se.Id, GrafoScript.Nao, Corrente(meio + 1, fim, prof + 1));
                        i = fim + 1;
                        continue;
                    }
                    int ate = fim >= 0 ? fim : b - 1;
                    for (int k = i; k <= ate; k++) livre.Add(_l[k]);
                    i = ate + 1;
                    continue;
                }
                if (!_dentro[i] && !_terminaDentro[i] && Achar(t, x => x.Categoria == CategoriaNo.Acao) is { } acao)
                {
                    Soltar();
                    ids.Add(Novo(acao.Tipo.Id, acao.Valores, prof).Id);
                    i++;
                    continue;
                }
                livre.Add(_l[i]);
                i++;
            }
            Soltar();
            for (int k = 0; k + 1 < ids.Count; k++) Ligar(ids[k], GrafoScript.Seguinte, ids[k + 1]);
            return ids.Count > 0 ? ids[0] : null;
        }

        /// <summary>As linhas [a, b) fora dos eventos, uma a uma: o que <paramref name="tentar"/> aceita vira nó; o resto,
        /// em grupos separados por linha em branco, vira texto livre de fora.</summary>
        private void Fora(int a, int b, Func<string, Action?>? tentar)
        {
            var livre = new List<string>();
            void Soltar()
            {
                if (livre.Count == 0) return;
                NovoLivre(CatalogoNos.IdLivreFora, livre, 0);
                livre.Clear();
            }
            for (int i = a; i < b; i++)
            {
                if (Branca(i)) Soltar();
                else if (tentar?.Invoke(_l[i].Trim()) is { } por)
                {
                    Soltar(); // o texto livre de antes fica antes do nó
                    por();
                }
                else livre.Add(_l[i]);
            }
            Soltar();
        }

        /// <summary>Até a última linha que não está em branco (para o texto livre de um bloco inteiro).</summary>
        private List<string> Trecho(int a, int b)
        {
            while (b > a && Branca(b - 1)) b--;
            return _l[a..b].ToList();
        }

        public void Ler()
        {
            if (_alvo == AlvoGrafo.Ps2Lua)
            {
                LerLua();
                return;
            }
            // PS1: os "quando" (eventos) ou os "estado" (IA) dividem o arquivo; antes do 1º, o resto do arquivo
            string chave = _alvo == AlvoGrafo.Ps1Eventos ? "quando" : "estado";
            List<int> inicios = Enumerable.Range(0, _l.Length).Where(i => _palavra[i] == chave).ToList();
            int primeiro = inicios.Count > 0 ? inicios[0] : _l.Length;
            if (_alvo == AlvoGrafo.Ps1Ia)
            {
                Fora(0, primeiro, t =>
                {
                    // o "personagem" não é nó: é o nome do grafo
                    if (!TinhaPersonagem && Regex.Match(t, "^personagem \"([^\"]*)\"$") is { Success: true } m && LinhaPersonagem(m.Groups[1].Value) == t)
                    {
                        return () =>
                        {
                            TinhaPersonagem = true;
                            G.Nome = m.Groups[1].Value;
                        };
                    }
                    return Achar(t, x => x.Id == "var") is { } v ? () => Novo(v.Tipo.Id, v.Valores, 0) : null;
                });
            }
            // FR3: nos eventos, as áreas (a declaração "area") antes do 1º "quando" viram o bloco delas
            else Fora(0, primeiro, t => Achar(t, x => x.Id == "area") is { } a ? () => Novo(a.Tipo.Id, a.Valores, 0) : null);
            for (int k = 0; k < inicios.Count; k++)
            {
                int ini = inicios[k], fim = k + 1 < inicios.Count ? inicios[k + 1] : _l.Length;
                // os comentários do fim, depois de uma linha em branco, são do próximo evento (ficam fora, como estavam)
                int fimCorpo = fim;
                for (int j = fim - 1; j > ini + 1 && (_palavra[j] == "#" || Branca(j)); j--)
                    if (_palavra[j] == "#" && Branca(j - 1)) fimCorpo = j;
                bool comentariosNoFim = fimCorpo < fim;
                if (Achar(_l[ini].Trim(), x => x.Categoria == CategoriaNo.Evento) is { } ev)
                {
                    NoGrafo e = Novo(ev.Tipo.Id, ev.Valores, 0);
                    Ligar(e.Id, GrafoScript.Seguinte, Corrente(ini + 1, fimCorpo, 1));
                }
                else NovoLivre(CatalogoNos.IdLivreFora, Trecho(ini, fimCorpo), 0);
                if (comentariosNoFim) Fora(fimCorpo, fim, null);
            }
        }

        private void LerLua()
        {
            var vistos = new HashSet<string>(StringComparer.Ordinal);
            bool depois = false;
            var livre = new List<string>();
            void Soltar()
            {
                if (livre.Count == 0) return;
                NovoLivre(CatalogoNos.IdLivreFora, livre, 0, depois ? CatalogoNos.LugarDepois : CatalogoNos.LugarAntes);
                livre.Clear();
            }
            int i = 0, n = _l.Length;
            while (i < n)
            {
                string t = _l[i].Trim();
                if (Branca(i))
                {
                    Soltar();
                    i++;
                    continue;
                }
                if (!_dentro[i] && _delta[i] > 0)
                {
                    (int fim, int meio, bool valido) = Bloco(i, n);
                    var f = GeradorNos.FuncoesLua.FirstOrDefault(x => x.Assinatura == t);
                    if (f.Grupo != null && fim >= 0 && valido && meio < 0 && _delta[i] == 1 && vistos.Add(f.Grupo))
                    {
                        Soltar();
                        depois = true;
                        Grupo(f.Grupo, i + 1, fim);
                        i = fim + 1;
                        continue;
                    }
                    int ate = fim >= 0 ? fim : n - 1;
                    for (int k = i; k <= ate; k++) livre.Add(_l[k]);
                    i = ate + 1;
                    continue;
                }
                if (!depois && !_dentro[i] && !_terminaDentro[i] && Achar(t, x => x.Id == "var") is { } v)
                {
                    Soltar();
                    Novo(v.Tipo.Id, v.Valores, 0);
                    i++;
                    continue;
                }
                livre.Add(_l[i]);
                i++;
            }
            Soltar();
        }

        /// <summary>O corpo [a, b) de uma função da engine (iniciar, quadro...): os "if" que um evento do grupo abre viram
        /// esse evento; o resto vai no evento do grupo que não pergunta nada (o "ao iniciar", o "a cada quadro"...).</summary>
        private void Grupo(string grupo, int a, int b)
        {
            List<TipoNo> tipos = CatalogoNos.Tipos(AlvoGrafo.Ps2Lua).Where(t => t.Categoria == CategoriaNo.Evento && t.Grupo == grupo).ToList();
            TipoNo vazio = tipos.First(t => t.Linha(t.Valores.ToDictionary(v => v.Chave, v => v.Padrao, StringComparer.Ordinal)).Length == 0);
            (TipoNo Tipo, Dictionary<string, string> Valores, int Fim)? Abre(int i)
            {
                if (_dentro[i] || _delta[i] != 1 || _terminaDentro[i]) return null;
                if (Achar(_l[i].Trim(), tipos.Contains) is not { } ev) return null;
                (int fim, int meio, bool valido) = Bloco(i, b);
                return fim >= 0 && valido && meio < 0 ? (ev.Tipo, ev.Valores, fim) : null;
            }
            int criados = 0, p = a;
            while (p < b)
            {
                if (Branca(p))
                {
                    p++;
                    continue;
                }
                if (Abre(p) is { } ev)
                {
                    NoGrafo e = Novo(ev.Tipo.Id, ev.Valores, 0);
                    Ligar(e.Id, GrafoScript.Seguinte, Corrente(p + 1, ev.Fim, 1));
                    p = ev.Fim + 1;
                    criados++;
                    continue;
                }
                int k = p;
                while (k < b)
                {
                    if (Branca(k))
                    {
                        k++;
                        continue;
                    }
                    if (Abre(k) != null) break;
                    if (!_dentro[k] && _delta[k] > 0)
                    {
                        int fim = Bloco(k, b).Fim;
                        k = fim >= 0 ? fim + 1 : b;
                    }
                    else k++;
                }
                NoGrafo solto = Novo(vazio.Id, null, 0);
                Ligar(solto.Id, GrafoScript.Seguinte, Corrente(p, k, 1));
                p = k;
                criados++;
            }
            if (criados == 0) Novo(vazio.Id, null, 0);
        }
    }
}
