using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli editor</c>: o editor de personagem (item 53) pela linha de comando. A pasta é a do personagem
/// (<c>edicao.json</c>; a de um personagem por IA da Produção IA também serve):
/// <list type="bullet">
/// <item><c>demo &lt;pasta&gt;</c>: o personagem de demonstração (o Humano editado por todas as partes do 53);</item>
/// <item><c>criar &lt;pasta&gt; --pronto Humano</c> ou <c>criar &lt;pasta&gt; --ia &lt;pasta do personagem por IA&gt;</c>;</item>
/// <item><c>info &lt;pasta&gt;</c>: os ossos de edição, as regiões, os encaixes, as peças e o orçamento;</item>
/// <item><c>ops &lt;pasta&gt; --alvo BícepsE (--json '{"operacoes":[...]}' | --pedido "engrossa o bíceps") [--aplicar]</c>: a lista de
/// operações conferida (pelo Qwen com --pedido), aplicada só com --aplicar;</item>
/// <item><c>textura &lt;pasta&gt; --alvo Peito --pedido "camisa rasgada" [--forca 0.75]</c>: repinta só a parte (FLUX/SD);</item>
/// <item><c>cabelo &lt;pasta&gt; --estilo curto [--comprimento 0.15] [--volume 1] [--cor RRGGBB]</c>, <c>barba &lt;pasta&gt; --estilo cavanhaque [--cor]</c>,
/// <c>sobrancelhas &lt;pasta&gt; --estilo grossa [--cor]</c>, <c>rosto &lt;pasta&gt; --controle "nariz grande" --valor 0.5</c>,
/// <c>cor &lt;pasta&gt; --faixa pele --cor RRGGBB</c>, <c>idade &lt;pasta&gt; --valor 0.6</c>, <c>altura &lt;pasta&gt; --metros 0.9</c>
/// (DT-126);</item>
/// <item><c>prender &lt;pasta&gt; --obj arquivo.obj --encaixe MãoD [--nome Espada]</c> e <c>expressao &lt;pasta&gt; --nome sorriso</c>;</item>
/// <item><c>variacoes &lt;pasta&gt; &lt;saida&gt; [--n 5] [--semente 1] [--destino ator|jogador|ps1]</c>: N moradores, cada um numa pasta;</item>
/// <item><c>ps2 &lt;pasta&gt; &lt;projeto&gt; (--jogador | --ator nome) [--cores 3] [--extras] [--sem-dedos]</c>: o .glb no projeto de PS2
/// (com as paletas por faixa e, sem o <c>--sem-dedos</c>, os dedos animados: DT-236; <c>--arma baixa|pronta [--olhar]
/// [--duas-maos]</c>: a espera das peças presas na mão, PA3);</item>
/// <item><c>ps1 &lt;pasta&gt; &lt;projeto&gt; [--nome jogador] [--dedos] [--sem-rosto]</c>: o personagem de peças rígidas em <c>characters/</c> do
/// projeto de PS1 (com o rosto com textura das expressões, DT-233, e, com <c>--dedos</c>, as 2 peças dos dedos, DT-236).</item>
/// </list>
/// </summary>
public static partial class Program
{
    private static int ExecuteEditor(string[] args)
    {
        string acao = args.FirstOrDefault()?.ToLowerInvariant() ?? "";
        string[] rest = args.Skip(1).ToArray();
        string? Opt(string n)
        {
            int i = Array.FindIndex(rest, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
        }
        bool Tem(string n) => rest.Contains(n, StringComparer.OrdinalIgnoreCase);
        var livres = rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !rest[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
        float F(string n, float padrao) => float.TryParse(Opt(n), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : padrao;
        Vector3 Cor(string? hex, Vector3 padrao) => hex is { Length: 6 } h && uint.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint c)
            ? new Vector3((c >> 16) & 0xFF, (c >> 8) & 0xFF, c & 0xFF) / 255f
            : padrao;
        try
        {
            if (livres.Count == 0) return UsoEditor();
            string pasta = Path.GetFullPath(livres[0]);
            PersonagemEditavel Abrir() => PersonagemEditavel.Ler(pasta) ?? PersonagemEditavel.DaPastaIa(pasta);
            void Salvar(PersonagemEditavel p, string o)
            {
                p.Salvar(pasta);
                Console.WriteLine($"  {o}");
                Console.WriteLine("  " + p.Resumo());
            }
            switch (acao)
            {
                case "mandibula":
                {
                    // DT-180: o osso da mandíbula num .glb que já existe (o personagem não é refeito)
                    string saida = Path.GetFullPath(Opt("--saida") ?? pasta);
                    GlbMandibulaResultado r = GlbMandibula.Adicionar(File.ReadAllBytes(pasta));
                    File.WriteAllBytes(saida, r.Glb);
                    Console.WriteLine($"  a mandíbula entrou como o osso {r.Osso}, filha de \"{r.Cabeca}\", com {r.Vertices} vértices do queixo; {saida}");
                    Console.WriteLine("[EDITOR OK]");
                    return 0;
                }
                case "demo":
                {
                    PersonagemEditavel p = EditorDemo.Heroi();
                    Salvar(p, "o personagem de demonstração (o Humano editado: rosto, cores por faixa, cabelo, cavanhaque, espada, bíceps, 2 expressões)");
                    Console.WriteLine("[EDITOR OK]");
                    return 0;
                }
                case "criar":
                {
                    PersonagemEditavel p = Opt("--ia") is { } ia ? PersonagemEditavel.DaPastaIa(Path.GetFullPath(ia))
                        : PersonagemEditavel.DePronto(Opt("--pronto") ?? "Humano", F("--altura", 1.75f));
                    if (Opt("--familia") is { } fam) p.Familia = Enum.Parse<FamiliaEdicao>(fam, ignoreCase: true);
                    p.Mudou();
                    Salvar(p, "criado");
                    Console.WriteLine("[EDITOR OK]");
                    return 0;
                }
                case "info":
                {
                    PersonagemEditavel p = Abrir();
                    EsqueletoEditado e = p.Edicao;
                    Console.WriteLine(p.Resumo());
                    if (p.AvisoRig is { } aviso) Console.WriteLine(aviso);
                    Console.WriteLine("Ossos de edição: " + string.Join(", ", e.Ossos.Select(o => $"{o.Nome} (no {o.Base})")));
                    Console.WriteLine("Regiões: " + string.Join(", ", e.Regioes.Select(r => r.Nome)));
                    Console.WriteLine("Encaixes: " + string.Join(", ", Encaixes.Ajustar(e).Select(x => x.Nome)));
                    Console.WriteLine("Peças: " + (p.Pecas.Count == 0 ? "nenhuma" : string.Join(", ", p.Pecas.Select(x => $"{x.Nome} ({x.Encaixe}, {x.Tris.Count} triângulos)"))));
                    foreach (DestinoPersonagem d in Enum.GetValues<DestinoPersonagem>())
                        Console.WriteLine($"Orçamento {d}: {MalhaOps.PassaDoOrcamento(p, d) ?? $"cabe ({p.Triangulos} de {MalhaOps.Limite(d)})"}");
                    return 0;
                }
                case "ops" when Opt("--alvo") is { } alvo:
                {
                    PersonagemEditavel p = Abrir();
                    List<OperacaoMalha> ops;
                    List<string> probs;
                    if (Opt("--json") is { } js)
                    {
                        ops = MalhaOps.Ler(js);
                        probs = MalhaOps.Conferir(p, ops);
                    }
                    else if (Opt("--pedido") is { } pedido)
                    {
                        (ops, probs) = new ConversaEditor(Ferramentas(), new IaExecutorProcesso()).PedirOperacoesAsync(p, alvo, pedido,
                            semente: (int)F("--semente", 7)).GetAwaiter().GetResult();
                    }
                    else return UsoEditor();
                    foreach (string l in MalhaOps.Descrever(ops)) Console.WriteLine("  - " + l);
                    if (probs.Count > 0)
                    {
                        foreach (string l in probs) Console.Error.WriteLine("  PROBLEMA: " + l);
                        return 1;
                    }
                    if (!Tem("--aplicar"))
                    {
                        Console.WriteLine("(não aplicado: use --aplicar)");
                        return 0;
                    }
                    MalhaOps.Aplicar(p, ops);
                    p.Mudou();
                    Salvar(p, "aplicado");
                    Console.WriteLine("[EDITOR OK]");
                    return 0;
                }
                case "textura" when Opt("--alvo") is { } alvo && Opt("--pedido") is { } pedido:
                {
                    PersonagemEditavel p = Abrir();
                    RepinturaResultado r = new ConversaEditor(Ferramentas(), new IaExecutorProcesso()).RepintarAsync(p, alvo, pedido, (int)F("--semente", 7), F("--forca", 0.75f))
                        .GetAwaiter().GetResult();
                    p.Textura = r.Textura;
                    p.TexturaMudou();
                    Salvar(p, $"repintado ({r.TexelsMudados} texels; pedido de imagem: {r.PromptImagem})");
                    Console.WriteLine("[EDITOR OK]");
                    return 0;
                }
                case "cabelo":
                {
                    PersonagemEditavel p = Abrir();
                    Aparencia.PorCabelo(p, Opt("--estilo") ?? "curto", F("--comprimento", 0.15f), F("--volume", 1f), Cor(Opt("--cor"), EditorDemo.CorCabelo), !Tem("--sem-mechas"));
                    Salvar(p, "cabelo");
                    return 0;
                }
                case "barba":
                {
                    PersonagemEditavel p = Abrir();
                    Aparencia.PorBarba(p, Opt("--estilo") ?? "cheia", Cor(Opt("--cor"), EditorDemo.CorCabelo), F("--comprimento", 0.04f));
                    Salvar(p, "barba");
                    return 0;
                }
                case "sobrancelhas":
                {
                    PersonagemEditavel p = Abrir();
                    Aparencia.PorSobrancelhas(p, Opt("--estilo") ?? "normal", Cor(Opt("--cor"), EditorDemo.CorCabelo));
                    Salvar(p, "sobrancelhas");
                    return 0;
                }
                case "rosto" when Opt("--controle") is { } ctl:
                {
                    PersonagemEditavel p = Abrir();
                    Aparencia.Rosto(p, ctl, F("--valor", 0.5f));
                    p.Mudou();
                    Salvar(p, $"rosto: {ctl}");
                    return 0;
                }
                case "idade":
                {
                    PersonagemEditavel p = Abrir();
                    Aparencia.Idade(p, F("--valor", 0.5f));
                    Salvar(p, "idade");
                    return 0;
                }
                case "altura" when Opt("--metros") is not null:
                {
                    PersonagemEditavel p = Abrir();
                    p.MudarAltura(F("--metros", 1.75f));
                    Salvar(p, string.Create(CultureInfo.InvariantCulture, $"altura {p.Altura:0.00} m"));
                    return 0;
                }
                case "cor" when Opt("--faixa") is { } fx && Opt("--cor") is { } hex:
                {
                    PersonagemEditavel p = Abrir();
                    FaixaCor f = Enum.Parse<FaixaCor>(fx.Replace("roupa", "Roupa", StringComparison.OrdinalIgnoreCase), ignoreCase: true);
                    p.CoresFaixa[f] = Cor(hex, Vector3.One);
                    Salvar(p, $"a cor da faixa {f}");
                    return 0;
                }
                case "prender" when Opt("--obj") is { } obj && Opt("--encaixe") is { } enc:
                {
                    PersonagemEditavel p = Abrir();
                    LoadedModel lm = ModelLoader.Load(Path.GetFullPath(obj));
                    var m = new SceneMesh();
                    foreach (SceneMesh parte in lm.Meshes)
                    {
                        int b0 = m.Positions.Count;
                        m.Positions.AddRange(parte.Positions);
                        m.Triangles.AddRange(parte.Triangles.Select(t => t with { I0 = t.I0 + b0, I1 = t.I1 + b0, I2 = t.I2 + b0 }));
                    }
                    if (m.Triangles.Count == 0) throw new IaException($"{obj} não tem triângulos.");
                    // o objeto vem nos eixos do PS1 (Y para baixo): para o espaço do editor (Y para cima), um giro de 180° em Z
                    var pos = m.Positions.Select(v => new Vector3(-v.X, -v.Y, v.Z)).ToList();
                    Encaixes.Prender(p, Opt("--nome") ?? Path.GetFileNameWithoutExtension(obj), enc, pos, [.. m.Triangles.Select(t => (t.I0, t.I1, t.I2))],
                        [.. m.Triangles.Select(t => new Vector3(t.R, t.G, t.B) / 255f)]);
                    Salvar(p, $"preso em {enc}");
                    return 0;
                }
                case "expressao" when Opt("--nome") is { } nome:
                {
                    PersonagemEditavel p = Abrir();
                    if (!Expressoes.Prontas.TryGetValue(nome, out OperacaoMalha[]? ops)) throw new IaException($"Expressões prontas: {string.Join(", ", Expressoes.Prontas.Keys)}.");
                    Expressoes.Criar(p, nome, ops);
                    Salvar(p, $"a expressão {nome}");
                    return 0;
                }
                case "variacoes" when livres.Count >= 2:
                {
                    PersonagemEditavel p = Abrir();
                    DestinoPersonagem d = Opt("--destino") switch { "jogador" => DestinoPersonagem.Ps2Jogador, "ps1" => DestinoPersonagem.Ps1, _ => DestinoPersonagem.Ps2Ator };
                    List<VariacaoNpc> vs = Variacoes.Gerar(p, (int)F("--n", 5), (int)F("--semente", 1), d, forma: !Tem("--so-cores"));
                    foreach (VariacaoNpc v in vs)
                    {
                        string dir = Path.Combine(Path.GetFullPath(livres[1]), v.Personagem.Nome);
                        v.Personagem.Salvar(dir);
                        Console.WriteLine($"  {v.Personagem.Nome}: {v.Descricao}");
                    }
                    Console.WriteLine("[EDITOR OK]");
                    return 0;
                }
                case "ps2" when livres.Count >= 2:
                {
                    PersonagemEditavel p = Abrir();
                    string projeto = Path.GetFullPath(livres[1]);
                    bool jogador = Tem("--jogador");
                    string? ator = Opt("--ator");
                    if (!jogador && ator == null) return UsoEditor();
                    // PA3: --arma baixa|pronta [--olhar] [--duas-maos]: a espera das peças presas na mão
                    if (Opt("--arma") is { } espera)
                    {
                        if (espera is not (EsperaArma.Baixa or EsperaArma.Pronta)) return UsoEditor();
                        foreach (PecaPresa pc in p.Pecas.Where(x => EsperaArma.LadoDaMao(x.Encaixe) != ' '))
                            (pc.Espera, pc.OlharLados, pc.DuasMaos) = (espera, Tem("--olhar"), Tem("--duas-maos"));
                    }
                    int nCores = (int)F("--cores", 0);
                    List<IReadOnlyDictionary<FaixaCor, Vector3>> cores = [.. EditorDemo.Variacoes().Take(nCores)];
                    if (nCores > cores.Count)
                        cores.AddRange(Variacoes.Gerar(p, nCores - cores.Count, (int)F("--semente", 1), DestinoPersonagem.Ps2Ator, forma: false)
                            .Select(v => (IReadOnlyDictionary<FaixaCor, Vector3>)v.Personagem.CoresFaixa));
                    var (r, info) = ConstrucaoConsole.Ps2(p, jogador ? IaHumano.MaxTriangulos : IaHumano.MaxTriangulosAtor,
                        Tem("--extras") ? [.. ReducaoConsole.ExtrasPs2(p.Edicao.Familia), .. (Tem("--sem-dedos") ? [] : AnimacaoEdicao.DedosPs2(p.Edicao))]
                        : Tem("--sem-dedos") ? ReducaoConsole.ExtrasBoca(p.Edicao) : null, cores);
                    string tmp = Path.Combine(pasta, jogador ? "jogador_ps2.glb" : $"ator_{IaOrquestrador.Slug(ator!)}.glb");
                    File.WriteAllBytes(tmp, r.Glb);
                    string onde = jogador ? IaHumano.UsarComoJogador(projeto, tmp) : "ator " + IaHumano.UsarComoAtor(projeto, tmp, ator!);
                    foreach (string a in info.Avisos) Console.WriteLine("  aviso: " + a);
                    Console.WriteLine($"  PS2: {info.Triangulos} triângulos, {info.Ossos} ossos, {info.Pecas} peças, {1 + cores.Count} paletas; {onde}");
                    Console.WriteLine("[EDITOR OK]");
                    return 0;
                }
                case "ps1" when livres.Count >= 2:
                {
                    PersonagemEditavel p = Abrir();
                    if (Opt("--nome") is { } nn) p.Nome = nn;
                    string arq = ConstrucaoConsole.SalvarPs1(Path.GetFullPath(livres[1]), p, out ConstrucaoResultado info, PaletasPs1(p, (int)F("--cores", 0)), Tem("--dedos"), !Tem("--sem-rosto"),
                        (int)F("--triangulos", Ps1Engine.Core.World.CharacterBuilder.MaxTriangles),
                        Opt("--retrato") is { } ret ? File.ReadAllBytes(ret) : null);
                    foreach (string a in info.Avisos) Console.WriteLine("  aviso: " + a);
                    // as peças que o jogo desenha (as que têm malha; as vazias só servem de junta)
                    int comMalha = Ps1Engine.Core.World.CharacterBuilder.Load(arq).Objects.Count(o => o.Mesh.Triangles.Count > 0);
                    Console.WriteLine($"  PS1: {info.Triangulos} triângulos, {comMalha} peças com malha (com {info.Pecas} peças presas nos ossos); {arq}");
                    Console.WriteLine("[EDITOR OK]");
                    return 0;
                }
                default:
                    return UsoEditor();
            }
        }
        catch (IaException e)
        {
            Console.Error.WriteLine("ERRO: " + e.Message);
            return 1;
        }
        IaFerramentas Ferramentas()
        {
            string root = RepoRoot() ?? throw new IaException("não achei a pasta do repositório (tools/ia).");
            IaFerramentas f = IaFerramentas.DoRepositorio(root);
            if (Environment.GetEnvironmentVariable("PS1_IA_DIR") is { Length: > 0 } fora && Directory.Exists(fora)) f = new IaFerramentas(fora, f.Workers);
            return f;
        }
    }

    /// <summary>As variações de cor do PS1 (a demonstração e, além dela, sorteadas).</summary>
    private static List<IReadOnlyDictionary<FaixaCor, Vector3>> PaletasPs1(PersonagemEditavel p, int n)
    {
        List<IReadOnlyDictionary<FaixaCor, Vector3>> cores = [.. EditorDemo.Variacoes().Take(n)];
        if (n > cores.Count)
            cores.AddRange(Variacoes.Gerar(p, n - cores.Count, 1, DestinoPersonagem.Ps1, forma: false).Select(v => (IReadOnlyDictionary<FaixaCor, Vector3>)v.Personagem.CoresFaixa));
        return cores;
    }

    private static int UsoEditor()
    {
        Console.Error.WriteLine("""
Uso: ps1cli editor <ação> <pasta> [opções]   (o editor de personagem, item 53)
  demo <pasta> | criar <pasta> --pronto Humano | criar <pasta> --ia <pasta do personagem por IA> | info <pasta>
  ops <pasta> --alvo BícepsE (--json '{"operacoes":[...]}' | --pedido "engrossa") [--aplicar]
  textura <pasta> --alvo Peito --pedido "camisa rasgada" [--forca 0.75]
  cabelo|barba|sobrancelhas <pasta> --estilo <estilo> [--cor RRGGBB]   rosto <pasta> --controle "nariz grande" --valor 0.5
  cor <pasta> --faixa pele|olhos|cabelo|roupa1|roupa2 --cor RRGGBB   idade <pasta> --valor 0.6   altura <pasta> --metros 0.9
  prender <pasta> --obj objeto.obj --encaixe MãoD [--nome Espada]   expressao <pasta> --nome sorriso
  variacoes <pasta> <saida> [--n 5] [--semente 1] [--destino ator|jogador|ps1] [--so-cores]
  ps2 <pasta> <projeto PS2> (--jogador | --ator nome) [--cores 3] [--extras] [--sem-dedos] [--arma baixa|pronta [--olhar] [--duas-maos]]
  mandibula <arquivo.glb> [--saida novo.glb]   (o osso da mandíbula num .glb pronto, para o lip-sync)
  ps1 <pasta> <projeto PS1> [--nome jogador] [--cores 3] [--dedos] [--sem-rosto] [--triangulos 600] [--retrato rosto.png]
""");
        return 2;
    }
}
