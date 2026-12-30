namespace Ps1Engine.Core.Ps2;

/// <summary>Como a cena está no segundo t (o que a prévia do Studio desenha).</summary>
/// <param name="Camera">A câmera (x, y, z e o ponto para onde olha; metros do jogo, Y para cima), ou null antes da 1ª marca de câmera.</param>
/// <param name="Legenda">A fala no ar ("quem: texto"), ou null.</param>
/// <param name="Escuro">O escuro da tela (0 = normal, 128 = preta).</param>
/// <param name="Flash">O branco do flash (0 a 128).</param>
public sealed record Ps2CinematicaQuadro(float[]? Camera, string? Legenda, float Escuro, float Flash);

/// <summary>
/// A cena de cinema no segundo t, com as mesmas contas da engine (o <c>cinematica.c</c>): as marcas na ordem do tempo (as do
/// mesmo tempo na ordem em que vieram); a câmera desliza de uma marca de câmera para a próxima pelo suave
/// u * u * (3 - 2u); a fala fica no ar pelos segundos dela; o escuro vai em reta do valor de antes até o pedido, nos
/// segundos dela; o flash começa no branco pedido e some em reta. A aba 🎬 Cinemáticas usa para a linha do tempo e a prévia.
/// </summary>
public static class Ps2CinematicaPrevia
{
    /// <summary>As marcas na ordem em que a engine guarda (o tempo; empate, a ordem da lista).</summary>
    public static List<MarcaCinematica> EmOrdem(Cinematica c) =>
        [.. c.Marcas.Select((m, i) => (m, i)).OrderBy(x => x.m.T).ThenBy(x => x.i).Select(x => x.m)];

    public static Ps2CinematicaQuadro Em(Cinematica c, float t)
    {
        List<MarcaCinematica> ms = EmOrdem(c);
        float tt = t + 1e-4f;
        // a câmera (o Cin_Camera)
        float[]? cam = null;
        int a = -1, b = -1;
        for (int i = 0; i < ms.Count; i++)
        {
            if (ms[i].Tipo != "camera" || ms[i].Camera.Length != 6) continue;
            if (ms[i].T <= tt) a = i;
            else
            {
                b = i;
                break;
            }
        }
        if (a >= 0)
        {
            cam = (float[])ms[a].Camera.Clone();
            if (b >= 0 && ms[b].T > ms[a].T)
            {
                float u = Math.Min(1f, (tt - ms[a].T) / (ms[b].T - ms[a].T));
                u = u * u * (3f - 2f * u);
                for (int k = 0; k < 6; k++) cam[k] += (ms[b].Camera[k] - cam[k]) * u;
            }
        }
        // a fala no ar (a última que começou e ainda não acabou)
        string? legenda = null;
        foreach (MarcaCinematica m in ms)
            if (m.Tipo == "fala" && m.T <= tt && tt < m.T + Math.Max(0, m.Segundos)) legenda = Ps2Cinematicas.Legenda(m);
        // o escuro: cada marca parte de onde o escuro estava quando ela disparou (a reta de antes, no tempo dela)
        float r0 = 0, r1 = 0, rt = 0, rd = 0;
        float Reta(float x) => rd <= 0 ? r1 : r0 + (r1 - r0) * Math.Clamp((x - rt) / rd, 0f, 1f);
        foreach (MarcaCinematica m in ms.Where(m => m.Tipo == "escuro" && m.T <= tt))
        {
            r0 = Reta(m.T);
            r1 = Math.Clamp(m.Alfa, 0, 128);
            rt = m.T;
            rd = Math.Max(0, m.Segundos);
        }
        float escuro = Reta(tt);
        // o flash: o último que disparou, sumindo em reta
        float flash = 0;
        foreach (MarcaCinematica m in ms.Where(m => m.Tipo == "flash" && m.T <= tt))
        {
            float de = Math.Clamp(m.Alfa, 0, 128), dura = Math.Max(1f / 60f, m.Segundos);
            float u = (tt - m.T) / dura;
            flash = u >= 1 ? 0 : de * (1 - u);
        }
        return new Ps2CinematicaQuadro(cam, legenda, escuro, flash);
    }
}
