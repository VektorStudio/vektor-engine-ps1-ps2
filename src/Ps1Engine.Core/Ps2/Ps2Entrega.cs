namespace Ps1Engine.Core.Ps2;

/// <summary>O resultado da entrega: a ISO (null na versão de teste, que vai só pela aba Apps) e a pasta do OPL.</summary>
public sealed record Ps2EntregaPronta(string RaizOpl, Ps2Disco? Disco, Ps2PastaOpl Apps, string Id);

/// <summary>
/// A entrega para o console (17/11/2026; no Core desde 20/11, o DS11, para o <c>ps1cli ps2 entrega</c> e o 💿 Gerar a ISO
/// do Studio fazerem o mesmo disco). A regra 27: o build do disco sem os autotestes (<c>ENTREGA=sim</c>, que no SCPH-90006
/// travavam a VRAM) e o ID do jogo no padrão do OPL, escolhido ou sorteado e fixo no projeto (<see cref="Ps2Iso.IdDoJogo"/>).
/// A ISO vai para <c>entrega/OPL/DVD/&lt;ID&gt;.&lt;Nome&gt;.iso</c> (o nome que o OPL mostra) e a mesma versão para a aba
/// Apps (<c>entrega/OPL/APPS/&lt;NOME&gt;/</c>); a pasta <c>entrega/OPL</c> inteira vai para a raiz do pendrive.
/// </summary>
public static class Ps2Entrega
{
    /// <summary>A pasta que vai para a raiz do pendrive.</summary>
    public static string RaizOpl(string projectDir) => Path.Combine(projectDir, "entrega", "OPL");

    /// <summary>
    /// Compila o build de entrega (<paramref name="teste"/>: a versão de teste, com o FPS na tela e o relatório gravado no
    /// pendrive). Devolve o build; quem chama confere o <see cref="Ps2Build.Ok"/>.
    /// </summary>
    public static Ps2Build Compilar(Ps2Ferramentas f, string projectDir, bool teste = false, Action<string>? aoVivo = null) =>
        Ps2Projeto.Compilar(f, projectDir, disco: true, entrega: true, relatorio: teste, fps: teste ? true : null, aoVivo: aoVivo);

    /// <summary>
    /// Monta a entrega a partir do <c>build/jogo.elf</c> já compilado pelo <see cref="Compilar"/>: a ISO com o ID e a
    /// pasta da aba Apps; na versão de teste, só a pasta da aba Apps ("Nome (TESTE)").
    /// </summary>
    public static Ps2EntregaPronta Montar(string projectDir, bool teste = false)
    {
        string elf = Path.Combine(projectDir, "build", "jogo.elf");
        if (!File.Exists(elf)) throw new IOException("compile antes (falta build/jogo.elf)");
        string id = Ps2Iso.IdDoJogo(projectDir);
        string nomeJogo = Ps2Projeto.Info(projectDir)?.Nome is { Length: > 0 } nj ? nj : Path.GetFileName(Path.TrimEndingDirectorySeparator(projectDir));
        string raiz = RaizOpl(projectDir);
        if (teste) return new Ps2EntregaPronta(raiz, null, Ps2Opl.Gerar(projectDir, elf, raiz, nomeJogo + " (TESTE)"), id);
        // o nome do arquivo no FAT32: sem os caracteres que o Windows e o OPL recusam
        string nomeArq = new string(nomeJogo.Select(c => "\\/:*?\"<>|".Contains(c) ? ' ' : c).ToArray()).Trim();
        string pastaDvd = Path.Combine(raiz, "DVD");
        if (Directory.Exists(pastaDvd)) Directory.Delete(pastaDvd, true);
        Ps2Disco d = Ps2Iso.Gerar(projectDir, elf, true, Path.Combine(pastaDvd, $"{id}.{nomeArq}.iso"), id);
        return new Ps2EntregaPronta(raiz, d, Ps2Opl.Gerar(projectDir, elf, raiz), id);
    }

    /// <summary>
    /// ES9 (29/11/2026): a conferência da entrega pronta, antes de ir ao pendrive ou ao DVD: o ID no padrão do OPL, o
    /// SYSTEM.CNF de dentro da ISO apontando o BOOT2 para o ELF com o ID (o OPL lê o ID dali), o tamanho igual aos
    /// setores e dentro do DVD-5, e a pasta da aba Apps com o ELF. Vazia = tudo certo; a versão de teste não tem ISO.
    /// </summary>
    public static List<string> Conferir(Ps2EntregaPronta e)
    {
        var p = new List<string>();
        if (!Ps2Iso.IdValido(e.Id)) p.Add($"o ID {e.Id} fora do padrão do OPL (ABCD_123.45)");
        if (!File.Exists(e.Apps.Elf)) p.Add($"a pasta da aba Apps sem o ELF: {e.Apps.Elf}");
        if (e.Disco is not { } d) return p;
        var fi = new FileInfo(d.Iso);
        if (!fi.Exists) return [.. p, $"a ISO não foi gravada: {d.Iso}"];
        if (fi.Length != (long)d.Setores * 2048) p.Add($"a ISO tem {fi.Length} bytes, e os {d.Setores} setores pedem {(long)d.Setores * 2048}");
        if (fi.Length > Ps2Iso.Dvd5Bytes) p.Add($"a ISO ({fi.Length / 1_048_576} MB) passa do DVD-5 de uma camada");
        if (!Contem(d.Iso, System.Text.Encoding.ASCII.GetBytes($"BOOT2 = cdrom0:\\{e.Id};1")))
            p.Add($"o SYSTEM.CNF da ISO não aponta o BOOT2 para cdrom0:\\{e.Id};1");
        return p;
    }

    /// <summary>Se o arquivo tem a sequência de bytes (lido em blocos de 1 MB, com a emenda entre eles).</summary>
    private static bool Contem(string arquivo, byte[] alvo)
    {
        using FileStream s = File.OpenRead(arquivo);
        byte[] buf = new byte[(1 << 20) + alvo.Length];
        int guardado = 0, n;
        while ((n = s.Read(buf, guardado, buf.Length - guardado)) > 0)
        {
            int total = guardado + n;
            if (buf.AsSpan(0, total).IndexOf(alvo) >= 0) return true;
            guardado = Math.Min(alvo.Length - 1, total);
            Array.Copy(buf, total - guardado, buf, 0, guardado);
        }
        return false;
    }
}
