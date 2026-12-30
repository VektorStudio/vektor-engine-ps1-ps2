using System.Numerics;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.World;

/// <summary>
/// A porta que recorta a parede no mundo do PS1 (item 52c, 2.4): o portal do vão (rooms.json) e o mesmo corte feito
/// sem o viewport (o <c>ps1cli porta cortar</c> e os testes). O Studio faz igual pelo viewport (soltar a porta).
/// </summary>
public static class PortaRecortada
{
    /// <summary>Quanto a área do portal passa da parede para cada lado (metros): o jogador entra nela ao chegar à porta.</summary>
    public const float AlemDaParede = 0.3f;

    /// <summary>A área do portal no vão (metros, eixos do PS1): o vão inteiro, de lado a lado da parede e mais um pouco.</summary>
    public static (float[] Min, float[] Max) AreaDoPortal(VaoDaPorta v)
    {
        int e = v.EixoEspessura;
        float f0 = MathF.Min(v.FaceA, v.FaceB) - AlemDaParede, f1 = MathF.Max(v.FaceA, v.FaceB) + AlemDaParede;
        Vector3 a = e == 0 ? new Vector3(f0, v.Min.Y, v.Min.Z) : new Vector3(v.Min.X, v.Min.Y, f0);
        Vector3 b = e == 0 ? new Vector3(f1, v.Max.Y, v.Max.Z) : new Vector3(v.Max.X, v.Max.Y, f1);
        return ([a.X, a.Y, a.Z], [b.X, b.Y, b.Z]);
    }

    /// <summary>
    /// O portal da porta no rooms.json: se já há um portal desta sala para a de destino, ele passa a ser o do vão (a
    /// chegada e a tranca continuam); senão, um novo (chegada no centro da sala de destino). Devolve o portal.
    /// </summary>
    public static WorldPortalDef Portal(WorldFile w, uint de, uint para, VaoDaPorta vao)
    {
        (float[] min, float[] max) = AreaDoPortal(vao);
        WorldPortalDef? p = w.Portals.FirstOrDefault(x => x.From == de && x.To == para);
        if (p == null)
        {
            p = new WorldPortalDef { From = de, To = para, Transition = 1 };
            w.Portals.Add(p);
        }
        p.TriggerMin = min;
        p.TriggerMax = max;
        return p;
    }

    /// <summary>
    /// Põe uma porta (o objeto "Porta" do Studio, no tamanho pedido) na parede, no ponto do comprimento dela, e recorta.
    /// Devolve a porta e o corte, ou null e o motivo.
    /// </summary>
    public static (SceneObject Porta, CorteDaParede Corte)? NaCena(SceneDocument doc, SceneObject parede, float noComprimento, float largura, float altura, out string erro)
    {
        Caixa w = Encaixe.CaixaDoMundo(doc, parede);
        Vector3 t = w.Max - w.Min;
        bool espX = t.X <= t.Z;
        // a porta do Studio tem 1 × 2,1 m, fina no Z: na parede fina no X, gira 90 graus
        var pos = espX ? new Vector3(w.Centro.X, 0, noComprimento) : new Vector3(noComprimento, 0, w.Centro.Z);
        pos.Y = w.Max.Y;
        SceneObject porta = doc.Add(Props.Create("Porta"), "Porta", pos);
        porta.Scale = new Vector3(largura / 1f, altura / 2.1f, 1);
        if (espX) porta.RotationDegrees = new Vector3(0, 90, 0);
        CorteDaParede? c = PortaNaParede.Cortar(doc, parede, porta, out erro);
        if (c == null)
        {
            doc.Undo(); // tira a porta posta agora
            return null;
        }
        parede.Mesh = c.Malha;
        PortaNaParede.EncaixarPorta(doc, porta, c.Vao);
        return (porta, c);
    }
}
