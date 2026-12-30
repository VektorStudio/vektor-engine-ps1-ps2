using Ps1Engine.Core.Ps2.Modelagem;

namespace Ps1Engine.Core.Scene;

/// <summary>Uma das 11 peças do personagem do PS1, com o pai e os nomes do mesmo osso no Blender e no Mixamo.</summary>
public sealed record PecaNomeada(string Peca, string? Pai, string Blender, string Mixamo);

/// <summary>
/// O esqueleto nomeado (item 12 do pedido 2, 04/11/2026): a tabela que liga as 11 peças rígidas do personagem do PS1
/// (os nomes do Studio, como no rig_ps1.py) aos nomes do Blender (<c>hips</c>, <c>upper_arm.L</c>...) e do Mixamo, e o
/// osso de qualquer esqueleto (Mixamo, Blender, BVH, o do PS2) à peça do PS1 onde ele cai. O reconhecimento do papel e do
/// lado é o do retarget do PS2 (<see cref="Retarget.Papel"/> e <see cref="Retarget.Lado"/>), para os dois consoles
/// lerem os nomes do mesmo jeito. O PS1 não tem mão, pé, pescoço nem ombro: eles vão para a peça que os carrega.
/// </summary>
public static class EsqueletoNomeado
{
    /// <summary>As 11 peças, na ordem do rig (o pai antes do filho).</summary>
    public static readonly IReadOnlyList<PecaNomeada> Pecas =
    [
        new("Quadril", null, "hips", "mixamorig:Hips"),
        new("Tronco", "Quadril", "spine", "mixamorig:Spine"),
        new("Cabeça", "Tronco", "head", "mixamorig:Head"),
        new("BraçoE", "Tronco", "upper_arm.L", "mixamorig:LeftArm"),
        new("AntebraçoE", "BraçoE", "forearm.L", "mixamorig:LeftForeArm"),
        new("BraçoD", "Tronco", "upper_arm.R", "mixamorig:RightArm"),
        new("AntebraçoD", "BraçoD", "forearm.R", "mixamorig:RightForeArm"),
        new("CoxaE", "Quadril", "thigh.L", "mixamorig:LeftUpLeg"),
        new("CanelaE", "CoxaE", "shin.L", "mixamorig:LeftLeg"),
        new("CoxaD", "Quadril", "thigh.R", "mixamorig:RightUpLeg"),
        new("CanelaD", "CoxaD", "shin.R", "mixamorig:RightLeg"),
    ];

    /// <summary>
    /// A peça do PS1 onde cai o osso <paramref name="osso"/> (de qualquer esqueleto), ou null se o nome não diz o papel.
    /// <paramref name="juntado"/> = o osso não tem peça própria no PS1 (mão, pé, dedos do pé, ombro, pescoço) e vai junto
    /// da peça que o carrega.
    /// </summary>
    public static string? PecaDe(string osso, out bool juntado)
    {
        juntado = false;
        string? papel = Retarget.Papel(osso);
        if (papel == null) return null;
        char lado = Retarget.Lado(osso);
        string? Lado(string baseNome) => lado is 'E' or 'D' ? baseNome + lado : null;
        switch (papel)
        {
            case "quadril": return "Quadril";
            case "tronco": return "Tronco";
            case "cabeca": return "Cabeça";
            case "pescoco":
            case "ombro":
                juntado = true;
                return "Tronco";
            case "braco": return Lado("Braço");
            case "antebraco": return Lado("Antebraço");
            case "mao":
                juntado = true;
                return Lado("Antebraço");
            case "coxa": return Lado("Coxa");
            case "canela": return Lado("Canela");
            case "pe":
            case "dedos_pe":
                juntado = true;
                return Lado("Canela");
            default: return null;
        }
    }

    /// <summary>O nome do Blender da peça (ou null se não é uma das 11).</summary>
    public static string? Blender(string peca) => Pecas.FirstOrDefault(p => p.Peca == peca)?.Blender;

    /// <summary>
    /// O mapa osso → peça de um esqueleto inteiro. Em cada peça, o osso "dela" (não juntado) vence; numa corrente do mesmo
    /// papel (as vértebras), o primeiro. <paramref name="semPeca"/> = os ossos que não caem em peça nenhuma (os dedos da
    /// mão, os nomes sem papel); <paramref name="faltando"/> = as peças sem osso nenhum.
    /// </summary>
    public static Dictionary<string, string> Mapa(IEnumerable<string> ossos, out List<string> semPeca, out List<string> faltando)
    {
        var mapa = new Dictionary<string, string>();
        semPeca = [];
        var proprio = new HashSet<string>();
        foreach (string o in ossos)
        {
            if (PecaDe(o, out bool juntado) is not { } p)
            {
                semPeca.Add(o);
                continue;
            }
            mapa[o] = p;
            if (!juntado) proprio.Add(p);
        }
        faltando = [.. Pecas.Select(p => p.Peca).Where(p => !proprio.Contains(p))];
        return mapa;
    }
}
