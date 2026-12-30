namespace Ps1Engine.Core.Luz;

/// <summary>
/// A opção do projeto para a oclusão de ambiente e o rebote de cor (item 52a): desligada por padrão (o projeto antigo sai
/// igual). No PS1 fica no <c>rooms.json</c> ("oclusao"); no PS2, no <c>ps2projeto.json</c> ("oclusao").
/// </summary>
public sealed class OclusaoOpcao
{
    public bool Ligada { get; set; }
    public float Raio { get; set; } = OclusaoParametros.Padrao.Raio;
    public int Raios { get; set; } = OclusaoParametros.Padrao.Raios;
    public float Forca { get; set; } = OclusaoParametros.Padrao.Forca;
    public float Rebote { get; set; } = OclusaoParametros.Padrao.Rebote;
    /// <summary>F54 (só o PS2): a luz das lâmpadas num lightmap por objeto (2º passe no console) em vez da cor dos vértices.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LuzMapa { get; set; }

    public OclusaoParametros Parametros() => new(Raio, Raios, Forca, Rebote);
}
