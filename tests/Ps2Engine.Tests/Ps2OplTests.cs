using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O item 55, E6 (só o lado do Studio; a prova no jogo é o PASTATEST, o PASTALIDA e a rodada "pela pasta do OPL" do gate
/// ps2): a pasta APPS/&lt;NOME&gt; da aba Apps do OPL com o ELF, o title.cfg e os mesmos arquivos da ISO, e a opção
/// "queda30" (E5) indo para o make.
/// </summary>
public sealed class Ps2OplTests
{
    [Fact]
    public void ONomeDaPastaEOTitleCfg()
    {
        Assert.Equal("MESH_DEPTH_PVP", Ps2Opl.NomePasta("Mesh Depth - PvP"));
        Assert.Equal("O_FAROL_DA_ILHA_CINZA", Ps2Opl.NomePasta("O Farol da Ilha Cinza"));
        Assert.Equal("CORACAO", Ps2Opl.NomePasta("Coração"));
        Assert.Equal("JOGO", Ps2Opl.NomePasta("!!!"));
        Assert.True(Ps2Opl.NomePasta(new string('A', 50)).Length <= 32);
        Assert.Equal("title=Mesh Depth - PvP\nboot=JOGO.ELF\n", Ps2Opl.Titulo("Mesh Depth - PvP"));
    }

    [Fact]
    public void APastaLevaOElfOTitleCfgEOsArquivosDaIso()
    {
        string proj = Directory.CreateTempSubdirectory("ps2opl_").FullName;
        try
        {
            File.WriteAllText(Path.Combine(proj, Ps2ProjetoInfo.FileName), "{\"plataforma\": \"PS2\", \"nome\": \"Mesh Depth - PvP\", \"queda30\": true}");
            Directory.CreateDirectory(Path.Combine(proj, "build"));
            byte[] elf = [0x7F, (byte)'E', (byte)'L', (byte)'F', 1, 2, 3];
            File.WriteAllBytes(Path.Combine(proj, "build", "jogo.elf"), elf);
            byte[] pacote = [.. "PS2P"u8, 2, 0, 0, 0];
            File.WriteAllBytes(Path.Combine(proj, "build", Ps2Projeto.ArquivoPacote), pacote);
            Directory.CreateDirectory(Path.Combine(proj, "disco", "dados"));
            File.WriteAllBytes(Path.Combine(proj, "disco", "dados", "quadros.mdq"), [1, 2, 3, 4]);

            Ps2PastaOpl o = Ps2Opl.Gerar(proj, Path.Combine(proj, "build", "jogo.elf"));
            Assert.Empty(o.Avisos);
            Assert.Equal(Path.Combine(proj, "build", "opl", "APPS", "MESH_DEPTH_PVP"), o.Pasta);
            Assert.Equal(elf, File.ReadAllBytes(Path.Combine(o.Pasta, "JOGO.ELF")));
            Assert.Equal("title=Mesh Depth - PvP\nboot=JOGO.ELF\n", File.ReadAllText(Path.Combine(o.Pasta, "title.cfg")));
            Assert.Equal(pacote, File.ReadAllBytes(Path.Combine(o.Pasta, "ASSETS", "PACOTE.BIN")));
            byte[] teste = File.ReadAllBytes(Path.Combine(o.Pasta, "ASSETS", Ps2Iso.ArquivoTeste));
            Assert.Equal(Ps2Iso.TamanhoTeste, teste.Length);
            Assert.Equal(Ps2Iso.ByteTeste(12345), teste[12345]);
            // a pasta disco/ do projeto com os nomes em maiúsculas, como na ISO (o jogo abre "DADOS/QUADROS.MDQ")
            Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(Path.Combine(o.Pasta, "DADOS", "QUADROS.MDQ")));
            // os mesmos arquivos da ISO, nenhum a mais nem a menos
            var iso = Ps2Iso.ArquivosDoJogo(proj).Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            var pasta = Directory.EnumerateFiles(o.Pasta, "*", SearchOption.AllDirectories)
                                 .Select(f => Path.GetRelativePath(o.Pasta, f).Replace('\\', '/'))
                                 .Where(f => f is not ("JOGO.ELF" or "title.cfg")).OrderBy(k => k, StringComparer.Ordinal).ToList();
            Assert.Equal(iso, pasta);
            Assert.True(Ps2Projeto.Info(proj)!.Queda30);
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }
}
