using System.Text;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Silicon;

public enum BiosKind
{
    /// <summary>BIOS da Sony (tem o texto de versão "x.y mm/dd/aa R" ou o kernel da Sony).</summary>
    Sony,

    /// <summary>OpenBIOS do PCSX-Redux (livre, MIT): roda jogos, mas não mostra a tela da Sony.</summary>
    OpenBios,

    /// <summary>512 KB de zeros: não é uma BIOS (o arquivo existe, mas está vazio).</summary>
    Vazia,

    /// <summary>512 KB, mas sem nada que identifique.</summary>
    Desconhecida,

    /// <summary>Não tem 512 KB (nem 1 MB de uma cópia dobrada).</summary>
    TamanhoErrado,

    NaoExiste,
}

/// <summary>
/// Uma BIOS identificada pelo próprio conteúdo (sem tabela de hashes): o texto de versão que a ROM da Sony traz
/// ("4.1 12/16/97 A": versão, data e região A = América, E = Europa, J = Japão), o "OpenBIOS" da BIOS livre, ou zeros.
/// As versões 1.0 e 1.1 não trazem a região no texto: só existiram no Japão.
/// </summary>
public sealed partial record BiosInfo(string Path, BiosKind Kind, string Version, string Date, char Region)
{
    public const int Size = 512 * 1024;

    public string RegionName => Region switch
    {
        'A' => "América (NTSC-U)",
        'E' => "Europa (PAL)",
        'J' => "Japão (NTSC-J)",
        'D' => "depuração",
        _ => "região desconhecida",
    };

    /// <summary>Serve para rodar o jogo (Sony ou OpenBIOS).</summary>
    public bool Usable => Kind is BiosKind.Sony or BiosKind.OpenBios;

    /// <summary>Mostra a tela de abertura da Sony (só a BIOS da Sony, e só se o disco tem a licença da mesma região).</summary>
    public bool ShowsSonyBoot => Kind == BiosKind.Sony;

    public string Label => Kind switch
    {
        BiosKind.Sony => $"Sony {Version} ({Date}) · {RegionName} · {System.IO.Path.GetFileName(Path)}",
        BiosKind.OpenBios => $"OpenBIOS (livre, MIT) · sem a tela da Sony · {System.IO.Path.GetFileName(Path)}",
        BiosKind.Vazia => $"{System.IO.Path.GetFileName(Path)}: só zeros — não é uma BIOS",
        BiosKind.Desconhecida => $"{System.IO.Path.GetFileName(Path)}: 512 KB sem identificação",
        BiosKind.TamanhoErrado => $"{System.IO.Path.GetFileName(Path)}: tamanho errado (BIOS tem 512 KB)",
        _ => $"{System.IO.Path.GetFileName(Path)}: não existe",
    };

    [GeneratedRegex(@"([1-9])\.([0-9]) ([0-9]{2}/[0-9]{2}/[0-9]{2}) ?([A-Z])?")]
    private static partial Regex VersionRe();

    /// <summary>Identifica um arquivo de BIOS.</summary>
    public static BiosInfo Identify(string path)
    {
        if (!File.Exists(path)) return new BiosInfo(path, BiosKind.NaoExiste, "", "", '?');
        long len = new FileInfo(path).Length;
        if (len != Size && len != 2 * Size) return new BiosInfo(path, BiosKind.TamanhoErrado, "", "", '?');
        byte[] d = File.ReadAllBytes(path);
        if (d.AsSpan(0, Size).IndexOfAnyExcept((byte)0) < 0) return new BiosInfo(path, BiosKind.Vazia, "", "", '?');
        string text = Encoding.Latin1.GetString(d, 0, Size);
        if (text.Contains("OpenBIOS", StringComparison.Ordinal)) return new BiosInfo(path, BiosKind.OpenBios, "", "", '?');
        Match m = VersionRe().Match(text);
        bool sony = text.Contains("Sony Computer Entertainment", StringComparison.Ordinal);
        if (m.Success && sony)
        {
            string ver = $"{m.Groups[1].Value}.{m.Groups[2].Value}";
            char region = m.Groups[4].Success ? m.Groups[4].Value[0] : ver.StartsWith("1.", StringComparison.Ordinal) ? 'J' : '?';
            return new BiosInfo(path, BiosKind.Sony, ver, m.Groups[3].Value, region);
        }
        if (sony) return new BiosInfo(path, BiosKind.Sony, "1.0", "", 'J'); // a 1.0 (SCPH-1000) não tem o texto de versão
        return new BiosInfo(path, BiosKind.Desconhecida, "", "", '?');
    }

