using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using EngineTests.Comum;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Rede;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O resto do pedido do online (19/10): a sala de espera (DT-163: as falas gravadas da roda de frases e o item do cartão)
/// e o IK dos pés nos jogadores remotos (DT-164) do lado do Studio e do jogo de demonstração. A parte do console tem os
/// autotestes dela (LOBBYTEST, LOBBYMUSICA, FALARODA, FALARODADISCO, ATORIK) e o percurso com os remotos.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2RedeSalaEsperaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2espera_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2RedeSalaEsperaTests() => Directory.CreateDirectory(_dir);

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

    private static string Src(string arq) => File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", arq));

    /// <summary>As 8 frases do Studio são as do lobby.c, na mesma ordem (a frase n do jogo toca a fala RODAn).</summary>
    [Fact]
    public void AsFrasesDaRodaSaoAsDoLobbyDoConsole()
    {
        Match m = Regex.Match(Src("lobby.c"), @"g_LobbyFrases\[LOBBY_FRASES\]\s*=\s*\{([^}]*)\}");
        Assert.True(m.Success);
        var doC = Regex.Matches(m.Groups[1].Value, "\"([^\"]*)\"").Select(x => x.Groups[1].Value).ToList();
        Assert.Equal(Ps2RedeFalas.Frases.Select(f => f.Tela), doC);
        Assert.Contains("#define LOBBY_FRASES " + Ps2RedeFalas.Frases.Length, Src("lobby.h"), StringComparison.Ordinal);
        // o prefixo padrão do console aponta os arquivos que o Studio grava (disco/VOZ/RODA<n>.VAG -> VOZ/RODA<n>.VAG)
        Assert.Contains("#define ONLINE_FALAS_PADRAO \"VOZ/RODA\"", Src("online.h"), StringComparison.Ordinal);
        Assert.EndsWith(Path.Combine("disco", "VOZ", "RODA3.VAG"), Ps2RedeFalas.Arquivo(_dir, 3), StringComparison.Ordinal);
    }

    /// <summary>As falas pela voz da IA (o Kokoro de mentira): 8 VAG em disco/VOZ, mono a 24000 Hz (a taxa do mixer da
    /// voz do console, sem reamostrar), com o nome RODA&lt;n&gt; no cabeçalho, e o pedido com o texto de cada frase.</summary>
    [Fact]
    public async Task AsFalasDaRodaSaemDaVozDaIaEmVag()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "Espera");
        var x = new IaExecutorFalso();
        var ia = new IaOrquestrador(p, new IaFerramentas(Path.Combine(_dir, "ia"), Path.Combine(_dir, "workers")), x);
        Assert.Equal(0, Ps2RedeFalas.Quantas(p));
        var gravados = await Ps2RedeFalas.GerarAsync(ia, "pm_alex");
        Assert.Equal(8, gravados.Count);
        Assert.Equal(8, Ps2RedeFalas.Quantas(p));
        for (int n = 1; n <= 8; n++)
        {
            byte[] v = File.ReadAllBytes(Ps2RedeFalas.Arquivo(p, n));
            Assert.Equal("VAGp"u8.ToArray(), v[..4]);
            int taxa = v[16] << 24 | v[17] << 16 | v[18] << 8 | v[19];
            Assert.Equal(24000, taxa);
            Assert.Equal($"RODA{n}", System.Text.Encoding.ASCII.GetString(v, 32, 16).TrimEnd('\0'));
            int dados = v[12] << 24 | v[13] << 16 | v[14] << 8 | v[15];
            Assert.True(dados > 16 * 100 && dados + 48 <= v.Length, $"RODA{n}: {dados} bytes de ADPCM");
        }
        // o pedido ao Kokoro: a voz escolhida e o texto falado de cada frase
        string pedido = File.ReadAllText(Path.Combine(p, "cache", "falas_roda", "voz_pedido.json"));
        Assert.Contains("\"pm_alex\"", pedido, StringComparison.Ordinal);
        Assert.Contains("Obrigado!", pedido, StringComparison.Ordinal);
        Assert.Single(x.Chamadas);
        // no PS1 não: o lobby é do PS2
        string ps1 = Path.Combine(_dir, "ps1");
        Directory.CreateDirectory(ps1);
        await Assert.ThrowsAsync<IaException>(() => Ps2RedeFalas.GerarAsync(new IaOrquestrador(ps1, new IaFerramentas(ps1, ps1), x), "pf_dora"));
    }

    /// <summary>O botão da aba 🌐 Rede &amp; Jogo Online grava as 8 falas com a voz escolhida e diz que estão prontas.</summary>
    [AvaloniaFact]
    public void OBotaoDaAbaGravaAsFalas()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "EsperaAba");
        var w = new Ps2Window(p, _f);
        w.Show();
        w.Vm!.Executor = new IaExecutorFalso();
        w.FindControl<TabItem>("AbaTestar")!.IsSelected = true;
        w.FindControl<TabItem>("AbaRede")!.IsSelected = true;
        Dispatcher.UIThread.RunJobs();
        var rede = w.RedeVm!;
        Assert.DoesNotContain("✔", rede.FalasStatus, StringComparison.Ordinal);
        Assert.Contains(w.GetLogicalDescendants().OfType<Button>(), b => b.Name == "GravarFalasBotao");
        rede.VozFalasIndex = 2;
        Environment.SetEnvironmentVariable("PS1_IA_DIR", null);
        rede.GravarFalasCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.StartsWith("✔ As 8 falas", rede.FalasStatus, StringComparison.Ordinal);
        Assert.Equal(8, Ps2RedeFalas.Quantas(p));
        Assert.Contains("\"pm_santa\"", File.ReadAllText(Path.Combine(p, "cache", "falas_roda", "voz_pedido.json")), StringComparison.Ordinal);
        w.Close();
    }

    /// <summary>O percurso do FPS anda com jogadores remotos (27/11: a parte do jogo do Farol saiu, o Farol fora dos testes).</summary>
    [Fact]
    public void OPercursoAndaComOsRemotos()
    {
        string percurso = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "teste", "percurso.lua"));
        Assert.Contains("ps2.entidade(\"remoto\"", percurso, StringComparison.Ordinal);
        Assert.Contains("PERCURSO_REMOTOS", percurso, StringComparison.Ordinal);
    }

    /// <summary>DT-350: o item do cartão em 3D é uma opção, junto com o texto de antes. A aba 🌐 Rede &amp; Jogo Online
    /// escolhe (texto, 3D ou os dois), o 💾 Salvar grava no ps2projeto.json (o padrão, o texto, nem aparece) e o build põe o
    /// ps2.online_item_modo no iniciar do jogo.</summary>
    [AvaloniaFact]
    public void OItemEm3DEUmaOpcaoDaAba()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "EsperaItem");
        var w = new Ps2Window(p, _f);
        w.Show();
        w.FindControl<TabItem>("AbaTestar")!.IsSelected = true;
        w.FindControl<TabItem>("AbaRede")!.IsSelected = true;
        Dispatcher.UIThread.RunJobs();
        var caixa = w.GetLogicalDescendants().OfType<ComboBox>().First(c => c.Name == "ItemSalaEsperaBox");
        Assert.Equal(3, caixa.ItemCount);
        Assert.Equal(0, w.Vm!.ItemSalaEsperaIndex);
        Assert.Equal("", Ps2Projeto.ItemSalaEsperaLua(""));
        Assert.DoesNotContain("online_item_modo", System.Text.Encoding.UTF8.GetString(Ps2Projeto.ScriptCompleto(p, [])), StringComparison.Ordinal);
        caixa.SelectedIndex = 1;
        Assert.Equal(1, w.Vm.ItemSalaEsperaIndex);
        w.Vm.SalvarCommand.Execute(null);
        Assert.Equal("3d", Ps2Projeto.Info(p)!.ItemSalaEspera);
        Assert.Contains("ps2.online_item_modo(\"3d\")", System.Text.Encoding.UTF8.GetString(Ps2Projeto.ScriptCompleto(p, [])), StringComparison.Ordinal);
        w.Close();
        // a engine: o modo e o modelo no Lua, o item tirado do mundo fora da sala de espera
        Assert.Contains("\"online_item_modo\"", Src("script.c"), StringComparison.Ordinal);
        Assert.Contains("Mundo_ObjetoTirar", Src("online.c"), StringComparison.Ordinal);
    }
}
