using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Ps2.Captura;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Testes dos novos blocos: pacote ao vivo expandido (corpo + mãos + rosto + olhar + câmera + quadril),
/// gravação direta em .psmov3d no PC, servidor OTA HTTP/UDP e leitura de versão do APK.
/// </summary>
public sealed class Ps2EstudioOtaEAoVivoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2ota_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2EstudioOtaEAoVivoTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void ReceptorLePacoteExpandidoEGravaPsmov3d()
    {
        string corpo = string.Join(",", Enumerable.Range(0, 32).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[{i * 0.01f:0.00},{1 + i * 0.01f:0.00},0.1,0.95]")));
        string mao = string.Join(",", Enumerable.Range(0, 21).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[{i * 0.001f:0.000},0.02,-0.01]")));
        var fe = new float[52];
        fe[25] = 0.8f; // jawOpen
        string feStr = string.Join(",", fe.Select(v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
        string json = "{\"t\":1.25,\"p\":[" + corpo + "],\"me\":[" + mao + "],\"md\":[" + mao + "],\"f\":[" + feStr +
                      "],\"o\":[0.5,0.4,0.6,0.5],\"cam\":[0.1,1.3,-2.0,0,0,0,1],\"q\":[0.1,1.3,-2.0],\"grav\":true}";

        QuadroPrevia? q = ReceptorPrevia.Ler(Encoding.UTF8.GetBytes(json));
        Assert.NotNull(q);
        Assert.Equal(1.25f, q.T);
        Assert.NotNull(q.MaoEsquerda);
        Assert.Equal(21, q.MaoEsquerda.Length);
        Assert.NotNull(q.MaoDireita);
        Assert.NotNull(q.Feicoes);
        Assert.Equal(0.8f, q.Feicoes[25], 2);
        Assert.NotNull(q.Olhar);
        Assert.Equal(4, q.Olhar.Length);
        Assert.Equal(new Vector3(0.1f, 1.3f, -2.0f), q.CameraPos);
        Assert.Equal(new Vector3(0.1f, 1.3f, -2.0f), q.Quadril);
        Assert.True(q.Gravando);

        var grav = new GravadorAoVivoPsmov3d();
        grav.Adicionar(q);
        grav.Adicionar(q with { T = 1.50f });
        string arq = Path.Combine(_dir, "ao_vivo.psmov3d");
        Assert.Equal(2, grav.Salvar(arq));

        Psmov3d lido = Psmov3d.Ler(arq);
        Assert.Equal(2, lido.Quadros.Count);
        Assert.Equal(Psmov3d.CameraArCore, lido.ModoCamera);
        Assert.Equal(Filme3dAssar.Feicoes52, lido.Nomes);
        Assert.Equal(0.8f, lido.Feicao(lido.Quadros[0], "jawOpen"), 2);
        Assert.NotNull(lido.Quadros[0].MaoEsquerda);
        Assert.NotNull(lido.Quadros[0].Camera);
    }

    [Fact]
    public async Task ServidorOtaServeManifestoApkRangeEDescobertaUdp()
    {
        string apk = Path.Combine(_dir, "app-debug.apk");
        byte[] conteudo = Enumerable.Range(0, 4096).Select(i => (byte)(i % 251)).ToArray();
        File.WriteAllBytes(apk, conteudo);
        string shaEsperado = Convert.ToHexString(SHA256.HashData(conteudo)).ToLowerInvariant();

        using var srv = new ServidorAtualizacaoApp(apk, 2, "1.1", "teste OTA", portaHttp: 0, portaDescoberta: 0);
        using var http = new HttpClient();

        // /atualizacao.json
        string metaJson = await http.GetStringAsync($"http://127.0.0.1:{srv.PortaLocal}/atualizacao.json");
        using (var doc = JsonDocument.Parse(metaJson))
        {
            Assert.Equal(2, doc.RootElement.GetProperty("versionCode").GetInt32());
            Assert.Equal("1.1", doc.RootElement.GetProperty("versionName").GetString());
            Assert.Equal(shaEsperado, doc.RootElement.GetProperty("sha256").GetString());
            Assert.Equal(4096, doc.RootElement.GetProperty("bytes").GetInt64());
        }

        // /app.apk completo
        byte[] baixado = await http.GetByteArrayAsync($"http://127.0.0.1:{srv.PortaLocal}/app.apk");
        Assert.Equal(conteudo, baixado);

        // /app.apk Range (206 Partial Content)
        var req = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{srv.PortaLocal}/app.apk");
        req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(100, 199);
        using HttpResponseMessage resp = await http.SendAsync(req);
        Assert.Equal(HttpStatusCode.PartialContent, resp.StatusCode);
        byte[] pedaco = await resp.Content.ReadAsByteArrayAsync();
        Assert.Equal(conteudo[100..200], pedaco);

        // Descoberta UDP
        using var udp = new UdpClient();
        udp.Client.ReceiveTimeout = 3000;
        byte[] ping = Encoding.UTF8.GetBytes(ServidorAtualizacaoApp.MsgDescoberta);
        await udp.SendAsync(ping, ping.Length, new IPEndPoint(IPAddress.Loopback, srv.PortaUdpLocal));
        UdpReceiveResult pong = await udp.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(3));
        string respTxt = Encoding.UTF8.GetString(pong.Buffer);
        Assert.Equal($"PS2STUDIO_OK {srv.PortaLocal} 2 1.1", respTxt);
    }

    [Fact]
    public void AppCelularLeVersaoDoMetadataOuGradle()
    {
        string pasta = Path.Combine(_dir, "app_fake");
        string debugDir = Path.Combine(pasta, "app", "build", "outputs", "apk", "debug");
        Directory.CreateDirectory(debugDir);
        File.WriteAllText(Path.Combine(pasta, "app", "build.gradle.kts"), "defaultConfig {\n versionCode = 7\n versionName = \"2.3\"\n}");
        Assert.Equal((7, "2.3"), AppCelular.LerVersaoApk(pasta));

        File.WriteAllText(Path.Combine(debugDir, "output-metadata.json"),
            """{"elements":[{"versionCode":9,"versionName":"2.5","outputFile":"app-debug.apk"}]}""");
        Assert.Equal((9, "2.5"), AppCelular.LerVersaoApk(pasta));
    }

    [Fact]
    public void ClaqueteFiltraDescartadasEExportaBvh()
    {
        string sessao = Path.Combine(_dir, "sessao_claq");
        string tomadas = Path.Combine(sessao, "tomadas");
        Directory.CreateDirectory(tomadas);

        var corpo = Enumerable.Range(0, 32).Select(i => (new Vector3(i * 0.01f, 0.9f + i * 0.01f, 0.05f), 0.95f)).ToArray();
        var q0 = new QuadroFilme3d(0, 0f, corpo, null, [], null, null, null);
        var q1 = new QuadroFilme3d(1600, 1f / 30f, corpo, null, [], null, null, null);
        Psmov3d.Gravar(Path.Combine(tomadas, "tomada_01_heroi_andar.psmov3d"), 48000, 30, Psmov3d.CameraParada, Filme3dAssar.Feicoes52, "{}", [q0, q1]);
        Psmov3d.Gravar(Path.Combine(tomadas, "tomada_02_heroi_andar.psmov3d"), 48000, 30, Psmov3d.CameraParada, Filme3dAssar.Feicoes52, "{}", [q0, q1]);

        File.WriteAllText(Path.Combine(tomadas, "claquete.json"),
            """
            {"versao":1,"tomadas":[
              {"numero":1,"arquivo":"tomadas/tomada_01_heroi_andar.psmov3d","personagem":"heroi","cena":"cena_01","acao":"andar","quadros":2,"duracao_s":0.1,"nota":"boa","observacao":"perfeita"},
              {"numero":2,"arquivo":"tomadas/tomada_02_heroi_andar.psmov3d","personagem":"heroi","cena":"cena_01","acao":"andar","quadros":2,"duracao_s":0.1,"nota":"descartar","observacao":"corte ruim"}
            ]}
            """);

        List<TomadaClaquete> meta = ClaqueteCaptura.Ler(sessao);
        Assert.Equal(2, meta.Count);
        Assert.Equal("boa", meta[0].Nota);

        string outDir = Path.Combine(_dir, "bvh_out");
        var (exp, pul, arqs) = ClaqueteCaptura.ExportarSessaoParaBvh(sessao, outDir);
        Assert.Equal(1, exp);
        Assert.Equal(1, pul);
        string bvhTxt = File.ReadAllText(Assert.Single(arqs));
        Assert.Contains("HIERARCHY", bvhTxt, StringComparison.Ordinal);
        Assert.Contains("MOTION", bvhTxt, StringComparison.Ordinal);
    }

    [Fact]
    public void AdrMesclaSubstituiFeicoesEOlharPreservandoCorpo()
    {
        string corpoArq = Path.Combine(_dir, "corpo.psmov3d");
        string adrArq = Path.Combine(_dir, "adr.psmov3d");
        string outArq = Path.Combine(_dir, "mesclado.psmov3d");

        var pts = Enumerable.Range(0, 32).Select(i => (new Vector3(i * 0.01f, 1.0f, 0f), 0.95f)).ToArray();
        var feZero = new float[52];
        Psmov3d.Gravar(corpoArq, 48000, 30, Psmov3d.CameraArCore, Filme3dAssar.Feicoes52, "{}",
        [
            new QuadroFilme3d(0, 0.0f, pts, feZero, [0, 0, 0, 0], null, null, (new Vector3(0, 1, -2), Quaternion.Identity)),
            new QuadroFilme3d(24000, 0.5f, pts, feZero, [0, 0, 0, 0], null, null, (new Vector3(0, 1, -2), Quaternion.Identity)),
            new QuadroFilme3d(48000, 1.0f, pts, feZero, [0, 0, 0, 0], null, null, (new Vector3(0, 1, -2), Quaternion.Identity)),
        ]);

        var feIni = new float[52]; feIni[25] = 0.0f;
        var feFim = new float[52]; feFim[25] = 1.0f;
        Psmov3d.Gravar(adrArq, 48000, 30, Psmov3d.CameraParada, Filme3dAssar.Feicoes52, "{}",
        [
            new QuadroFilme3d(0, 0.0f, null, feIni, [0.2f, 0.5f, 0.2f, 0.5f], null, null, null),
            new QuadroFilme3d(48000, 1.0f, null, feFim, [0.8f, 0.5f, 0.8f, 0.5f], null, null, null),
        ]);

        Assert.Equal(3, AdrMescla.Mesclar(corpoArq, adrArq, outArq));
        Psmov3d lido = Psmov3d.Ler(outArq);
        Assert.Equal(3, lido.Quadros.Count);
        Assert.Equal(Psmov3d.CameraArCore, lido.ModoCamera);
        Assert.NotNull(lido.Quadros[1].Corpo);
        Assert.NotNull(lido.Quadros[1].Camera);
        Assert.Equal(0.5f, lido.Feicao(lido.Quadros[1], "jawOpen"), 2);
        Assert.Equal(0.5f, lido.Quadros[1].Olhar[0], 2);
    }

    [Fact]
    public void MultiCameraAlinhaYawEFundeOclusoes()
    {
        // Pose de referência (ombros no eixo X: esquerdo em +0.2, direito em -0.2)
        var ptsRef = new Vector3[32];
        var vis1 = Enumerable.Repeat(0.95f, 32).ToArray();
        ptsRef[5] = new(0.2f, 0.45f, 0f);
        ptsRef[12] = new(-0.2f, 0.45f, 0f);
        ptsRef[18] = new(0.1f, 0f, 0f);
        ptsRef[22] = new(-0.1f, 0f, 0f);
        ptsRef[7] = new(0.55f, 0.30f, 0.20f); // mão esquerda
        ptsRef[24] = new(-0.12f, -0.85f, 0.10f); // pé direito

        // Câmera 2 está girada 90° em torno de Y (yaw = -PI/2 em relação à ref)
        var ptsCam2 = ptsRef.Select(p => MultiCameraFusao.GirarYaw(p, -MathF.PI / 2f)).ToArray();
        var vis2 = Enumerable.Repeat(0.95f, 32).ToArray();

        // Oclusão cruzada: cam1 perde mão esquerda (7), cam2 perde pé direito (24)
        vis1[7] = 0.05f;
        vis2[24] = 0.05f;

        QuadroFundido fundido = MultiCameraFusao.FundirQuadros(1.0f,
        [
            new AmostraCamera("cam1", ptsRef, vis1),
            new AmostraCamera("cam2", ptsCam2, vis2),
        ]);

        Assert.Equal(2, fundido.CamerasUsadas);
        Assert.InRange(Vector3.Distance(ptsRef[7], fundido.Pontos[7]), 0f, 0.02f);
        Assert.InRange(Vector3.Distance(ptsRef[24], fundido.Pontos[24]), 0f, 0.02f);
        Assert.True(fundido.Vis[7] > 0.9f);
        Assert.True(fundido.Vis[24] > 0.9f);

        // Fusão offline de 2 arquivos .psmov3d
        string arq1 = Path.Combine(_dir, "mc1.psmov3d");
        string arq2 = Path.Combine(_dir, "mc2.psmov3d");
        string outArq = Path.Combine(_dir, "mc_fundido.psmov3d");
        Psmov3d.Gravar(arq1, 48000, 30, Psmov3d.CameraParada, Filme3dAssar.Feicoes52, "{}",
            [new QuadroFilme3d(0, 0f, [.. Enumerable.Range(0, 32).Select(j => (ptsRef[j], vis1[j]))], null, [], null, null, null)]);
        Psmov3d.Gravar(arq2, 48000, 30, Psmov3d.CameraParada, Filme3dAssar.Feicoes52, "{}",
            [new QuadroFilme3d(0, 0f, [.. Enumerable.Range(0, 32).Select(j => (ptsCam2[j], vis2[j]))], null, [], null, null, null)]);

        Assert.Equal(1, MultiCameraFusao.FundirArquivosPsmov3d([arq1, arq2], outArq));
        Psmov3d res = Psmov3d.Ler(outArq);
        Assert.NotNull(res.Quadros[0].Corpo);
        Assert.InRange(Vector3.Distance(ptsRef[7], res.Quadros[0].Corpo![7].P), 0f, 0.02f);
    }

    [Fact]
    public void CorteInOutEAplicadoNaExportacaoBvh()
    {
        string sessao = Path.Combine(_dir, "sessao_trim");
        string tomadas = Path.Combine(sessao, "tomadas");
        Directory.CreateDirectory(tomadas);
        var corpo = Enumerable.Range(0, 32).Select(i => (new Vector3(i * 0.01f, 0.9f + i * 0.01f, 0.05f), 0.95f)).ToArray();
        var quadros = Enumerable.Range(0, 10)
            .Select(i => new QuadroFilme3d(i * 4800L, i * 0.1f, corpo, null, [], null, null, null))
            .ToArray();
        Psmov3d.Gravar(Path.Combine(tomadas, "tomada_01.psmov3d"), 48000, 10, Psmov3d.CameraParada, Filme3dAssar.Feicoes52, "{}", quadros);
        File.WriteAllText(Path.Combine(tomadas, "claquete.json"),
            """{"versao":1,"tomadas":[{"numero":1,"arquivo":"tomadas/tomada_01.psmov3d","personagem":"heroi","cena":"c1","acao":"andar","quadros":10,"duracao_s":0.9,"nota":"boa","in_s":0.2,"out_s":0.5}]}""");

        string outDir = Path.Combine(_dir, "bvh_trim");
        var (exp, _, arqs) = ClaqueteCaptura.ExportarSessaoParaBvh(sessao, outDir, apenasBoas: true);
        Assert.Equal(1, exp);
        string fullBvh = File.ReadAllText(ClaqueteCaptura.ExportarArquivoBvh(Path.Combine(tomadas, "tomada_01.psmov3d"), Path.Combine(_dir, "full.bvh")));
        string bvh = File.ReadAllText(arqs[0]);
        static int LerFrames(string txt)
        {
            var m = System.Text.RegularExpressions.Regex.Match(txt, @"Frames:\s*(\d+)");
            Assert.True(m.Success, "Linha 'Frames:' ausente no BVH.");
            return int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        }
        int fFull = LerFrames(fullBvh);
        int fTrim = LerFrames(bvh);
        Assert.InRange(fTrim, 2, fFull / 2); // 0.3s vs 0.9s (reamostrado para 30 fps no Assar)
    }

    [Fact]
    public async Task VCamPcLeArquivoEPacoteUdpAoVivo()
    {
        const string json = """{"versao":1,"tipo":"vcam","nome":"vcam_01","suavizacao":0.6,"trava_eixo":"trilho_x","quadros":[[0.0,0,1,2,0,0,0,1,50],[1.5,1,1,2,0,0,0,1,42]]}""";
        TomadaVCamPc tomada = VCamPc.LerJson(json);
        Assert.Equal("vcam_01", tomada.Nome);
        Assert.Equal("trilho_x", tomada.TravaEixo);
        Assert.Equal(2, tomada.Quadros.Count);
        Assert.Equal(1.5f, tomada.DuracaoSeg, 2);
        Assert.Equal(42f, tomada.Quadros[1].FovGraus, 1);

        using var receptor = new ReceptorPrevia(0);
        var recebeu = new TaskCompletionSource<QuadroVCamPc>(TaskCreationOptions.RunContinuationsAsynchronously);
        receptor.QuadroVCam += vq => recebeu.TrySetResult(vq);

        using var udp = new UdpClient();
        byte[] pkt = """{"vcam":1,"t":2.0,"cam":[1.5,2.0,-3.0,0,0,0,1],"fov":55}"""u8.ToArray();
        await udp.SendAsync(pkt, pkt.Length, new IPEndPoint(IPAddress.Loopback, receptor.PortaLocal));

        QuadroVCamPc vq = await recebeu.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, receptor.RecebidosVCam);
        Assert.Equal(new Vector3(1.5f, 2.0f, -3.0f), vq.Posicao);
        Assert.Equal(55f, vq.FovGraus, 1);
    }

    [Fact]
    public void AppCelularFuncionaComApkPreCompiladoLiteEListaDependencias()
    {
        string fakeLite = Path.Combine(_dir, "lite_fake");
        string apkDir = Path.Combine(fakeLite, "tools", "ps2_captura_android", "apk");
        Directory.CreateDirectory(apkDir);
        string apkPath = Path.Combine(apkDir, "app-release.apk");
        File.WriteAllBytes(apkPath, [1, 2, 3, 4]);
        File.WriteAllText(Path.Combine(apkDir, "output-metadata.json"),
            """{"elements":[{"versionCode":10,"versionName":"1.9","outputFile":"app-release.apk"}]}""");

        string? achada = AppCelular.Pasta(fakeLite);
        Assert.NotNull(achada);
        Assert.False(AppCelular.TemCodigoFonte(achada));
        Assert.False(AppCelular.Desatualizado(achada));
        Assert.Equal(apkPath, AppCelular.ApkPreferencial(achada));
        Assert.Equal((10, "1.9"), AppCelular.LerVersaoApk(achada, apkPath));
        Assert.Contains("pré-compilado v1.9 (build 10)", AppCelular.Estado(achada), StringComparison.Ordinal);

        var depsPs1 = Ps1Engine.Core.Build.InstaladorDependencias.Listar(ehPs2: false, fakeLite);
        var depsPs2 = Ps1Engine.Core.Build.InstaladorDependencias.Listar(ehPs2: true, fakeLite);
        Assert.NotEmpty(depsPs1);
        Assert.NotEmpty(depsPs2);
        Assert.Contains(depsPs1, d => d.Id == "adb");
        Assert.Contains(depsPs2, d => d.Id == "adb");
    }
}
