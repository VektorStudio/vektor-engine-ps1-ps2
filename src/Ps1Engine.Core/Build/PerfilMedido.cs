using System.Globalization;
using System.Text.RegularExpressions;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Build;

/// <summary>
/// E2 (28/11/2026): o perfil do console medido. Lê o último build e troca o "não medido" do orçamento no
/// <c>MAPA_DO_JOGO.md</c> (<see cref="GddInicial"/>) pelo número e a fonte. Os números vêm das medidas que a engine já
/// faz: no PS1, o tamanho do <c>build/MAIN.EXE</c>, a RAM do mapa do linker (<see cref="Ps1Budget.RamFromMap"/>), a
/// VRAM e a Sound RAM das texturas e dos sons do projeto (as contas do <see cref="Ps1Certification"/>); no PS2, o
/// tamanho do <c>build/jogo.elf</c> e as linhas do <c>build/ps2engine.log</c> do último teste (<c>MAPATEST</c>: a
/// arena; <c>VRAMTEST</c>: a VRAM livre; <c>SPU2CHEIO</c>: o topo dos sons no SPU2).
/// </summary>
public static partial class PerfilMedido
{
    /// <summary>Os itens medidos: o nome da linha do mapa, o valor e a fonte; o que não foi medido fica de fora.</summary>
    public static List<(string Item, string Valor, string Fonte)> Ps1(string projeto)
    {
        var r = new List<(string, string, string)>();
        string exe = Path.Combine(projeto, "build", "MAIN.EXE");
        if (File.Exists(exe)) r.Add(("Tamanho do EXE", Kb(new FileInfo(exe).Length), "build/MAIN.EXE"));
        if (Ps1Budget.RamFromMap(projeto) is { } ram) r.Add(("RAM usada", $"{Kb(ram)} de 2048 KB", "build/output.map (o mapa do linker)"));
        long vram = Ps1Budget.VramBytes(projeto);
        r.Add(("VRAM livre", $"{Kb(Ps1Budget.VramTextureAreaBytes - vram)} de {Kb(Ps1Budget.VramTextureAreaBytes)}", "as texturas do projeto (a área de texturas da VRAM)"));
        r.Add(("SPU usada", Kb(Ps1Budget.SoundBytes(projeto)), "os sons do projeto (a Sound RAM)"));
        return r;
    }

    public static List<(string Item, string Valor, string Fonte)> Ps2(string projeto)
    {
        var r = new List<(string, string, string)>();
        string elf = Path.Combine(projeto, "build", "jogo.elf");
        if (File.Exists(elf)) r.Add(("Tamanho do ELF", Kb(new FileInfo(elf).Length), "build/jogo.elf"));
        string log = Path.Combine(projeto, "build", "ps2engine.log");
        if (!File.Exists(log)) return r;
        string t = File.ReadAllText(log);
        // a última ocorrência de cada medida (o registro pode juntar rodadas)
        Match? Ultimo(Regex re) => re.Matches(t) is { Count: > 0 } ms ? ms[^1] : null;
        if (Ultimo(ReArena()) is { } a) r.Add(("Arena livre", $"{a.Groups[1].Value} de {a.Groups[2].Value} KB", "MAPATEST no build/ps2engine.log"));
        if (Ultimo(ReVram()) is { } v)
        {
            long livre = long.Parse(v.Groups[2].Value, CultureInfo.InvariantCulture) - long.Parse(v.Groups[1].Value, CultureInfo.InvariantCulture);
            r.Add(("VRAM livre", $"{Kb(livre)} de {Kb(long.Parse(v.Groups[2].Value, CultureInfo.InvariantCulture))}", "VRAMTEST no build/ps2engine.log"));
        }
        if (Ultimo(ReSpu()) is { } s)
        {
            long topo = Convert.ToInt64(s.Groups[3].Value, 16) - Convert.ToInt64(s.Groups[2].Value, 16);
            r.Add(("SPU2 usada", $"{Kb(topo)} em {s.Groups[1].Value} som(ns) de 2048 KB", "SPU2CHEIO no build/ps2engine.log"));
        }
        else if (t.Contains("PS2ENGINE:SPU2CHEIO SKIP", StringComparison.Ordinal))
            r.Add(("SPU2 usada", "sem sons no SPU2", "SPU2CHEIO SKIP no build/ps2engine.log"));
        return r;
    }

    /// <summary>Troca as linhas do orçamento no MAPA_DO_JOGO.md (criado pelo E1 se faltar). Devolve as linhas trocadas.</summary>
    public static int Preencher(string projeto, bool ps2)
    {
        GddInicial.Escrever(projeto, Path.GetFileName(Path.GetFullPath(projeto)), ps2);
        string arq = Path.Combine(projeto, GddInicial.Mapa);
        string texto = File.ReadAllText(arq);
        int n = 0;
        foreach (var (item, valor, fonte) in ps2 ? Ps2(projeto) : Ps1(projeto))
        {
            var re = new Regex(@"^\| " + Regex.Escape(item) + @" \|[^\n]*\|[^\n]*\|$", RegexOptions.Multiline);
            string nova = $"| {item} | {valor} | {fonte} |";
            if (!re.IsMatch(texto)) continue;
            texto = re.Replace(texto, nova.Replace("$", "$$", StringComparison.Ordinal), 1);
            n++;
        }
        File.WriteAllText(arq, texto);
        return n;
    }

    private static string Kb(long b) => $"{(b / 1024.0).ToString("0.0", CultureInfo.InvariantCulture)} KB";

    [GeneratedRegex(@"MAPATEST OK .*?arena do nivel \S+ \((\d+) de (\d+) KB\)")]
    private static partial Regex ReArena();

    [GeneratedRegex(@"VRAMTEST OK .*?livre a partir de (\d+) bytes de (\d+)")]
    private static partial Regex ReVram();

    [GeneratedRegex(@"SPU2CHEIO OK .*?(\d+) som\(ns\) de 0x([0-9A-Fa-f]+) a 0x([0-9A-Fa-f]+)")]
    private static partial Regex ReSpu();
}
