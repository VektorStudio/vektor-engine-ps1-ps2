using System.Buffers.Binary;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.World;

/// <summary>
/// Item 60e: a textura do reflexo de metal (o "mapa de ambiente" falso dos carros do Gran Turismo): 64x64, 4 bits, vista
/// como uma esfera de frente. O alto é o céu claro, uma faixa clara no horizonte, o chão escuro embaixo e duas manchas
/// de luz (janelas) no alto à esquerda. O jogo soma a textura à cor do objeto (a mistura B + F da GPU) com a UV pela
/// normal de cada canto vista da câmera; a cor 0 é preta (somar preto não muda nada) e as outras têm o bit 15 (STP):
/// no PS1, a semitransparência de uma primitiva com textura só vale nos texels com STP (psx-spx, "GPU Texture").
/// Vai para <c>assets/textures/tex_refl.tim</c> quando alguma entidade tem reflexo.
/// </summary>
public static class ReflexoTexture
{
    public const string Name = "refl";
    public const int Size = 64;

    /// <summary>A paleta: 0 preto (sem STP: some na soma), 1..15 cinza azulado crescente com STP.</summary>
    public static ushort[] Clut()
    {
        var c = new ushort[16];
        for (int i = 1; i < 16; i++)
        {
            int g = i * 2, b = Math.Min(31, i * 2 + 2); // até 30/31 de 5 bits: a soma clareia sem estourar tudo
            c[i] = (ushort)(0x8000 | g | g << 5 | b << 10);
        }
        return c;
    }

    /// <summary>Os índices (0..15) da esfera: o céu, o horizonte, o chão e as janelas.</summary>
    public static byte[] Indices()
    {
        var idx = new byte[Size * Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                // de -1 a 1 na esfera vista de frente (y para baixo)
                double sx = (x + 0.5) / Size * 2 - 1, sy = (y + 0.5) / Size * 2 - 1;
                double v;
                if (sy < -0.05) v = 6 + 5 * (-sy);            // o céu, mais claro para cima
                else if (sy < 0.08) v = 13;                    // a faixa do horizonte
                else v = Math.Max(0, 3 - 4 * sy);              // o chão escuro
                // as janelas: duas manchas no alto à esquerda
                foreach (var (cx, cy, r) in new[] { (-0.45, -0.55, 0.16), (-0.15, -0.6, 0.12) })
                {
                    double d = Math.Sqrt((sx - cx) * (sx - cx) + (sy - cy) * (sy - cy));
                    if (d < r) v = Math.Max(v, 15 - 4 * d / r);
                }
                idx[y * Size + x] = (byte)Math.Clamp((int)Math.Round(v), 0, 15);
            }
        }
        return idx;
    }

    /// <summary>A TIM (4 bits com CLUT); a posição na VRAM é a do alocador (o estágio do CD regrava).</summary>
    public static byte[] Tim()
    {
        byte[] idx = Indices();
        ushort[] clut = Clut();
        int clutBlock = 12 + 16 * 2, imgBlock = 12 + Size * Size / 2;
        var t = new byte[8 + clutBlock + imgBlock];
        BinaryPrimitives.WriteUInt32LittleEndian(t, 0x10);
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(4), 0x08); // 4 bits + CLUT
        int o = 8;
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(o), (uint)clutBlock);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 4), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 6), 481);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 8), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 10), 1);
        for (int i = 0; i < 16; i++) BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 12 + i * 2), clut[i]);
        o += clutBlock;
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(o), (uint)imgBlock);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 4), 336);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 6), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 8), Size / 4);
        BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(o + 10), Size);
        for (int i = 0; i < Size * Size / 2; i++) t[o + 12 + i] = (byte)(idx[i * 2] | idx[i * 2 + 1] << 4);
        return t;
    }

    /// <summary>Grava a TIM na biblioteca se não existe ou mudou. Devolve true se gravou.</summary>
    public static bool Ensure(string projectDir)
    {
        string p = Textures.TextureLibrary.PathFor(projectDir, Name);
        byte[] tim = Tim();
        if (File.Exists(p) && File.ReadAllBytes(p).AsSpan().SequenceEqual(tim)) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, tim);
        return true;
    }

    /// <summary>Alguma sala do mundo tem uma entidade com reflexo? (lê as cenas; uma cena ilegível conta como sem)</summary>
    public static bool Pedido(string projectDir, WorldFile world)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (WorldRoomDef r in world.Rooms)
        {
            string scenePath = Path.Combine(projectDir, r.Scene.Replace('/', Path.DirectorySeparatorChar));
            if (r.Scene.Length == 0 || !File.Exists(scenePath)) continue;
            try
            {
                if (SceneFile.Load(scenePath).Any(o => o.Kind == ObjectKind.Entity && !o.Hidden && o.Reflexo > 0)) return true;
            }
            catch (IOException)
            {
                // a cena ilegível é avisada pela exportação da sala
            }
            catch (InvalidDataException)
            {
                // o mesmo caso acima
            }
            catch (System.Text.Json.JsonException)
            {
                // o mesmo caso acima
            }
        }
        return false;
    }
}
