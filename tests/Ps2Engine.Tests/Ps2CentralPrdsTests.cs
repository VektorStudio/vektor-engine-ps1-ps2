using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2.Prds;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// PRDS6 (28/11/2026): a Central PRDS no 📡 Console. O registro do lado do PC (as linhas do tools/prds/central_pc.py e as
/// que a Central manda, escritas como saem) vira o estado da sessão, e o painel mostra.
/// </summary>
public sealed class Ps2CentralPrdsTests
{
    private static readonly string[] Linhas =
    [
        "PC:CONEXAO a Central conectou",
        "PC:OLA OLA CENTRAL 2 caps=65",
        "PC:CAPS em comum 65 (telemetria, captura_gs, batida, packbits)",
        "PC:BATIDA a Central está viva (1)",
        "PC:DERRUBADA o gate fecha esta conexão para provar a volta",
        "PC:CONEXAO a Central desconectou (1 batida(s))",
        "PC:CONEXAO a Central conectou",
        "PRDS:PING enviados=4 recebidos=4 min_ms=0.81 med_ms=1.02 max_ms=1.40 desvio_ms=0.22",
        "PRDS:CENTRAL q=600 fps=59.9 quadro_ms=4.10 rede=6 estourou=0 monitor=12 monitor_ms=0.13 monitor_pior_ms=0.20 fila_recusadas=0 fila_tiradas=0",
        "PRDS:HW bios 0220JC20060905 medido",
        "PRDS:HW temperatura 41 medido",
        "PRDS:IOP modulos=22 rede=ok custo_ms=0.420 medido",
        "PRDS:POS q=10 sala=posto x=1 y=2 z=3",
    ];

    [Fact]
    public void ORegistroViraOEstado()
    {
        PrdsEstado e = Ps2CentralPrds.Ler(Linhas);
        Assert.True(e.Conectada);
        Assert.Equal(1, e.Voltas);
        Assert.True(e.BatidaVista);
        Assert.Equal("telemetria, captura_gs, batida, packbits", e.Capacidades);
        Assert.Equal("4/4, médio 1.02 ms (mín. 0.81, máx. 1.40, desvio 0.22)", e.Ping);
        Assert.Equal(59.9, e.FpsCentral);
        Assert.Equal(new PrdsMedida("bios", "0220JC20060905", "medido"), e.Hardware["bios"]);
        Assert.Equal("41", e.Hardware["temperatura"].Valor);
        Assert.StartsWith("IOP modulos=22 rede=ok", e.Iop);
        Assert.Equal(1, e.LinhasTelemetriaJogo);
        Assert.False(Ps2CentralPrds.Ler(Linhas[..6]).Conectada);
    }

