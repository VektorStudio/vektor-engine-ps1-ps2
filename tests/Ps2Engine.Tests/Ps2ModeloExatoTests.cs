using System.Security.Cryptography;
using System.Text.Json;
using EngineTests.Comum;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Captura;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O item 57 no Studio do PS2: o manifesto do app leva o tipo (o modo escolhido na abertura) e o jeito, o pacote vai
/// sozinho para onde deve (<see cref="RotaCaptura"/>: o Filme 3D para a aba 🎬 Filme 3D) e a malha exata da
/// fotogrametria vira o jogador ou um ator do PS2 pelas ferramentas que já existem (<see cref="ModeloExato"/>).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2ModeloExatoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2exato_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2ModeloExatoTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "ps2projeto.json"), """{ "plataforma": "PS2", "tipo": "3D", "nome": "Teste" }""");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static string Man(string extra) => $$"""{"versao":1,"app":"PS2Scan3D","aparelho":"A52s","modo":4,"Ignore_Audio_Gear":false,"esqueleto":"","altura_pessoa":1.68{{extra}},"arquivos":[]}""";

    [Fact]
    public void OManifestoLeOTipoEOJeito()
    {
        ManifestoCaptura m = ManifestoCaptura.Ler(Man(",\"tipo\":\"modelo3d\",\"jeito\":\"volta\""));
        Assert.Equal(ManifestoCaptura.TipoModelo3d, m.Tipo);
        Assert.Equal("volta", m.Jeito);
        Assert.Equal(1.68f, m.AlturaPessoa, 3);
        // o pacote de antes do item 57 (sem o tipo) vale pelo modo: 3 é o Filme 3D
        Assert.Equal(ManifestoCaptura.TipoFilme3d, ManifestoCaptura.Ler(Man("").Replace("\"modo\":4", "\"modo\":3", StringComparison.Ordinal)).Tipo);
        Assert.Equal(ManifestoCaptura.TipoModelo3d, ManifestoCaptura.Ler(Man("").Replace("\"modo\":4", "\"modo\":1", StringComparison.Ordinal)).Tipo);
        Assert.Throws<InvalidDataException>(() => ManifestoCaptura.Ler(Man(",\"tipo\":\"foto\"")));
    }

    [Fact]
    public void OPacoteDoFilme3dVaiSozinhoParaAAbaFilme3d()
    {
        string sessao = Path.Combine(_dir, "assets", "captura", "filme_1");
        Directory.CreateDirectory(Path.Combine(sessao, "tomadas"));
        string tomada = Path.Combine(sessao, "tomadas", "tomada_01.psmov3d");
        Filme3dExemplo.Gravar(tomada, 2.0);
        byte[] b = File.ReadAllBytes(tomada);
        var m = new ManifestoCaptura(1, "A52s", 3, false, "", [new ArquivoCaptura("tomadas/tomada_01.psmov3d", b.Length, Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant())],
            ManifestoCaptura.TipoFilme3d);
        RotaResultado r = RotaCaptura.Rotear(_dir, sessao, m);
        Assert.Empty(r.Problemas);
        Assert.Equal(["tomada_01"], r.Filmes);
        Filme3dArquivo arq = Filme3dArquivo.Ler(_dir);
        Filme3dDef f = Assert.Single(arq.Filmes);
        Assert.Equal("filme3d/tomadas/tomada_01.psmov3d", f.Tomada);
        Assert.True(File.Exists(Path.Combine(_dir, "filme3d", "tomadas", "tomada_01.psmov3d")));
        Assert.Contains("aba 🎬 Filme 3D", r.Mensagens[0], StringComparison.Ordinal);
        // a mesma tomada de novo entra com outro nome (não apaga o filme que já estava)
        RotaCaptura.Rotear(_dir, sessao, m);
        Assert.Equal(["tomada_01", "tomada_01_2"], Filme3dArquivo.Ler(_dir).Filmes.Select(x => x.Nome));
    }

    [Fact]
    public void OPacoteDoModelo3dFicaParaOExatoENaoCriaFilme()
    {
        RotaResultado volta = RotaCaptura.Rotear(_dir, _dir, ManifestoCaptura.Ler(Man(",\"tipo\":\"modelo3d\",\"jeito\":\"volta\"")));
        Assert.Empty(volta.Filmes);
        Assert.Contains("📐 Modelo 3D exato", volta.Mensagens[0], StringComparison.Ordinal);
        RotaResultado tripe = RotaCaptura.Rotear(_dir, _dir, ManifestoCaptura.Ler(Man(",\"tipo\":\"modelo3d\",\"jeito\":\"tripe\"")));
        Assert.Contains("🧍 Gerar personagem", tripe.Mensagens[0], StringComparison.Ordinal);
        Assert.False(File.Exists(Filme3dArquivo.Caminho(_dir)));
        // um Filme 3D sem tomada é problema (não passa calado)
        Assert.NotEmpty(RotaCaptura.Rotear(_dir, _dir, ManifestoCaptura.Ler(Man(",\"tipo\":\"filme3d\""))).Problemas);
    }

    [Fact]
    public void OObjDaFotogrametriaViraOJsonDasIasDeModelagem()
    {
        string obj = Path.Combine(_dir, "m.obj");
        File.WriteAllText(obj, "mtllib m.mtl\nv 1 2 3\nv 0 0 0\nv 0 1 0\nvt 0.25 0.75\nvt 0 0\nvt 1 1\nf 1/1 2/2 3/3\n");
        File.WriteAllText(Path.Combine(_dir, "m.mtl"), "newmtl a\nmap_Kd m.png\n");
        File.WriteAllBytes(Path.Combine(_dir, "m.png"), [1, 2, 3]);
        var (json, tex, altura) = ModeloExato.ObjParaIa(obj);
        using JsonDocument d = JsonDocument.Parse(json);
        // o espaço do trabalhador: (x, y, z) do jogo vira (z, y, -x); o Preparar desfaz
        Assert.Equal([3f, 2f, -1f, 0f, 0f, 0f, 0f, 1f, 0f], d.RootElement.GetProperty("positions").EnumerateArray().Select(x => x.GetSingle()).Select(x => x == 0 ? 0f : x));
        // o V de cima para baixo (como a TIM)
        Assert.Equal([0.25f, 0.25f, 0f, 1f, 1f, 0f], d.RootElement.GetProperty("uvs").EnumerateArray().Select(x => x.GetSingle()));
        Assert.Equal([1, 2, 3], tex);
        Assert.Equal(2f, altura);
    }

    [Fact]
    public void AMalhaExataViraOJogadorEUmAtorDoPs2()
    {
        string pasta = Path.Combine(_dir, ModeloExato.PastaProjeto, "sessao1");
        MalhaExataDeTeste.Gravar(pasta);
        File.Copy(Path.Combine(pasta, "modelo_leve.obj"), Path.Combine(pasta, ModeloExato.ArquivoExato));
        string msg = ModeloExato.ParaPs2(_dir, pasta, false, "jogador");
        Assert.StartsWith("✔ PS2:", msg, StringComparison.Ordinal);
        string glb = Assert.Single(Directory.GetFiles(Path.Combine(_dir, Ps2Personagem.PastaPersonagem), "*.glb"));
        var problemas = new List<string>();
        Ps2PersonagemDados? d = Ps2Personagem.Ler(glb, problemas);
        Assert.True(d != null, string.Join("; ", problemas));
        Assert.InRange(d!.Pos.Count / 3, 1000, IaHumano.MaxTriangulos);
        Assert.InRange(d.NOssos, 15, 30);
        Assert.True(File.Exists(Path.Combine(pasta, "edicao.json"))); // o editor de personagem abre a malha exata
        // o ator: até 2.000 triângulos
        ModeloExato.ParaPs2(_dir, pasta, true, "Vizinho");
        Ps2PersonagemDados? a = Ps2Personagem.Ler(Path.Combine(_dir, "assets", "atores", "vizinho.glb"), problemas);
        Assert.NotNull(a);
        Assert.InRange(a!.Pos.Count / 3, 500, IaHumano.MaxTriangulosAtor);
        Assert.Contains(Ps2Atores.Ler(_dir), x => x.Nome == "vizinho");
    }

    /// <summary>O executor de mentira da fotogrametria: confere os argumentos e grava o que o pipeline grava.</summary>
    private sealed class FotogrametriaFalsa : IIaExecutor
    {
        public List<string> Args { get; } = [];

        public Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente, TimeSpan limite,
            CancellationToken cancelar, Action<string>? linha = null)
        {
            Args.AddRange(argumentos);
            string saida = argumentos[4];
            MalhaExataDeTeste.Gravar(saida, "modelo_exato");
            File.WriteAllText(Path.Combine(saida, ModeloExato.ArquivoRelatorio), """
                {"fotos": 99, "fotos_com_pose": 97, "exato": {"triangulos": 81274, "altura_m": 1.7176, "arcore": {"erro_medio_cm": 0.3, "erro_max_cm": 0.7, "fotos": 97, "escala": 0.47},
                 "profundidade": {"diferenca_mediana_cm": 0.2, "razao_mediana": 1.0, "pontos": 1000}}, "tempos_s": {"total": 124.2}, "avisos": ["só 97 de 99 fotos entraram"]}
                """);
            linha?.Invoke("EXATO OK");
            return Task.FromResult(new IaExecucao(0, "EXATO OK", "", false));
        }
    }

    [Fact]
    public async Task GerarChamaAFotogrametriaEGuardaAMalhaNoProjeto()
    {
        string sessao = Path.Combine(_dir, "assets", "captura", "20261020_101010");
        Directory.CreateDirectory(sessao);
        File.WriteAllText(Path.Combine(sessao, "manifesto.json"), Man(",\"tipo\":\"modelo3d\",\"jeito\":\"volta\""));
        var x = new FotogrametriaFalsa();
        var m = new ModeloExato(Raiz.Repo(), x) { PythonForcado = "python" };
        ExatoGerado g = await m.GerarAsync(_dir, sessao);
        Assert.True(g.Ok, g.Mensagem);
        Assert.Equal(["-m", "captura_pc", "exato", sessao, ModeloExato.Pasta(_dir, sessao), "--centro", "auto"], x.Args);
        Assert.Equal(Path.Combine(_dir, "assets", "modelo_exato", "20261020_101010"), g.Pasta);
        Assert.Contains("97 de 99 fotos com pose", g.Mensagem, StringComparison.Ordinal);
        Assert.Contains("1.718 m de altura", g.Mensagem.Replace(',', '.'), StringComparison.Ordinal);
        Assert.Contains("ARCore (erro médio 0.3 cm)", g.Mensagem.Replace(',', '.'), StringComparison.Ordinal);
        Assert.Contains("Aviso: só 97 de 99 fotos entraram", g.Mensagem, StringComparison.Ordinal);
        // o centro pela malha (DT-392) vai para o pipeline; um modo que não existe é recusado
        x.Args.Clear();
        m.Centro = "malha";
        Assert.True((await m.GerarAsync(_dir, sessao)).Ok);
        Assert.Equal("malha", x.Args[^1]);
        m.Centro = "meio";
        Assert.False((await m.GerarAsync(_dir, sessao)).Ok);
        m.Centro = "auto";
        // sem o manifesto não é sessão
        Directory.CreateDirectory(Path.Combine(_dir, "vazia"));
        Assert.False((await m.GerarAsync(_dir, Path.Combine(_dir, "vazia"))).Ok);
    }
    /// <summary>(05/11/2026) As opções novas vão para o pipeline: o recorte do fundo (desligável), o rosto riscado e o
    /// espelho da cabeça pelo lado da pessoa; um lado que não existe é recusado sem rodar nada.</summary>
    [Fact]
    public async Task AsOpcoesDoRecorteEDoRostoVaoParaOPipeline()
    {
        string sessao = Path.Combine(_dir, "assets", "captura", "20261105_010101");
        Directory.CreateDirectory(sessao);
        File.WriteAllText(Path.Combine(sessao, "manifesto.json"), Man(",\"tipo\":\"modelo3d\",\"jeito\":\"volta\""));
        var x = new FotogrametriaFalsa();
        var m = new ModeloExato(Raiz.Repo(), x) { PythonForcado = "python", Recorte = false, RostoRiscado = true, EspelharRosto = "esquerdo" };
        Assert.True((await m.GerarAsync(_dir, sessao)).Ok);
        Assert.Equal(["-m", "captura_pc", "exato", sessao, ModeloExato.Pasta(_dir, sessao), "--centro", "auto", "--sem-recorte", "--rosto-riscado",
            "--espelhar-rosto", "esquerdo"], x.Args);
        x.Args.Clear();
        m.EspelharRosto = "meio";
        Assert.False((await m.GerarAsync(_dir, sessao)).Ok);
        Assert.Empty(x.Args);
        // o padrão: com o recorte, sem o rosto
        Assert.Equal(["-m", "captura_pc", "exato", "s", "o", "--centro", "auto"], new ModeloExato(Raiz.Repo(), x).Argumentos("s", "o"));
    }

    /// <summary>(05/11/2026) A captura livre do app: o Filme 3D só com vídeos não é erro (não há tomada para a aba), e as
    /// fotos livres do Modelo 3D (com o poses.json, sem a profundidade do ARCore) apontam para o 📐 Modelo 3D exato.</summary>
    [Fact]
    public void ACapturaLivreDoAppVaiParaOLugarCerto()
    {
        string s1 = Path.Combine(_dir, "assets", "captura", "filme_livre");
        Directory.CreateDirectory(Path.Combine(s1, "videos"));
        File.WriteAllBytes(Path.Combine(s1, "videos", "v_01.mp4"), [1, 2, 3]);
        var m1 = new ManifestoCaptura(1, "A52s", 3, false, "", [new ArquivoCaptura("videos/v_01.mp4", 3, new string('0', 64))], ManifestoCaptura.TipoFilme3d);
        RotaResultado r1 = RotaCaptura.Rotear(_dir, s1, m1);
        Assert.Empty(r1.Problemas);
        Assert.Empty(r1.Filmes);
        Assert.Contains(r1.Mensagens, x => x.Contains("vídeo(s) livre(s)", StringComparison.Ordinal) && x.Contains("📷 Captura", StringComparison.Ordinal));
        string s2 = Path.Combine(_dir, "assets", "captura", "modelo_livre");
        Directory.CreateDirectory(Path.Combine(s2, "fotogrametria", "fotos"));
        File.WriteAllText(Path.Combine(s2, "fotogrametria", "poses.json"), "{}");
        var m2 = new ManifestoCaptura(1, "A52s", 4, false, "", [new ArquivoCaptura("fotogrametria/fotos/f_000.jpg", 3, new string('0', 64))], ManifestoCaptura.TipoModelo3d);
        RotaResultado r2 = RotaCaptura.Rotear(_dir, s2, m2);
        Assert.Empty(r2.Problemas);
        Assert.Contains(r2.Mensagens, x => x.Contains("foto(s) livre(s)", StringComparison.Ordinal) && x.Contains("Modelo 3D exato", StringComparison.Ordinal));
    }

    /// <summary>O executor de mentira da webcam: grava a sessão como o webcam_modelo.py grava.</summary>
    private sealed class WebcamFalsa : IIaExecutor
    {
        public List<string> Args { get; } = [];
        public string Programa { get; private set; } = "";

        public Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente, TimeSpan limite,
            CancellationToken cancelar, Action<string>? linha = null)
        {
            Programa = programa;
            Args.AddRange(argumentos);
            string saida = argumentos[argumentos.ToList().IndexOf("--saida") + 1];
            Directory.CreateDirectory(Path.Combine(saida, "fotogrametria"));
            File.WriteAllText(Path.Combine(saida, "manifesto.json"), "{}");
            return Task.FromResult(new IaExecucao(0, "{\"fotos\": 72}", "", false));
        }
    }

    /// <summary>(05/11/2026) A webcam como fonte do modelo: o webcam_modelo.py no Python da webcam, com a câmera ou o vídeo,
    /// os segundos e a altura; a sessão sai na pasta dada.</summary>
    [Fact]
    public async Task AWebcamGravaASessaoPeloScriptDaWebcam()
    {
        var x = new WebcamFalsa();
        var m = new ModeloExato(Raiz.Repo(), x);
        if (!File.Exists(m.PythonWebcam))
            return; // sem o Python da webcam nesta máquina, o método só avisa (conferido abaixo com um repositório falso)
        string sessao = Path.Combine(_dir, "assets", "captura", "20261105_020202_webcam");
        var (ok, msg) = await m.GravarWebcamAsync(sessao, 20, 1.62, camera: 1);
        Assert.True(ok, msg);
        Assert.Equal(m.PythonWebcam, x.Programa);
        Assert.EndsWith(Path.Combine("tools", "captura_pc", "webcam_modelo.py"), x.Args[1], StringComparison.Ordinal);
        // (05/11/2026) a lente e o temporizador de 3 s sempre vão; a parede só quando escolhida
        Assert.Equal(["--saida", sessao, "--segundos", "20", "--altura", "1.62", "--abertura", "60", "--temporizador", "3", "--camera", "1"], x.Args.Skip(2).ToList());
        Assert.Contains("{\"fotos\": 72}", msg, StringComparison.Ordinal);
        x.Args.Clear();
        Assert.True((await m.GravarWebcamAsync(Path.Combine(_dir, "s2"), 10, 1.8, video: "giro.mp4")).Ok);
        Assert.Equal(["--video", "giro.mp4"], x.Args.TakeLast(2).ToList());
    }

    [Fact]
    public async Task SemOPythonDaWebcamAGravacaoAvisa()
    {
        var (ok, msg) = await new ModeloExato(_dir, new WebcamFalsa()).GravarWebcamAsync(Path.Combine(_dir, "s"));
        Assert.False(ok);
        Assert.Contains("Python da webcam", msg, StringComparison.Ordinal);
    }
}
