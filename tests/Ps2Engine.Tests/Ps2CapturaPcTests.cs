using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using EngineTests.Comum;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Captura;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A fase D da captura (item 34) e os itens 36l e 36m: a prévia ao vivo pelo UDP, achar o celular pelo mDNS, o diretor por
/// voz e o personagem gerado pelo pipeline do PC (tools/captura_pc) a partir de uma sessão sintética, conferido pelo leitor
/// do jogo (Ps2Personagem).
/// </summary>
public sealed class Ps2CapturaPcTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2cappc_" + Guid.NewGuid().ToString("N"));

    public Ps2CapturaPcTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string PacotePrevia(float t) =>
        "{\"t\":" + t.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"p\":[" +
        string.Join(",", Enumerable.Range(0, 32).Select(i => $"[{i}.5,{-i},0.25,0.9]")) + "]}";

    [Fact]
    public void PacoteDaPreviaDoApp()
    {
        QuadroPrevia? q = ReceptorPrevia.Ler(Encoding.UTF8.GetBytes(PacotePrevia(1.5f)));
        Assert.NotNull(q);
        Assert.Equal(1.5f, q.T);
        Assert.Equal(31.5f, q.Pontos[31].X);
        Assert.Equal(-31f, q.Pontos[31].Y);
        Assert.Equal(0.9f, q.Vis[0]);
        Assert.Null(ReceptorPrevia.Ler("{\"t\":1,\"p\":[[1,2,3,4]]}"u8.ToArray())); // não tem os 32
        Assert.Null(ReceptorPrevia.Ler("lixo"u8.ToArray()));
    }

    [Fact]
    public async Task PreviaAoVivoPeloUdp()
    {
        using var r = new ReceptorPrevia(0);
        var chegou = new TaskCompletionSource<QuadroPrevia>(TaskCreationOptions.RunContinuationsAsynchronously);
        r.Quadro += q => chegou.TrySetResult(q);
        using var cel = new UdpClient();
        byte[] p = Encoding.UTF8.GetBytes(PacotePrevia(2.25f));
        await cel.SendAsync(p, p.Length, new IPEndPoint(IPAddress.Loopback, r.PortaLocal));
        QuadroPrevia q = await chegou.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2.25f, q.T);
        Assert.Equal(1, r.Recebidos);
    }

    // ---------------------------------------------------------------- mDNS

    private static void Nome(List<byte> b, string nome)
    {
        foreach (string parte in nome.Split('.'))
        {
            b.Add((byte)parte.Length);
            b.AddRange(Encoding.ASCII.GetBytes(parte));
        }
        b.Add(0);
    }

    private static void U16(List<byte> b, int v) => b.AddRange(new[] { (byte)(v >> 8), (byte)v });

    /// <summary>Uma resposta como a do NsdManager: o PTR, o SRV e o A, com ponteiros de compressão.</summary>
    private static byte[] RespostaMdns()
    {
        var b = new List<byte>();
        U16(b, 0); U16(b, 0x8400); U16(b, 0); U16(b, 1); U16(b, 0); U16(b, 2);
        int servico = b.Count;
        Nome(b, "_ps2scan3d._tcp.local"); // o nome do PTR
        U16(b, 12); U16(b, 1); b.AddRange(new byte[] { 0, 0, 0x11, 0x94 });
        var rd = new List<byte> { 15 };
        rd.AddRange(Encoding.ASCII.GetBytes("PS2Scan3D-Pixel"));
        rd.Add(0xC0); rd.Add((byte)servico); // "...._ps2scan3d._tcp.local" pelo ponteiro
        U16(b, rd.Count);
        int instancia = b.Count;
        b.AddRange(rd);
        // o SRV da instância (o nome pelo ponteiro): a porta 47321 e o alvo Pixel.local
        b.Add(0xC0); b.Add((byte)instancia);
        U16(b, 33); U16(b, 0x8001); b.AddRange(new byte[] { 0, 0, 0, 120 });
        var srv = new List<byte>();
        U16(srv, 0); U16(srv, 0); U16(srv, 47321);
        Nome(srv, "Pixel.local");
        U16(b, srv.Count);
        int alvo = b.Count + 6;
        b.AddRange(srv);
        // o A do Pixel.local (pelo ponteiro para o alvo do SRV)
        b.Add(0xC0); b.Add((byte)alvo);
        U16(b, 1); U16(b, 0x8001); b.AddRange(new byte[] { 0, 0, 0, 120 });
        U16(b, 4); b.AddRange(new byte[] { 192, 168, 0, 20 });
        return [.. b];
    }

    [Fact]
    public void MdnsPerguntaELeOCelular()
    {
        byte[] q = DescobertaCelular.Consulta();
        Assert.Equal(1, q[5]); // uma pergunta
        Assert.Equal(new byte[] { 0, 12, 0x80, 1 }, q[^4..]); // PTR, IN com o bit QU
        Assert.Contains("_ps2scan3d", Encoding.ASCII.GetString(q), StringComparison.Ordinal);
        CelularAchado c = Assert.Single(DescobertaCelular.Ler(RespostaMdns()));
        Assert.Equal("PS2Scan3D-Pixel", c.Nome);
        Assert.Equal("192.168.0.20", c.Ip);
        Assert.Equal(Recebimento.Porta, c.Porta);
        Assert.Empty(DescobertaCelular.Ler(RespostaMdns()[..40])); // cortada: nada
    }

    // ---------------------------------------------------------------- o diretor por voz

    private string ProjetoPs2()
    {
        string p = Path.Combine(_dir, "proj");
        Directory.CreateDirectory(p);
        File.WriteAllText(Path.Combine(p, Ps2ProjetoInfo.FileName), "{\"nome\":\"Teste\"}");
        return p;
    }

    private const string Manifesto = """
{"versao":1,"encerrar":true,"pedidos":[
 {"tipo":"objeto3d","descricao":"espada medieval low poly","poligonos":400,"no":15,"fala":"IA, gere asset 3D de uma espada medieval"},
 {"tipo":"textura","descricao":"armadura desgastada","lado":100,"parte":"tronco","no":2,"fala":"IA, gere textura de armadura desgastada"},
 {"tipo":"som","descricao":"passos metalicos","fala":"IA, gere som de passos metálicos"},
 {"tipo":"musica","descricao":"suspense industrial","bpm":110,"segundos":45,"fala":"IA, gere música tema"}]}
""";

    [Fact]
    public void DiretorLeOManifestoEPrefereOWhisper()
    {
        string s = Path.Combine(_dir, "sessao");
        Directory.CreateDirectory(s);
        Assert.Empty(DiretorIa.Ler(s));
        File.WriteAllText(Path.Combine(s, "ai_manifest.json"), Manifesto);
        List<PedidoDiretor> p = DiretorIa.Ler(s);
        Assert.Equal(["objeto3d", "textura", "som", "musica"], p.Select(x => x.Tipo));
        Assert.Equal(400, p[0].Numero("poligonos"));
        Assert.Equal("tronco", p[1].Parte);
        Assert.Equal(64, DiretorIa.LadoDe(p[1])); // 100 → a potência de 2 de baixo
        Assert.Equal(256, DiretorIa.LadoDe(p[0]));
        Assert.Matches("^[a-z0-9_]{1,12}$", DiretorIa.NomeDe(p[2], 2));
        Assert.True(IaEfeitos.NomeValido(DiretorIa.NomeDe(p[2], 2)));
        Assert.Equal(2, DiretorIa.ParaEfeito(p[2]).Segundos);
        PedidoMusicaIa m = DiretorIa.ParaMusica(p[3]);
        Assert.Equal((110, 45), (m.Bpm, m.Segundos));
        File.WriteAllText(Path.Combine(s, "ai_manifest_whisper.json"), """{"versao":1,"pedidos":[{"tipo":"som","descricao":"trovao","fala":"x"}]}""");
        Assert.Equal("trovao", Assert.Single(DiretorIa.Ler(s)).Descricao);
    }

    [Fact]
    public async Task DiretorGeraOObjetoEATexturaPelaEsteira()
    {
        string proj = ProjetoPs2();
        string s = Path.Combine(_dir, "sessao2");
        Directory.CreateDirectory(s);
        File.WriteAllText(Path.Combine(s, "ai_manifest.json"), Manifesto);
        List<PedidoDiretor> p = DiretorIa.Ler(s);
        var x = new IaExecutorFalso();
        var d = new DiretorIa(Raiz.Repo(), x);
        string r0 = await d.GerarAsync(proj, p[0], 0);
        Assert.StartsWith("✔ objeto 3D", r0, StringComparison.Ordinal);
        Assert.Contains("HAND_RIGHT", r0, StringComparison.Ordinal);
        Assert.Single(Directory.GetFiles(Path.Combine(proj, "assets", "ia"), IaObjeto.FileName, SearchOption.AllDirectories));
        string r1 = await d.GerarAsync(proj, p[1], 1);
        Assert.StartsWith("✔ textura 64x64", r1, StringComparison.Ordinal);
        string png = Directory.GetFiles(Path.Combine(proj, "assets", "texturas_voz"), "*.png").Single(f => !f.EndsWith("_ia.png", StringComparison.Ordinal));
        using var bmp = SkiaSharp.SKBitmap.Decode(png);
        Assert.Equal((64, 64), (bmp.Width, bmp.Height));
        Assert.True(bmp.Pixels.Select(c => (uint)c).Distinct().Count() <= 256);
    }

    // ---------------------------------------------------------------- a ponte com o FreeMoCap (DT-141)

    /// <summary>Um .npy de float64 (o formato do NumPy, versão 1.0) com a forma dada.</summary>
    private static void Npy(string arquivo, double[] dados, params int[] forma)
    {
        string cab = "{'descr': '<f8', 'fortran_order': False, 'shape': (" + string.Join(", ", forma) + (forma.Length == 1 ? "," : "") + "), }";
        int total = 10 + cab.Length + 1;
        cab = cab.PadRight(cab.Length + (64 - total % 64) % 64) + "\n";
        using var f = new BinaryWriter(File.Create(arquivo));
        f.Write(new byte[] { 0x93, (byte)'N', (byte)'U', (byte)'M', (byte)'P', (byte)'Y', 1, 0 });
        f.Write((ushort)cab.Length);
        f.Write(Encoding.ASCII.GetBytes(cab));
        foreach (double d in dados) f.Write(d);
    }

    [Fact]
    public async Task TrazerDoFreeMoCapViraUmClipeDaSessao()
    {
        // uma gravação no formato da versão 2.0 alfa 25 (conferido no PC do usuário): 27 pontos do RTMPose em milímetros, Z para cima
        string[] nomes = ["nose", "left_eye", "right_eye", "left_ear", "right_ear", "left_shoulder", "right_shoulder", "left_elbow", "right_elbow",
            "left_wrist", "right_wrist", "left_hip", "right_hip", "left_knee", "right_knee", "left_ankle", "right_ankle", "left_big_toe",
            "left_small_toe", "left_heel", "right_big_toe", "right_small_toe", "right_heel", "head_center", "neck_center", "trunk_center", "hips_center"];
        double[][] base0 =
        [
            [0, -80, 1600], [30, -70, 1630], [-30, -70, 1630], [75, 0, 1600], [-75, 0, 1600], [190, 0, 1420], [-190, 0, 1420], [300, 0, 1200],
            [-300, 0, 1200], [380, 0, 1000], [-380, 0, 1000], [90, 0, 920], [-90, 0, 920], [95, 0, 500], [-95, 0, 500], [95, 10, 80],
            [-95, 10, 80], [100, -130, 20], [120, -120, 20], [95, 40, 20], [-100, -130, 20], [-120, -120, 20], [-95, 40, 20], [0, 0, 1600],
            [0, 0, 1420], [0, 0, 1150], [0, 0, 920],
        ];
        int q = 20;
        var dados = new List<double>();
        var csv = new StringBuilder("frame,keypoint,x,y,z\n");
        for (int f = 0; f < q; f++)
            for (int i = 0; i < 27; i++)
            {
                double[] p = [base0[i][0], base0[i][1], base0[i][2] + (i is 13 or 15 or 17 ? 40 * Math.Sin(f / 3.0) : 0)];
                dados.AddRange(p);
                csv.Append(System.Globalization.CultureInfo.InvariantCulture, $"{f},{nomes[i]},{p[0]},{p[1]},{p[2]}\n");
            }
        string grav = Path.Combine(_dir, "freemocap_data", "recordings", "teste");
        Directory.CreateDirectory(Path.Combine(grav, "output_data"));
        Npy(Path.Combine(grav, "output_data", "rtmpose_body_3d_xyz.npy"), [.. dados], q, 27, 3);
        File.WriteAllText(Path.Combine(grav, "output_data", "rtmpose_body_3d_xyz.csv"), csv.ToString());
        Assert.Equal(grav, Assert.Single(FreeMoCapPonte.Gravacoes(Path.Combine(_dir, "freemocap_data", "recordings"))));
        string sessao = Path.Combine(_dir, "sessao_fmc");
        Directory.CreateDirectory(sessao);
        var p0 = new FreeMoCapPonte(Raiz.Repo(), new IaExecutorProcesso()) { PythonForcado = "python" };
        var (ok, linhas) = await p0.TrazerAsync(grav, sessao, "andar");
        Assert.True(ok, string.Join(" | ", linhas));
        Assert.Contains(linhas, l => l == "FREEMOCAP OK clipe andar: 20 quadros (0.67 s) em freemocap_andar.skel32");
        var (fps, quadros) = Skel32.Ler(File.ReadAllBytes(Path.Combine(sessao, "freemocap_andar.skel32")));
        Assert.Equal((30, 20), (fps, quadros.Count));
        Assert.Equal(0f, quadros[0].Pontos[0].P.Length(), 3); // a origem no quadril, como o celular grava
        Assert.Contains("\"andar\"", File.ReadAllText(Path.Combine(sessao, "clipes_extra.json")), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- o manifesto do app chega inteiro

    private sealed class CelularFalso(string manifesto, Dictionary<string, byte[]> arquivos) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var q = System.Web.HttpUtility.ParseQueryString(req.RequestUri!.Query);
            if (req.RequestUri.AbsolutePath == "/manifesto.json")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(manifesto, Encoding.UTF8, "application/json") });
            return Task.FromResult(q["caminho"] is { } c && arquivos.TryGetValue(c, out byte[]? d)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(d) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    [Fact]
    public async Task RecebimentoGuardaOManifestoComoOAppMandou()
    {
        byte[] t = "{}"u8.ToArray();
        string sha = Convert.ToHexString(SHA256.HashData(t)).ToLowerInvariant();
        string man = "{\"versao\":1,\"aparelho\":\"X\",\"modo\":1,\"Ignore_Audio_Gear\":true,\"Debug_Wireframe_Skin\":true,\"grade_rosto\":true,\"altura_pessoa\":1.62," +
                     "\"esqueleto\":\"\",\"arquivos\":[{\"caminho\":\"tempos.json\",\"bytes\":2,\"sha256\":\"" + sha + "\"}]}";
        using var http = new HttpClient(new CelularFalso(man, new() { ["tempos.json"] = t }));
        string dest = Path.Combine(_dir, "rec");
        ResultadoRecebimento r = await Recebimento.BaixarAsync(http, new Uri("http://192.0.2.1:47321/"), "123456", dest);
        Assert.True(r.Ok, string.Join("; ", r.Problemas));
        string gravado = File.ReadAllText(Path.Combine(dest, "manifesto.json"));
        Assert.Contains("\"Debug_Wireframe_Skin\":true", gravado, StringComparison.Ordinal);
        Assert.Contains("\"altura_pessoa\":1.62", gravado, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- o personagem pelo pipeline do PC

    [Fact]
    public async Task SemOGlbOPipelineFalhaComOMotivo()
    {
        string sessao = Path.Combine(_dir, "s0");
        Directory.CreateDirectory(sessao);
        File.WriteAllText(Path.Combine(sessao, "manifesto.json"), "{}");
        var c = new CapturaPersonagem(Raiz.Repo(), new IaExecutorFalso { FalharCom = 1 }) { PythonForcado = "python" };
        CapturaGerada g = await c.GerarAsync(ProjetoPs2(), sessao);
        Assert.False(g.Ok);
        Assert.StartsWith("O pipeline falhou", g.Mensagem, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_dir, "proj", "assets", "personagem", "personagem.glb")));
    }

    /// <summary>
    /// O caminho inteiro com o Python de verdade (o mesmo do gate pytools, com o NumPy, o SciPy e o Pillow): a sessão
    /// sintética do celular (um corpo de elipsoides girando na frente da câmera), o pipeline do PC e o personagem lido pelo
    /// leitor do jogo, com os 25 ossos, o IK dos pés, a cabeça, os clipes e a textura.
    /// </summary>
    [Fact]
    public async Task SessaoSinteticaViraOPersonagemDoJogo()
    {
        string repo = Raiz.Repo();
        string sessao = Path.Combine(_dir, "sessao_sintetica");
        var psi = new ProcessStartInfo("python") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in new[] { "-m", "captura_pc", "sintetico", sessao, "--vistas", "16" }) psi.ArgumentList.Add(a);
        psi.Environment["PYTHONPATH"] = Path.Combine(repo, "tools");
        using (Process p = Process.Start(psi)!)
        {
            string erro = await p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync();
            Assert.True(p.ExitCode == 0, "a sessão sintética não foi gerada (o Python do PATH precisa do NumPy, do SciPy e do Pillow): " + erro);
        }
        string proj = ProjetoPs2();
        string antigo = Path.Combine(proj, "assets", "personagem", "aaa_antigo.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(antigo)!);
        File.WriteAllBytes(antigo, [1, 2, 3]);
        var linhas = new List<string>();
        var c = new CapturaPersonagem(repo, new IaExecutorProcesso()) { PythonForcado = "python", SemBlender = true };
        CapturaGerada g = await c.GerarAsync(proj, sessao, l => { lock (linhas) linhas.Add(l); });
        Assert.True(g.Ok, g.Mensagem + " | " + string.Join(" | ", linhas.TakeLast(5)));
        Assert.Contains(linhas, l => l.StartsWith("CAPTURA OK", StringComparison.Ordinal));
        // o .glb antigo foi guardado, não apagado; o jogo pega o personagem novo
        Assert.False(File.Exists(antigo));
        Assert.Single(Directory.GetFiles(Path.Combine(proj, "assets", "personagem_antigo"), "aaa_antigo_*.glb"));
        Assert.Equal(g.Glb, Ps2Personagem.Fonte(proj));
        var problemas = new List<string>();
        Ps2PersonagemDados? d = Ps2Personagem.Ler(g.Glb!, problemas);
        Assert.NotNull(d);
        Assert.Equal(25, d.NOssos);
        Assert.InRange(d.Pos.Count / 3, 1800, 2500);
        Assert.NotNull(d.Esqueleto);
        Assert.Equal(2, d.Esqueleto.Pernas.Count); // o IK dos pés reconhece as duas pernas
        Assert.True(d.Esqueleto.Cabeca >= 0);
        Assert.True(Ps2Personagem.Escolher(d.Clipes.Select(x => x.Nome).ToList(), "parado") >= 0);
        Assert.True(Ps2Personagem.Escolher(d.Clipes.Select(x => x.Nome).ToList(), "andar") >= 0);
        Assert.NotNull(d.Textura);
        Assert.All(d.Pesos, w => Assert.Equal(255, w[0] + w[1] + w[2] + w[3]));
        // o jogo põe o personagem com 1,70 m, de pé em Y = 0
        float altura = Enumerable.Range(0, d.Pos.Count).Max(v => Ps2Personagem.PosicaoNoJogo(d, 0, 0, v).Y);
        Assert.InRange(altura, 1.6f, 1.8f);
        Assert.True(File.Exists(Path.Combine(sessao, "personagem_relatorio.json")));
        // a pose ao vivo no jogo (17/10): os 25 ossos do personagem da captura são achados um a um pelo nome
        Ps2PoseAoVivo? pose = Ps2PoseAoVivo.DoPersonagem(g.Glb!, problemas);
        Assert.True(pose != null, string.Join(" ", problemas));
        Assert.Equal(25, pose.Ligados);
        Ps2PoseAoVivoTests.ConferirRepousoEBraco(pose);
    }
}
