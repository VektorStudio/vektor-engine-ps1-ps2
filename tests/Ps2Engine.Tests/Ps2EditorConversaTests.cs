using System.Numerics;
using EngineTests.Comum;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace Ps2Engine.Tests;

/// <summary>
/// O editor de personagem (item 53) pela conversa e o que acelera: a malha (53d), a textura (53c), o histórico, a
/// biblioteca, as variações e as expressões (53e) e a aparência (53f). As IAs são o executor falso; as contas conferidas
/// por um caminho à parte.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2EditorConversaTests(ITestOutputHelper output)
{
    private readonly IaFerramentas _f = new(Path.Combine(Path.GetTempPath(), "ia_falsa"), Path.Combine(Path.GetTempPath(), "ia_falsa_workers"));

    private static PersonagemEditavel Novo() => Ps2EditorPersonagemTests.Editavel();

    private static float DistSeg(Vector3 p, OssoEditado o) => EsqueletoEdicao.DistSegmento(p, o.Inicio, o.Fim);

    /// <summary>As arestas usadas por um triângulo só (a borda aberta da malha).</summary>
    private static int Abertas(PersonagemEditavel p)
    {
        var uso = new Dictionary<(int, int), int>();
        foreach (var (a, b, c) in p.Tris)
            foreach (var (x, y) in new[] { (a, b), (b, c), (c, a) })
            {
                var k = x < y ? (x, y) : (y, x);
                uso[k] = uso.GetValueOrDefault(k) + 1;
            }
        return uso.Count(kv => kv.Value == 1);
    }

    /// <summary>
    /// 53d: "engrossa bem os dois bíceps" vira a lista conferida (engrossar + espelhar) pelo intérprete próprio (sem a
    /// IA: o Qwen pequeno errou este pedido na prova com as IAs de verdade), mostrada em português; aplicada pelo
    /// histórico, os vértices do bíceps se afastam do eixo do braço (a conta à parte: a distância ao osso antes e depois)
    /// e os de fora das duas regiões não mexem. Desfazer volta ao de antes. Um pedido sem palavra conhecida vai para a IA,
    /// com a resposta presa ao esquema.
    /// </summary>
    [Fact]
    public async Task TheMeshConversationThickensBothBicepsAndNothingElse()
    {
        var x = new IaExecutorFalso { RespostaTexto = """{"operacoes":[{"op":"engrossar","alvo":"BícepsE","valor":1.4},{"op":"espelhar","alvo":"","valor":1}]} [end of text]""" };
        PersonagemEditavel p = Novo();
        var conv = new ConversaEditor(_f, x);
        var (ops, probs) = await conv.PedirOperacoesAsync(p, "BícepsE", "engrossa bem os dois bíceps");
        Assert.Empty(probs);
        Assert.Equal("pelo texto", conv.UltimaOrigem);
        Assert.Empty(x.Chamadas);
        List<string> texto = MalhaOps.Descrever(ops);
        output.WriteLine(string.Join(" | ", texto));
        Assert.Equal(["Engrossar BícepsE em 45%", "Repetir tudo no outro lado"], texto);
        // sem palavra conhecida: a IA (o executor falso), presa ao esquema JSON
        var (opsIa, probsIa) = await conv.PedirOperacoesAsync(p, "BícepsE", "deixa como o de um herói de desenho");
        Assert.Empty(probsIa);
        Assert.Equal("pela IA", conv.UltimaOrigem);
        var llama = x.Chamadas.Single(c => Path.GetFileName(c.Programa).StartsWith("llama", StringComparison.Ordinal)).Args.ToList();
        Assert.Contains("-jf", llama);
        string prompt = llama[llama.IndexOf("-p") + 1];
        Assert.Contains("BícepsE", prompt, StringComparison.Ordinal);
        Assert.Contains("deixa como o de um herói de desenho", prompt, StringComparison.Ordinal);
        Assert.Equal(["Engrossar BícepsE em 40%", "Repetir tudo no outro lado"], MalhaOps.Descrever(opsIa));

        var h = new Historico(p);
        EsqueletoEditado e = p.Edicao;
        float[] wE = e.PesoRegiao(e.Regiao("BícepsE"), p.Pos), wD = e.PesoRegiao(e.Regiao("BícepsD"), p.Pos);
        PersonagemEditavel depois = h.Mudar("engrossar o bíceps", q => MalhaOps.Aplicar(q, ops));
        OssoEditado bE = e.Ossos[e.Osso("BraçoE")], bD = e.Ossos[e.Osso("BraçoD")];
        int vE = Enumerable.Range(0, wE.Length).MaxBy(v => wE[v]), vD = Enumerable.Range(0, wD.Length).MaxBy(v => wD[v]);
        output.WriteLine($"bíceps E: peso {wE[vE]:0.00}, {DistSeg(p.Pos[vE], bE):0.000} → {DistSeg(depois.Pos[vE], bE):0.000} m");
        Assert.True(DistSeg(depois.Pos[vE], bE) > DistSeg(p.Pos[vE], bE) * (1 + 0.2f * wE[vE]));
        Assert.True(DistSeg(depois.Pos[vD], bD) > DistSeg(p.Pos[vD], bD) * (1 + 0.2f * wD[vD]));
        // fora das regiões (e longe da borda) nada mexe
        int fora = 0;
        for (int v = 0; v < p.Pos.Count; v++)
            if (wE[v] == 0 && wD[v] == 0 && p.Pos[v] != depois.Pos[v]) fora++;
        Assert.Equal(0, fora);
        Assert.Equal(p.Tris.Count, depois.Tris.Count);
        var (antes, dep, txt) = h.AntesDepois!.Value;
        Assert.Equal("engrossar o bíceps", txt);
        Assert.Equal(p.Pos, antes.Pos);
        Assert.True(h.PodeDesfazer);
        Assert.Equal(p.Pos, h.Desfazer().Pos);
        Assert.Equal(dep.Pos, h.Refazer().Pos);
    }

    /// <summary>
    /// 53d: o intérprete próprio dos pedidos comuns (a tabela abaixo é a conta à parte: o que cada frase tem de virar).
    /// Frase sem palavra conhecida = null (vai para a IA).
    /// </summary>
    [Theory]
    [InlineData("engrossa os dois bíceps um pouco", "engrossar 1.12|espelhar 1")]
    [InlineData("deixa bem mais fino", "afinar 0.72")]
    [InlineData("mais comprido", "alongar 1.2")]
    [InlineData("encurta um pouco", "alongar 0.93")]
    [InlineData("nariz maior", "escalar 1.15")]
    [InlineData("orelhas muito menores", "escalar 0.72")]
    [InlineData("inclina pra trás", "inclinar -15")]
    [InlineData("suaviza a barriga", "suavizar 2")]
    [InlineData("mais detalhe na cabeça", "subdividir 1")]
    [InlineData("simplifica bastante", "reduzir 0.4")]
    [InlineData("derrete tudo", "")]
    public void ThePortugueseInterpreterMapsTheCommonRequests(string pedido, string esperado)
    {
        List<OperacaoMalha>? ops = MalhaOps.Interpretar(pedido, "BícepsE");
        string r = ops == null ? "" : string.Join("|", ops.Select(o => o.Op + " " + o.Valor.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(esperado, r);
        if (ops != null) Assert.Empty(MalhaOps.Conferir(Novo(), ops));
    }

    /// <summary>53d: o que a IA inventar (uma operação que não existe, uma parte que não existe, um valor fora da faixa) é recusado com o motivo.</summary>
    [Fact]
    public async Task InventedOperationsAreRefused()
    {
        var x = new IaExecutorFalso { RespostaTexto = """{"operacoes":[{"op":"derreter","alvo":"BraçoE","valor":1},{"op":"escalar","alvo":"Asa","valor":1.2},{"op":"alongar","alvo":"BraçoE","valor":5},{"op":"inclinar","alvo":"Cabeça","valor":10,"eixo":"cima"}]}""" };
        PersonagemEditavel p = Novo();
        var (ops, probs) = await new ConversaEditor(_f, x).PedirOperacoesAsync(p, "BraçoE", "derrete o braço");
        output.WriteLine(string.Join("\n", probs));
        Assert.Equal(4, probs.Count);
        Assert.Contains(probs, s => s.Contains("derreter", StringComparison.Ordinal));
        Assert.Contains(probs, s => s.Contains("Asa", StringComparison.Ordinal));
        Assert.Contains(probs, s => s.Contains("fora de", StringComparison.Ordinal));
        Assert.Contains(probs, s => s.Contains("eixo", StringComparison.Ordinal));
        Assert.Throws<IaException>(() => MalhaOps.Aplicar(p, ops));
    }

    /// <summary>
    /// 53d: alongar o braço leva o cotovelo junto (a junta do antebraço no rig do console se afasta do ombro na mesma
    /// proporção) e o personagem continua abrindo no leitor do PS2 com a mão mais longe do ombro na pose T.
    /// </summary>
    [Fact]
    public void LengtheningTheArmMovesTheElbowJoint()
    {
        PersonagemEditavel p = Novo();
        int braco = Array.FindIndex(p.Rig.Ossos, o => o.Nome == "BraçoE"), ante = Array.FindIndex(p.Rig.Ossos, o => o.Nome == "AntebraçoE");
        float antes = Vector3.Distance(p.Rig.Ossos[braco].Liga.Translation, p.Rig.Ossos[ante].Liga.Translation);
        float maoAntes = p.Pos.Max(v => v.X);
        MalhaOps.Aplicar(p, [new OperacaoMalha("alongar", "BraçoE", 1.25f)]);
        float depois = Vector3.Distance(p.Rig.Ossos[braco].Liga.Translation, p.Rig.Ossos[ante].Liga.Translation);
        output.WriteLine($"ombro-cotovelo {antes:0.000} → {depois:0.000}");
        Assert.Equal(antes * 1.25f, depois, 3);
        Assert.True(p.Pos.Max(v => v.X) > maoAntes + 0.03f);
        // o Local do antebraço (o que o .glb grava) é a junta nova no espaço do braço
        Assert.Equal(depois, p.Rig.Ossos[ante].Local.Length(), 3);
        var (r, _) = ConstrucaoConsole.Ps2(p);
        string arq = Path.Combine(Path.GetTempPath(), $"ed53_{Guid.NewGuid():N}.glb");
        File.WriteAllBytes(arq, r.Glb);
        try { Assert.NotNull(Ps2Personagem.Ler(arq, [])); }
        finally { File.Delete(arq); }
    }

    /// <summary>53d: subdividir e reduzir a região não abrem buraco (as arestas de borda continuam as mesmas: o boneco é fechado) e o orçamento é conferido.</summary>
    [Fact]
    public void SubdivideAndReduceKeepTheMeshClosedAndTheBudgetIsChecked()
    {
        PersonagemEditavel p = Novo();
        int abertas = Abertas(p), t0 = p.Tris.Count;
        MalhaOps.Aplicar(p, [new OperacaoMalha("subdividir", "Cabeça")]);
        output.WriteLine($"subdividir: {t0} → {p.Tris.Count} triângulos, arestas abertas {abertas} → {Abertas(p)}");
        Assert.True(p.Tris.Count > t0 + 100);
        Assert.Equal(abertas, Abertas(p));
        Assert.Equal(p.Pos.Count, p.Rig.Pesos.Count);
        int t1 = p.Tris.Count;
        MalhaOps.Aplicar(p, [new OperacaoMalha("reduzir", "Cabeça", 0.5f)]);
        output.WriteLine($"reduzir: {t1} → {p.Tris.Count}");
        Assert.True(p.Tris.Count < t1 - 100);
        Assert.Equal(abertas, Abertas(p));
        Assert.Equal(p.Pos.Count, p.Rig.Pesos.Count);
        Assert.Equal(p.Tris.Count, p.St.Count);
        // o orçamento: o boneco passa do do PS1 e do ator, cabe no do jogador
        Assert.Null(MalhaOps.PassaDoOrcamento(p, DestinoPersonagem.Ps2Jogador));
        Assert.Contains("1500", MalhaOps.PassaDoOrcamento(p, DestinoPersonagem.Ps1), StringComparison.Ordinal);
    }

    /// <summary>
    /// 53c: a conversa da textura repinta só a camisa: o stable-diffusion.cpp recebe a imagem, a máscara e a força; fora da
    /// máscara os texels são idênticos aos de antes (conferido texel a texel), dentro mudam.
    /// </summary>
    [Fact]
    public async Task TheTextureConversationRepaintsOnlyThePart()
    {
        var x = new IaExecutorFalso { RespostaTexto = """{"prompt":"torn dirty shirt"}""" };
        PersonagemEditavel p = Novo();
        RepinturaResultado r = await new ConversaEditor(_f, x).RepintarAsync(p, "Peito", "camisa rasgada", forca: 0.8f);
        var sd = x.Chamadas.Single(c => Path.GetFileName(c.Programa).StartsWith("sd", StringComparison.Ordinal)).Args.ToList();
        Assert.Contains("-i", sd);
        Assert.Contains("--mask", sd);
        Assert.Equal("0.80", sd[sd.IndexOf("--strength") + 1]);
        Assert.StartsWith("torn dirty shirt", sd[sd.IndexOf("-p") + 1], StringComparison.Ordinal);
        using SKBitmap a = SKBitmap.Decode(p.Textura), b = SKBitmap.Decode(r.Textura), m = SKBitmap.Decode(r.Mascara);
        int fora = 0, dentro = 0, nDentro = 0;
        for (int y = 0; y < a.Height; y++)
            for (int xx = 0; xx < a.Width; xx++)
            {
                bool naMascara = m.GetPixel(xx, y).Red > 0;
                bool mudou = a.GetPixel(xx, y) != b.GetPixel(xx, y);
                if (!naMascara && mudou) fora++;
                if (naMascara)
                {
                    nDentro++;
                    if (mudou) dentro++;
                }
            }
        output.WriteLine($"máscara {nDentro} texels, {dentro} mudaram; fora {fora}");
        Assert.Equal(0, fora);
        Assert.True(dentro > nDentro / 4);
        Assert.Equal(r.TexelsMudados, dentro);
        // a máscara do peito não pega a cabeça nem as pernas: a conta à parte pelos triângulos de cada parte
        float[] mk = ConversaEditor.Mascara(p, "Peito", a.Width);
        EsqueletoEditado e = p.Edicao;
        float[] wc = e.PesoParte(e.Osso("Cabeça"), p.Pos.Count);
        int naCabeca = 0;
        for (int t = 0; t < p.Tris.Count; t++)
        {
            if (p.St[t] is not { } s || wc[p.Tris[t].A] < 0.99f || wc[p.Tris[t].B] < 0.99f || wc[p.Tris[t].C] < 0.99f) continue;
            Vector2 c = (s[0] + s[1] + s[2]) / 3 * a.Width;
            if (mk[(int)c.Y * a.Width + (int)c.X] >= 1) naCabeca++;
        }
        Assert.Equal(0, naCabeca);
        // sem textura (o pronto do Studio), a conversa explica
        await Assert.ThrowsAsync<IaException>(() => new ConversaEditor(_f, x).RepintarAsync(PersonagemEditavel.DePronto("Humano"), "Peito", "rasgada"));
    }

    /// <summary>
    /// 53e: a biblioteca guarda a cabeça de um e põe no encaixe de outro pela lista de operações; as variações de NPC
    /// saem diferentes, no orçamento do ator e iguais com a mesma semente.
    /// </summary>
    [Fact]
    public void LibraryAndNpcVariations()
    {
        string pasta = Path.Combine(Path.GetTempPath(), $"bib53_{Guid.NewGuid():N}");
        try
        {
            var bib = new BibliotecaPartes(pasta);
            PersonagemEditavel p = Novo();
            bib.GuardarParte(p, "Cabeça", "Cabeça", "Cabeça do boneco");
            var (pos, tris) = Ps2EditorPersonagemTests.Caixa(new Vector3(0.25f, 0.06f, 0.25f));
            bib.Guardar(new PecaPresa { Nome = "Chapéu", Encaixe = "Cabeça", Pos = pos, Tris = tris, CorTri = [.. tris.Select(_ => new Vector3(0.3f, 0.2f, 0.1f))], Faixa = FaixaCor.Roupa2 });
            Assert.Equal(["Cabeça do boneco", "Chapéu"], bib.Nomes());
            PersonagemEditavel outro = PersonagemEditavel.DePronto("Humano");
            MalhaOps.Aplicar(outro, [new OperacaoMalha("por_peca", Peca: "Chapéu", Encaixe: "Cabeça")], bib);
            Assert.Equal("Chapéu", outro.Pecas.Single().Nome);
            MalhaOps.Aplicar(outro, [new OperacaoMalha("tirar_peca", Peca: "Chapéu")], bib);
            Assert.Empty(outro.Pecas);

            List<VariacaoNpc> v = Variacoes.Gerar(p, 5, 42, DestinoPersonagem.Ps2Ator, biblioteca: bib);
            Assert.Equal(5, v.Count);
            foreach (VariacaoNpc x in v)
            {
                output.WriteLine($"{x.Personagem.Nome}: {x.Personagem.Triangulos} triângulos; {x.Descricao}");
                Assert.True(x.Personagem.Triangulos <= IaHumano.MaxTriangulosAtor);
            }
            Assert.Equal(5, v.Select(x => string.Join(",", x.Personagem.CoresFaixa.Values)).Distinct().Count());
            List<VariacaoNpc> denovo = Variacoes.Gerar(p, 5, 42, DestinoPersonagem.Ps2Ator, biblioteca: bib);
            Assert.Equal(v[3].Personagem.Pos, denovo[3].Personagem.Pos);
            Assert.Equal(v[3].Descricao, denovo[3].Descricao);
            // e cada uma vira um ator que o PS2 lê
            var (r, info) = ConstrucaoConsole.Ps2(v[0].Personagem, IaHumano.MaxTriangulosAtor);
            string arq = Path.Combine(pasta, "npc.glb");
            File.WriteAllBytes(arq, r.Glb);
            Assert.NotNull(Ps2Personagem.Ler(arq, []));
            Assert.True(info.Triangulos <= IaHumano.MaxTriangulosAtor);
        }
        finally
        {
            if (Directory.Exists(pasta)) Directory.Delete(pasta, true);
        }
    }

    /// <summary>
    /// 53e: as expressões viram alvos de morph do .glb que o leitor do PS2 entende (os nomes e os deslocamentos: a conta à
    /// parte é a diferença das posições antes e depois das operações), só na cabeça.
    /// </summary>
    [Fact]
    public void ExpressionsBecomeMorphTargetsOnTheHead()
    {
        PersonagemEditavel p = Novo();
        foreach (var (nome, ops) in Expressoes.Prontas) Expressoes.Criar(p, nome, ops);
        Assert.Equal(Expressoes.Prontas.Count, p.Expressoes.Count);
        float[] cab = p.Edicao.PesoParte(p.Edicao.Osso("Pescoço"), p.Pos.Count);
        IaGlbMorph boca = p.Expressoes.Single(m => m.Nome == "boca aberta");
        Assert.True(boca.Delta.Max(d => d.Length()) > 0.005f);
        for (int v = 0; v < p.Pos.Count; v++)
            if (cab[v] == 0) Assert.Equal(Vector3.Zero, boca.Delta[v]);
        var (r, _) = ConstrucaoConsole.Ps2(p);
        string arq = Path.Combine(Path.GetTempPath(), $"ed53_{Guid.NewGuid():N}.glb");
        File.WriteAllBytes(arq, r.Glb);
        try
        {
            Ps2PersonagemDados d = Ps2Personagem.Ler(arq, [])!;
            Assert.Equal(Expressoes.Prontas.Keys.Order(), d.Morphs!.Select(m => m.Nome).Order());
            Ps2PersMorph dm = d.Morphs!.Single(m => m.Nome == "boca aberta");
            // o leitor reescala para 1,70 m: o maior deslocamento na mesma proporção
            float escala = Ps2Personagem.Altura / 1.75f;
            Assert.Equal(boca.Delta.Max(x => x.Length()) * escala, dm.Delta.Max(x => x.Length()), 2);
        }
        finally
        {
            File.Delete(arq);
        }
    }

    /// <summary>
    /// 53f: cada estilo de cabelo vira uma peça presa à cabeça na faixa do cabelo, de poucos polígonos e fora da cabeça; o
    /// longo cai abaixo do queixo; a barba e as sobrancelhas pintadas mudam junto com a cor do cabelo pela faixa.
    /// </summary>
    [Fact]
    public void HairBeardEyebrowsFollowTheHairBand()
    {
        PersonagemEditavel p = Novo();
        Aparencia.Cabeca cab = Aparencia.MedirCabeca(p);
        foreach (string estilo in Aparencia.EstilosCabelo.Where(s => s != "careca"))
        {
            PecaPresa c = Aparencia.PorCabelo(p, estilo, 0.3f, 1.2f, new Vector3(0.3f, 0.2f, 0.1f))!;
            Matrix4x4 m = Encaixes.Mundo(p, c);
            var mundo = c.Pos.Select(v => Vector3.Transform(v, m)).ToList();
            output.WriteLine($"{estilo}: {c.Tris.Count} triângulos, de {mundo.Min(v => v.Y):0.00} a {mundo.Max(v => v.Y):0.00} m");
            Assert.Equal(FaixaCor.Cabelo, c.Faixa);
            Assert.InRange(c.Tris.Count, 20, 400);
            Assert.True(mundo.Max(v => v.Y) > cab.Centro.Y + cab.Raio.Y * 0.95f, $"{estilo}: o cabelo não cobre o alto da cabeça");
            if (estilo == "longo") Assert.True(mundo.Min(v => v.Y) < cab.Queixo - 0.1f);
            Assert.Single(p.Pecas, x => x.Tipo == "cabelo");
        }
        Assert.Null(Aparencia.PorCabelo(p, "careca", 0, 1, Vector3.Zero));
        Assert.DoesNotContain(p.Pecas, x => x.Tipo == "cabelo");
        // o rosto do boneco tem poucos vértices (caixas): subdividido 2 vezes, como uma malha de IA tem
        MalhaOps.Aplicar(p, [new OperacaoMalha("subdividir", "Cabeça"), new OperacaoMalha("subdividir", "Cabeça")]);
        foreach (string b in Aparencia.EstilosBarba.Where(s => s is not "nenhuma" and not "por fazer"))
        {
            Aparencia.PorBarba(p, b, new Vector3(0.2f, 0.15f, 0.1f));
            PecaPresa barba = Assert.Single(p.Pecas, x => x.Tipo == "barba");
            output.WriteLine($"barba {b}: {barba.Tris.Count} triângulos");
        }
        Aparencia.PorBarba(p, "nenhuma", Vector3.Zero);
        Aparencia.PorSobrancelhas(p, "grossa", new Vector3(0.1f, 0.08f, 0.05f));
        Assert.NotNull(p.FaixaTexel);
        int marcados = p.FaixaTexel!.Count(b => b == (byte)FaixaCor.Cabelo + 1);
        Assert.True(marcados > 5, $"{marcados} texels das sobrancelhas na faixa do cabelo");
        // trocar a cor do cabelo pinta as sobrancelhas (os texels marcados) e não o resto do rosto
        p.CoresFaixa[FaixaCor.Cabelo] = new Vector3(0.9f, 0.1f, 0.1f);
        PersonagemEditavel r = PaletaFaixas.Aplicar(p);
        using SKBitmap a = SKBitmap.Decode(p.Textura), z = SKBitmap.Decode(r.Textura);
        int mudouMarcado = 0;
        for (int i = 0; i < p.FaixaTexel.Length; i++)
            if (p.FaixaTexel[i] == (byte)FaixaCor.Cabelo + 1 && a.GetPixel(i % a.Width, i / a.Width) != z.GetPixel(i % a.Width, i / a.Width)) mudouMarcado++;
        Assert.True(mudouMarcado > marcados / 2);
        // as orelhas pontudas mexem só nas orelhas
        PersonagemEditavel o = Novo();
        float[] wo = o.Edicao.PesoRegiao(o.Edicao.Regiao("OrelhaE"), o.Pos), wd = o.Edicao.PesoRegiao(o.Edicao.Regiao("OrelhaD"), o.Pos);
        var antes = o.Pos.ToList();
        Aparencia.Rosto(o, "orelhas pontudas", 1);
        for (int v = 0; v < antes.Count; v++)
            if (wo[v] == 0 && wd[v] == 0) Assert.Equal(antes[v], o.Pos[v]);
        Assert.Contains(Enumerable.Range(0, antes.Count), v => wo[v] > 0 && antes[v] != o.Pos[v]);
    }
}
