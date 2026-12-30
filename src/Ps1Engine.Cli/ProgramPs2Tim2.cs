using System.Globalization;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli ps2 tm2 info &lt;arquivo.tm2&gt; | png &lt;arquivo.tm2&gt; &lt;saida.png&gt; | de-png &lt;imagem.png&gt; &lt;saida.tm2&gt; [--bits 4|8|16|32]</c>:
/// o TIM2 do PS2 (item 51b, <see cref="Ps2Tim2"/>).
/// </summary>
public static partial class Program
{
    private static int ExecuteTim2Ps2(string[] rest)
    {
        string acao = rest.FirstOrDefault()?.ToLowerInvariant() ?? "";
        string[] resto = [.. rest.Skip(1)];
        string[] arg = [.. resto.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || resto[i - 1] != "--bits"))];
        string? Opt(string n)
        {
            int i = Array.IndexOf(resto, n);
            return i >= 0 && i + 1 < resto.Length ? resto[i + 1] : null;
        }
        try
        {
            switch (acao)
            {
                case "info" when arg.Length >= 1:
                    foreach (string linha in Ps2Tim2.Descrever(arg[0])) Console.WriteLine(linha); // o mesmo texto do Studio
                    return 0;
                case "png" when arg.Length >= 2:
                    foreach (string s in Ps2Tim2.Tim2ParaPng(arg[0], arg[1])) Console.WriteLine("gravado: " + s);
                    return 0;
                case "de-png" when arg.Length >= 2:
                {
                    string? b = Opt("--bits");
                    int bits = b == null ? 8 : int.Parse(b, CultureInfo.InvariantCulture);
                    Ps2Tim2.PngParaTim2(arg[0], arg[1], bits);
                    Console.WriteLine($"gravado: {arg[1]} ({bits} bits)");
                    return 0;
                }
                default:
                    Console.Error.WriteLine("Uso: ps1cli ps2 tm2 info <arquivo.tm2> | png <arquivo.tm2> <saida.png> | de-png <imagem.png> <saida.tm2> [--bits 4|8|16|32]");
                    return 2;
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or FormatException)
        {
            Console.Error.WriteLine("ERRO: " + e.Message);
            return 1;
        }
    }
}
