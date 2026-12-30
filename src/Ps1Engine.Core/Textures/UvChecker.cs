using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.Textures;

/// <summary>
/// Textura de teste de UV (xadrez numerado): 256×256, 4 bits (16 cores), dividida em 8×8 setores de 32 texels com o
/// nome do setor (coluna A–H da esquerda para a direita, linha 1–8 de cima para baixo) escrito no canto. Cada setor
/// tem um xadrez de 8 texels de uma cor própria (vizinhos sempre com cores diferentes) e uma linha escura na borda:
/// no modelo, o texto legível mostra que a ilha não está espelhada, e o xadrez quadrado mostra que não está esticada.
/// </summary>
public static class UvChecker
{
    public const int Size = 256, Sectors = 8, SectorSize = Size / Sectors;

    /// <summary>Nome da textura na biblioteca (até 4 letras: vira o nome do CD).</summary>
    public const string TextureName = "uvck";

    // 16 cores exatas em 15 bits (múltiplos de 8): escuro, branco e 7 tons em claro/escuro
    private static readonly (byte R, byte G, byte B)[] Palette =
    [
        (24, 24, 32), (248, 248, 248),
        (232, 88, 88), (240, 160, 64), (232, 216, 80), (96, 200, 96), (80, 200, 216), (96, 128, 232), (184, 104, 224),
        (160, 48, 48), (176, 104, 32), (168, 152, 40), (48, 136, 56), (40, 128, 152), (56, 72, 168), (120, 56, 160),
    ];

    // letras e números de 3×5
    private static readonly Dictionary<char, string[]> Glyphs = new()
    {
        ['A'] = [".#.", "#.#", "###", "#.#", "#.#"], ['B'] = ["##.", "#.#", "##.", "#.#", "##."],
        ['C'] = [".##", "#..", "#..", "#..", ".##"], ['D'] = ["##.", "#.#", "#.#", "#.#", "##."],
        ['E'] = ["###", "#..", "##.", "#..", "###"], ['F'] = ["###", "#..", "##.", "#..", "#.."],
        ['G'] = [".##", "#..", "#.#", "#.#", ".##"], ['H'] = ["#.#", "#.#", "###", "#.#", "#.#"],
        ['1'] = [".#.", "##.", ".#.", ".#.", "###"], ['2'] = ["##.", "..#", ".#.", "#..", "###"],
        ['3'] = ["##.", "..#", ".#.", "..#", "##."], ['4'] = ["#.#", "#.#", "###", "..#", "..#"],
        ['5'] = ["###", "#..", "##.", "..#", "##."], ['6'] = [".##", "#..", "###", "#.#", "###"],
        ['7'] = ["###", "..#", ".#.", ".#.", ".#."], ['8'] = ["###", "#.#", "###", "#.#", "###"],
    };

    /// <summary>Nome do setor de uma coluna e linha (0..7): "A1" é o canto de cima à esquerda.</summary>
    public static string SectorName(int col, int row) => $"{(char)('A' + col)}{row + 1}";

    /// <summary>O setor (nome) de um texel.</summary>
    public static string SectorAt(int x, int y) => SectorName(Math.Clamp(x, 0, Size - 1) / SectorSize, Math.Clamp(y, 0, Size - 1) / SectorSize);

    /// <summary>Índice da paleta de um texel (0..15).</summary>
    public static int IndexAt(int x, int y)
    {
        int col = x / SectorSize, row = y / SectorSize, lx = x % SectorSize, ly = y % SectorSize;
        if (lx == 0 || ly == 0) return 0;                               // linha da borda
        // rótulo: caixa escura de (3,3) a (27,21) com o texto branco em escala 3
        if (lx is >= 3 and <= 27 && ly is >= 3 and <= 21)
        {
            string name = SectorName(col, row);
            for (int c = 0; c < 2; c++)
            {
                int gx = (lx - 5 - c * 12) / 3, gy = (ly - 5) / 3;
                if (lx - 5 - c * 12 >= 0 && gx < 3 && ly >= 5 && gy < 5 && Glyphs[name[c]][gy][gx] == '#') return 1;
            }
            return 0;
        }
        int hue = (col + row * 2) % 7;
        bool light = ((lx / 8) + (ly / 8)) % 2 == 0;
        return light ? 2 + hue : 9 + hue;
    }

    /// <summary>Os pixels da textura (para gravar como TIM de 4 bits).</summary>
    public static RgbaColor[] Generate()
    {
        var px = new RgbaColor[Size * Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                var (r, g, b) = Palette[IndexAt(x, y)];
                px[y * Size + x] = new RgbaColor(r, g, b);
            }
        }
        return px;
    }

    /// <summary>Grava a textura na biblioteca do projeto (assets/textures/tex_uvck.tim) se ainda não existe.</summary>
    public static string Ensure(string projectDir)
    {
        string path = TextureLibrary.PathFor(projectDir, TextureName);
        return File.Exists(path) ? path : TextureLibrary.Save(projectDir, TextureName, Size, Size, Generate(), eightBit: false);
    }
}
