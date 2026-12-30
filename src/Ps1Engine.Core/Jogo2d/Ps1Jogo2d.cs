using System.Globalization;
using System.Text;
using Ps1Engine.Core.Assets.Save;

namespace Ps1Engine.Core.Jogo2d;

/// <summary>
/// O build do jogo 2D do PS1 (item 51d): o <see cref="Jogo2dGerador"/> para o PS1 e o cabeçalho "SC" do save (o mesmo
/// formato do jogo 3D, <see cref="MemoryCardFormat"/>), com um ícone de 16x16 próprio. O <c>ps1cli build</c> chama isto
/// no lugar dos geradores do 3D quando o projeto tem o <c>jogo2d.json</c>.
/// </summary>
public static class Ps1Jogo2d
{
    /// <summary>O nome do arquivo no cartão (o código de produto e o nome, como o do jogo 3D).</summary>
    public const string ArquivoSave = "BASLUS-00000JOGO2D";

    public static bool Preparar(string projectDir, List<string> problemas)
    {
        if (!Jogo2dGerador.Gerar(projectDir, Console2d.Ps1, problemas)) return false;
        Jogo2dInfo info = Jogo2dInfo.Ler(projectDir)!;
        byte[] cab = MemoryCardFormat.BuildSaveHeader(new SaveHeaderInfo(info.Titulo.ToUpperInvariant(), Paleta(), [Icone()]));
        var sb = new StringBuilder();
        sb.Append("\n/* o save no cartão (PS1): o nome do arquivo e o cabeçalho \"SC\" de 512 bytes (MemoryCardFormat) */\n");
        sb.Append(CultureInfo.InvariantCulture, $"const char g_Save2dNome[] = \"{ArquivoSave}\";\n");
        sb.Append("const unsigned char g_Save2dCab[512] = {");
        for (int i = 0; i < cab.Length; i++) sb.Append(i % 32 == 0 ? "\n    " : "").Append(cab[i].ToString(CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\n};\n");
        File.AppendAllText(Path.Combine(projectDir, "src", Jogo2dGerador.ArquivoC), sb.ToString());
        return true;
    }

    /// <summary>A paleta do ícone (BGR555): 0 fundo azul-escuro, 1 borda branca, 2 amarelo, 3 vermelho.</summary>
    public static ushort[] Paleta()
    {
        var p = new ushort[16];
        p[0] = (ushort)(4 | 4 << 5 | 12 << 10);
        p[1] = 0x7FFF;
        p[2] = (ushort)(31 | 28 << 5 | 4 << 10);
        p[3] = (ushort)(30 | 6 << 5 | 6 << 10);
        return p;
    }

    /// <summary>O ícone 16x16 de 4 bits (o 1º pixel nos 4 bits de baixo): uma moldura e um quadrado com uma bolinha.</summary>
    public static byte[] Icone()
    {
        var b = new byte[128];
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                int c = x == 0 || y == 0 || x == 15 || y == 15 ? 1 : (x is >= 4 and <= 11 && y is >= 4 and <= 11) ? 2 : 0;
                if ((x - 8) * (x - 8) + (y - 8) * (y - 8) <= 4) c = 3;
                b[y * 8 + x / 2] |= (byte)(c << ((x & 1) * 4));
            }
        return b;
    }
}