    /// <summary>As BIOS (arquivos .bin de 512 KB ou 1 MB) das pastas dadas, sem repetir.</summary>
    public static List<BiosInfo> Scan(IEnumerable<string> dirs)
    {
        var list = new List<BiosInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string dir in dirs.Where(Directory.Exists))
        {
            foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                         .Where(f => f.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".rom", StringComparison.OrdinalIgnoreCase)))
            {
                if (!seen.Add(System.IO.Path.GetFullPath(f))) continue;
                long len = new FileInfo(f).Length;
                if (len != Size && len != 2 * Size) continue;
                list.Add(Identify(f));
            }
        }
        return list.OrderBy(b => b.Kind).ThenByDescending(b => b.Version, StringComparer.Ordinal).ThenBy(b => b.Region).ToList();
    }

    /// <summary>
    /// Onde procurar: a pasta bios/ do repositório, a OpenBIOS que vem com a engine (tools/openbios), as BIOS da
    /// documentação externa (só no computador do usuário) e a pasta de BIOS do DuckStation.
    /// </summary>
    public static List<string> DefaultDirs(string repoRoot)
    {
        var dirs = new List<string>();
        if (Ps1Engine.Core.Build.AtualizarEngine.LiteHomePs1() is { } lite)
            dirs.Add(System.IO.Path.Combine(lite, "tools", "openbios"));
        dirs.Add(System.IO.Path.Combine(AppContext.BaseDirectory, "tools", "openbios"));
        dirs.Add(System.IO.Path.Combine(repoRoot, "bios"));
        dirs.Add(System.IO.Path.Combine(repoRoot, "tools", "openbios"));
        dirs.Add(System.IO.Path.Combine(repoRoot, "DocumentaçãoExterna", "modelos_e_engines", "projetos", "bios"));
        string? local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (!string.IsNullOrEmpty(local)) dirs.Add(System.IO.Path.Combine(local, "DuckStation", "bios"));
        return dirs;
    }

    /// <summary>
    /// A região da licença do disco do projeto (license/LICENSEx.DAT, a mesma que o masterizador grava nos setores
    /// 0-15): pelo texto do setor 4 ("Sony Computer Entertainment Amer/Euro/Inc.") ou pela letra do nome. null = sem
    /// licença.
    /// </summary>
    public static char? LicenseRegion(string projectDir)
    {
        string dir = System.IO.Path.Combine(projectDir, "license");
        if (!Directory.Exists(dir)) return null;
        string? f = Directory.EnumerateFiles(dir).FirstOrDefault(x => System.IO.Path.GetFileName(x).StartsWith("license", StringComparison.OrdinalIgnoreCase) &&
                                                                     x.EndsWith(".dat", StringComparison.OrdinalIgnoreCase));
        if (f == null) return null;
        string text = Encoding.Latin1.GetString(File.ReadAllBytes(f));
        if (text.Contains("Sony Computer Entertainment Amer", StringComparison.Ordinal)) return 'A';
        if (text.Contains("Sony Computer Entertainment Euro", StringComparison.Ordinal)) return 'E';
        if (text.Contains("Sony Computer Entertainment Inc.", StringComparison.Ordinal)) return 'J';
        char c = char.ToUpperInvariant(System.IO.Path.GetFileNameWithoutExtension(f)[^1]);
        return c is 'A' or 'E' or 'J' ? c : null;
    }

    /// <summary>A BIOS recomendada: Sony da região da licença (ou América), a versão mais nova; senão a OpenBIOS.</summary>
    public static BiosInfo? Recommended(IReadOnlyList<BiosInfo> all, char? licenseRegion)
    {
        char want = licenseRegion ?? 'A';
        return all.Where(b => b.Kind == BiosKind.Sony && b.Region == want).OrderByDescending(b => b.Version, StringComparer.Ordinal).FirstOrDefault()
            ?? all.Where(b => b.Kind == BiosKind.Sony && b.Region is 'A' or 'E' or 'J').OrderByDescending(b => b.Version, StringComparer.Ordinal).FirstOrDefault()
            ?? all.FirstOrDefault(b => b.Kind == BiosKind.OpenBios);
    }

    /// <summary>
    /// Põe a BIOS na pasta de BIOS do DuckStation e grava no settings.ini dele qual usar para a região (chaves
    /// PathNTSCU / PathPAL / PathNTSCJ da seção [BIOS]). Devolve a mensagem do que foi feito.
    /// </summary>
    public static string UseInDuckStation(BiosInfo bios, string duckDir)
    {
        if (!bios.Usable) throw new ArgumentException($"{bios.Label}: não serve para rodar o jogo.", nameof(bios));
        string biosDir = System.IO.Path.Combine(duckDir, "bios");
        Directory.CreateDirectory(biosDir);
        string name = System.IO.Path.GetFileName(bios.Path);
        string dest = System.IO.Path.Combine(biosDir, name);
        if (!string.Equals(System.IO.Path.GetFullPath(dest), System.IO.Path.GetFullPath(bios.Path), StringComparison.OrdinalIgnoreCase)) File.Copy(bios.Path, dest, overwrite: true);
        string ini = System.IO.Path.Combine(duckDir, "settings.ini");
        if (!File.Exists(ini)) return $"BIOS copiada para {biosDir}; o settings.ini do DuckStation não existe (abra o DuckStation uma vez).";
        string key = bios.Region switch { 'E' => "PathPAL", 'J' => "PathNTSCJ", _ => "PathNTSCU" };
        var lines = File.ReadAllLines(ini).ToList();
        int section = lines.FindIndex(l => l.Trim().Equals("[BIOS]", StringComparison.OrdinalIgnoreCase));
        if (section < 0)
        {
            lines.Add("[BIOS]");
            section = lines.Count - 1;
        }
        int end = lines.FindIndex(section + 1, l => l.TrimStart().StartsWith('['));
        if (end < 0) end = lines.Count;
        int existing = lines.FindIndex(section + 1, end - section - 1, l => l.TrimStart().StartsWith(key + " ", StringComparison.Ordinal) || l.TrimStart().StartsWith(key + "=", StringComparison.Ordinal));
        string line = $"{key} = {name}";
        if (existing >= 0) lines[existing] = line;
        else lines.Insert(section + 1, line);
        File.WriteAllLines(ini, lines);
        return $"DuckStation: {key} = {name} (em {biosDir}).";
    }
}
