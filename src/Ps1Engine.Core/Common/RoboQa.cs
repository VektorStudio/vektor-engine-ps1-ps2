using System.Numerics;

namespace Ps1Engine.Core.Common;

/// <summary>A cor de um ponto do mapa de calor do robô de QA (item 52a).</summary>
public enum CalorNivel
{
    /// <summary>60 quadros por segundo com folga, nada de errado.</summary>
    Verde,
    /// <summary>Perto do orçamento do quadro (acima de 80% dele).</summary>
    Amarelo,
    /// <summary>O quadro passou do orçamento ou a colisão falhou (atravessou, ficou dentro, caiu).</summary>
    Vermelho,
}

/// <summary>
/// Um ponto onde o robô de QA andou: a sala, o lugar (no espaço do Studio daquele console), a medida do quadro (linhas no
/// PS1, milissegundos no PS2), as falhas e os motivos, e a cor do mapa de calor.
/// </summary>
public sealed record RoboPonto(string Sala, Vector3 Lugar, double Medida, int Falhas, string Motivos, CalorNivel Nivel);

/// <summary>
/// O arquivo do robô de QA que o gate grava no projeto (item 52a): <c>cache/robo_qa.txt</c>, as linhas do robô como o
/// console escreveu. O Studio lê e desenha o mapa de calor no viewport (as cores: <see cref="CalorNivel"/>). Cada console
/// tem o seu leitor (<c>World.Ps1Robo</c> e <c>Ps2.Ps2Robo</c>).
/// </summary>
public static class RoboQa
{
    public const string Arquivo = "robo_qa.txt";

    public static string Caminho(string projectDir) => Path.Combine(projectDir, "cache", Arquivo);

    /// <summary>As linhas do arquivo do projeto (vazio se o robô ainda não rodou).</summary>
    public static string[] Linhas(string projectDir)
    {
        string p = Caminho(projectDir);
        return File.Exists(p) ? File.ReadAllLines(p) : [];
    }

    /// <summary>A cor no Studio (R, G, B) de cada nível.</summary>
    public static (byte R, byte G, byte B) Cor(CalorNivel n) => n switch
    {
        CalorNivel.Verde => (0x40, 0xC0, 0x57),
        CalorNivel.Amarelo => (0xE5, 0xC0, 0x30),
        _ => (0xE0, 0x40, 0x40),
    };
}
