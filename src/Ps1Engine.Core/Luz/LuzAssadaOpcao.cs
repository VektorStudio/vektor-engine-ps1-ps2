namespace Ps1Engine.Core.Luz;

/// <summary>
/// A opção do projeto para a luz assada (A1, 26/10): desligada por padrão (o projeto antigo sai igual). Fica no
/// <c>rooms.json</c> ("luzAssada"). Ligada, cada sala sai com a luz pronta do cenário (sombras e rebatimento) no fim do
/// TMD, no lugar da oclusão de ambiente (que a luz assada já inclui).
/// </summary>
public sealed class LuzAssadaOpcao
{
    public bool Ligada { get; set; }
    public int Raios { get; set; } = LuzAssadaParametros.Padrao.Raios;
    public int Rebatimentos { get; set; } = LuzAssadaParametros.Padrao.Rebatimentos;
    public float Alcance { get; set; } = LuzAssadaParametros.Padrao.Alcance;
    public float RaioOclusao { get; set; } = LuzAssadaParametros.Padrao.RaioOclusao;
    public float ForcaOclusao { get; set; } = LuzAssadaParametros.Padrao.ForcaOclusao;
    public float ForcaRebote { get; set; } = LuzAssadaParametros.Padrao.ForcaRebote;

    /// <summary>
    /// A3: divide os triângulos onde a luz muda depressa (a borda da sombra, o halo da lâmpada): a luz por vértice só
    /// desenha a sombra onde há vértice. Ligado por padrão com a luz assada.
    /// </summary>
    public bool Subdividir { get; set; } = true;
    /// <summary>A3: a diferença de luz (vezes a cor de base) que pede um corte: 0,10 ≈ 13 de 128.</summary>
    public float Tolerancia { get; set; } = 0.10f;
    /// <summary>A3: a aresta mais curta que ainda pode ser cortada (metros).</summary>
    public float ArestaMin { get; set; } = 0.25f;
    /// <summary>A3: quantas vezes seguidas a mesma região pode ser cortada.</summary>
    public int Niveis { get; set; } = 2;
    /// <summary>A3: o teto de triângulos a mais por sala, em % dos triângulos do cenário (o custo de CPU do PS1).</summary>
    public int ExtraMax { get; set; } = 20;

    public LuzAssadaParametros Parametros() => new(Raios, Rebatimentos, Alcance, RaioOclusao, ForcaOclusao, ForcaRebote);
}
