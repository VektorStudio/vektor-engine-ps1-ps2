using Ps1Engine.Core.Scripting;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Os scripts visuais por nós (item 52c, 2.3) do lado do PS1: o grafo vira o texto dos eventos (.ps1s) e da IA (.ps1ia),
/// que os compiladores de sempre aceitam; o mesmo grafo dá sempre o mesmo texto; o grafo de prova do gate é o mesmo
/// programa do eventos.ps1s do MeuJogoPS1 (o VMTEST roda o texto gerado no emulador); o aviso de texto mudado à mão.
/// </summary>
public sealed class GrafoNosTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nos_" + Guid.NewGuid().ToString("N")[..8]);

    public GrafoNosTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private static string Prova => Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "tools", "verify", "nos", "eventos_meujogops1.nos.json");

    [Fact]
    public void OGrafoDeProvaGeraOMesmoProgramaDoEventosDoExemplo()
    {
        TextoGerado r = GrafoScript.Ler(Prova).Gerar();
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        Assert.Empty(r.Avisos);
        CompiledScript dosNos = ScriptCompiler.Compile(r.Texto);
        Assert.True(dosNos.Ok, string.Join("; ", dosNos.Errors));
        CompiledScript aMao = ScriptCompiler.Compile(File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1", "eventos.ps1s")));
        Assert.Equal(aMao.Code, dosNos.Code);
        Assert.Equal(aMao.Strings, dosNos.Strings);
        Assert.Equal(aMao.Handlers.Select(h => (h.Event, h.Arg, h.Offset)), dosNos.Handlers.Select(h => (h.Event, h.Arg, h.Offset)));
    }

    [Fact]
    public void OMesmoGrafoGeraSempreOMesmoTexto()
    {
        GrafoScript g = GrafoScript.Ler(Prova);
        string a = g.Gerar().Texto, b = g.Gerar().Texto;
        Assert.Equal(a, b);
        // ida e volta pelo JSON (e a ordem dos valores no arquivo não importa)
        string p = Path.Combine(_dir, "eventos.nos.json");
        g.Salvar(p);
        Assert.Equal(a, GrafoScript.Ler(p).Gerar().Texto);
        Assert.Equal(g.ParaJson(), GrafoScript.Ler(p).ParaJson());
        // mexer no lugar dos nós na tela não muda o texto
        foreach (NoGrafo n in g.Nos) n.X += 37;
        Assert.Equal(a, g.Gerar().Texto);
    }

    [Fact]
    public void OsBlocosNovosDoFr3CompilamEVoltamDoTexto()
    {
        // FR3 (20/11/2026): os comandos que só existiam em texto, com os campos opcionais preenchidos
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps1Eventos };
        NoGrafo area = g.Adicionar("area", 0, 0);
        area.Valores["n"] = "3";
        area.Valores["sala"] = "2";
        area.Valores["x0"] = "-1.5";
        area.Valores["cada"] = "60";
        area.Valores["vez"] = "uma vez";
        NoGrafo ev = g.Adicionar("quando_interagir_sala", 0, 0);
        ev.Valores["sala"] = "7";
        ev.Valores["n"] = "2";
        string ant = ev.Id;
        foreach ((string id, (string k, string v)[] vals) in new (string, (string, string)[])[]
        {
            ("dar_itens", [("item", "4"), ("qtd", "3")]),
            ("raio", [("metros", "500"), ("forca", "180")]),
            ("clima", [("tipo", "neve"), ("intens", "40")]),
            ("relampago", [("quadros", "8"), ("forca", "150")]),
            ("distorcer", [("quadros", "30"), ("forca", "6")]),
            ("queimar_inimigos", [("seg", "5")]),
            ("pele", [("personagem", "Claire"), ("variacao", "")]),
            ("final", [("n", "1")]),
        })
        {
            NoGrafo n = g.Adicionar(id, 0, 0);
            foreach ((string k, string v) in vals) n.Valores[k] = v;
            Assert.True(g.Ligar(ant, GrafoScript.Seguinte, n.Id), id);
            ant = n.Id;
        }
        g.Adicionar("quando_entrar_area", 0, 0).Valores["n"] = "3";
        TextoGerado r = g.Gerar();
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        Assert.Contains("area 3 sala 2 -1.5 -1 1 1 cada 60 uma_vez", r.Texto, StringComparison.Ordinal);
        Assert.Contains("quando interagir 7 2", r.Texto, StringComparison.Ordinal);
        Assert.Contains("dar_item 4 3", r.Texto, StringComparison.Ordinal);
        Assert.Contains("raio 500 180", r.Texto, StringComparison.Ordinal);
        CompiledScript s = ScriptCompiler.Compile(r.Texto);
        Assert.True(s.Ok, string.Join("; ", s.Errors) + "\n" + r.Texto);
        Assert.Single(s.Areas);
        Assert.Equal(7 * 16 + 2, s.Handlers.Single(h => h.Event == ScriptEvent.Interagir).Arg);
        // de volta do texto: tudo vira bloco (nenhum texto livre) e gera o mesmo texto
        LeituraTexto l = LeitorNos.Ler(AlvoGrafo.Ps1Eventos, r.Texto, "");
        Assert.True(l.Ok, string.Join("; ", l.Erros));
        Assert.Equal(0, l.Livres);
        Assert.True(l.Exato);
    }

    [Fact]
    public void TodosOsNosDoPs1CompilamComOsValoresPadrao()
    {
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps1Eventos };
        NoGrafo ev = g.Adicionar("quando_inicio", 0, 0);
        string ant = ev.Id;
        // as ações e as condições numa corrente (o texto livre de fora, DT-210, não entra em corrente: vai solto)
        foreach (TipoNo t in CatalogoNos.Tipos(AlvoGrafo.Ps1Eventos).Where(t => t.Categoria is CategoriaNo.Acao or CategoriaNo.Condicao && t.Id != "parar"))
        {
            NoGrafo n = g.Adicionar(t.Id, 0, 0);
            Assert.True(g.Ligar(ant, GrafoScript.Seguinte, n.Id), t.Id);
            ant = n.Id;
        }
        g.Adicionar(CatalogoNos.IdLivreFora, 0, 0);
        foreach (TipoNo t in CatalogoNos.Tipos(AlvoGrafo.Ps1Eventos).Where(t => t.Categoria == CategoriaNo.Evento)) g.Adicionar(t.Id, 0, 0);
        TextoGerado r = g.Gerar();
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        CompiledScript s = ScriptCompiler.Compile(r.Texto);
        Assert.True(s.Ok, string.Join("; ", s.Errors) + "\n" + r.Texto);
        Assert.Equal(1 + CatalogoNos.Tipos(AlvoGrafo.Ps1Eventos).Count(t => t.Categoria == CategoriaNo.Evento), s.Handlers.Count);

        var ia = new GrafoScript { Alvo = AlvoGrafo.Ps1Ia, Nome = "Corvo" };
        ia.Adicionar("var", 0, 0);
        NoGrafo est = ia.Adicionar("estado", 0, 0);
        ia.Adicionar("estado", 0, 0).Valores["nome"] = "perseguir";
        ant = est.Id;
        foreach (TipoNo t in CatalogoNos.Tipos(AlvoGrafo.Ps1Ia).Where(t => t.Categoria is CategoriaNo.Acao or CategoriaNo.Condicao))
        {
            NoGrafo n = ia.Adicionar(t.Id, 0, 0);
            Assert.True(ia.Ligar(ant, GrafoScript.Seguinte, n.Id), t.Id);
            ant = n.Id;
        }
        r = ia.Gerar();
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        AiProgram p = AiCompiler.Compile(r.Texto);
        Assert.True(p.Ok, string.Join("; ", p.Errors) + "\n" + r.Texto);
        Assert.Equal("Corvo", p.Character);
        Assert.Equal(["vigiar", "perseguir"], p.States);
    }

    [Fact]
    public void AIaFeitaPorNosRodaNaVmDeReferencia()
    {
        // vigiar: se a distância < visão, ir perseguir; perseguir: perto ataca, senão anda correndo
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps1Ia, Nome = "Cão monstro" };
        NoGrafo vigiar = g.Adicionar("estado", 0, 0);
        NoGrafo se = g.Adicionar("se_distancia", 0, 0);
        NoGrafo ir = g.Adicionar("ir", 0, 0);
        NoGrafo pers = g.Adicionar("estado", 0, 0);
        pers.Valores["nome"] = "perseguir";
        NoGrafo perto = g.Adicionar("se_distancia", 0, 0);
        perto.Valores["op"] = "<=";
        perto.Valores["valor"] = "alcance";
        NoGrafo atacar = g.Adicionar("atacar", 0, 0);
        NoGrafo andar = g.Adicionar("andar_para_jogador", 0, 0);
        andar.Valores["passo"] = "correndo";
        Assert.True(g.Ligar(vigiar.Id, GrafoScript.Seguinte, se.Id));
        Assert.True(g.Ligar(se.Id, GrafoScript.Sim, ir.Id));
        Assert.True(g.Ligar(pers.Id, GrafoScript.Seguinte, perto.Id));
        Assert.True(g.Ligar(perto.Id, GrafoScript.Sim, atacar.Id));
        Assert.True(g.Ligar(perto.Id, GrafoScript.Nao, andar.Id));
        TextoGerado r = g.Gerar();
        AiProgram p = AiCompiler.Compile(r.Texto);
        Assert.True(p.Ok, string.Join("; ", p.Errors));
        var mem = new AiMemory();
        var longe = new AiSense { Dist = 3 * 1024, SightRange = 8 * 1024, AttackRange = 1024, Health = 10, HealthMax = 10, Visible = 1 };
        AiCompiler.Tick(p, mem, longe, out _);
        Assert.Equal(1, mem.State); // viu: foi perseguir
        AiCompiler.Tick(p, mem, longe, out AiIntent it);
        Assert.Equal((1, 1), (it.Move, it.Run));
        var colado = longe with { Dist = 512 };
        AiCompiler.Tick(p, mem, colado, out it);
        Assert.Equal(1, it.Attack);
    }

    [Fact]
    public void LigacoesRecusamLacoEUmaEntradaPorNo()
    {
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps1Eventos };
        NoGrafo ev = g.Adicionar("quando_inicio", 0, 0), a = g.Adicionar("esperar", 0, 0), b = g.Adicionar("parar", 0, 0), c = g.Adicionar("musica", 0, 0);
        Assert.True(g.Ligar(ev.Id, GrafoScript.Seguinte, a.Id));
        Assert.True(g.Ligar(a.Id, GrafoScript.Seguinte, b.Id));
        Assert.False(g.Ligar(b.Id, GrafoScript.Seguinte, a.Id)); // laço
        Assert.False(g.Ligar(a.Id, GrafoScript.Sim, c.Id));       // a ação não tem "sim"
        Assert.False(g.Ligar(a.Id, GrafoScript.Seguinte, ev.Id));  // o evento não recebe ligação
        Assert.True(g.Ligar(ev.Id, GrafoScript.Seguinte, c.Id));   // troca a ligação antiga da saída
        Assert.Single(g.Ligacoes, l => l.De == ev.Id);
        TextoGerado r = g.Gerar();
        Assert.True(r.Ok);
        Assert.Contains(r.Avisos, x => x.Contains(a.Id, StringComparison.Ordinal)); // "esperar" ficou solto
        // um JSON escrito à mão com duas entradas no mesmo nó, um tipo que não existe e um valor fora da faixa
        g.Ligacoes.Add(new LigacaoGrafo { De = a.Id, Saida = GrafoScript.Seguinte, Para = c.Id });
        g.Nos.Add(new NoGrafo { Id = "x1", Tipo = "voar" });
        c.Valores["faixa"] = "300";
        r = g.Gerar();
        Assert.False(r.Ok);
        Assert.Equal("", r.Texto);
        Assert.Contains(r.Erros, e => e.Contains("recebe 2 ligações", StringComparison.Ordinal));
        Assert.Contains(r.Erros, e => e.Contains("\"voar\" não existe", StringComparison.Ordinal));
        Assert.Contains(r.Erros, e => e.Contains("de 0 a 99", StringComparison.Ordinal));
    }

    [Fact]
    public void OEditorSabeQuandoOTextoFoiMudadoAMao()
    {
        GrafoScript g = GrafoScript.Ler(Prova);
        string p = Path.Combine(_dir, "eventos.nos.json");
        Assert.False(g.MudadoAMao("qualquer")); // nunca gerado: nada a comparar
        TextoGerado r = ArquivoNos.GerarEGravar(g, p);
        Assert.True(r.Ok);
        string texto = Path.Combine(_dir, "eventos.ps1s");
        Assert.Equal(r.Texto, File.ReadAllText(texto));
        GrafoScript lido = GrafoScript.Ler(p);
        Assert.False(lido.MudadoAMao(File.ReadAllText(texto)));
        Assert.False(lido.MudadoAMao(File.ReadAllText(texto).Replace("\n", "\r\n", StringComparison.Ordinal))); // só o fim de linha
        File.AppendAllText(texto, "quando sinal 5\n  ligar_flag 3\n");
        Assert.True(lido.MudadoAMao(File.ReadAllText(texto)));
        // com erro de compilação, nada é gravado
        lido.Nos.Single(n => n.Tipo == "quando_inimigo_morto").Tipo = "quando_inicio";
        lido.Ligacoes.Add(new LigacaoGrafo { De = "n3", Saida = GrafoScript.Seguinte, Para = "n17" });
        string antes = File.ReadAllText(texto);
        Assert.False(ArquivoNos.GerarEGravar(lido, p).Ok);
        Assert.Equal(antes, File.ReadAllText(texto));
    }

    // ------------------------------------------------------------------ DT-210: o texto de volta para os nós

    /// <summary>Gera o texto, lê de volta, gera de novo: o mesmo texto (e mais uma volta, o mesmo).</summary>
    private static LeituraTexto IdaEVolta(GrafoScript g)
    {
        TextoGerado a = g.Gerar();
        Assert.True(a.Ok, string.Join("; ", a.Erros));
        LeituraTexto l = LeitorNos.Ler(g.Alvo, a.Texto, g.Nome);
        Assert.True(l.Ok, string.Join("; ", l.Erros) + "\n" + a.Texto);
        Assert.True(l.Exato, a.Texto + "\n----\n" + l.Grafo.Gerar().Texto);
        string b = l.Grafo.Gerar().Texto;
        Assert.Equal(a.Texto, b);
        Assert.Equal(a.Texto, LeitorNos.Ler(g.Alvo, b, g.Nome).Grafo.Gerar().Texto);
        return l;
    }

    private static GrafoScript TodosOsEventos()
    {
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps1Eventos };
        string ant = g.Adicionar("quando_inicio", 0, 0).Id;
        foreach (TipoNo t in CatalogoNos.Tipos(AlvoGrafo.Ps1Eventos).Where(t => t.Categoria is CategoriaNo.Acao or CategoriaNo.Condicao && t.Id != "parar"))
        {
            NoGrafo n = g.Adicionar(t.Id, 0, 0);
            Assert.True(g.Ligar(ant, GrafoScript.Seguinte, n.Id));
            ant = n.Id;
        }
        foreach (TipoNo t in CatalogoNos.Tipos(AlvoGrafo.Ps1Eventos).Where(t => t.Categoria == CategoriaNo.Evento)) g.Adicionar(t.Id, 0, 0);
        return g;
    }

    [Fact]
    public void IdaEVoltaDosEventosDaIaEDoTextoLivre()
    {
        // o grafo de prova do gate: cada nó volta como o mesmo nó (nenhum texto livre)
        GrafoScript prova = GrafoScript.Ler(Prova);
        LeituraTexto l = IdaEVolta(prova);
        Assert.Equal(0, l.Livres);
        Assert.Equal(prova.Nos.Select(n => n.Tipo).Order(StringComparer.Ordinal), l.Grafo.Nos.Select(n => n.Tipo).Order(StringComparer.Ordinal));

        // todos os nós dos eventos (com as condições e os ramos "senão") e os da IA
        GrafoScript ev = TodosOsEventos();
        NoGrafo se = ev.Nos.First(n => n.Tipo == "se_flag");
        NoGrafo sim = ev.Adicionar("mensagem", 0, 0), nao = ev.Adicionar("musica", 0, 0);
        sim.Valores["l2"] = "segunda linha";
        Assert.True(ev.Ligar(se.Id, GrafoScript.Sim, sim.Id));
        Assert.True(ev.Ligar(se.Id, GrafoScript.Nao, nao.Id));
        l = IdaEVolta(ev);
        Assert.Equal(1, l.Livres); // o nó "texto livre" do catálogo
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == "mensagem" && n.Valores["l2"] == "segunda linha");

        var ia = new GrafoScript { Alvo = AlvoGrafo.Ps1Ia, Nome = "Corvo" };
        ia.Adicionar("var", 0, 0);
        NoGrafo est = ia.Adicionar("estado", 0, 0);
        ia.Adicionar("estado", 0, 0).Valores["nome"] = "perseguir";
        string ant = est.Id;
        foreach (TipoNo t in CatalogoNos.Tipos(AlvoGrafo.Ps1Ia).Where(t => t.Categoria is CategoriaNo.Acao or CategoriaNo.Condicao && t.Id != CatalogoNos.IdLivre))
        {
            NoGrafo n = ia.Adicionar(t.Id, 0, 0);
            Assert.True(ia.Ligar(ant, GrafoScript.Seguinte, n.Id));
            ant = n.Id;
        }
        // o "se" com o padrão ("distancia < visao") escreve a mesma linha do "se a distância": outra expressão aqui
        ia.Nos.Single(n => n.Tipo == "se").Valores["expr"] = "raiva > 3 e ve";
        l = IdaEVolta(ia);
        Assert.Equal(0, l.Livres);
        Assert.Equal("Corvo", l.Grafo.Nome);
        Assert.Equal(ia.Nos.Select(n => n.Tipo).Order(StringComparer.Ordinal), l.Grafo.Nos.Select(n => n.Tipo).Order(StringComparer.Ordinal));

        // um texto livre dentro do evento e outro fora (entre os eventos), com várias linhas
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps1Eventos };
        NoGrafo e1 = g.Adicionar("quando_inicio", 0, 0), livre = g.Adicionar(CatalogoNos.IdLivre, 0, 0), fora = g.Adicionar(CatalogoNos.IdLivreFora, 0, 0);
        NoGrafo e2 = g.Adicionar("quando_sinal", 0, 0), dar = g.Adicionar("dar_item", 0, 0);
        livre.Valores["texto"] = "  esperar   10   # escrito do meu jeito\n  # e um comentário";
        fora.Valores["texto"] = "# ---- os sinais ----\n# (uma nota)";
        Assert.True(g.Ligar(e1.Id, GrafoScript.Seguinte, livre.Id));
        Assert.True(g.Ligar(e2.Id, GrafoScript.Seguinte, dar.Id));
        l = IdaEVolta(g);
        Assert.Equal(2, l.Livres);
    }

    [Fact]
    public void OTextoMudadoAMaoVoltaParaOsNosSemPerderNenhumaLinha()
    {
        string gerado = GrafoScript.Ler(Prova).Gerar().Texto;
        string aMao = gerado + "\nquando sinal 5      # novo, escrito à mão\n  ligar_flag 3\n  esperar  30\n  # lembrete: o sino toca aqui\n  se_item 2\n    dar_item 3\n  fim\n";
        LeituraTexto l = LeitorNos.Ler(AlvoGrafo.Ps1Eventos, aMao);
        Assert.True(l.Ok, string.Join("; ", l.Erros));
        Assert.True(l.Exato); // escrito com o recuo e os brancos do gerador: volta letra por letra
        string novo = l.Grafo.Gerar().Texto;
        Assert.Equal(aMao, novo);
        // o que os nós cobrem virou nó; a linha que nenhum nó escreve assim ("esperar  30", com dois espaços) e o
        // comentário ficaram num texto livre
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == "quando_sinal" && n.Valores["n"] == "5" && n.Valores[CatalogoNos.ChaveComentario] == "      # novo, escrito à mão");
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == "ligar_flag" && n.Valores["flag"] == "3");
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == "se_item" && n.Valores["item"] == "2");
        NoGrafo livre = Assert.Single(l.Grafo.Nos, n => n.Tipo == CatalogoNos.IdLivre);
        Assert.Equal("  esperar  30\n  # lembrete: o sino toca aqui", livre.Valores["texto"]);
        Assert.Equal(ScriptCompiler.Compile(aMao).Code, ScriptCompiler.Compile(novo).Code);
        // mexer num nó lido muda só a linha dele: a linha à mão continua
        l.Grafo.Nos.Single(n => n.Tipo == "ligar_flag" && n.Valores["flag"] == "3").Valores["flag"] = "4";
        string mexido = l.Grafo.Gerar().Texto;
        Assert.Contains("  ligar_flag 4\n  esperar  30\n  # lembrete: o sino toca aqui\n  se_item 2\n", mexido, StringComparison.Ordinal);

        // um recuo diferente e linhas em branco a mais: os nós voltam com o recuo do gerador, nenhuma linha some
        string torto = "quando inicio\n\n\tligar_flag 7\n        som SINO\n\n\nquando sinal 3\n parar\n";
        l = LeitorNos.Ler(AlvoGrafo.Ps1Eventos, torto);
        Assert.True(l.Ok, string.Join("; ", l.Erros));
        Assert.False(l.Exato);
        Assert.Equal(0, l.Livres);
        Assert.Equal(ScriptCompiler.Compile(torto).Code, ScriptCompiler.Compile(l.Grafo.Gerar().Texto).Code);
    }

    [Fact]
    public void OsScriptsDeVerdadeVoltamParaOsNosEDaoOMesmoPrograma()
    {
        // o eventos.ps1s do MeuJogoPS1, escrito à mão (com os comentários no fim das linhas)
        string ev = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1", "eventos.ps1s"));
        LeituraTexto l = LeitorNos.Ler(AlvoGrafo.Ps1Eventos, ev);
        Assert.True(l.Ok, string.Join("; ", l.Erros));
        string novo = l.Grafo.Gerar().Texto;
        CompiledScript a = ScriptCompiler.Compile(ev), b = ScriptCompiler.Compile(novo);
        Assert.True(b.Ok, string.Join("; ", b.Errors));
        Assert.Equal(a.Code, b.Code);
        Assert.Equal(a.Strings, b.Strings);
        Assert.True(l.Grafo.Nos.Count(n => n.Tipo.StartsWith("quando_", StringComparison.Ordinal)) >= 4, novo);
        Assert.Equal(novo, LeitorNos.Ler(AlvoGrafo.Ps1Eventos, novo).Grafo.Gerar().Texto);

        // a IA de sempre (o modelo do Studio, com "senao" dentro de "se" e comentários)
        string ia = AiCompiler.Template("Cão monstro");
        l = LeitorNos.Ler(AlvoGrafo.Ps1Ia, ia);
        Assert.True(l.Ok, string.Join("; ", l.Erros));
        Assert.Equal("Cão monstro", l.Grafo.Nome);
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == "se_distancia" && n.Valores["op"] == "<=" && n.Valores["valor"] == "alcance");
        Assert.Equal(2, l.Grafo.Nos.Count(n => n.Tipo == "estado"));
        AiProgram pa = AiCompiler.Compile(ia), pb = AiCompiler.Compile(l.Grafo.Gerar().Texto);
        Assert.True(pb.Ok, string.Join("; ", pb.Errors));
        Assert.Equal(pa.Code, pb.Code);
        Assert.Equal(pa.States, pb.States);
        Assert.Equal(pa.Vars, pb.Vars);
    }

    [Fact]
    public void LerOTextoGravaOGrafoEOEditorParaDeAvisar()
    {
        string p = Path.Combine(_dir, "eventos.nos.json"), texto = Path.Combine(_dir, "eventos.ps1s");
        GrafoScript g = GrafoScript.Ler(Prova);
        Assert.True(ArquivoNos.GerarEGravar(g, p).Ok);
        File.AppendAllText(texto, "\nquando sinal 5\n  ligar_flag 3   # à mão\n  musica 2\n");
        Assert.True(GrafoScript.Ler(p).MudadoAMao(File.ReadAllText(texto)));
        string aMao = File.ReadAllText(texto);
        LeituraTexto l = ArquivoNos.LerEGravar(AlvoGrafo.Ps1Eventos, aMao, p);
        Assert.True(l.Ok, string.Join("; ", l.Erros));
        Assert.Equal(aMao, File.ReadAllText(texto)); // o texto não muda
        GrafoScript lido = GrafoScript.Ler(p);
        Assert.False(lido.MudadoAMao(aMao));
        Assert.Contains(lido.Nos, n => n.Tipo == "musica" && n.Valores["faixa"] == "2");
        // gerar de novo (sem "substituir") grava o mesmo texto
        Assert.True(ArquivoNos.GerarEGravar(lido, p).Ok);
        Assert.Equal(aMao, File.ReadAllText(texto));

        // um texto que não vira um grafo que gera (uma IA sem o "personagem") não grava nada
        string json = File.ReadAllText(p);
        Assert.False(ArquivoNos.LerEGravar(AlvoGrafo.Ps1Ia, "# só um comentário\n", Path.Combine(_dir, "corvo.nos.json")).Ok);
        Assert.False(File.Exists(Path.Combine(_dir, "corvo.nos.json")));
        Assert.Equal(json, File.ReadAllText(p));
    }
}
