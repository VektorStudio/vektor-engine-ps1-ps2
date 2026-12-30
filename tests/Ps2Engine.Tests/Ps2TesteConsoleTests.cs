using System.Text;
using Ps1Engine.Core.Ps2;
using Xunit;
using Xunit.Abstractions;

namespace Ps2Engine.Tests;

/// <summary>
/// A ISO de teste do console (Ps2TesteConsole) roda como num PS2 de verdade sem o PC: no PCSX2 com a BIOS do console e o
/// host: desligado, pelo disco. O jogo não acha o PC, mostra o resumo dos autotestes na tela e grava o registro inteiro no
/// cartão (mc0:/PS2ENGINE/REGISTRO.TXT), que o leitor de cartão do Studio lê de volta.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2TesteConsoleTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2console_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());
    private readonly ITestOutputHelper _out;

    public Ps2TesteConsoleTests(ITestOutputHelper output)
    {
        _out = output;
        Directory.CreateDirectory(_dir);
    }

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

    [FactEmulador]
    public void TestIsoRunsWithoutThePcAndLeavesTheLogOnTheCard()
    {
        if (!_f.Pronto) return; // sem o ps2dev: o gate ps2 diz o que falta
        Ps2TesteConsoleIso r = Ps2TesteConsole.Gerar(_f, _dir, Path.Combine(_dir, "iso"));
        Assert.True(r.Ok, string.Join("\n", r.Problemas));
        Assert.Equal("TESTE_PS2_ENGINE.iso", Path.GetFileName(r.Iso));
        // o conteúdo que o teste precisa foi para o projeto
        foreach (string a in new[] { "assets/video/intro.m2v", "assets/video/intro.ogg", "assets/musica/musica.mid", "assets/personagem/personagem.glb", "assets/terreno/altura.png", "scripts/jogo.lua" })
            Assert.True(File.Exists(Path.Combine(r.Projeto, a)), a);
        // o painel de diagnóstico só no jogo de teste: a cópia tem os remendos, o modelo da engine não
        Assert.True(File.Exists(Path.Combine(r.Projeto, "src", "diagnostico.c")));
        Assert.Contains("Diag_Quadro(&mundo", File.ReadAllText(Path.Combine(r.Projeto, "src", "main.c")), StringComparison.Ordinal);
        Assert.Contains("g_DiagSkinEE", File.ReadAllText(Path.Combine(r.Projeto, "src", "mundo.c")), StringComparison.Ordinal);
        string modelo = Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src");
        Assert.DoesNotContain("Diag_", File.ReadAllText(Path.Combine(modelo, "main.c")), StringComparison.Ordinal);
        Assert.DoesNotContain("g_Diag", File.ReadAllText(Path.Combine(modelo, "mundo.c")), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(modelo, "diagnostico.c")));
        if (Ps2Pcsx2.Bios() == null || !File.Exists(Ps2Ferramentas.Pcsx2)) return; // sem o PCSX2 e a BIOS do console: só o que dá
        using TravaEmulador trava = TravaEmulador.Pegar("ps2", nameof(TestIsoRunsWithoutThePcAndLeavesTheLogOnTheCard)); // DT-498
        string cartao = Ps2Pcsx2.Cartao1(_f);
        if (File.Exists(cartao))
        {
            Ps2Cartao antes = Ps2Cartao.Abrir(cartao);
            if (antes.Existe("/PS2ENGINE/REGISTRO.TXT"))
            {
                antes.Apagar("/PS2ENGINE/REGISTRO.TXT");
                antes.Salvar(cartao);
            }
        }
        Ps2Execucao e = Ps2Pcsx2.Rodar(_f, r.Iso!, TimeSpan.FromSeconds(150), "PS2ENGINE:REGISTROMC", hostFs: false);
        string tudo = string.Join("\n", e.Linhas);
        Assert.Contains(e.Linhas, l => l.StartsWith("PS2ENGINE:BOOT_OK modelo 3D, ps2sdk (cdrom0:", StringComparison.Ordinal));
        string? resumo = e.Linhas.FirstOrDefault(l => l.StartsWith("PS2ENGINE:RESUMO OK", StringComparison.Ordinal));
        Assert.True(resumo != null, tudo);
        // (as linhas com FAIL na mensagem: qual autoteste caiu na ISO do console)
        Assert.True(resumo!.Contains(" 0 falhas", StringComparison.Ordinal), resumo + "\n" + string.Join("\n", e.Linhas.Where(l => l.Contains(" FAIL", StringComparison.Ordinal))));
        Assert.Contains("registro no cartao", resumo, StringComparison.Ordinal); // sem o host: o jogo usou o cartão
        Assert.Contains(e.Linhas, l => l.StartsWith("PS2ENGINE:REGISTROMC OK", StringComparison.Ordinal));
        foreach (string m in new[] { "PERSIA OK", "LUAJOGO OK", "INTRO OK", "MUSICA OK", "DISCOTEST OK", "PACOTETEST OK", "TERRENO OK", "TERRENOJOGO OK", "SKINVU OK", "LUZTEST OK", "FAIXATEST OK", "FAIXAVU OK", "PARTICULATEST OK", "PARTICULATELA OK", "SOMBRATEST OK", "SOMBRATELA OK", "LODTEST OK", "LODTELA OK", "OCTREETEST OK", "LZ4TEST OK", "ESTRESSEDMA OK", "ESTRESSEFLOAT OK", "ESTRESSEGS OK", "ESTRESSESIF OK", "CRASHTEST OK", "CONTROLETEST OK", "TELALARGA OK", "VIDEOMODO OK", "AGUATEST OK", "AGUATELA OK", "IKTEST OK", "BLOOMTEST OK", "NEBLINATEST OK", "REFLEXOVU OK", "REFLEXOTELA OK", "INSPETORVRAM OK", "ANELTEST OK", "MIRATEST OK", "UCABTEST OK", "RWTEST OK", "RWTELA OK", "RWTXDTEST OK", "RWTXDTELA OK", "RWNATIVO OK", "RECORTEVU OK", "RECORTETELA OK", "FLUXOTEST OK", "MARCASTEST OK", "SALATEST OK", "CAMERATEST OK", "CAMPOTEST OK", "ENTIDADETEST OK", "DIALOGOTEST OK", "DIALOGOTELA OK", "RWINSTTEST OK", "RWALFATEST OK", "SOMBRAPLANAR OK", "DECALTEST OK", "DECALTELA OK", "PAUSATEST OK", "PAUSATELA OK", "SOM3DTEST OK", "SOM3DJOGO OK", "CREDITOSTEST OK", "CREDITOSTELA OK", "REVERBTEST OK", "VOZTEST OK", "SIMDTEST OK", "SPRITETEST OK", "SPRITETELA OK", "CAMADA2DTEST OK", "CAMADA2DTELA OK", "MEMMAPA OK", "INVTEST OK", "DOFTESTE OK", "TEX4TEST OK", "DIAG OK", "DOUTORTEST OK", "DOUTORTEMPO OK", "SAVEICONE OK", "CONSOLE OK BIOS" })
            Assert.True(e.Linhas.Any(l => l.StartsWith("PS2ENGINE:" + m, StringComparison.Ordinal)), m + "\n" + tudo);
        // o registro no cartão, lido pelo leitor de cartão do Studio
        string texto = Encoding.UTF8.GetString(Ps2Cartao.Abrir(cartao).Ler("/PS2ENGINE/REGISTRO.TXT"));
        Assert.Contains("PS2ENGINE:BOOT_OK modelo 3D, ps2sdk (cdrom0:", texto, StringComparison.Ordinal);
        Assert.Contains("PS2ENGINE:RESUMO OK", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(" FAIL", texto, StringComparison.Ordinal);
        // o ícone do navegador da BIOS que a engine gravou na pasta do save, lido pelo leitor de cartão do Studio
        Ps2Cartao mc = Ps2Cartao.Abrir(cartao);
        byte[] sys = mc.Ler("/PS2ENGINE/icon.sys"), icn = mc.Ler("/PS2ENGINE/JOGO.ICN");
        Assert.Equal(964, sys.Length);
        Assert.Equal("PS2D", Encoding.ASCII.GetString(sys, 0, 4));
        Assert.Equal("JOGO.ICN", Encoding.ASCII.GetString(sys, 0x104, 8));
        Assert.Equal(0x00010000, BitConverter.ToInt32(icn, 0));
        // o personagem de teste anima no ícone (DT-108): 2 formas; o tamanho pelos blocos de chaves de cada forma
        int formas = BitConverter.ToInt32(icn, 4), nv = BitConverter.ToInt32(icn, 16);
        Assert.Equal(2, formas);
        int o = 20 + nv * (8 * formas + 16) + 20;
        for (int f = 0; f < formas; f++) o += 8 + 8 * BitConverter.ToInt32(icn, o + 4);
        Assert.Equal(o + 128 * 128 * 2, icn.Length);
    }

    // (27/11) a ISO de teste com os personagens do Farol saiu: o Farol fora dos testes
}
