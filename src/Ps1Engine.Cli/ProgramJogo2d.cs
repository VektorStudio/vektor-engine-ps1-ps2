using Ps1Engine.Core.Jogo2d;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli jogo2d previa &lt;projeto&gt; &lt;fase&gt; &lt;saida.png&gt; [--grade] [--camada N] | quadro &lt;pasta do sprite&gt; &lt;n&gt; &lt;saida.png&gt; |
/// conferir &lt;projeto&gt; [ps1|ps2]</c>: o jogo 2D (item 51d/51e) pela linha de comando: a prévia de uma fase (o mapa
/// inteiro com os objetos), um quadro de sprite com as caixas, e a conferência do jogo (o que o build faria, sem compilar).
/// </summary>
public static partial class Program
{
    private static int ExecuteJogo2d(string[] args)
    {
        string acao = args.FirstOrDefault()?.ToLowerInvariant() ?? "";
        string[] r = [.. args.Skip(1)];
        string[] livres = [.. r.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || r[i - 1] != "--camada"))];
        try
        {
            switch (acao)
            {
                case "previa" when livres.Length >= 3:
                {
                    Mapa2d m = Mapa2d.Ler(Mapa2d.Caminho(livres[0], livres[1]));
                    int i = Array.IndexOf(r, "--camada");
                    int camada = i >= 0 && i + 1 < r.Length && int.TryParse(r[i + 1], out int c) ? c : -1;
                    using var bmp = Jogo2dPrevia.Mapa(livres[0], m, camada, r.Contains("--grade"));
                    using var fs = File.Create(livres[2]);
                    bmp.Encode(fs, SkiaSharp.SKEncodedImageFormat.Png, 100);
                    Console.WriteLine($"gravado: {livres[2]} ({bmp.Width}x{bmp.Height}, {m.Camadas.Count} camadas, {m.Objetos.Count} objetos)");
                    return 0;
                }
                case "quadro" when livres.Length >= 3:
                {
                    using var bmp = Jogo2dPrevia.Quadro(livres[0], int.Parse(livres[1], System.Globalization.CultureInfo.InvariantCulture));
                    using var fs = File.Create(livres[2]);
                    bmp.Encode(fs, SkiaSharp.SKEncodedImageFormat.Png, 100);
                    Console.WriteLine($"gravado: {livres[2]}");
                    return 0;
                }
                case "conferir" when livres.Length >= 1:
                {
                    var p = new List<string>();
                    Console2d alvo = livres.Length > 1 && livres[1].Equals("ps2", StringComparison.OrdinalIgnoreCase) ? Console2d.Ps2 : Console2d.Ps1;
                    string tmp = Path.Combine(Path.GetTempPath(), "jogo2d_conferir_" + Guid.NewGuid().ToString("N")[..8]);
                    try
                    {
                        foreach (string f in Directory.GetFiles(livres[0], "*", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}build{Path.DirectorySeparatorChar}")))
                        {
                            string rel = Path.GetRelativePath(livres[0], f);
                            if (!rel.StartsWith("assets", StringComparison.Ordinal) && rel != Jogo2dInfo.Arquivo) continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(tmp, rel))!);
                            File.Copy(f, Path.Combine(tmp, rel));
                        }
                        bool ok = Jogo2dGerador.Gerar(tmp, alvo, p);
                        foreach (string x in p) Console.WriteLine((x.StartsWith("aviso", StringComparison.Ordinal) ? "  " : "  ✖ ") + x);
                        Console.WriteLine(ok ? $"OK: o jogo 2D monta para o {alvo}." : $"FALHOU: o jogo 2D não monta para o {alvo}.");
                        return ok ? 0 : 1;
                    }
                    finally
                    {
                        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                    }
                }
                default:
                    Console.Error.WriteLine("Uso: ps1cli jogo2d previa <projeto> <fase> <saida.png> [--grade] [--camada N] | quadro <pasta do sprite> <n> <saida.png> | conferir <projeto> [ps1|ps2]");
                    return 2;
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or FormatException)
        {
            Console.Error.WriteLine("ERRO: " + e.Message);
            return 1;
        }
    }

    /// <summary><c>ps1cli manual pdf [saida.pdf]</c>: gera todos os manuais (principal + hardware/uso PS1 e PS2) em PDF, ou um arquivo específico.</summary>
    private static int ExecuteManual(string[] args)
    {
        string? root = RepoRoot();
        if (root == null || args.FirstOrDefault()?.ToLowerInvariant() != "pdf")
        {
            Console.Error.WriteLine("Uso: ps1cli manual pdf [saida.pdf] (rode dentro do repositório)");
            return 2;
        }
        try
        {
            if (args.Length > 1)
            {
                string saida = Path.GetFullPath(args[1]);
                int paginas = Ps1Engine.Core.Common.ManualPdf.Gerar(root, saida);
                Console.WriteLine($"gravado: {saida} ({paginas} páginas)");
            }
            else
            {
                Dictionary<string, int> gerados = Ps1Engine.Core.Common.ManualPdf.GerarTodos(root);
                foreach (KeyValuePair<string, int> item in gerados)
                    Console.WriteLine($"gravado: {item.Key} ({item.Value} páginas)");
            }
            return 0;
        }
        catch (IOException e)
        {
            Console.Error.WriteLine("ERRO: " + e.Message);
            return 1;
        }
    }
}
