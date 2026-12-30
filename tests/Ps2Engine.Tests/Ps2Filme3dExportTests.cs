using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O Filme 3D no PS2 (itens 54c e 54d): os dedos pelo Hand Landmarker, a mandíbula pela feição jawOpen (o mesmo giro do
/// Boca_Girar), as feições nos alvos de morph pelo nome, o clipe f3d_nome no jogador, o filme3d_ia.c com a conferência do
/// FILMEJOGO, a marca "filme" da cinemática, o desenho do vídeo e a aba 🎬 Filme 3D.
/// </summary>
[Collection("Ps2")]
public sealed partial class Ps2Filme3dExportTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2f3d_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2Filme3dExportTests() => Directory.CreateDirectory(_dir);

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

    /// <summary>Um projeto do PS2 com o personagem pronto Humano e o filme de exemplo (a tomada sintética).</summary>
    private string Projeto(string nome = "ex")
    {
        string p = Path.Combine(_dir, "proj");
        Directory.CreateDirectory(Path.Combine(p, "src"));
        File.WriteAllText(Path.Combine(p, "ps2projeto.json"), "{\"plataforma\": \"PS2\", \"tipo\": \"3D\", \"nome\": \"F\", \"modelo\": \"modelo3d\", \"personagem\": \"Humano\"}");
        string tomada = Path.Combine(_dir, nome + ".psmov3d");
        Filme3dExemplo.Gravar(tomada, 4.0);
        var arq = new Filme3dArquivo();
        Filme3dDef f = arq.Importar(p, tomada);
        f.DistanciaM = Vector3.Distance(Filme3dExemplo.Camera(0, 4).Pos, new Vector3(0, Filme3dExemplo.AlturaQuadril, 0));
        f.AncoraX = 1;
        f.AncoraZ = 2;
        f.AncoraYaw = 90;
        arq.Salvar(p);
        return p;
    }

    [Fact]
    public void OsDedosSaoAchadosPeloNome()
    {
        Assert.Equal((0, 1, 2), Ps2PoseAoVivo.DedoPeloNome("mixamorig:LeftHandIndex2"));
        Assert.Equal((1, 0, 3), Ps2PoseAoVivo.DedoPeloNome("RightHandThumb3"));
        Assert.Equal((1, 2, 1), Ps2PoseAoVivo.DedoPeloNome("Médio1D"));
        Assert.Equal((0, 4, 3), Ps2PoseAoVivo.DedoPeloNome("Mínimo3E"));
        Assert.Null(Ps2PoseAoVivo.DedoPeloNome("LeftHand"));
        Assert.Null(Ps2PoseAoVivo.DedoPeloNome("Indicador4E"));
        Assert.Null(Ps2PoseAoVivo.DedoPeloNome("OmbroE"));
    }

    /// <summary>Um esqueleto de teste com o indicador da mão esquerda em 3 falanges (as juntas = os pontos da pose de repouso).</summary>
    private static (Ps2PoseAoVivo Pose, int[] Indicador) EsqueletoComDedos()
    {
        Vector3[] p = Filme3dExemplo.Repouso();
        Vector3 q = new(0, 0.9f, 0);
        Vector3[] mao = Filme3dExemplo.Mao(0, 1);
        Vector3 pulsoE = p[7] + q, base0 = pulsoE + (mao[5] - mao[0]);
        var ossos = new List<(string Nome, int Pai, Vector3 J)>
        {
            ("Hips", -1, p[0] + q), ("Spine", 0, p[1] + q), ("Spine2", 1, p[2] + q), ("Neck", 2, p[3] + q), ("Head", 3, p[26] + q),
            ("LeftArm", 2, p[5] + q), ("LeftForeArm", 5, p[6] + q), ("LeftHand", 6, pulsoE),
            ("LeftHandIndex1", 7, base0), ("LeftHandIndex2", 8, base0 + (mao[6] - mao[5])), ("LeftHandIndex3", 9, base0 + (mao[7] - mao[5])),
            ("RightArm", 2, p[12] + q), ("RightForeArm", 11, p[13] + q), ("RightHand", 12, p[14] + q),
            ("LeftUpLeg", 0, p[18] + q), ("LeftLeg", 14, p[19] + q), ("LeftFoot", 15, p[20] + q),
            ("RightUpLeg", 0, p[22] + q), ("RightLeg", 17, p[23] + q), ("RightFoot", 18, p[24] + q),
        };
        var r = new Ps2PersRepouso([.. ossos.Select(o => o.Nome)], [.. ossos.Select(o => o.Pai)], [.. ossos.Select(_ => Matrix4x4.Identity)], [.. ossos.Select(o => o.J)]);
        var problemas = new List<string>();
        Ps2PoseAoVivo pose = Ps2PoseAoVivo.DoRepouso(r, "teste", problemas)!;
        Assert.Empty(problemas);
        return (pose, [8, 9, 10]);
    }

    [Fact]
    public void OsDedosDoHandLandmarkerGiramAsFalanges()
    {
        var (pose, ind) = EsqueletoComDedos();
        Assert.Equal(3, pose.Dedos);
        Vector3[] p = Filme3dExemplo.Pose(0);
        float[] vis = [.. Enumerable.Repeat(1f, 32)];
        Matrix4x4[] aberta = pose.Pose(p, vis, Filme3dExemplo.Mao(0, 1), null), fechada = pose.Pose(p, vis, Filme3dExemplo.Mao(1, 1), null);
        float Giro(Matrix4x4[] a, Matrix4x4[] b, int o) => Quaternios.Angulo(Quaternion.CreateFromRotationMatrix(a[o]), Quaternion.CreateFromRotationMatrix(b[o]));
        // fechando a mão, a ponta gira mais que a base (cada falange soma o giro da de antes)
        float g1 = Giro(aberta, fechada, ind[0]), g3 = Giro(aberta, fechada, ind[2]);
        Assert.True(g1 > 0.2f && g3 > g1, $"a falange 1 girou {g1:0.000} e a 3 {g3:0.000} rad");
        // a falange aponta para onde o Hand Landmarker mandou (o indicador do 5 ao 6, do 6 ao 7)
        Vector3[] mf = Filme3dExemplo.Mao(1, 1);
        Ps2PersRepouso r = pose.Esqueleto;
        for (int k = 0; k < 2; k++)
        {
            Vector3 repouso = r.Juntas[ind[k + 1]] - r.Juntas[ind[k]];
            Vector3 agora = Vector3.Normalize(Vector3.TransformNormal(repouso, fechada[ind[k]]));
            Vector3 quer = Vector3.Normalize(mf[6 + k] - mf[5 + k]);
            Assert.True(Vector3.Dot(agora, quer) > 0.9999f, $"a falange {k + 1} aponta para {agora}, o landmarker para {quer}");
        }
        // os outros ossos não mudam com a mão
        Assert.True(Giro(aberta, fechada, 6) < 1e-4f);
    }

    [Fact]
    public void AMandibulaGiraComoOBocaGirar()
    {
        // 3 ossos: a cabeça (0), a mandíbula (1, a junta em (0, 1,6, 0,05)) e o dente (2, filho da mandíbula)
        Matrix4x4[] m = [Matrix4x4.Identity, Matrix4x4.Identity, Matrix4x4.Identity];
        int[] pais = [-1, 0, 1];
        Vector3 j = new(0, 1.6f, 0.05f);
        float rad = 63 * (18 * MathF.PI / 180) / 63; // a abertura toda: os 18 graus do LipSync.MandibulaGraus
        Filme3dPersonagem.GirarOsso(m, pais, j, 1, rad);
        // o Boca_Girar do jogo: Pos(m, j, c, s) com rj = (x, y·c − z·s, y·s + z·c): o queixo em (0, 1,5, 0,12) desce e vai para trás
        Vector3 queixo = new(0, 1.5f, 0.12f), d = queixo - j;
        float c = MathF.Cos(rad), s = MathF.Sin(rad);
        Vector3 esperado = j + new Vector3(d.X, d.Y * c - d.Z * s, d.Y * s + d.Z * c);
        Assert.InRange(Vector3.Distance(Vector3.Transform(queixo, m[1]), esperado), 0, 1e-5f);
        Assert.InRange(Vector3.Distance(Vector3.Transform(queixo, m[2]), esperado), 0, 1e-5f); // o filho vai junto
        Assert.Equal(Matrix4x4.Identity, m[0]); // a cabeça não
        Assert.True(Vector3.Transform(queixo, m[1]).Y < queixo.Y);
    }

    [Fact]
    public void AsFeicoesVaoParaOsAlvosPeloNome()
    {
        var v = new Dictionary<string, float> { ["jawOpen"] = 0.8f, ["mouthSmileLeft"] = 0.4f, ["mouthSmileRight"] = 0.6f, ["eyeBlinkLeft"] = 1, ["eyeBlinkRight"] = float.NaN, ["browInnerUp"] = 0.3f, ["eyeWideLeft"] = 0.7f, ["eyeWideRight"] = 0.5f };
        float F(string n) => v.TryGetValue(n, out float x) ? x : float.NaN;
        Assert.Equal(0.8f, Filme3dPersonagem.PesoDoMorph("boca aberta", F));
        Assert.Equal(0.8f, Filme3dPersonagem.PesoDoMorph("JawOpen", F)); // o alvo com o nome da feição
        Assert.Equal(0.5f, Filme3dPersonagem.PesoDoMorph("sorriso", F), 5);
        Assert.Equal(1f, Filme3dPersonagem.PesoDoMorph("olhos fechados", F)); // o lado sem medida não entra na média
        Assert.Equal(0.6f, Filme3dPersonagem.PesoDoMorph("surpresa", F), 5);
        Assert.True(float.IsNaN(Filme3dPersonagem.PesoDoMorph("chapéu", F)));
        Assert.True(float.IsNaN(Filme3dPersonagem.PesoDoMorph("bravo", F))); // sem nenhuma medida: sem peso (não é 0)
    }

    [Fact]
    public void OAtorQuePedeRecebeOClipeDoFilme()
    {
        // DT-330: o ator com "filmes": true ganha o f3d_ex no esqueleto dele; o outro não (não gasta memória)
        string p = Projeto();
        var problemas = new List<string>();
        var com = new AtorDef { Nome = "guarda", Fonte = "preset:Humano", Filmes = true };
        var sem = new AtorDef { Nome = "outro", Fonte = "preset:Humano" };
        string c = Ps2Atores.Codigo([com, sem], problemas, p);
        Assert.Contains("\"f3d_ex\"", c.Split("/* outro:")[0], StringComparison.Ordinal);
        Assert.DoesNotContain("\"f3d_ex\"", c.Split("/* outro:")[1], StringComparison.Ordinal);
        Assert.DoesNotContain("\"f3d_ex\"", Ps2Atores.Codigo([com], problemas), StringComparison.Ordinal); // sem o projeto, sem filme
        // o atores.json guarda o "filmes" só quando ligado
        Ps2Atores.Salvar(p, [com, sem]);
        string json = File.ReadAllText(Path.Combine(p, Ps2Atores.Arquivo));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(json, "\"filmes\""));
        Assert.True(Ps2Atores.Ler(p)[0].Filmes);
    }

    [Fact]
    public void OFilmeViraOClipeDoJogadorEOFilme3dIaC()
    {
        string p = Projeto();
        var problemas = new List<string>();
        Ps2PersonagemDados d = Ps2Personagem.LerJogador(p, Ps2Personagem.Fonte(p)!, problemas)!;
        Assert.Empty(problemas.Where(x => !x.StartsWith("aviso", StringComparison.Ordinal)));
        Ps2PersClipe c = d.Clipes[^1];
        Assert.Equal("f3d_ex", c.Nome);
        Assert.False(c.Laco);
        Assert.Equal(120, c.Quadros.Count);
        // o filme nunca vira o parado, o andar nem o pular
        var nomes = d.Clipes.Select(x => x.Nome).ToList();
        Assert.NotEqual(nomes.Count - 1, Ps2Personagem.Escolher(nomes, "parado"));
        Assert.Equal(-1, Ps2Personagem.Escolher(["f3d_parado"], "parado"));
        // o C do jogo: a entrada, a câmera (120 x 6), a voz no disco e a conferência do FILMEJOGO
        Assert.Equal(1, Filme3dExportar.GerarPs2(p, problemas));
        string src = File.ReadAllText(Path.Combine(p, "src", "filme3d_ia.c"));
        Assert.Contains("{ \"ex\", \"f3d_ex\", 120, 2, 0, s_f0_cam, 0, \"VOZ/F3D01.VAG\" },", src, StringComparison.Ordinal);
        Assert.Contains("static const float s_f0_cam[720]", src, StringComparison.Ordinal);
        Match conf = ConfC().Match(src);
        Assert.True(conf.Success, src[^400..]);
        Assert.Equal(60, int.Parse(conf.Groups[1].Value, CultureInfo.InvariantCulture));
        int osso = int.Parse(conf.Groups[2].Value, CultureInfo.InvariantCulture);
        float[] mat = [.. conf.Groups[3].Value.Split(',').Select(x => float.Parse(x.Trim().TrimEnd('f'), CultureInfo.InvariantCulture))];
        Matrix4x4 m = c.Quadros[60][osso];
        float[] quer = [m.M11, m.M21, m.M31, m.M41, m.M12, m.M22, m.M32, m.M42, m.M13, m.M23, m.M33, m.M43];
        for (int k = 0; k < 12; k++) Assert.Equal(quer[k], mat[k], 4);
        byte[] vag = File.ReadAllBytes(Path.Combine(p, "disco", "VOZ", "F3D01.VAG"));
        Assert.Equal("VAGp", System.Text.Encoding.ASCII.GetString(vag, 0, 4));
        Assert.Equal(Filme3dExportar.TaxaVozPs2, (vag[16] << 24) | (vag[17] << 16) | (vag[18] << 8) | vag[19]);
        // sem filmes, a tabela vazia (o build de todo projeto compila)
        File.Delete(Filme3dArquivo.Caminho(p));
        Assert.Equal(0, Filme3dExportar.GerarPs2(p, problemas));
        Assert.Contains("const int g_Filmes3dCount = 0;", File.ReadAllText(Path.Combine(p, "src", "filme3d_ia.c")), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"g_Filme3dConf = \{ (\d+), (\d+), \{ ([^}]*) \}")]
    private static partial Regex ConfC();

    [Fact]
    public void AExportacaoEmTempoRealGravaACinematica()
    {
        string p = Projeto();
        ResultadoFilme3d r = Filme3dEstudio.Exportar(p, "ex", ModoExportacao.TempoReal);
        Assert.True(r.Ok, r.Mensagem);
        Cinematica c = Assert.Single(Ps2Cinematicas.Ler(p), x => x.Nome == "filme_ex");
        MarcaCinematica f = c.Marcas[0];
        Assert.Equal(("filme", "ex", 1f, 2f, 90f), (f.Tipo, f.Texto, f.X, f.Z, f.Graus));
        Assert.Equal((float)(120 * 2002 / 60000.0), c.Marcas[^1].T, 4); // o fim na duração do filme pela grade de 59,94
        Assert.Equal(4, c.Marcas.Count(m => m.Tipo == "musica")); // as 2 falas: abaixa e volta (o ducking)
        Assert.Contains(c.Marcas, m => m.Tipo == "musica" && m.Volume == 50);
        var (erros, _) = Ps2Cinematicas.Validar([c]);
        Assert.Empty(erros);
        Assert.Contains("filme = {\"ex\", 1, 2, 90}", Ps2Cinematicas.Lua([c]), StringComparison.Ordinal);
        c.Marcas[0].Texto = "Nome Ruim";
        Assert.NotEmpty(Ps2Cinematicas.Validar([c]).Erros);
    }

    [Fact]
    public void AEngineTocaOFilmePelaCenaENaGradeDaTv()
    {
        string src = Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src");
        string cin = File.ReadAllText(Path.Combine(src, "cinematica.c")), scr = File.ReadAllText(Path.Combine(src, "script.c"));
        string per = File.ReadAllText(Path.Combine(src, "personagem.c")), mun = File.ReadAllText(Path.Combine(src, "mundo.c"));
        Assert.Contains("#define CIN_HZ (60000.0f / 1001.0f)", cin, StringComparison.Ordinal);
        Assert.DoesNotContain("1.0f / 60.0f", cin, StringComparison.Ordinal);
        Assert.Contains("case CIN_FILME:", cin, StringComparison.Ordinal);
        Assert.Contains("lua_getfield(L, m_ix, \"filme\");", scr, StringComparison.Ordinal);
        Assert.Contains("{ \"filme\", L_filme }", scr, StringComparison.Ordinal);
        Assert.Contains("Filme3d_Aplicar(s_ossos, g_PersIa.ossos);", per, StringComparison.Ordinal);
        Assert.Contains("Filme3d_Camera(cam_pos, cam_rot);", mun, StringComparison.Ordinal);
        // a engine e as cópias compilam o filme3d e a tabela (o Farol fora dos testes, 27/11)
        foreach (string mk in (string[])["engines/ps2/modelo3d/Makefile", "projects_ps2/MeuJogoPS2/Makefile", "projects_ps2/MeshDepth/Makefile"])
            Assert.Contains("build/filme3d.o build/filme3d_ia.o", File.ReadAllText(Path.Combine(Raiz.Repo(), mk)), StringComparison.Ordinal);
    }

    [Fact]
    public void ODesenhoDoVideoMostraOPersonagem()
    {
        string p = Projeto();
        Filme3dDef f = Filme3dArquivo.Ler(p).Filmes[0];
        var problemas = new List<string>();
        Filme3dEstudio.Montado m = Filme3dEstudio.Montar(p, f, problemas)!;
        Assert.NotNull(m);
        var r = new Filme3dRender(m.Malha, OlharVideo.Ps2);
        Assert.Equal((640, 448), (r.Largura, r.Altura));
        int[] px = r.Quadro(m.Matrizes[0], m.Assado.Quadros[0].CamPos, m.Assado.Quadros[0].CamAlvo);
        // o centro da imagem (o ator, para onde a câmera olha) não é o céu nem o chão
        int meio = px[224 * 640 + 320], ceu = px[2 * 640 + 2];
        Assert.NotEqual(ceu, meio);
        var r1 = new Filme3dRender(m.Malha, OlharVideo.Ps1);
        int[] p1 = r1.Quadro(m.Matrizes[0], m.Assado.Quadros[0].CamPos, m.Assado.Quadros[0].CamAlvo);
        Assert.All(p1, c => Assert.Equal(0, c & 0x070707)); // a cor do PS1: 5 bits por canal
        Assert.Equal(2 * MathF.Atan(120f / 256f), r1.CampoVertical, 5);
    }

    /// <summary>
    /// (05/11/2026) O fundo do vídeo do filme: o verde de recorte (sem o chão), uma cor, uma imagem de outro ambiente (que
    /// cobre a tela), a imagem que falta (volta o céu, com o aviso) e a neblina, que cobre o ator longe com a cor dela.
    /// </summary>
    [Fact]
    public void OFundoDoVideoTrocaPorCorImagemOuVerdeEANeblinaCobre()
    {
        string p = Projeto();
        Filme3dDef f = Filme3dArquivo.Ler(p).Filmes[0];
        Filme3dEstudio.Montado m = Filme3dEstudio.Montar(p, f, [])!;
        Assert.NotNull(m);
        int Quadro(Filme3dDef d, out int[] px, out string? aviso)
        {
            var r = new Filme3dRender(m.Malha, OlharVideo.Ps2);
            aviso = r.Ambiente(d, p);
            px = r.Quadro(m.Matrizes[0], m.Assado.Quadros[0].CamPos, m.Assado.Quadros[0].CamAlvo);
            return px[224 * 640 + 320];
        }
        static (int R, int G, int B) Rgb(int c) => ((c >> 16) & 255, (c >> 8) & 255, c & 255);
        // o verde de recorte: o canto de cima e o de baixo (onde ficaria o chão) são verdes; o ator não
        var verde = f.Clone();
        verde.Fundo = "verde";
        int ator = Quadro(verde, out int[] pv, out _);
        Assert.Equal((0, 177, 64), Rgb(pv[2 * 640 + 2]));
        Assert.Equal((0, 177, 64), Rgb(pv[445 * 640 + 2]));
        Assert.NotEqual((0, 177, 64), Rgb(ator));
        // uma cor
        var cor = f.Clone();
        cor.Fundo = "cor";
        cor.FundoCor = [16, 32, 48];
        Quadro(cor, out int[] pc, out _);
        Assert.Equal((16, 32, 48), Rgb(pc[2 * 640 + 2]));
        // uma imagem (vermelha), relativa ao projeto, cobrindo a tela inteira
        string img = Path.Combine(p, "filme3d", "fundos", "sala.png");
        Directory.CreateDirectory(Path.GetDirectoryName(img)!);
        using (var b = new SkiaSharp.SKBitmap(64, 48))
        {
            b.Erase(new SkiaSharp.SKColor(200, 30, 20));
            using var data = SkiaSharp.SKImage.FromBitmap(b).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(img, data.ToArray());
        }
        var imagem = f.Clone();
        imagem.Fundo = "imagem";
        imagem.FundoImagem = "filme3d/fundos/sala.png";
        imagem.Chao = false;
        Quadro(imagem, out int[] pi, out string? semAviso);
        Assert.Null(semAviso);
        Assert.Equal((200, 30, 20), Rgb(pi[2 * 640 + 2]));
        Assert.Equal((200, 30, 20), Rgb(pi[445 * 640 + 637]));
        // a imagem que falta: volta o céu, e o aviso diz por quê
        imagem.FundoImagem = "nao_existe.png";
        Quadro(imagem, out int[] pf, out string? aviso);
        Assert.Contains("não foi achada", aviso, StringComparison.Ordinal);
        Assert.Equal(pv.Length, pf.Length);
        // a neblina branca de 0 a 0,5 m: o ator (a uns metros da câmera) fica branco
        var nevoa = f.Clone();
        nevoa.Neblina = true;
        nevoa.NeblinaCor = [255, 255, 255];
        nevoa.NeblinaPerto = 0;
        nevoa.NeblinaLonge = 0.5f;
        Assert.Equal((255, 255, 255), Rgb(Quadro(nevoa, out _, out _)));
        // o clone não divide as cores com o original
        nevoa.NeblinaCor[0] = 1;
        Assert.Equal(150, f.NeblinaCor[0]);
    }

    [AvaloniaFact]
    public async Task AAbaFilme3dImportaMostraEExporta()
    {
        string p = Path.Combine(_dir, "aba");
        Directory.CreateDirectory(p);
        File.WriteAllText(Path.Combine(p, "ps2projeto.json"), "{\"plataforma\": \"PS2\", \"tipo\": \"3D\", \"nome\": \"A\", \"modelo\": \"modelo3d\", \"personagem\": \"Humano\"}");
        var painel = new Filme3dPanel(() => p);
        var w = new Window { Content = painel, Width = 900, Height = 900 };
        w.Show();
        painel.Recarregar();
        Assert.Equal(ConsoleFilme.Ps2, painel.Console);
        painel.Exemplo();
        var lista = painel.GetLogicalDescendants().OfType<ListBox>().FirstOrDefault(x => x.Name == "Filme3dLista") ?? throw new InvalidOperationException("sem a lista");
        Assert.Equal(1, lista.ItemCount);
        Assert.Contains("120 quadros", painel.GetLogicalDescendants().OfType<TextBlock>().First(x => x.Name == "Filme3dStatus").Text, StringComparison.Ordinal);
        Assert.NotNull(painel.GetLogicalDescendants().OfType<Image>().First(x => x.Name == "Filme3dPrevia").Source);
        ResultadoFilme3d? r = await painel.Exportar(ModoExportacao.TempoReal);
        Assert.True(r!.Ok, r.Mensagem);
        Assert.Contains(Ps2Cinematicas.Ler(p), c => c.Nome.StartsWith("filme_exemplo", StringComparison.Ordinal));
        w.Close();
        // a aba está na janela do PS2, na 🗺 Mundo
        string axaml = File.ReadAllText(Path.Combine(Raiz.Repo(), "src", "Ps1Engine.Studio", "Views", "Ps2Window.axaml"));
        Assert.Contains("<TabItem x:Name=\"AbaFilme3d\" Header=\"🎬 Filme 3D\">", axaml, StringComparison.Ordinal);
    }
}
