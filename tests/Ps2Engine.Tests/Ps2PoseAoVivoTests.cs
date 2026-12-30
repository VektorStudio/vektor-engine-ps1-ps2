using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>A pose ao vivo no jogo do PS2 (a opção 1 da captura ao vivo, 17/10): os 32 pontos → as matrizes dos ossos, o
/// arquivo host:pose_ao_vivo.bin e o botão 🎮 Pose no jogo. A leitura no jogo é o autoteste POSEVIVO do gate ps2.</summary>
[Collection("Ps2")]
public sealed class Ps2PoseAoVivoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2pose_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2PoseAoVivoTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>Os pontos da pose de repouso devolvem a pose de repouso; o braço esquerdo para cima leva o cotovelo para
    /// cima do ombro (com o comprimento do braço do personagem); o lado esquerdo da pessoa é o +X.</summary>
    internal static void ConferirRepousoEBraco(Ps2PoseAoVivo pose)
    {
        var (p, v) = pose.PontosDeRepouso();
        Matrix4x4[] r = pose.Repouso(), m = pose.Pose(p, v);
        Assert.Equal(pose.Ossos, m.Length);
        for (int b = 0; b < m.Length; b++)
            for (int k = 0; k < 16; k++)
                Assert.True(MathF.Abs(m[b][k / 4, k % 4] - r[b][k / 4, k % 4]) < 1e-3f, $"osso {b}: a pose de repouso mudou ({m[b]} x {r[b]})");
        int braco = pose.OssoDo("LeftArm"), ante = pose.OssoDo("LeftForeArm"), direito = pose.OssoDo("RightArm");
        Assert.True(braco >= 0 && ante >= 0 && direito >= 0, string.Join(", ", pose.Mapa));
        Vector3 ombro = pose.JuntaDeRepouso(braco), cotovelo = pose.JuntaDeRepouso(ante);
        Assert.True(ombro.X > pose.JuntaDeRepouso(direito).X, "o braço esquerdo tem de ficar em +X");
        // o braço esquerdo esticado para cima (a pessoa com o cotovelo e o pulso acima do ombro)
        var q = (Vector3[])p.Clone();
        float l = 0.3f;
        q[6] = q[5] + new Vector3(0, l, 0);
        q[7] = q[6] + new Vector3(0, l, 0);
        v[6] = v[7] = 1;
        m = pose.Pose(q, v);
        Assert.True(Matrix4x4.Invert(r[braco], out Matrix4x4 inv));
        Vector3 c = Vector3.Transform(Vector3.Transform(cotovelo, inv), m[braco]);
        float comp = Vector3.Distance(ombro, cotovelo);
        Assert.True(Vector3.Distance(c, ombro + new Vector3(0, comp, 0)) < 0.01f, $"o cotovelo foi para {c}; esperado {ombro + new Vector3(0, comp, 0)}");
        // o braço direito e as pernas não mexeram
        int coxa = pose.OssoDo("LeftUpLeg");
        Assert.True(coxa >= 0);
        for (int k = 0; k < 16; k++) Assert.True(MathF.Abs(m[coxa][k / 4, k % 4] - r[coxa][k / 4, k % 4]) < 1e-3f);
        for (int k = 0; k < 16; k++) Assert.True(MathF.Abs(m[direito][k / 4, k % 4] - r[direito][k / 4, k % 4]) < 1e-3f);
    }

    [Fact]
    public void PersonagemProntoDoStudioSegueOsPontos()
    {
        var problemas = new List<string>();
        Ps2PoseAoVivo? pose = Ps2PoseAoVivo.DoPersonagem("preset:Soldado", problemas);
        Assert.True(pose != null, string.Join(" ", problemas));
        Assert.True(pose.Ligados >= 9, string.Join(", ", pose.Mapa));
        Assert.Contains(pose.Mapa, x => x.StartsWith("Hips=Quadril", StringComparison.Ordinal));
        ConferirRepousoEBraco(pose);
    }

    [Fact]
    public void PersonagemSemOsOssosDaCapturaAvisa()
    {
        // o GLB de teste do gate: 2 ossos sem os nomes do corpo
        string glb = Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "teste", "personagem_teste.glb");
        var problemas = new List<string>();
        Assert.Null(Ps2PoseAoVivo.DoPersonagem(glb, problemas));
        Assert.Contains(problemas, x => x.Contains("não tem os ossos com os nomes da captura", StringComparison.Ordinal));
        // e o boneco da engine (sem personagem no projeto)
        string proj = Ps2Projeto.Criar(_f, _dir, "SemPersonagem");
        problemas.Clear();
        Assert.Null(Ps2PoseAoVivo.Abrir(proj, problemas));
        Assert.Contains(problemas, x => x.Contains("boneco da engine", StringComparison.Ordinal));
    }

    [Fact]
    public void PacoteTemOFormatoQueAEngineLe()
    {
        // o mesmo formato do src/pose_ao_vivo.h: "POSV", versão 1, a sequência, os ossos, o tempo, 12 zeros e 3 linhas de 4
        byte[] b = Ps2PoseAoVivo.Pacote(7, 1.5f, [Matrix4x4.CreateTranslation(1, 2, 3), Matrix4x4.CreateScale(2)]);
        Assert.Equal(32 + 2 * 48, b.Length);
        Assert.Equal("POSV", Encoding.ASCII.GetString(b, 0, 4));
        Assert.Equal(1, BitConverter.ToInt32(b, 4));
        Assert.Equal(7u, BitConverter.ToUInt32(b, 8));
        Assert.Equal(2, BitConverter.ToInt32(b, 12));
        Assert.Equal(1.5f, BitConverter.ToSingle(b, 16));
        Assert.All(b[20..32], x => Assert.Equal(0, x));
        float[] m0 = [.. Enumerable.Range(0, 12).Select(k => BitConverter.ToSingle(b, 32 + k * 4))];
        Assert.Equal(new float[] { 1, 0, 0, 1, 0, 1, 0, 2, 0, 0, 1, 3 }, m0);
        Assert.Equal(2f, BitConverter.ToSingle(b, 32 + 48));
        // gravar pelo temporário e apagar
        string pasta = Path.Combine(_dir, "host");
        Directory.CreateDirectory(pasta);
        Assert.Equal(1, Ps2PoseAoVivo.GravarPacote([pasta, Path.Combine(_dir, "nao_existe")], b));
        Assert.Equal(b, File.ReadAllBytes(Path.Combine(pasta, Ps2PoseAoVivo.Arquivo)));
        Assert.False(File.Exists(Path.Combine(pasta, Ps2PoseAoVivo.Arquivo + ".tmp")));
        Ps2PoseAoVivo.Apagar([pasta]);
        Assert.False(File.Exists(Path.Combine(pasta, Ps2PoseAoVivo.Arquivo)));
    }

    [AvaloniaFact]
    public void BotaoPoseNoJogoGravaOArquivoComAPrevia()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoPoseVivo");
        string json = Path.Combine(p, "ps2projeto.json");
        var info = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(json))!.AsObject();
        info["personagem"] = "Soldado";
        File.WriteAllText(json, info.ToJsonString());
        string host = Path.Combine(_dir, "host_jogo");
        Directory.CreateDirectory(host);
        var w = new Ps2Window(p, _f);
        w.Show();
        Ps2ProjetoViewModel vm = w.Vm!;
        Assert.Contains(w.GetLogicalDescendants().OfType<Control>(), c => c.Name == "PoseNoJogoBotao");
        vm.PastasPose = [host];
        vm.PoseNoJogo = true;
        Assert.True(vm.PoseNoJogo, vm.PoseNoJogoInfo);
        Assert.True(vm.PreviaLigada); // ligar a pose liga a prévia (é ela que recebe os pontos)
        string arq = Path.Combine(host, Ps2PoseAoVivo.Arquivo);
        using (var cel = new UdpClient())
        {
            string pac = "{\"t\":2.0,\"p\":[" + string.Join(",", Enumerable.Range(0, 32).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[0.0{i % 10},{i * 0.05},0,0.9]"))) + "]}";
            byte[] b = Encoding.UTF8.GetBytes(pac);
            for (int k = 0; k < 50 && !File.Exists(arq); k++)
            {
                cel.Send(b, b.Length, new IPEndPoint(IPAddress.Loopback, ReceptorPrevia.Porta));
                Thread.Sleep(80);
                Dispatcher.UIThread.RunJobs();
            }
        }
        Assert.True(File.Exists(arq), vm.PoseNoJogoInfo + " | " + vm.PreviaInfo);
        byte[] d = File.ReadAllBytes(arq);
        Assert.Equal("POSV", Encoding.ASCII.GetString(d, 0, 4));
        int ossos = BitConverter.ToInt32(d, 12);
        Assert.Equal(32 + ossos * 48, d.Length);
        Assert.True(BitConverter.ToUInt32(d, 8) >= 1);
        Assert.Equal(2.0f, BitConverter.ToSingle(d, 16));
        vm.PoseNoJogo = false;
        Assert.False(File.Exists(arq)); // desligar apaga: o jogo volta aos clipes
        vm.PreviaLigada = false;
        w.Close();
    }
}
