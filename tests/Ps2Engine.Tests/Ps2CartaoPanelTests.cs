using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS11 e (20/11/2026): o cartão de memória do PS2 completo no Studio (Views/Ps2CartaoPanel, o mesmo Ps2Cartao do
/// ps1cli ps2 cartao): formatar sem apagar o que existe, criar pasta, pôr e tirar um arquivo, apagar, e pôr o ps2link.
/// Cada mudança fica gravada na imagem (relida do disco no fim).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2CartaoPanelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2cartaopainel_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2CartaoPanelTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [AvaloniaFact]
    public void FormatarCriarPorTirarEApagarFicamGravadosNaImagem()
    {
        string img = Path.Combine(_dir, "cartao.ps2");
        var painel = new Ps2CartaoPanel(_f, () => "192.0.2.80");
        var w = new Window { Content = painel };
        w.Show();
        try
        {
            Assert.Null(painel.Formatar(img));
            Assert.NotNull(painel.Formatar(img)); // o arquivo já existe: formatar de novo é recusado
            Assert.Null(painel.CriarPasta("MEUJOGO"));
            Assert.Contains("MEUJOGO/", painel.Nomes);
            painel.Escolher("MEUJOGO");
            painel.Entrar();
            Assert.Equal("/MEUJOGO", painel.Pasta);
            string arq = Path.Combine(_dir, "dados.bin");
            byte[] dados = [.. Enumerable.Range(0, 3000).Select(i => (byte)(i * 7))];
            File.WriteAllBytes(arq, dados);
            Assert.Null(painel.Por(arq));
            Assert.Contains("dados.bin", painel.Nomes);

            // a imagem gravada no disco tem o arquivo, igual
            Assert.Equal(dados, Ps2Cartao.Abrir(img).Ler("/MEUJOGO/dados.bin"));
            painel.Escolher("dados.bin");
            string volta = Path.Combine(_dir, "volta.bin");
            Assert.Null(painel.Tirar(volta));
            Assert.Equal(dados, File.ReadAllBytes(volta));

            Assert.Null(painel.Apagar());
            Assert.False(Ps2Cartao.Abrir(img).Existe("/MEUJOGO/dados.bin"));
        }
        finally
        {
            w.Close();
        }
    }

    [AvaloniaFact]
    public void OPs2linkVaiParaOCartaoComOIpDoConsole()
    {
        if (!_f.Pronto) return; // sem o ps2link compilado (tools/ps2, fora do git): o gate ps2 diz o que falta
        string img = Path.Combine(_dir, "console.ps2");
        var painel = new Ps2CartaoPanel(_f, () => "192.0.2.80");
        var w = new Window { Content = painel };
        w.Show();
        try
        {
            Assert.Null(painel.Formatar(img));
            Assert.Null(painel.PorPs2link());
            Ps2Cartao c = Ps2Cartao.Abrir(img);
            Assert.True(c.Existe(Ps2Console.PastaNoCartao + "/PS2LINK.ELF"));
            var semIp = new Ps2CartaoPanel(_f, () => "");
            Assert.Null(semIp.Abrir(img));
            Assert.NotNull(semIp.PorPs2link()); // sem o IP do console, recusa
        }
        finally
        {
            w.Close();
        }
    }
}
