using System.Numerics;
using EngineTests.Comum;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Ps2;
using Xunit;
using Xunit.Abstractions;

namespace Ps2Engine.Tests;

/// <summary>
/// O editor de personagem (item 53) no PS2: o esqueleto de edição (53a) e a redução para 30 ossos e 2 pesos, os encaixes
/// (53b), a paleta por faixas (53f). As contas conferidas por um caminho à parte (o rig do <see cref="IaRig"/> direto, a
/// pose calculada osso a osso).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2EditorPersonagemTests(ITestOutputHelper output)
{
    /// <summary>O boneco do executor falso (caixas: pernas, pés, tronco, braços em T e cabeça) pela esteira do personagem por IA, 1,75 m.</summary>
    internal static IaHumanoBase Boneco(string esqueleto = "Humano") =>
        IaHumano.Preparar(IaExecutorFalso.MalhaBoneco(), IaExecutorFalso.Imagem(512, false), esqueleto, "Boneco", 1.75f);

    internal static PersonagemEditavel Editavel() => PersonagemEditavel.DeIa(Boneco());

    private static readonly string[] Pedidos =
    [
        "Mandíbula", "Pescoço", "Cabeça", "Peito", "Barriga", "Quadril",
        "OmbroE", "BraçoE", "AntebraçoE", "PulsoE", "MãoE", "CoxaE", "JoelhoE", "CanelaE", "TornozeloE", "PéE", "DedosPéE",
        "OmbroD", "BraçoD", "AntebraçoD", "PulsoD", "MãoD", "CoxaD", "JoelhoD", "CanelaD", "TornozeloD", "PéD", "DedosPéD",
    ];

    /// <summary>
    /// 53a: o esqueleto de edição do humano tem todos os ossos pedidos (os 5 dedos de 3 falanges nas duas mãos: 58 ossos),
    /// as regiões do bíceps, do tríceps e da barriga, e a redução sem extras devolve EXATAMENTE os pesos do rig (a conta à
    /// parte: o <see cref="IaRig.Fazer"/> rodado de novo na mesma malha).
    /// </summary>
    [Fact]
    public void TheHumanEditSkeletonHasFingersAndReducesBackToTheRig()
    {
        IaHumanoBase b = Boneco();
        EsqueletoEditado e = EsqueletoEdicao.Ajustar(b.Rig, b.Pos, b.Tris, "Humano");
        output.WriteLine($"{e.Ossos.Length} ossos de edição, {e.Regioes.Length} regiões");
        Assert.Equal(FamiliaEdicao.Humano, e.Familia);
        Assert.Equal(58, e.Ossos.Length);
        foreach (string n in Pedidos) Assert.True(e.Osso(n) >= 0, $"falta o osso {n}");
        foreach (string d in new[] { "Polegar", "Indicador", "Médio", "Anelar", "Mínimo" })
            foreach (string l in new[] { "E", "D" })
                for (int k = 1; k <= 3; k++) Assert.True(e.Osso($"{d}{k}{l}") >= 0, $"falta {d}{k}{l}");
        foreach (string rg in new[] { "BícepsE", "TrícepsE", "BícepsD", "TrícepsD", "Barriga", "Nariz", "OlhoE", "OrelhaD" }) Assert.True(e.Regiao(rg) >= 0, $"falta a região {rg}");
        // os dedos ficam depois do pulso, longe do ombro
        Vector3 ombro = e.Ossos[e.Osso("BraçoE")].Inicio;
        Assert.True(Vector3.Distance(e.Ossos[e.Osso("Médio3E")].Fim, ombro) > Vector3.Distance(e.Ossos[e.Osso("PulsoE")].Fim, ombro));
        Assert.True(e.Ossos[e.Osso("MãoE")].Inicio.X > 0.3f, "a mão esquerda fica em +X (na pose T)");
        Assert.True(e.Ossos[e.Osso("MãoD")].Inicio.X < -0.3f);
        // os pesos de edição somam o mesmo que os do rig
        for (int v = 0; v < b.Pos.Count; v++) Assert.Equal(b.Rig.Pesos[v].Pesos.Sum(), e.Pesos[v].Pesos.Sum(), 3);
        // a redução sem extras é o rig
        IaRigResultado r = ReducaoConsole.ParaPs2(e);
        IaRigResultado aparte = IaRig.Fazer(b.Pos, b.Tris, "Humano");
        Assert.Equal(aparte.Ossos.Select(o => o.Nome), r.Ossos.Select(o => o.Nome));
        for (int v = 0; v < b.Pos.Count; v++)
        {
            var w1 = aparte.Pesos[v].Ossos.Zip(aparte.Pesos[v].Pesos).ToDictionary(x => x.First, x => x.Second);
            var w2 = r.Pesos[v].Ossos.Zip(r.Pesos[v].Pesos).ToDictionary(x => x.First, x => x.Second);
            Assert.Equal(w1.Keys.Order(), w2.Keys.Order());
            foreach (int k in w1.Keys) Assert.Equal(w1[k], w2[k], 3);
        }
        Assert.Empty(ReducaoConsole.ConferirPs2(r));
    }

    /// <summary>
    /// 53a: a redução "completa" (os ossos do console mais pescoço, mandíbula, mãos, pés, ombros e peito) fica em 20 ossos,
    /// até 2 pesos, e o .glb abre no leitor do PS2 com as 2 pernas do IK e a cabeça. No "andar", os ossos extras seguem o
    /// pai: a mão fica à mesma distância do cotovelo em todos os quadros (a conta à parte, pela pose osso a osso).
    /// </summary>
    [Fact]
    public void TheFullReductionKeepsUpTo30BonesAndTheExtrasFollowTheParent()
    {
        PersonagemEditavel p = Editavel();
        var (r, info) = ConstrucaoConsole.Ps2(p, IaHumano.MaxTriangulos, ReducaoConsole.ExtrasPs2(FamiliaEdicao.Humano));
        Assert.Equal(20, info.Ossos);
        string arq = Path.Combine(Path.GetTempPath(), $"ed53_{Guid.NewGuid():N}.glb");
        File.WriteAllBytes(arq, r.Glb);
        try
        {
            var probs = new List<string>();
            Ps2PersonagemDados? d = Ps2Personagem.Ler(arq, probs);
            Assert.True(d != null, string.Join(" ", probs));
            Assert.Equal(20, d.NOssos);
            Assert.All(d.Pesos, w => Assert.Equal(255, w.Sum(x => x)));
            Assert.All(d.Pesos, w => Assert.Equal(0, w[2] + w[3]));
            Assert.Equal(2, d.Esqueleto!.Pernas.Count);
            Assert.True(d.Esqueleto.Cabeca >= 0);
            int mao = d.NomesOssos!.ToList().IndexOf("MãoE"), ante = d.NomesOssos!.ToList().IndexOf("AntebraçoE");
            Assert.True(mao >= 0 && ante >= 0);
            int andar = d.Clipes.FindIndex(c => c.Nome == "andar");
            // a junta da mão (no espaço de ligação) levada pela matriz da mão e pela do antebraço dá o mesmo ponto
            Vector3 jm = d.Esqueleto.Juntas[mao];
            for (int f = 0; f < d.Clipes[andar].Quadros.Count; f += 5)
            {
                Matrix4x4[] m = d.Clipes[andar].Quadros[f];
                Assert.True(Vector3.Distance(Vector3.Transform(jm, m[mao]), Vector3.Transform(jm, m[ante])) < 1e-3f, $"quadro {f}: a mão saiu do antebraço");
            }
        }
        finally
        {
            File.Delete(arq);
        }
        // mais de 30 é recusado
        string[] demais = [.. p.Edicao.Ossos.Select(o => o.Nome).Take(40)];
        Assert.Throws<IaException>(() => ReducaoConsole.ParaPs2(p.Edicao, demais));
    }

    /// <summary>53a: o bíceps pesa na frente do braço e o tríceps atrás (no boneco em T, a frente é +Z).</summary>
    [Fact]
    public void BicepsIsInFrontAndTricepsBehindTheUpperArm()
    {
        PersonagemEditavel p = Editavel();
        EsqueletoEditado e = p.Edicao;
        float[] bi = e.PesoRegiao(e.Regiao("BícepsE"), p.Pos), tri = e.PesoRegiao(e.Regiao("TrícepsE"), p.Pos);
        Vector3 Centro(float[] w)
        {
            Vector3 s = Vector3.Zero;
            float n = 0;
            for (int v = 0; v < w.Length; v++)
            {
                s += p.Pos[v] * w[v];
                n += w[v];
            }
            return s / n;
        }
        Assert.True(bi.Sum() > 1 && tri.Sum() > 1);
        Vector3 cb = Centro(bi), ct = Centro(tri);
        output.WriteLine($"bíceps {cb}, tríceps {ct}");
        Assert.True(cb.Z > ct.Z + 0.01f, "o bíceps fica na frente do tríceps");
        Assert.True(cb.X > 0.2f && ct.X > 0.2f, "os dois no braço esquerdo (+X)");
        // nenhum peso fora do braço esquerdo
        for (int v = 0; v < bi.Length; v++)
            if (bi[v] > 0) Assert.True(p.Pos[v].X > 0.1f);
    }

    /// <summary>53a: o cão vira o quadrúpede (coluna e cauda em 4, patas em 3 partes e o pé) e o corvo, o voador (asas em 3 partes).</summary>
    [Fact]
    public void TheDogAndTheCrowGetTheirFamilies()
    {
        PersonagemEditavel cao = PersonagemEditavel.DePronto("Cão monstro");
        EsqueletoEditado e = cao.Edicao;
        Assert.Equal(FamiliaEdicao.Quadrupede, e.Familia);
        foreach (string n in new[] { "Coluna1", "Coluna4", "Pescoço", "Cabeça", "Mandíbula", "Cauda1", "Cauda4", "CoxaFE", "CanelaFE", "MetaFE", "PéFE", "PéTD" })
            Assert.True(e.Osso(n) >= 0, $"falta {n}");
        Assert.Equal(27, e.Ossos.Length);
        Assert.Equal(12, ReducaoConsole.ParaPs2(e).Ossos.Length);
        Assert.True(ReducaoConsole.ParaPs2(e, ReducaoConsole.ExtrasPs2(FamiliaEdicao.Quadrupede)).Ossos.Length <= ReducaoConsole.MaxOssosPs2);
        PersonagemEditavel corvo = PersonagemEditavel.DePronto("Corvo");
        Assert.Equal(FamiliaEdicao.Voador, corvo.Edicao.Familia);
        foreach (string n in new[] { "Asa1E", "Asa2E", "Asa3E", "Asa3D", "Bico", "Cauda2" }) Assert.True(corvo.Edicao.Osso(n) >= 0, $"falta {n}");
        // a aranha: genérico, osso por osso
        PersonagemEditavel aranha = PersonagemEditavel.DePronto("Aranha gigante");
        Assert.Equal(FamiliaEdicao.Generico, aranha.Edicao.Familia);
        Assert.Equal(aranha.Rig.Ossos.Length, aranha.Edicao.Ossos.Length);
        // o monstro: o humano com asas, cauda e braços a mais, que voltam para o tronco e o quadril no console
        IaHumanoBase b = Boneco();
        EsqueletoEditado m = EsqueletoEdicao.Ajustar(b.Rig, b.Pos, b.Tris, "Humano", FamiliaEdicao.Monstro);
        Assert.True(m.Osso("AsaExtra3E") >= 0 && m.Osso("CaudaExtra4") >= 0 && m.Osso("AntebraçoExtraD") >= 0);
        string[] mapa = ReducaoConsole.Mapa(m, new HashSet<string>(b.Rig.Ossos.Select(o => o.Nome)));
        Assert.Equal("Tronco", mapa[m.Osso("AsaExtra3E")]);
        Assert.Equal("Quadril", mapa[m.Osso("CaudaExtra4")]);
    }

    /// <summary>
    /// 53b: uma espada presa à mão direita vira parte da malha com peso 1 no antebraço direito (o osso do console da mão);
    /// em todos os quadros do "andar" a ponta da espada fica à mesma distância do cotovelo (a conta à parte: as posições no
    /// jogo de cada quadro pelo <see cref="Ps2Personagem.PosicaoNoJogo"/>).
    /// </summary>
    [Fact]
    public void ASwordInTheRightHandFollowsTheForearm()
    {
        PersonagemEditavel p = Editavel();
        var (pos, tris) = Caixa(new Vector3(0.02f, 0.9f, 0.04f));
        PecaPresa espada = Encaixes.Prender(p, "Espada", "MãoD", pos, tris, [.. tris.Select(_ => new Vector3(0.6f, 0.6f, 0.65f))]);
        Assert.Equal(0, espada.Pos.Min(v => v.Y), 3); // a pega na origem
        Assert.Equal(0.9f, espada.Pos.Max(v => v.Y), 3); // o comprimento em +Y
        var (r, info) = ConstrucaoConsole.Ps2(p);
        Assert.Equal(1, info.Pecas);
        Assert.Equal(p.Tris.Count + tris.Count, info.Triangulos);
        string arq = Path.Combine(Path.GetTempPath(), $"ed53_{Guid.NewGuid():N}.glb");
        File.WriteAllBytes(arq, r.Glb);
        try
        {
            Ps2PersonagemDados d = Ps2Personagem.Ler(arq, [])!;
            int ante = d.NomesOssos!.ToList().IndexOf("AntebraçoD");
            // os vértices da espada: os que pesam 255 no antebraço e estão mais longe da junta dele
            var daEspada = Enumerable.Range(0, d.Pos.Count).Where(v => d.Ossos[v][0] == ante && d.Pesos[v][0] == 255).ToList();
            Vector3 cot = d.Esqueleto!.Juntas[ante];
            int ponta = daEspada.MaxBy(v => Vector3.Distance(d.Pos[v], cot));
            int andar = d.Clipes.FindIndex(c => c.Nome == "andar");
            float d0 = Vector3.Distance(Ps2Personagem.PosicaoNoJogo(d, andar, 0, ponta), Vector3.Transform(cot, d.Clipes[andar].Quadros[0][ante]));
            for (int f = 1; f < d.Clipes[andar].Quadros.Count; f++)
            {
                float df = Vector3.Distance(Ps2Personagem.PosicaoNoJogo(d, andar, f, ponta), Vector3.Transform(cot, d.Clipes[andar].Quadros[f][ante]));
                Assert.Equal(d0, df, 3);
            }
            // e a ponta mexe (o braço balança no andar)
            Vector3 a = Ps2Personagem.PosicaoNoJogo(d, andar, 0, ponta), z = Ps2Personagem.PosicaoNoJogo(d, andar, d.Clipes[andar].Quadros.Count / 2, ponta);
            Assert.True(Vector3.Distance(a, z) > 0.05f, "a espada não mexeu no andar");
        }
        finally
        {
            File.Delete(arq);
        }
        // o encaixe mais perto de um ponto solto ao lado da mão direita é a mão direita
        Vector3 mao = Encaixes.Ajustar(p.Edicao).Single(x => x.Nome == "MãoD").Espaco.Translation;
        Assert.Equal("MãoD", Encaixes.MaisPerto(p.Edicao, mao + new Vector3(0, 0.05f, 0.05f))!.Nome);
        Assert.Null(Encaixes.MaisPerto(p.Edicao, new Vector3(5, 5, 5)));
        Assert.Throws<IaException>(() => Encaixes.Prender(p, "x", "Rabo", pos, tris, [.. tris.Select(_ => Vector3.One)]));
    }

    /// <summary>Uma caixa de lados <paramref name="s"/> com o meio na origem (12 triângulos, para fora).</summary>
    internal static (List<Vector3>, List<(int, int, int)>) Caixa(Vector3 s)
    {
        var pos = new List<Vector3>();
        for (int i = 0; i < 8; i++) pos.Add(new Vector3((i & 1) != 0 ? s.X / 2 : -s.X / 2, (i & 2) != 0 ? s.Y / 2 : -s.Y / 2, (i & 4) != 0 ? s.Z / 2 : -s.Z / 2));
        List<(int, int, int)> tris = [(0, 2, 1), (1, 2, 3), (4, 5, 6), (5, 7, 6), (0, 1, 4), (1, 5, 4), (2, 6, 3), (3, 6, 7), (0, 4, 2), (2, 4, 6), (1, 3, 5), (3, 7, 5)];
        return (pos, tris);
    }

    /// <summary>
    /// 53f: a paleta por faixas. A textura em índices de 8 bits põe cada texel no trecho da faixa dele (a conta à parte: o
    /// mapa de faixas pintado de novo e comparado), e a variação com a pele trocada só muda as 48 entradas da pele.
    /// </summary>
    [Fact]
    public void ThePaletteByBandsChangesOnlyTheBandEntries()
    {
        PersonagemEditavel p = Editavel();
        Assert.NotNull(p.Textura);
        Assert.Contains(FaixaCor.Pele, p.FaixaTri);
        Assert.Contains(FaixaCor.Roupa1, p.FaixaTri);
        Assert.Contains(FaixaCor.Roupa2, p.FaixaTri);
        TexturaIndexada t = PaletaFaixas.Indexar(p, 8);
        FaixaCor[] mapa = PaletaFaixas.MapaDeFaixas(p, t.Lado);
        for (int i = 0; i < mapa.Length; i++)
        {
            var (ini, tam) = PaletaFaixas.Faixa(mapa[i], 8);
            Assert.InRange(t.Indices[i], ini, ini + tam - 1);
        }
        Vector3[] v = PaletaFaixas.Variacao(t, new Dictionary<FaixaCor, Vector3> { [FaixaCor.Pele] = new(0.35f, 0.22f, 0.15f) });
        var (pi, pt) = PaletaFaixas.Faixa(FaixaCor.Pele, 8);
        int mudou = 0;
        for (int k = 0; k < 256; k++)
        {
            if (k >= pi && k < pi + pt) { if (v[k] != t.Paleta[k]) mudou++; }
            else Assert.Equal(t.Paleta[k], v[k]);
        }
        Assert.True(mudou > 0, "a pele não mudou");
        // a de 4 bits: 16 entradas, cada faixa no trecho dela
        TexturaIndexada t4 = PaletaFaixas.Indexar(p, 4);
        Assert.All(t4.Indices, x => Assert.InRange(x, 0, 15));
        // trocar a cor da roupa 1 muda a textura só nos texels da roupa 1
        p.CoresFaixa[FaixaCor.Roupa1] = new Vector3(0.8f, 0.1f, 0.1f);
        PersonagemEditavel r = PaletaFaixas.Aplicar(p);
        using var a = SkiaSharp.SKBitmap.Decode(p.Textura);
        using var b = SkiaSharp.SKBitmap.Decode(r.Textura);
        int fora = 0, dentro = 0;
        for (int i = 0; i < mapa.Length; i++)
        {
            bool dif = a.GetPixel(i % t.Lado, i / t.Lado) != b.GetPixel(i % t.Lado, i / t.Lado);
            if (mapa[i] == FaixaCor.Roupa1) dentro += dif ? 1 : 0;
            else fora += dif ? 1 : 0;
        }
        Assert.Equal(0, fora);
        Assert.True(dentro > 0);
    }

    /// <summary>
    /// 53f no PS2: o personagem com cabelo e 3 variações de cor sai com a textura em índices e 4 CLUTs. O leitor do PS2
    /// usa os índices como estão; o cabelo (uma peça) aponta para texels da faixa do cabelo; e a variação que troca o
    /// cabelo muda só as entradas da faixa do cabelo (a conta à parte: a CLUT de cada paleta comparada entrada a entrada).
    /// O C gerado (o jogador e o ator) e o bloco do pacote levam as paletas.
    /// </summary>
    [Fact]
    public void TheEditedCharacterCarriesBandPalettesToThePs2()
    {
        PersonagemEditavel p = Editavel();
        Aparencia.PorCabelo(p, "curto", 0.1f, 1f, new Vector3(0.25f, 0.15f, 0.08f));
        var vars = new List<IReadOnlyDictionary<FaixaCor, Vector3>>
        {
            new Dictionary<FaixaCor, Vector3> { [FaixaCor.Cabelo] = new(0.9f, 0.85f, 0.4f) },
            new Dictionary<FaixaCor, Vector3> { [FaixaCor.Roupa1] = new(0.7f, 0.1f, 0.1f), [FaixaCor.Pele] = new(0.4f, 0.27f, 0.18f) },
            new Dictionary<FaixaCor, Vector3> { [FaixaCor.Roupa2] = new(0.1f, 0.3f, 0.6f) },
        };
        var (r, info) = ConstrucaoConsole.Ps2(p, IaHumano.MaxTriangulos, null, vars);
        Assert.Empty(info.Avisos.Where(a => a.Contains("sem lugar", StringComparison.Ordinal)));
        string arq = Path.Combine(Path.GetTempPath(), $"ed53_{Guid.NewGuid():N}.glb");
        File.WriteAllBytes(arq, r.Glb);
        try
        {
            Ps2PersonagemDados d = Ps2Personagem.Ler(arq, [])!;
            Assert.NotNull(d.Paletas);
            Assert.Equal(4, d.Paletas!.Count);
            Assert.Equal(d.Textura!.Clut, d.Paletas[0]);
            int lado = d.Textura.Lado;
            // a faixa de cada entrada da CLUT (na ordem CSM1 do GS)
            FaixaCor FaixaDa(int pos)
            {
                int i = Enumerable.Range(0, 256).First(k => Ps2Projeto.PosicaoClut(k) == pos);
                return PaletaFaixas.Todas.First(f => PaletaFaixas.Faixa(f, 8) is var (a, t) && i >= a && i < a + t);
            }
            for (int pos = 0; pos < 256; pos++)
            {
                FaixaCor f = FaixaDa(pos);
                if (f != FaixaCor.Cabelo) Assert.Equal(d.Paletas[0][pos], d.Paletas[1][pos]);
                if (f is not (FaixaCor.Roupa1 or FaixaCor.Pele)) Assert.Equal(d.Paletas[0][pos], d.Paletas[2][pos]);
                if (f != FaixaCor.Roupa2) Assert.Equal(d.Paletas[0][pos], d.Paletas[3][pos]);
            }
            Assert.NotEqual(d.Paletas[0], d.Paletas[1]);
            // o cabelo: os 12 vértices mais altos (o alto do cabelo passa da cabeça) apontam para texels da faixa do cabelo
            var (ini, tam) = PaletaFaixas.Faixa(FaixaCor.Cabelo, 8);
            foreach (int v in Enumerable.Range(0, d.Pos.Count).OrderByDescending(v => d.Pos[v].Y).Take(12))
            {
                Vector2 s = d.St![v];
                byte idx = d.Textura.Indices[(int)(s.Y * lado) * lado + (int)(s.X * lado)];
                Assert.InRange(idx, ini, ini + tam - 1);
            }
            // o C do jogador e do ator e o bloco do pacote
            string c = Ps2Personagem.Codigo(d);
            Assert.Contains("const int g_PersIaPaletasN = 4;", c, StringComparison.Ordinal);
            Assert.Contains("g_PersIaMorphDelta, 4, g_PersIaPaletas, ", c, StringComparison.Ordinal);
            byte[] bloco = Ps2Personagem.Bloco(d);
            Assert.Equal(4, BitConverter.ToInt32(bloco, 152));
            Assert.Equal(d.Paletas[3][^1], BitConverter.ToUInt32(bloco, bloco.Length - 4 - (bloco.Length % 16 == 0 ? 0 : 0)));
            var probs = new List<string>();
            string atores = Ps2Atores.Codigo([new AtorDef { Nome = "npc", Fonte = arq }], probs);
            Assert.Empty(probs);
            Assert.Contains("const int g_Ator0_PaletasN = 4;", atores, StringComparison.Ordinal);
            Assert.Contains("4, g_Ator0_Paletas, ", atores, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(arq);
        }
        // sem variações: a textura em índices, sem paletas a mais no jogo
        var (r0, _) = ConstrucaoConsole.Ps2(p);
        string a0 = Path.Combine(Path.GetTempPath(), $"ed53_{Guid.NewGuid():N}.glb");
        File.WriteAllBytes(a0, r0.Glb);
        try { Assert.Null(Ps2Personagem.Ler(a0, [])!.Paletas); }
        finally { File.Delete(a0); }
    }

    /// <summary>O edicao.json grava e lê de volta tudo (a malha, o rig, as peças, as expressões e as cores das faixas).</summary>
    [Fact]
    public void TheEditFileRoundTrips()
    {
        PersonagemEditavel p = Editavel();
        var (pos, tris) = Caixa(new Vector3(0.3f, 0.4f, 0.15f));
        Encaixes.Prender(p, "Mochila", "Costas", pos, tris, [.. tris.Select(_ => new Vector3(0.4f, 0.3f, 0.2f))], FaixaCor.Roupa2, deitar: false);
        p.Expressoes.Add(new IaGlbMorph("sorriso", [.. p.Pos.Select((_, i) => new Vector3(0, i % 7 == 0 ? 0.01f : 0, 0))]));
        p.CoresFaixa[FaixaCor.Pele] = new Vector3(0.5f, 0.4f, 0.3f);
        string dir = Path.Combine(Path.GetTempPath(), $"ed53_{Guid.NewGuid():N}");
        try
        {
            p.Salvar(dir);
            PersonagemEditavel q = PersonagemEditavel.Ler(dir)!;
            Assert.Equal(p.Pos, q.Pos);
            Assert.Equal(p.Tris, q.Tris);
            Assert.Equal(p.FaixaTri, q.FaixaTri);
            Assert.Equal(p.Rig.Ossos.Select(o => o.Liga), q.Rig.Ossos.Select(o => o.Liga));
            Assert.Equal(p.Rig.Clipes.Count, q.Rig.Clipes.Count);
            Assert.Equal(p.Rig.Clipes[1].Rot[3], q.Rig.Clipes[1].Rot[3]);
            Assert.Equal("Mochila", q.Pecas.Single().Nome);
            Assert.Equal(p.Expressoes[0].Delta, q.Expressoes[0].Delta);
            Assert.Equal(p.CoresFaixa[FaixaCor.Pele], q.CoresFaixa[FaixaCor.Pele]);
            Assert.Equal(p.Textura, q.Textura);
            Assert.Equal(p.Edicao.Ossos.Length, q.Edicao.Ossos.Length);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>
    /// DT-231: o boneco com os braços caídos (fora da pose T) não cai mais no ajuste pela caixa: o rig vai "pela forma"
    /// (o pescoço pela fatia mais fina, a mão pelo ponto mais longe do ombro por fora das pernas). A conta à parte: o
    /// pescoço do boneco é o topo da caixa do tronco (0,84 da altura); todo vértice da caixa da cabeça fica só na cabeça,
    /// nenhum do tronco pega a cabeça, a ponta de cada braço vai para o antebraço do lado certo, e no editor a parte
    /// "Peito" não pega a cabeça (o que a repintura do pescador pegava) e o aviso do rig some.
    /// </summary>
    [Fact]
    public void ArmsDownFitByShapeAndTheHeadStaysOutOfTheChest()
    {
        IaHumanoBase b = IaHumano.Preparar(IaExecutorFalso.MalhaBoneco(bracosCaidos: true), IaExecutorFalso.Imagem(512, false), "Humano", "Boneco", 1.75f);
        output.WriteLine(b.Rig.Ajuste);
        Assert.StartsWith("pela forma", b.Rig.Ajuste);
        float h = 1.75f;
        int cab = Array.FindIndex(b.Rig.Ossos, o => o.Nome == "Cabeça");
        int anteE = Array.FindIndex(b.Rig.Ossos, o => o.Nome == "AntebraçoE"), anteD = Array.FindIndex(b.Rig.Ossos, o => o.Nome == "AntebraçoD");
        float? pescoco = IaRig.Pescoco(b.Pos, b.Tris, new Vector3(-1, 0, -1), new Vector3(1, h, 1));
        Assert.NotNull(pescoco);
        Assert.InRange(pescoco!.Value, 0.81f * h, 0.87f * h);
        int cabecas = 0, maos = 0;
        for (int v = 0; v < b.Pos.Count; v++)
        {
            Vector3 p = b.Pos[v];
            var (os, ps) = b.Rig.Pesos[v];
            if (p.Y > 0.87f * h)
            {
                cabecas++;
                Assert.Equal(new[] { cab }, os);
            }
            if (p.Y < 0.80f * h) Assert.DoesNotContain(cab, os);
            if (p.Y < 0.45f * h && MathF.Abs(p.X) > 0.16f * h)
            {
                maos++;
                int forte = os[Array.IndexOf(ps, ps.Max())];
                Assert.Equal(p.X > 0 ? anteE : anteD, forte);
            }
        }
        Assert.True(cabecas > 50 && maos > 20, $"{cabecas} vértices da cabeça, {maos} das mãos");
        PersonagemEditavel ed = PersonagemEditavel.DeIa(b);
        Assert.Null(ed.AvisoRig);
        float[] peito = ed.Edicao.PesoParte(ed.Edicao.Osso("Peito"), ed.Pos.Count);
        for (int v = 0; v < ed.Pos.Count; v++)
            if (ed.Pos[v].Y > 0.87f * h) Assert.Equal(0, peito[v]);
    }

    /// <summary>DT-231: a malha sem forma de gente (uma esfera) continua indo pela caixa, com o aviso.</summary>
    [Fact]
    public void ABlobStillFallsBackToTheBoxWithTheWarning()
    {
        IaHumanoBase b = IaHumano.Preparar(IaExecutorFalso.MalhaDensa(), IaExecutorFalso.Imagem(512, false), "Humano", "Bola", 1.75f);
        Assert.StartsWith("pela caixa", b.Rig.Ajuste);
        Assert.NotNull(PersonagemEditavel.DeIa(b).AvisoRig);
    }

    /// <summary>
    /// DT-230: as pontas do cabelo recortadas pelo alfa no PS2. O herói da demonstração (cabelo "curto") vai para o .glb
    /// do PS2: a última volta da casca do cabelo leva as mechas (um bloco de 16×16 por tom, com as pontas transparentes),
    /// a textura em índices usa a entrada 254 nos texels transparentes, e o leitor do PS2 deixa essa entrada com o alfa 0
    /// em todas as CLUTs (o jogo liga o teste de alfa por isso). A conta à parte: os texels 254 são exatamente os das
    /// pontas (16 − ponta de cada coluna, em cada bloco), e o canto de baixo (V = 1) dos triângulos das mechas cai num
    /// texel transparente da coluna dele ou do lado.
    /// </summary>
    [Fact]
    public void TheHairTipsAreCutByAlphaOnThePs2()
    {
        PersonagemEditavel p = EditorDemo.Heroi();
        PecaPresa cabelo = p.Pecas.Single(x => x.Tipo == "cabelo");
        Assert.NotNull(cabelo.Mechas);
        Assert.Equal(cabelo.Tris.Count, cabelo.Mechas!.Count);
        int triMechas = cabelo.Mechas.Count(m => m != null);
        Assert.True(triMechas >= 16, $"{triMechas} triângulos com mechas");
        var (r, info) = ConstrucaoConsole.Ps2(p, IaHumano.MaxTriangulos, null, EditorDemo.Variacoes());
        Assert.Contains(info.Avisos, a => a.Contains("recortadas pelo alfa", StringComparison.Ordinal));
        string arq = Path.Combine(Path.GetTempPath(), $"ed230_{Guid.NewGuid():N}.glb");
        File.WriteAllBytes(arq, r.Glb);
        try
        {
            Ps2PersonagemDados d = Ps2Personagem.Ler(arq, [])!;
            Ps2Projeto.Ps2Textura t = d.Textura!;
            int pos254 = Ps2Projeto.PosicaoClut(PaletaFaixas.IndiceTransparente);
            Assert.All(d.Paletas!, c => Assert.Equal(0u, c[pos254]));
            Assert.All(d.Paletas!, c => Assert.Equal(0x80u, c[Ps2Projeto.PosicaoClut(0)] >> 24));
            int porBloco = Enumerable.Range(0, PaletaFaixas.LadoMechas).Sum(x => PaletaFaixas.LadoMechas - PaletaFaixas.PontaMecha(x));
            int transparentes = t.Indices.Count(i => i == PaletaFaixas.IndiceTransparente);
            output.WriteLine($"{triMechas} triângulos com mechas; {transparentes} texels transparentes ({porBloco} por bloco)");
            Assert.True(transparentes > 0 && transparentes % porBloco == 0, $"{transparentes} texels transparentes não fecham blocos de {porBloco}");
            // o canto da ponta (V = 1) dos triângulos das mechas cai num texel transparente (na coluna dele ou ao lado)
            int pontas = 0, pontasVazias = 0;
            for (int v = 0; v + 2 < d.Pos.Count; v += 3)
            {
                Vector2 a = d.St![v], b = d.St[v + 1], c = d.St[v + 2];
                if (a == b && b == c) continue; // a cor lisa (o meio de um bloco de 4×4)
                foreach (Vector2 q in new[] { a, b, c })
                {
                    int x = (int)(q.X * t.Lado), y = (int)(q.Y * t.Lado);
                    if (y + 1 >= t.Lado || t.Indices[(y + 1) * t.Lado + x] != PaletaFaixas.IndiceTransparente && t.Indices[y * t.Lado + x] != PaletaFaixas.IndiceTransparente) continue;
                    pontas++;
                    if (t.Indices[y * t.Lado + x] == PaletaFaixas.IndiceTransparente || t.Indices[y * t.Lado + Math.Max(0, x - 1)] == PaletaFaixas.IndiceTransparente) pontasVazias++;
                }
            }
            Assert.True(pontas > 0 && pontasVazias * 2 >= pontas, $"{pontas} cantos de ponta, {pontasVazias} em texel transparente");
        }
        finally
        {
            File.Delete(arq);
        }
        // sem cabelo, nenhum texel transparente; e o PS1 (cor por triângulo) continua com as peças inteiras
        PersonagemEditavel careca = EditorDemo.Heroi();
        Aparencia.PorCabelo(careca, "careca", 0.1f, 1, EditorDemo.CorCabelo);
        Assert.Equal(-1, PaletaFaixas.Indexar(careca, 8).Transparente);
        var (objs, info1) = ConstrucaoConsole.Ps1(p);
        Assert.Equal(p.Triangulos, info1.Triangulos);
    }

    /// <summary>O ângulo (graus) entre dois vetores.</summary>
    private static float Angulo(Vector3 a, Vector3 b) =>
        MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f)) * 180f / MathF.PI;

    /// <summary>
    /// DT-236: os dedos animam no PS2. O boneco em T vai para o .glb com a mandíbula e os 6 ossos dos dedos (18 ossos, até
    /// 30) e com os clipes "fechar_mao" e "apontar". A conta à parte é a do leitor do PS2 (as matrizes de cada quadro que o
    /// jogo usa): a junta de cada dedo fica presa ao antebraço; no "fechar_mao" a ponta do médio dobra 90° e desce (a
    /// palma do boneco em T fica para baixo); no "apontar" o indicador fica esticado e o médio dobra 90°; no "andar" a mão
    /// fica relaxada (25°).
    /// </summary>
    [Fact]
    public void TheFingersCurlInTheHandClipsOnThePs2()
    {
        PersonagemEditavel p = Editavel();
        EsqueletoEditado e = p.Edicao;
        foreach (char l in "ED") Assert.True(AnimacaoEdicao.EixoDaCurva(e, "Médio1" + l).Palma.Y < -0.9f, $"a palma {l} do boneco em T fica para baixo");
        var (r, info) = ConstrucaoConsole.Ps2(p);
        Assert.Equal(18, info.Ossos);
        string arq = Path.Combine(Path.GetTempPath(), $"ed236_{Guid.NewGuid():N}.glb");
        File.WriteAllBytes(arq, r.Glb);
        try
        {
            Ps2PersonagemDados d = Ps2Personagem.Ler(arq, [])!;
            var nomes = d.NomesOssos!.ToList();
            Assert.True(d.NOssos <= ReducaoConsole.MaxOssosPs2);
            foreach (string c in AnimacaoEdicao.ClipesDeMao) Assert.Contains(d.Clipes, x => x.Nome == c);
            float Curva(string clipe, string dedo, char l, out Vector3 desce)
            {
                Ps2PersClipe c = d.Clipes.Single(x => x.Nome == clipe);
                Matrix4x4[] m = c.Quadros[0];
                int b = nomes.IndexOf(dedo + "1" + l), ante = nomes.IndexOf("Antebraço" + l);
                OssoEditado o = e.Ossos[e.Osso(dedo + "1" + l)];
                Vector3 junta = d.Esqueleto!.Juntas[b], ponta = e.Ossos[e.Osso(dedo + "3" + l)].Fim;
                Assert.True(Vector3.Distance(junta, o.Inicio) < 1e-3f, "a junta do dedo no .glb é a do esqueleto de edição");
                Assert.True(Vector3.Distance(Vector3.Transform(junta, m[b]), Vector3.Transform(junta, m[ante])) < 1e-3f, $"{clipe}: a junta de {dedo}{l} saiu do antebraço");
                Vector3 j = Vector3.Transform(junta, m[b]), pf = Vector3.Transform(ponta, m[b]), pa = Vector3.Transform(ponta, m[ante]);
                // "desce": para onde a ponta foi, no espaço do antebraço (de volta para a ligação)
                Matrix4x4.Invert(m[ante], out Matrix4x4 inv);
                desce = Vector3.Transform(pf, inv) - ponta;
                return Angulo(pf - j, pa - j);
            }
            foreach (char l in "ED")
            {
                float punho = Curva("fechar_mao", "Médio", l, out Vector3 desce);
                output.WriteLine($"{l}: punho {punho:0.0}°, a ponta foi {desce}");
                Assert.InRange(punho, 88, 92);
                Assert.True(desce.Y < -0.02f, "o dedo dobra para a palma (para baixo no boneco em T)");
                Assert.InRange(Curva("apontar", "Indicador", l, out _), 0, 1);
                Assert.InRange(Curva("apontar", "Médio", l, out _), 88, 92);
                Assert.InRange(Curva("andar", "Médio", l, out _), 23, 27);
                Assert.InRange(Curva("atirar", "Indicador", l, out _), 88, 92);
            }
        }
        finally
        {
            File.Delete(arq);
        }
        // sem os dedos (só a mandíbula) o personagem continua com 12 ossos e sem os clipes de mão
        IaRigResultado so = ReducaoConsole.ParaPs2(e, ReducaoConsole.ExtrasBoca(e));
        Assert.Equal(12, so.Ossos.Length);
        Assert.DoesNotContain(so.Clipes, c => c.Nome == "fechar_mao");
    }

    /// <summary>
    /// DT-236: o pescoço fica com metade do giro da cabeça (em relação ao peito) em todos os quadros de todos os clipes, e o
    /// ombro com 30% do giro do braço; a conta à parte pela pose osso a osso (<see cref="IaRig.Pose"/>).
    /// </summary>
    [Fact]
    public void TheNeckFollowsHalfTheHeadAndTheShoulderPartOfTheArm()
    {
        PersonagemEditavel p = Editavel();
        EsqueletoEditado e = p.Edicao;
        IaRigResultado r = ReducaoConsole.ParaPs2(e, [.. ReducaoConsole.ExtrasPs2(e.Familia), .. AnimacaoEdicao.DedosPs2(e)]);
        Assert.Equal(26, r.Ossos.Length);
        Assert.Empty(ReducaoConsole.ConferirPs2(r));
        int B(string n) => Array.FindIndex(r.Ossos, o => o.Nome == n);
        int cab = B("Cabeça"), pes = B("Pescoço"), peito = B("Peito"), braco = B("BraçoE"), ombro = B("OmbroE");
        float Giro(Matrix4x4 a, Matrix4x4 pai, int ba, int bp)
        {
            // o giro do osso em relação ao pai, tirando o da ligação
            Matrix4x4 rel = (a with { M41 = 0, M42 = 0, M43 = 0 }) * Matrix4x4.Transpose(pai with { M41 = 0, M42 = 0, M43 = 0 });
            Matrix4x4 lig = (r.Ossos[ba].Liga with { M41 = 0, M42 = 0, M43 = 0 }) * Matrix4x4.Transpose(r.Ossos[bp].Liga with { M41 = 0, M42 = 0, M43 = 0 });
            Quaternion q = Quaternion.CreateFromRotationMatrix(rel * Matrix4x4.Transpose(lig));
            return 2 * MathF.Acos(Math.Clamp(MathF.Abs(q.W), 0, 1)) * 180 / MathF.PI;
        }
        float maiorCab = 0;
        foreach (IaClipeRig c in r.Clipes)
            for (int f = 0; f < c.Rot.Length; f++)
            {
                Matrix4x4[] g = IaRig.Pose(r.Ossos, c, f);
                float gc = Giro(g[cab], g[peito], cab, peito), gp = Giro(g[pes], g[peito], pes, peito);
                maiorCab = MathF.Max(maiorCab, gc);
                Assert.True(MathF.Abs(gp - gc * AnimacaoEdicao.PescocoDaCabeca) < 0.5f, $"{c.Nome} q{f}: a cabeça girou {gc:0.0}° e o pescoço {gp:0.0}°");
                float gb = Giro(g[braco], g[peito], braco, peito), go = Giro(g[ombro], g[peito], ombro, peito);
                Assert.True(MathF.Abs(go - gb * AnimacaoEdicao.OmbroDoBraco) < 1f, $"{c.Nome} q{f}: o braço girou {gb:0.0}° e o ombro {go:0.0}°");
            }
        output.WriteLine($"o maior giro da cabeça nos clipes: {maiorCab:0.0}°");
        Assert.True(maiorCab > 5, "algum clipe gira a cabeça");
    }
}
