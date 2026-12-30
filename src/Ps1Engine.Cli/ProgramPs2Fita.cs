using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli ps2 fita gravar [projeto] [--minutos M]</c> e <c>ps1cli ps2 fita repetir [projeto] [--fita arquivo]</c> (item
/// 49k): gravar uma partida no Play! (Select + Start por 2 s para parar) e repetir sem ninguém, conferindo o estado no fim.
/// </summary>
public static partial class Program
{
    private static int ExecuteFitaPs2(string[] args, Ps2Ferramentas f, string root)
    {
        string acao = args.FirstOrDefault()?.ToLowerInvariant() ?? "";
        string[] rest = args.Skip(1).ToArray();
        string? Opt(string n)
        {
            int i = Array.FindIndex(rest, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
        }
        var livres = rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !rest[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
        string projeto = Path.GetFullPath(livres.Count > 0 ? livres[0] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
        try
        {
            switch (acao)
            {
                case "gravar":
                {
                    int minutos = int.TryParse(Opt("--minutos"), out int m) ? Math.Clamp(m, 1, 60) : 15;
                    Console.WriteLine($"Jogue no Play!; para parar, segure Select + Start por 2 s (esperando até {minutos} min).");
                    var (fita, _, problema) = Ps2Fita.Gravar(f, projeto, TimeSpan.FromMinutes(minutos));
                    if (fita is null)
                    {
                        Console.Error.WriteLine("ERRO: " + problema);
                        return 1;
                    }
                    Ps2FitaInfo i = Ps2Fita.Ler(File.ReadAllBytes(fita))!;
                    Console.WriteLine($"[PS2 FITA OK] {Path.GetRelativePath(projeto, fita)}: {i.Quadros} quadros ({i.Segundos:0.#} s) em {i.Entradas} entradas");
                    return 0;
                }
                case "repetir":
                {
                    string? fita = Opt("--fita") is { } a ? Path.GetFullPath(a) : Ps2Fita.Listar(projeto).FirstOrDefault();
                    if (fita is null)
                    {
                        Console.Error.WriteLine("ERRO: o projeto não tem fitas (grave uma com: ps1cli ps2 fita gravar).");
                        return 1;
                    }
                    Ps2FitaRepeticao r = Ps2Fita.Repetir(f, projeto, fita);
                    Console.WriteLine((r.Ok ? "[PS2 FITA OK] " : "[PS2 FITA FAIL] ") + r.Detalhe);
                    return r.Ok ? 0 : 1;
                }
                default:
                    Console.Error.WriteLine("Uso: ps1cli ps2 fita gravar|repetir [projeto] [--minutos M] [--fita arquivo.fita2]");
                    return 2;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
