using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.World;

/// <summary>
/// Texto para literais de C gerados (nomes de salas, personagens, clipes). Os bytes UTF-8 fora do ASCII viram
/// escapes octais de 3 dígitos, então "Cão monstro" tem os mesmos bytes em todos os arquivos gerados e o jogo acha
/// o personagem pelo nome com strcmp. Aspas e barra invertida são escapadas.
/// </summary>
public static class CText
{
    public static string Literal(string s)
    {
        var sb = new StringBuilder();
        foreach (byte b in Encoding.UTF8.GetBytes(s))
        {
            if (b is (byte)'"' or (byte)'\\') sb.Append('\\').Append((char)b);
            else if (b < 32 || b > 126) sb.Append(CultureInfo.InvariantCulture, $"\\{Convert.ToString(b, 8).PadLeft(3, '0')}");
            else sb.Append((char)b);
        }
        return sb.ToString();
    }
}