    [Fact]
    public void OComandoEORegistroMaisNovo()
    {
        string raiz = Directory.CreateTempSubdirectory("prds6_").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(raiz, "tools", "prds", "saida"));
            File.WriteAllText(Path.Combine(raiz, "tools", "prds", "central_pc.py"), "");
            Assert.Equal(raiz, Ps2CentralPrds.AcharRaiz(Path.Combine(raiz, "tools", "prds", "saida")));
            string velho = Ps2CentralPrds.RegistroNovo(raiz, new DateTime(2026, 11, 28, 10, 0, 0));
            string novo = Ps2CentralPrds.RegistroNovo(raiz, new DateTime(2026, 11, 28, 11, 0, 0));
            File.WriteAllLines(velho, ["PC:CONEXAO a Central conectou"]);
            File.WriteAllLines(novo, Linhas);
            File.SetLastWriteTimeUtc(velho, DateTime.UtcNow.AddMinutes(-5));
            Assert.Equal(novo, Ps2CentralPrds.RegistroMaisNovo(Path.Combine(raiz, Ps2CentralPrds.PastaSaida)));
            Assert.Equal(Linhas.Length, Ps2CentralPrds.LerRegistro(novo).Count);
            var psi = Ps2CentralPrds.Comando(raiz, novo, janela: true);
            Assert.Equal([Path.Combine(raiz, "tools", "prds", "central_pc.py"), "--quieto", "--registro", novo, "--janela"], psi.ArgumentList);
        }
        finally
        {
            Directory.Delete(raiz, true);
        }
    }

    [Fact]
    public void OPedidoDeLeituraDaMemoria()
    {
        Assert.Equal("ler 00100000 256", Ps2CentralPrds.PedidoLer("0x100000", "256"));
        Assert.Equal("ler 70000000 16", Ps2CentralPrds.PedidoLer(" 70000000 ", "16"));
        Assert.Null(Ps2CentralPrds.PedidoLer("xyz", "16"));
        Assert.Null(Ps2CentralPrds.PedidoLer("100000", "0"));
        Assert.Null(Ps2CentralPrds.PedidoLer("100000", "5000"));
        Assert.Equal("00100000 64 bytes, o CRC conferido", Ps2CentralPrds.Ler(["PC:MEM 00100000 64 bytes, o CRC conferido"]).UltimaLeitura);
    }

    [AvaloniaFact]
    public void AsSessoesGravadasNoHistorico()
    {
        string raiz = Directory.CreateTempSubdirectory("prds13_").FullName;
        try
        {
            string pasta = Path.Combine(raiz, Ps2CentralPrds.PastaSaida, "sessoes");
            Directory.CreateDirectory(Path.Combine(pasta, "central_a"));
            Directory.CreateDirectory(Path.Combine(pasta, "central_b"));
            Directory.CreateDirectory(Path.Combine(pasta, "estragada"));
            File.WriteAllText(Path.Combine(pasta, "central_a", "sessao.json"), """{"nome":"central_a","gravada":"2026-11-28T07:00:00","linhas":104,"alertas":{"alta":1,"média":1}}""");
            File.WriteAllText(Path.Combine(pasta, "central_b", "sessao.json"), """{"nome":"central_b","gravada":"2026-11-28T08:00:00","linhas":50,"alertas":{}}""");
            File.WriteAllText(Path.Combine(pasta, "estragada", "sessao.json"), "{");
            List<PrdsSessao> s = Ps2CentralPrds.Sessoes(raiz);
            Assert.Equal(["central_b", "central_a"], s.Select(x => x.Nome));
            Assert.Equal("1 alta, 1 média", s[1].Alertas);
            var psi = Ps2CentralPrds.ComandoGravar(raiz, "r.log");
            Assert.Equal([Path.Combine(raiz, "tools", "prds", "sessoes.py"), "gravar", "r.log"], psi.ArgumentList);
            var p = new Ps2CentralPrdsPanel(raiz);
            p.MostrarHistorico();
            Assert.StartsWith("central_b: 2026-11-28T08:00:00, 50 linhas", p.Historico);
            Assert.Contains("central_a: 2026-11-28T07:00:00, 104 linhas, alertas: 1 alta, 1 média", p.Historico);
        }
        finally
        {
            Directory.Delete(raiz, true);
        }
    }

    [AvaloniaFact]
    public void OPainelMostraASessao()
    {
        var p = new Ps2CentralPrdsPanel(Path.GetTempPath());
        p.Mostrar("central_teste.log", Linhas);
        (string estado, string hw, string log) = p.Textos;
        Assert.Contains("🟢 a Central conectada", estado);
        Assert.Contains("conectou de novo 1 vez(es)", estado);
        Assert.Contains("Ping: 4/4", estado);
        Assert.Contains("IOP: IOP modulos=22 rede=ok", estado);
        Assert.Contains("temperatura", hw);
        Assert.EndsWith("PRDS:POS q=10 sala=posto x=1 y=2 z=3", log);
        Assert.False(Ps2CentralPrdsPanel.Rodando);
    }
}
