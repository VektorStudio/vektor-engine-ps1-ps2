using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Cli;

/// <summary>
/// HE8 (22/11/2026), o céu da sala (<see cref="Ps2Ceu"/>): <c>ps1cli ps2 ceu &lt;pasta&gt; &lt;projeto&gt; --nome C01
/// [--lado 64]</c> junta as 6 faces da pasta (frente, tras, direita, esquerda, cima e baixo) em
/// <c>&lt;projeto&gt;/disco/CEU/C01.CEU</c>; no Lua, <c>ps2.ceu("CEU/C01.CEU")</c> no entrar_sala.
/// </summary>
public static partial class Program
{
    private const string UsoCeu = "Uso: ps1cli ps2 ceu <pasta com frente/tras/direita/esquerda/cima/baixo.png> <projeto> --nome C01 [--lado 32|64|128]";

    private static int ExecuteCeuPs2(string[] args)
    {
        string? Valor(string op)
        {
            int i = Array.FindIndex(args, a => a.Equals(op, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var soltos = args.Where((a, k) => !a.StartsWith("--", StringComparison.Ordinal) && (k == 0 || !args[k - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
        string? nome = Valor("--nome");
        if (soltos.Count < 2 || nome == null || nome.Length is < 1 or > 8 || !nome.All(char.IsAsciiLetterOrDigit))
        {
            Console.Error.WriteLine(UsoCeu + " (o nome: até 8 letras e números)");
            return 2;
        }
        int lado = int.TryParse(Valor("--lado"), out int l) ? l : 64;
        try
        {
            string saida = Path.Combine(Path.GetFullPath(soltos[1]), "disco", "CEU", nome.ToUpperInvariant() + ".CEU");
            int tam = Ps2Ceu.Converter(Path.GetFullPath(soltos[0]), saida, lado);
            Console.WriteLine($"[PS2 CEU OK] {Path.GetFileName(saida)}: 6 faces de {lado} px em 256 cores, {tam / 1024} KB no disco e {6 * (lado * lado + 1024) / 1024} KB de VRAM; no Lua: ps2.ceu(\"CEU/{nome.ToUpperInvariant()}.CEU\")");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
