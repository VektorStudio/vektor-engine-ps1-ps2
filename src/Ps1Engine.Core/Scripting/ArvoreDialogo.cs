using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Scripting;

public sealed class OpcaoDialogo
{
    public string Texto { get; set; } = "Continuar";
    public int ProximoNoId { get; set; }
    public int LigarFlag { get; set; }
}

public sealed class NoDialogo
{
    public int Id { get; set; } = 1;
    public int SinalEntrada { get; set; } = 100;
    public string Falante { get; set; } = "NPC";
    public string Timbre { get; set; } = "homem"; // homem, mulher, robo, grave, monstro, radio, crianca, mudo
    public string SomId { get; set; } = "";
    public int RetratoAtlas { get; set; }
    public int RetratoQuadro { get; set; }
    public List<string> Linhas { get; set; } = ["Ola, viajante!"];
    public List<OpcaoDialogo> Opcoes { get; set; } = [];
    public int DarItem { get; set; }
    public int DarOuro { get; set; }
    public int AbrirLoja { get; set; } // 0 = nao abre; 1..4 = loja (1-based)
    public double X { get; set; } = 40;
    public double Y { get; set; } = 40;
}

public sealed class DialogoArquivo
{
    public const string FileName = "dialogos.json";
    public int Version { get; set; } = 1;
    public List<NoDialogo> Nos { get; set; } = [];

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    public static DialogoArquivo LoadOrDefaults(string projectDir)
    {
        string p = PathIn(projectDir);
        if (!File.Exists(p)) return Defaults();
        DialogoArquivo f = JsonSerializer.Deserialize<DialogoArquivo>(File.ReadAllText(p), JsonOpts) ?? new DialogoArquivo();
        f.Nos ??= [];
        foreach (NoDialogo n in f.Nos)
        {
            n.Linhas ??= ["..."];
            n.Opcoes ??= [];
        }
        return f;
    }

    public static DialogoArquivo Defaults() => new()
    {
        Nos =
        [
            new NoDialogo
            {
                Id = 1,
                SinalEntrada = 120,
                Falante = "Comerciante",
                Timbre = "homem",
                Linhas = ["Bem-vindo ao posto avancado!", "Precisa de suprimentos?"],
                Opcoes =
                [
                    new OpcaoDialogo { Texto = "Abrir loja", ProximoNoId = 2, LigarFlag = 40 },
                    new OpcaoDialogo { Texto = "Ate logo", ProximoNoId = 0, LigarFlag = 41 },
                ],
                X = 60, Y = 50,
            },
            new NoDialogo
            {
                Id = 2,
                SinalEntrada = 121,
                Falante = "Comerciante",
                Timbre = "homem",
                Linhas = ["Aqui esta o meu estoque atual."],
                AbrirLoja = 1,
                X = 320, Y = 50,
            },
        ],
    };

    public void Save(string projectDir)
    {
        string p = PathIn(projectDir);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this, JsonOpts));
        File.Move(p + ".tmp", p, overwrite: true);
    }
}

/// <summary>
/// Compila uma arvore visual de dialogos (<see cref="DialogoArquivo"/>) para blocos validos da VM <c>eventos.ps1s</c>
/// e os sincroniza sem sobrescrever scripts manuais do projeto.
/// </summary>
public static class ArvoreDialogo
{
    public const string MarkerStart = "# --- DIALOGOS_AUTO_INI ---";
    public const string MarkerEnd = "# --- DIALOGOS_AUTO_FIM ---";

    private static string EscAspas(string? s) =>
        (s ?? string.Empty).Replace("\"", "'").Replace('\r', ' ').Replace('\n', ' ').Trim();

