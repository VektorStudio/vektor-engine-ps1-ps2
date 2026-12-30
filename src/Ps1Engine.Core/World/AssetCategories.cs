using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.World;

/// <summary>Categoria de um modelo do jogo, para o limite de triângulos.</summary>
public enum AssetCategory
{
    Jogador,
    Inimigo,
    Personagem,
    Cenario,
    Objeto,
}

/// <summary>
/// Limite de triângulos por categoria de modelo, tirado do custo <b>medido neste motor</b> no emulador
/// (<see cref="Ps1Budget"/>): um personagem custa ~0,2 linha do quadro por triângulo do modelo inteiro e o cenário
/// ~0,56 por triângulo na tela. Com estes limites um personagem fica em até ~60 das 263 linhas do quadro e um objeto do
/// cenário, inteiro na tela, em ~80. Não são os números de outro jogo (o "3.000 triângulos por quadro" do Silent Hill
/// vale para o código em assembly da Konami; este motor mede o próprio custo). O total do quadro é a regra
/// "Processador". Acima do limite é aviso; acima do dobro, excesso.
/// </summary>
public static class AssetCategories
{
    public static int Limit(AssetCategory c) => c switch
    {
        AssetCategory.Jogador or AssetCategory.Inimigo or AssetCategory.Personagem => 300,
        AssetCategory.Cenario => 300,
        _ => 120,
    };

    public static string Name(AssetCategory c) => c switch
    {
        AssetCategory.Jogador => "jogador",
        AssetCategory.Inimigo => "inimigo",
        AssetCategory.Personagem => "personagem",
        AssetCategory.Cenario => "objeto do cenário",
        _ => "objeto solto (entidade, coletável)",
    };

    public static BudgetLevel Level(AssetCategory c, int triangles) =>
        triangles > 2 * Limit(c) ? BudgetLevel.Excesso : triangles > Limit(c) ? BudgetLevel.Aviso : BudgetLevel.Ok;

    /// <summary>A categoria de um objeto da cena (personagem pelo papel; senão pelo tipo do objeto).</summary>
    public static AssetCategory Of(SceneObject o) => o.Profile?.Role switch
    {
        CharacterRole.Jogador => AssetCategory.Jogador,
        CharacterRole.Inimigo => AssetCategory.Inimigo,
        CharacterRole.Neutro when o.Clips != null => AssetCategory.Personagem,
        _ => o.Kind == ObjectKind.Entity ? AssetCategory.Objeto : AssetCategory.Cenario,
    };

    /// <summary>Os modelos da cena por categoria: cada personagem com todas as peças, e cada objeto avulso.</summary>
    public static List<(string Name, AssetCategory Category, int Triangles)> FromScene(SceneDocument doc)
    {
        var list = new List<(string, AssetCategory, int)>();
        var parts = new HashSet<Guid>();
        foreach (SceneObject ch in doc.Objects.Where(o => o.Clips != null && !o.Hidden))
        {
            List<SceneObject> rig = CharacterRig.Parts(doc, ch);
            foreach (SceneObject p in rig) parts.Add(p.Id);
            list.Add((ch.Name, Of(ch), rig.Sum(p => p.Hidden ? 0 : p.Mesh.Triangles.Count)));
        }
        foreach (SceneObject o in doc.Objects.Where(o => !o.Hidden && !parts.Contains(o.Id) && o.Kind is ObjectKind.Scenery or ObjectKind.Entity))
        {
            list.Add((o.Name, Of(o), o.Mesh.Triangles.Count));
        }
        return list;
    }

    /// <summary>Aviso para um modelo importado (null = dentro do limite).</summary>
    public static string? ImportWarning(string name, AssetCategory c, int triangles) => Level(c, triangles) == BudgetLevel.Ok ? null
        : $"'{name}' tem {triangles} triângulos: o limite de {Name(c)} neste motor é {Limit(c)} (cada triângulo a mais custa processador do PS1). Simplifique o modelo.";
}
