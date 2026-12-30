using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O 🕹 Jogar aqui dentro do PS2 (07/11/2026): o PCSX2 abre sem esperar (Ps2Pcsx2.Iniciar), o jogo escreve no console do
/// EE e a janela dele é achada para o encaixe (o mesmo NativeWindows do DuckStation no PS1).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2JogarAquiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2jogaraqui_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2JogarAquiTests() => Directory.CreateDirectory(_dir);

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
    public void TheWindowHasThePlayHereTab()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoAqui");
        var w = new Ps2Window(p, _f);
        Assert.NotNull(w.FindControl<TabItem>("AbaJogarAqui"));
        Assert.NotNull(w.JogarAqui);
        Assert.Null(w.JogarAqui!.Emulador);
        w.Close();
    }

    [FactEmulador]
    public void Pcsx2OpensWithoutWaitingWritesTheConsoleAndHasAWindowToEmbed()
    {
        if (!_f.ProntoParaCompilar || Ps2Pcsx2.Bios() == null || !File.Exists(Ps2Ferramentas.Pcsx2)) return; // sem o PCSX2 e a BIOS: só o de cima
        string p = Ps2Projeto.Criar(_f, _dir, "JogoAqui2");
        Ps2Build b = Ps2Projeto.Compilar(_f, p);
        Assert.True(b.Ok, string.Join("\n", b.Problemas));
        using TravaEmulador trava = TravaEmulador.Pegar("ps2", nameof(Pcsx2OpensWithoutWaitingWritesTheConsoleAndHasAWindowToEmbed)); // DT-498
        var sw = Stopwatch.StartNew();
        (Process? emu, string log, string? erro) = Ps2Pcsx2.Iniciar(_f, Path.Combine(p, "build", "jogo.elf"), pine: Ps2Pine.SlotPadrao);
        Assert.True(emu != null, erro);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), "o Iniciar esperou o jogo (devia voltar na hora)");
        try
        {
            // a janela que o encaixe pega (o NativeWindows.FindMainWindow do Studio procura a janela visível do processo)
            nint janela = 0;
            while (OperatingSystem.IsWindows() && janela == 0 && sw.Elapsed < TimeSpan.FromSeconds(40))
            {
                Thread.Sleep(250);
                emu!.Refresh();
                janela = emu.MainWindowHandle;
            }
            Assert.True(!OperatingSystem.IsWindows() || janela != 0, "a janela do PCSX2 não apareceu para o encaixe");
            List<string> linhas = [];
            while (sw.Elapsed < TimeSpan.FromSeconds(90) && !linhas.Any(l => l.StartsWith("PS2ENGINE:FRAME", StringComparison.Ordinal)))
            {
                Thread.Sleep(500);
                linhas = Ps2Pcsx2.LerConsole(log);
            }
            Assert.Contains(linhas, l => l.StartsWith("PS2ENGINE:FRAME", StringComparison.Ordinal));

            // o 🐞 Depurador do EE: o PINE responde, e uma constante do jogo lida da RAM é a mesma que está no ELF
            using Ps2Pine? pine = Ps2Pine.Ligar(esperaMs: 3000);
            Assert.True(pine != null, "o PCSX2 não abriu o PINE no slot " + Ps2Pine.SlotPadrao);
            Assert.Contains("PCSX2", pine!.LerVersao() ?? "", StringComparison.OrdinalIgnoreCase);
            Assert.Equal(Ps2PineEstado.Rodando, pine.LerEstado());
            string elfNomes = Ps2Simbolos.ElfDoProjeto(p);
            (List<Ps2Simbolo> simbolos, string? problema) = Ps2Simbolos.Ler(_f, elfNomes);
            Assert.True(problema == null, problema);
            Assert.Contains(simbolos, s => s.Nome == "g_ScriptJogoTamanho");
            byte[] elf = File.ReadAllBytes(elfNomes);
            Ps2Simbolo c = simbolos.First(s => s.SoLeitura && s.Tamanho >= 16 && NoArquivo(elf, s.Endereco) >= 0);
            byte[]? daRam = pine.LerBloco(c.Endereco, 16);
            Assert.True(daRam != null, $"o PINE não leu {c.Nome} em 0x{c.Endereco:X8}");
            Assert.Equal(elf.AsSpan(NoArquivo(elf, c.Endereco), 16).ToArray(), daRam);
            // escrever: a variável do tamanho do script recebe o mesmo valor que já tem (o jogo não muda) e o PCSX2 aceita
            Ps2Simbolo t = simbolos.First(s => s.Nome == "g_ScriptJogoTamanho");
            uint antes = pine.Ler4(t.Endereco)!.Value; // (0 num projeto novo, sem script)
            Assert.True(pine.Escrever4(t.Endereco, antes));
            Assert.Equal(antes, pine.Ler4(t.Endereco));
        }
        finally
        {
            if (!emu!.HasExited) emu.Kill(entireProcessTree: true);
            emu.WaitForExit(5000);
            emu.Dispose();
        }
    }

    /// <summary>Onde o endereço da RAM fica dentro do arquivo ELF (o segmento PT_LOAD que o contém), ou -1.</summary>
    private static int NoArquivo(byte[] elf, uint endereco)
    {
        uint phoff = BitConverter.ToUInt32(elf, 0x1C);
        int phentsize = BitConverter.ToUInt16(elf, 0x2A), phnum = BitConverter.ToUInt16(elf, 0x2C);
        for (int i = 0; i < phnum; i++)
        {
            int h = (int)phoff + i * phentsize;
            if (BitConverter.ToUInt32(elf, h) != 1) continue; // PT_LOAD
            uint offset = BitConverter.ToUInt32(elf, h + 4), vaddr = BitConverter.ToUInt32(elf, h + 8), filesz = BitConverter.ToUInt32(elf, h + 16);
            if (endereco >= vaddr && endereco + 16 <= vaddr + filesz) return (int)(offset + endereco - vaddr);
        }
        return -1;
    }
}