    public static string CompilarParaPs1s(DialogoArquivo arq)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        var porId = arq.Nos.ToDictionary(n => n.Id, n => n);
        int baseFlag = 180;
        sb.AppendLine(MarkerStart);
        sb.AppendLine("# Bloco gerado pela aba Dialogos Visuais (nao edite entre os marcadores).");
        foreach (NoDialogo no in arq.Nos)
        {
            int sig = no.SinalEntrada > 0 ? no.SinalEntrada : 100 + no.Id;
            sb.AppendLine(ci, $"quando sinal {sig}");
            if (no.RetratoAtlas is >= 1 and <= 8)
                sb.AppendLine(ci, $"  retrato {no.RetratoAtlas} {Math.Clamp(no.RetratoQuadro, 0, 255)}");
            if (!string.IsNullOrWhiteSpace(no.SomId))
                sb.AppendLine(ci, $"  som {no.SomId.Trim().ToUpperInvariant()}");

            var linhas = no.Linhas.Where(l => !string.IsNullOrWhiteSpace(l)).Take(3).ToList();
            if (linhas.Count == 0) linhas.Add("...");
            string textoJoined = string.Join(" | ", linhas.Select(l => $"\"{EscAspas(l)}\""));
            string timbre = string.IsNullOrWhiteSpace(no.Timbre) ? "mudo" : no.Timbre.Trim().ToLowerInvariant();
            if (timbre == "mudo" || string.Equals(timbre, "sem", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine(ci, $"  mensagem {textoJoined}");
            else
                sb.AppendLine(ci, $"  falar {timbre} {textoJoined}");

            if (no.DarItem is >= 1 and <= ScriptCompiler.MaxItems)
                sb.AppendLine(ci, $"  dar_item {no.DarItem}");
            if (no.DarOuro != 0)
                sb.AppendLine(ci, $"  dar_ouro {Math.Clamp(no.DarOuro, -32000, 32000)}");
            if (no.AbrirLoja is >= 1 and <= 4)
                sb.AppendLine(ci, $"  abrir_loja {no.AbrirLoja - 1}");

            if (no.Opcoes.Count is >= 2 and <= 3)
            {
                int fbase = baseFlag;
                baseFlag = Math.Min(ScriptCompiler.MaxFlags - 4, baseFlag + no.Opcoes.Count);
                string opsTxt = string.Join(" | ", no.Opcoes.Select(o => $"\"{EscAspas(o.Texto)}\""));
                sb.AppendLine(ci, $"  escolha {fbase} {opsTxt}");
                for (int i = 0; i < no.Opcoes.Count; i++)
                {
                    OpcaoDialogo op = no.Opcoes[i];
                    int fl = fbase + i;
                    sb.AppendLine(ci, $"  se_flag {fl}");
                    sb.AppendLine(ci, $"    desligar_flag {fl}");
                    if (op.LigarFlag is >= 1 and <= ScriptCompiler.MaxFlags)
                        sb.AppendLine(ci, $"    ligar_flag {op.LigarFlag}");
                    if (op.ProximoNoId > 0 && porId.TryGetValue(op.ProximoNoId, out NoDialogo? dst))
                    {
                        int dsig = dst.SinalEntrada > 0 ? dst.SinalEntrada : 100 + dst.Id;
                        sb.AppendLine(ci, $"    emitir {dsig}");
                    }
                    sb.AppendLine("  fim");
                }
            }
            else if (no.Opcoes.Count == 1 && no.Opcoes[0].ProximoNoId > 0 && porId.TryGetValue(no.Opcoes[0].ProximoNoId, out NoDialogo? next))
            {
                int dsig = next.SinalEntrada > 0 ? next.SinalEntrada : 100 + next.Id;
                sb.AppendLine(ci, $"  emitir {dsig}");
            }

            if (no.RetratoAtlas is >= 1 and <= 8)
                sb.AppendLine("  retrato nenhum");
            sb.AppendLine();
        }
        sb.AppendLine(MarkerEnd);
        return sb.ToString();
    }

    public static void SincronizarNoEventosPs1s(string projectDir, DialogoArquivo arq)
    {
        string path = Path.Combine(projectDir, ScriptCompiler.FileName);
        string existing = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        string block = CompilarParaPs1s(arq);
        int i0 = existing.IndexOf(MarkerStart, StringComparison.Ordinal);
        int i1 = i0 >= 0 ? existing.IndexOf(MarkerEnd, i0, StringComparison.Ordinal) : -1;
        string updated;
        if (i0 >= 0 && i1 > i0)
        {
            int endAfter = i1 + MarkerEnd.Length;
            updated = existing[..i0] + block.TrimEnd() + existing[endAfter..];
        }
        else
        {
            updated = string.IsNullOrWhiteSpace(existing)
                ? block
                : existing.TrimEnd() + Environment.NewLine + Environment.NewLine + block;
        }
        File.WriteAllText(path, updated);
    }
}
