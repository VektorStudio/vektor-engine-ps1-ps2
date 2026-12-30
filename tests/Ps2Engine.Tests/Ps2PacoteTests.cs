using System.Text.Json;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O pacote do quadro pelo uso do projeto (DT-143): o "pacoteKb" do ps2projeto.json vai para o make (PACOTE_KB, o
/// -DPS2_PACOTE_KB da engine); sem ele o make não recebe nada (o pior caso da engine, como antes); um valor pequeno demais
/// para a parte fixa do pacote é recusado no build.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2PacoteTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2pacote_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2PacoteTests() => Directory.CreateDirectory(_dir);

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

    [Fact]
    public void FramePacketSizeIsOmittedWhenZeroAndReadBack()
    {
        string sem = JsonSerializer.Serialize(new Ps2ProjetoInfo { Nome = "x" });
        Assert.DoesNotContain("pacoteKb", sem, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("skinNaBorda", sem, StringComparison.OrdinalIgnoreCase); // DT-130: o projeto antigo não muda
        File.WriteAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName), "{\"plataforma\":\"PS2\",\"nome\":\"x\",\"pacoteKb\":2048}");
        Assert.Equal(2048, Ps2Projeto.Info(_dir)!.PacoteKb);
    }

    [Fact]
    public void FramePacketSizeGoesToMakeAndTooSmallIsRefused()
    {
        if (!_f.Pronto) return; // sem o ps2dev: o gate ps2 diz o que falta
        string p = Ps2Projeto.Criar(_f, _dir, "JogoPacote");
        Ps2ProjetoInfo info = Ps2Projeto.Info(p)!;
        Assert.Equal(0, info.PacoteKb); // o projeto novo: o pior caso da engine (os outros testes compilam assim)
        info.PacoteKb = Ps2ProjetoInfo.PacoteKbMinimo - 1;
        Ps2Projeto.Salvar(p, info);
        Ps2Build b = Ps2Projeto.Compilar(_f, p);
        Assert.False(b.Ok);
        Assert.Contains(b.Problemas, s => s.Contains("\"pacoteKb\": 1023 é pouco", StringComparison.Ordinal));
        info.PacoteKb = 2048;
        info.PersonagensNaTela = Ps2ProjetoInfo.PersonagensNaTelaMax + 1;
        Ps2Projeto.Salvar(p, info);
        b = Ps2Projeto.Compilar(_f, p);
        Assert.False(b.Ok);
        Assert.Contains(b.Problemas, s => s.Contains("\"personagensNaTela\": 65 fora", StringComparison.Ordinal));
        info.PersonagensNaTela = 4; // 4 lutadores do mesmo corpo
        info.SkinNaBorda = "exato"; // DT-130: só ee ou vu1
        Ps2Projeto.Salvar(p, info);
        b = Ps2Projeto.Compilar(_f, p);
        Assert.False(b.Ok);
        Assert.Contains(b.Problemas, s => s.Contains("\"skinNaBorda\": \"exato\" não existe", StringComparison.Ordinal));
        info.SkinNaBorda = "vu1"; // o personagem cortado pela borda pela VU1 (o Farol com os personagens da IA)
        Ps2Projeto.Salvar(p, info);
        b = Ps2Projeto.Compilar(_f, p);
        Assert.True(b.Ok, string.Join("\n", b.Problemas.Concat(b.Log.TakeLast(10))));
        Assert.Contains(b.Log, l => l.Contains("pacote do quadro 2048 KB", StringComparison.Ordinal));
        Assert.Contains(b.Log, l => l.Contains("-DPS2_PACOTE_KB=2048", StringComparison.Ordinal));
        Assert.Contains(b.Log, l => l.Contains("-DPS2_PERSONAGENS_NA_TELA=4", StringComparison.Ordinal));
        Assert.Contains(b.Log, l => l.Contains("personagem na borda pelo vu1", StringComparison.Ordinal));
        Assert.Contains(b.Log, l => l.Contains("-DPS2_SKIN_BORDA_VU1", StringComparison.Ordinal));
    }

    [Fact]
    public void PacoteKbPropostoPeloMaiorPicoComFolga()
    {
        // DT-489: o maior PACOTEPICO (64.000 qwords = 1.000 KB; com 25% = 1.250) arredondado para 1.280 KB
        const string reg = "PS2ENGINE:PACOTEPICO 30000 de 340000 qwords (468 KB de 5312 KB, 8%) no quadro 2, sala a\n"
                         + "PS2ENGINE:PACOTEPICO 64000 de 340000 qwords (1000 KB de 5312 KB, 18%) no quadro 90, sala b\n";
        Assert.Equal(1280, Ps2ProjetoInfo.PacoteKbProposto(reg, 0));
        Assert.Null(Ps2ProjetoInfo.PacoteKbProposto(reg, 1280));
        Assert.Null(Ps2ProjetoInfo.PacoteKbProposto("sem pico", 0));
        Assert.Equal(Ps2ProjetoInfo.PacoteKbMinimo, Ps2ProjetoInfo.PacoteKbProposto("PACOTEPICO 6400 de 1", 0)); // nunca abaixo do mínimo
    }
}
