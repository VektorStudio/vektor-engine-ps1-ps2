using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// H6: o mapa da RAM lido do output.map do linker (o formato do GNU ld: a seção, o endereço, o tamanho e o arquivo, às
/// vezes o nome comprido numa linha e o resto na de baixo). O build de verdade escreve o build/ram_mapa.txt.
/// </summary>
public sealed class RamMapaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rammapa_" + Guid.NewGuid().ToString("N"));

    public RamMapaTests() => Directory.CreateDirectory(Path.Combine(_dir, "build"));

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
    public void SomaAsPartesDeCadaArquivo()
    {
        File.WriteAllLines(Path.Combine(_dir, "build", "output.map"),
        [
            "Archive member included to satisfy reference by file (symbol)",
            " .text          0x00000000      0x999 build/descartado.o",
            "Linker script and memory map",
            ".text           0x80010000     0x3000",
            " .text          0x80010000     0x2000 build/main.o",
            " .text.startup",
            "                0x80012000      0x400 build/main.o",
            " .text          0x80012400      0x200 ../../sdk/lib/libc.a(string.o)",
            " .rodata        0x80013000      0x800 build/main.o",
            " .data          0x80013800       0x40 build/sons.o",
            " .sdata         0x80013840        0x8 build/sons.o",
            " .bss           0x80013860    0x10000 build/sons.o",
            " .bss           0x80023860        0x0 build/vazio.o",
            " .bss           0x1f800000      0x100 build/rascunho.o",
            "                0x80023860                _bss_end = .",
        ]);
        RamMapaResultado? r = RamMapa.Ler(_dir, null);
        Assert.NotNull(r);
        Assert.Equal(0x23860, r.FimDoPrograma);
        Assert.Equal(0x2600, r.Codigo);
        Assert.Equal(0x800, r.Constantes);
        Assert.Equal(0x48, r.Dados);
        Assert.Equal(0x10000, r.Zerados);
        Assert.Equal(["sons.o", "main.o", "libc.a"], r.Modulos.Select(m => m.Nome).ToList());
        Assert.Equal(0x2C00, r.Modulos[1].Total);
        Assert.Equal(RamMapa.RamTotal - 0x23860, r.Livres);
        Assert.Contains("zerados (buffers e tabelas) 64 KB", RamMapa.Linhas(r)[0], StringComparison.Ordinal);
    }

    [Fact]
    public void SemMapaNada() => Assert.Null(RamMapa.Ler(_dir, null));

    private void Mapa(string bssEnd) => File.WriteAllLines(Path.Combine(_dir, "build", "output.map"),
    [
        "Linker script and memory map",
        " .text          0x80010000     0x2000 build/main.o",
        " .bss           0x80012000    0x10000 build/spu_audio.o",
        " .bss           0x1f800000      0x100 build/rascunho.o",
        $"                0x{bssEnd}                _bss_end = .",
    ]);

    [Fact]
    public void Nc1ReprovaOMallocNoJogoEFechaOs2MB()
    {
        Mapa("80022000");
        Directory.CreateDirectory(Path.Combine(_dir, "src"));
        File.WriteAllText(Path.Combine(_dir, "src", "jogo.c"),
            "/* sem malloc( aqui */\nstatic const char *t = \"free(x)\";\n// free(y)\nvoid f(void)\n{\n    char *p = malloc(16);\n}\n");
        RamMapaResultado r = RamMapa.Ler(_dir, null)!;
        Assert.Equal(["src/jogo.c:6: malloc"], r.Malloc);
        Assert.False(r.Ok);
        Assert.Contains(RamMapa.Linhas(r), l => l.Contains("REPROVA: memória dinâmica em src/jogo.c:6: malloc", StringComparison.Ordinal));
        Assert.Equal(RamMapa.RamTotal, r.Regioes.Sum(x => x.Bytes));
        Assert.Equal(0x10000, r.Regioes.Single(x => x.Nome.StartsWith("os sons", StringComparison.Ordinal)).Bytes);
        Assert.Contains(r.Scratchpad, x => x.Quem.EndsWith("rascunho.o", StringComparison.Ordinal) && x.Bytes == 0x100);

        File.WriteAllText(Path.Combine(_dir, "src", "jogo.c"), "void f(void) { }\n");
        Assert.True(RamMapa.Ler(_dir, null)!.Ok);
    }

    [Fact]
    public void Nc1ReprovaASobraAbaixoDoPiso()
    {
        Mapa("801F8000"); // 32 KB do topo: abaixo do piso de 64 KB
        RamMapaResultado r = RamMapa.Ler(_dir, null)!;
        Assert.Equal(32 * 1024, r.Sobra);
        Assert.False(r.Ok);
        Assert.Contains(RamMapa.Linhas(r), l => l.Contains("abaixo do piso de 64 KB", StringComparison.Ordinal));
    }
}
