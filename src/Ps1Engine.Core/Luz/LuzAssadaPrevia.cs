using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Luz;

/// <summary>
/// A5 (26/10): a luz assada da prévia do Studio. A mesma conta do build (<see cref="LuzAssada.Assar"/>), feita sobre os
/// triângulos da cena aberta (o cenário, sem os decalques e sem a subdivisão do build), guardada por canto (a posição e
/// a normal). O viewport, na Prévia PS1, pinta cada canto do cenário com ela, como o console vai pintar. É aproximada:
/// o jogo corta as paredes nas repetições da textura e onde a luz muda depressa (A3), então o degradê lá é mais fino.
/// </summary>
public sealed class LuzAssadaPrevia
{
    private readonly Dictionary<(Vector3, Vector3), Vector3> _cantos = [];

    public LuzAssada.Resultado Resultado { get; }

    private static (Vector3, Vector3) Chave(Vector3 p, Vector3 n) =>
        (new Vector3(MathF.Round(p.X * 1000f), MathF.Round(p.Y * 1000f), MathF.Round(p.Z * 1000f)),
         new Vector3(MathF.Round(n.X * 100f), MathF.Round(n.Y * 100f), MathF.Round(n.Z * 100f)));

    /// <summary>
    /// Calcula a luz dos triângulos do cenário. <paramref name="corDaTextura"/>: a cor média (0..1) da textura de um
    /// objeto pelo nome (null = a textura não está na biblioteca: o cinza do meio).
    /// </summary>
    public LuzAssadaPrevia(IEnumerable<SceneMesh> cenario, Func<Textures.ObjectTexture, Vector3?> corDaTextura, WorldLightDef luz, LuzAssadaParametros par)
    {
        var faces = new List<LuzAssada.Face>();
        foreach (SceneMesh m in cenario)
        {
            if (m.Decalque > 0) continue;
            Vector3? texCor = m.Texture is { } ot ? corDaTextura(ot) ?? new Vector3(0.5f) : null;
            foreach (MeshTriangle t in m.Triangles)
            {
                Vector3 a = m.Positions[t.I0], b = m.Positions[t.I1], c = m.Positions[t.I2];
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.LengthSquared() < 1e-12f) continue;
                faces.Add(new LuzAssada.Face(a, b, c, Vector3.Normalize(n), texCor ?? new Vector3(t.R / 255f, t.G / 255f, t.B / 255f)));
            }
        }
        Resultado = LuzAssada.Assar(faces, luz, [.. (luz.Points ?? []).Select(p => !p.Ligavel)], par);
        for (int i = 0; i < faces.Count; i++)
        {
            LuzAssada.Face f = faces[i];
            _cantos[Chave(f.A, f.N)] = Resultado.Cantos[i * 3];
            _cantos[Chave(f.B, f.N)] = Resultado.Cantos[i * 3 + 1];
            _cantos[Chave(f.C, f.N)] = Resultado.Cantos[i * 3 + 2];
        }
    }

    public int Cantos => _cantos.Count;

    /// <summary>A luz (vezes a cor de base) no canto p com a normal n (unitária), ou null se o canto não é do cenário calculado.</summary>
    public Vector3? Luz(Vector3 p, Vector3 n) => _cantos.TryGetValue(Chave(p, n), out Vector3 v) ? v : null;

    /// <summary>A cor do canto como o console pinta: a cor de base · luz · 128 / 128, até 255 por canal.</summary>
    public static (byte R, byte G, byte B) Pintar(byte r, byte g, byte b, Vector3 luz)
    {
        static byte C(byte c, float l) => (byte)Math.Min(255, c * LuzAssada.Byte(l) >> 7);
        return (C(r, luz.X), C(g, luz.Y), C(b, luz.Z));
    }
}
