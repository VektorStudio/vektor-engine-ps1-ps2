using System.Net;
using System.Net.Sockets;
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

/// <summary>A aba 📱 Captura da janela do PS2 (item 34): os botões novos, a prévia ao vivo e a lista das sessões.</summary>
[Collection("Ps2")]
public sealed class Ps2CapturaStudioTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2capstudio_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2CapturaStudioTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [AvaloniaFact]
    public void AbaCapturaTemOsBotoesDaFaseDEAPreviaAoVivo()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoCaptura");
        // uma sessão recebida, com 2 pedidos da voz
        string s = Path.Combine(p, "assets", "captura", "20261017_120000");
        Directory.CreateDirectory(s);
        File.WriteAllText(Path.Combine(s, "manifesto.json"), "{}");
        File.WriteAllText(Path.Combine(s, "ai_manifest.json"),
            """{"versao":1,"pedidos":[{"tipo":"som","descricao":"trovao","fala":"x"},{"tipo":"textura","descricao":"pedra","fala":"y"}]}""");
        var w = new Ps2Window(p, _f);
        w.Show();
        Ps2ProjetoViewModel vm = w.Vm!;
        foreach (string nome in new[] { "AcharCelularBotao", "GerarPersonagemCapturaBotao", "GerarPedidosVozBotao", "PreviaCapturaBotao", "PreviaEsqueleto", "MandarFreeMoCapBotao", "TrazerFreeMoCapBotao", "ClipeFreeMoCapBox" })
            Assert.True(w.GetLogicalDescendants().OfType<Control>().Any(c => c.Name == nome), "falta o controle " + nome);
        vm.AtualizarCapturas();
        Assert.Contains("2 pedido(s) da voz", Assert.Single(vm.Capturas), StringComparison.Ordinal);

        // a prévia ao vivo: o pacote do app chega pela porta da prévia e vira o quadro desenhado
        vm.PreviaLigada = true;
        Assert.StartsWith("Escutando", vm.PreviaInfo, StringComparison.Ordinal);
        using (var cel = new UdpClient())
        {
            string pac = "{\"t\":3.5,\"p\":[" + string.Join(",", Enumerable.Range(0, 32).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"[0.0{i % 10},{i * 0.05},0,0.9]"))) + "]}";
            byte[] b = Encoding.UTF8.GetBytes(pac);
            for (int k = 0; k < 50 && vm.QuadroPrevia == null; k++)
            {
                cel.Send(b, b.Length, new IPEndPoint(IPAddress.Loopback, ReceptorPrevia.Porta));
                Thread.Sleep(40);
                Dispatcher.UIThread.RunJobs();
            }
        }
        Assert.True(vm.QuadroPrevia != null, vm.PreviaInfo);
        Assert.Equal(3.5f, vm.QuadroPrevia!.T);
        Assert.StartsWith("Ao vivo", vm.PreviaInfo, StringComparison.Ordinal);
        Assert.Same(vm.QuadroPrevia, w.GetLogicalDescendants().OfType<PreviaEsqueletoControl>().Single().Quadro);
        vm.PreviaLigada = false;
        Assert.Equal("Prévia desligada.", vm.PreviaInfo);
        w.Close();
    }

    [AvaloniaFact]
    public void ZipQueChegaNaPastaVigiadaEntraNaListaDasSessoes()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoVigia");
        string down = Path.Combine(_dir, "Downloads");
        Directory.CreateDirectory(down);
        var w = new Ps2Window(p, _f);
        w.Show();
        Ps2ProjetoViewModel vm = w.Vm!;
        Assert.Contains(w.GetLogicalDescendants().OfType<Control>(), c => c.Name == "VigiarRecepcaoBotao");
        vm.PastasVigiadas = [down];
        vm.VigiarRecepcao = true;
        Assert.StartsWith("Vigiando: ", vm.VigiaInfo, StringComparison.Ordinal);
        // o .zip que o botão ZIP do app manda (a pasta da sessão com o manifesto e o SHA-256 de cada arquivo)
        byte[] t = "{}"u8.ToArray();
        string sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(t)).ToLowerInvariant();
        string tmp = Path.Combine(_dir, "s.zip");
        using (var z = System.IO.Compression.ZipFile.Open(tmp, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var sw = new StreamWriter(z.CreateEntry("20261017_140000/manifesto.json").Open()))
                sw.Write("{\"versao\":1,\"app\":\"PS2Scan3D\",\"aparelho\":\"A52s\",\"modo\":1,\"esqueleto\":\"\",\"arquivos\":[{\"caminho\":\"tempos.json\",\"bytes\":2,\"sha256\":\"" + sha + "\"}]}");
            using Stream s = z.CreateEntry("20261017_140000/tempos.json").Open();
            s.Write(t);
        }
        File.Copy(tmp, Path.Combine(down, "20261017_140000.zip"));
        for (int k = 0; k < 300 && vm.Capturas.Count == 0; k++)
        {
            Thread.Sleep(100);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.Contains("20261017_140000: 2 arquivos", Assert.Single(vm.Capturas), StringComparison.Ordinal);
        Assert.Contains("Recepção: 1 de 1 arquivos certos", vm.Log, StringComparison.Ordinal);
        vm.VigiarRecepcao = false;
        w.Close();
    }
}
