using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Producao;

/// <summary>
/// AS2 (16/11/2026, o bloco AS da fila): os números da cena do viewport do Studio (os objetos, os vértices, os triângulos e
/// os bytes de textura) e a comparação com os limites que a engine de cada console já usa. Os limites não são novos: o
/// PS1 é o <see cref="Ps1Budget"/> (as linhas do quadro e a área de textura da VRAM) e o PS2 é o <see cref="Ps2Projeto"/>
/// (os vértices e os objetos dos modelos do jogo, os bytes de textura). A conta do PS1 é o pior caso: todos os
/// triângulos da cena na tela.
/// </summary>
public static class NumerosDaCena
{
    /// <summary>Os números da cena.</summary>
    public sealed record Numeros(int Objetos, int Vertices, int Triangulos, int TriangulosComTextura, long TexturaBytes, int Texturas);

    /// <summary>Uma comparação com um limite do console.</summary>
    public sealed record Regra(string Console, string Nome, long Medido, long Limite, bool Ok)
    {
        public string Texto => $"{Console} {Nome}: {Medido:N0} de {Limite:N0} {(Ok ? "✔" : "✖")}";
    }

    /// <summary>Os bytes de uma textura no console. PS1: os pixels pelo número de bits mais a paleta (16 ou 256 cores de 2
    /// bytes; 15 bits sem paleta). PS2: a mesma conta do build (<c>Ps2Projeto</c>, o <c>BytesVram</c>): a largura do buffer
    /// do GS é de no mínimo 128 pixels em 4 bits e 64 em 8, mais a paleta (256 bytes e 1 KB).</summary>
    public static long BytesDaTextura(int largura, int altura, int bpp, bool ps2)
    {
        if (largura <= 0 || altura <= 0 || bpp <= 0) return 0;
        if (ps2)
            return bpp switch
            {
                4 => (long)Math.Max(largura, 128) * altura / 2 + 256,
                8 => (long)Math.Max(largura, 64) * altura + 1024,
                _ => (long)largura * altura * bpp / 8,
            };
        long paleta = bpp switch { 4 => 16, 8 => 256, _ => 0 } * 2;
        return (long)largura * altura * bpp / 8 + paleta;
    }

    /// <summary>Soma os objetos da cena (vértices, triângulos e se o objeto tem textura) e as texturas diferentes que eles
    /// usam (largura, altura e bits por pixel).</summary>
    public static Numeros Somar(IEnumerable<(int Vertices, int Triangulos, bool ComTextura)> objetos,
                                IEnumerable<(int Largura, int Altura, int Bpp)> texturas, bool ps2)
    {
        int n = 0, v = 0, t = 0, tt = 0;
        foreach (var o in objetos)
        {
            n++;
            v += o.Vertices;
            t += o.Triangulos;
            if (o.ComTextura) tt += o.Triangulos;
        }
        long bytes = 0;
        int nt = 0;
        foreach (var x in texturas)
        {
            bytes += BytesDaTextura(x.Largura, x.Altura, x.Bpp, ps2);
            nt++;
        }
        return new Numeros(n, v, t, tt, bytes, nt);
    }

    /// <summary>O PS1: as linhas do quadro estimadas pelo <see cref="Ps1Budget.EstimateLines"/> (todos os triângulos na
    /// tela, o pior caso) contra o quadro do alvo de FPS (263 linhas a 60, 526 a 30: a regra 16), e os bytes de textura
    /// contra a área de textura da VRAM.</summary>
    public static IReadOnlyList<Regra> CompararPs1(Numeros n, int fps = 30)
    {
        int linhas = Ps1Budget.EstimateLines(n.Triangulos, 0, n.TriangulosComTextura);
        int quadro = Ps1Budget.FrameLines(fps);
        return
        [
            new Regra("PS1", $"linhas do quadro a {fps} fps (todos na tela)", linhas, quadro, linhas <= quadro),
            new Regra("PS1", "bytes de textura na VRAM", n.TexturaBytes, Ps1Budget.VramTextureAreaBytes, n.TexturaBytes <= Ps1Budget.VramTextureAreaBytes),
        ];
    }

    /// <summary>O PS2: os vértices (3 por triângulo, como o build conta os modelos) contra o
    /// <see cref="Ps2Projeto.MaxVertsModelos"/>, os objetos contra o <see cref="Ps2Projeto.MaxModelos"/> e os bytes de
    /// textura contra o <see cref="Ps2Projeto.TexturasBytesMax"/>.</summary>
    public static IReadOnlyList<Regra> CompararPs2(Numeros n)
    {
        long verts = 3L * n.Triangulos;
        return
        [
            new Regra("PS2", "vértices dos modelos", verts, Ps2Projeto.MaxVertsModelos, verts <= Ps2Projeto.MaxVertsModelos),
            new Regra("PS2", "objetos", n.Objetos, Ps2Projeto.MaxModelos, n.Objetos <= Ps2Projeto.MaxModelos),
            new Regra("PS2", "bytes de textura", n.TexturaBytes, Ps2Projeto.TexturasBytesMax, n.TexturaBytes <= Ps2Projeto.TexturasBytesMax),
        ];
    }
}
