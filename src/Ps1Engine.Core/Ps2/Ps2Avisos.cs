using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Os avisos de terceiros do jogo de PS2 (item 37, a parte das licenças): o que o ELF do disco leva de código de outros
/// (o que o Makefile do modelo3d linka) com a licença de cada um. Vai na raiz do disco como <c>AVISOS.TXT</c> (o
/// <see cref="Ps2Iso.Gerar"/>; um <c>disco/AVISOS.TXT</c> do projeto vale mais) e as mesmas linhas estão no jogo
/// (<c>ps2.creditos_avisos()</c>, do <c>creditos.c</c>) para entrar nos créditos. O ps2gl (LGPL-2.1) não vai para o
/// disco (<see cref="Ps2Projeto.Compilar"/> recusa).
/// </summary>
public static class Ps2Avisos
{
    public const string Arquivo = "AVISOS.TXT";

    /// <summary>As linhas fixas (as mesmas do <c>g_CreditosAvisos</c> do creditos.c; o teste confere).</summary>
    public static readonly string[] Linhas =
    [
        "# Componentes de terceiros",
        "ps2sdk (ps2dev) e a libmpeg dele",
        "  Academic Free License 2.0",
        "newlib e libgcc (o toolchain ps2dev)",
        "  BSD e a GCC Runtime Library Exception",
        "Lua 5 (Lua.org, PUC-Rio): licenca MIT",
        "libogg, libvorbis e libtheora",
        "  (Xiph.Org Foundation): BSD-3-Clause",
        "orwf (formatos RenderWare): licenca MIT",
    ];

    /// <summary>
    /// Gera <c>src/avisos_ia.c</c>: as atribuições dos assets do projeto (a origem gravada pela aba Modelagem 3D: o
    /// OpenStreetMap, o Copernicus...), que o <c>ps2.creditos_avisos()</c> devolve depois das linhas fixas. Devolve quantas.
    /// </summary>
    public static int GerarC(string projectDir)
    {
        List<string> a = Modelagem.Ps2Modelagem.Atribuicoes(projectDir);
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Avisos.GerarC): as atribuições dos assets do projeto (OpenStreetMap,\n");
        sb.Append(" * Copernicus...) para o fim dos créditos. Não edite. */\n#include \"creditos.h\"\n\n");
        sb.Append(a.Count == 0
            ? "const char *const g_AvisosProjeto[1] = { \"\" };\n"
            : "const char *const g_AvisosProjeto[" + a.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + "] = { " + string.Join(", ", a.Select(x => "\"" + Ps2Projeto.CUtf8(x) + "\"")) + " };\n");
        sb.Append("const int g_AvisosProjetoN = " + a.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + ";\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "avisos_ia.c"), sb.ToString());
        return a.Count;
    }

    /// <summary>O texto do AVISOS.TXT do projeto (as linhas fixas e, se a música usa o FluidR3_GM, o aviso dele).</summary>
    public static string Texto(string projectDir)
    {
        var sb = new StringBuilder();
        sb.Append("AVISOS DE TERCEIROS\r\n===================\r\n\r\n");
        sb.Append("Este jogo foi feito com a Vektor Engine e usa os componentes abaixo, cada um com a sua licenca.\r\n\r\n");
        foreach (string l in Linhas.Skip(1)) sb.Append(l).Append("\r\n");
        if (Ps2Musica.Fontes(projectDir) is { } m && Path.GetFileName(m.Sf2).Contains("FluidR3", StringComparison.OrdinalIgnoreCase))
            sb.Append("FluidR3_GM SoundFont (Frank Wen): licenca MIT\r\n");
        foreach (string a in Modelagem.Ps2Modelagem.Atribuicoes(projectDir)) sb.Append(a).Append("\r\n");
        sb.Append("\r\nOs textos completos das licencas estao nas paginas de cada projeto.\r\n");
        return sb.ToString();
    }
}
