using System.Numerics;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// 30/10: os prefabs do projeto (prefabs/NOME.prefab.json): um grupo de objetos (a malha, a textura, a colisão, o papel no
/// jogo, os filhos) guardado uma vez e posto em qualquer cena ou sala. Grava com o mesmo formato das cenas
/// (<see cref="SceneFile"/>), com as raízes do grupo relativas à 1ª raiz; ao pôr, cada objeto ganha outro Id (os filhos
/// seguem o pai) e as raízes vão para o ponto pedido. A cópia posta é solta: mudar o prefab depois não muda as já postas.
/// As texturas vão pelo nome da biblioteca do projeto (a mesma textura em vários objetos é carregada uma vez na VRAM da
/// sala, como sempre).
/// </summary>
public static partial class Prefabs
{
    public const string Folder = "prefabs";
    public const string Extension = ".prefab.json";

    [GeneratedRegex("^[A-Za-z0-9_-]{1,32}$")]
    private static partial Regex NomeOk();

    /// <summary>O nome do arquivo a partir do nome do objeto: letras sem acento, números, _ e -, até 32.</summary>
    public static string NomeDe(string nome)
    {
        string n = new string(nome.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_').ToArray()).Trim('_');
        if (n.Length > 32) n = n[..32];
        return n.Length == 0 ? "prefab" : n;
    }

    public static string PathOf(string projectDir, string nome) => Path.Combine(projectDir, Folder, nome + Extension);

    /// <summary>Os prefabs do projeto (os nomes, em ordem).</summary>
    public static IReadOnlyList<string> List(string projectDir)
    {
        string dir = Path.Combine(projectDir, Folder);
        if (!Directory.Exists(dir)) return [];
        return [.. Directory.GetFiles(dir, "*" + Extension).Select(f => Path.GetFileName(f)[..^Extension.Length]).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Grava os objetos como o prefab NOME (os filhos de um objeto do grupo vão junto se estiverem na lista). Devolve o
    /// erro ou null. Os objetos da cena não mudam.
    /// </summary>
    public static string? Save(string projectDir, string nome, IReadOnlyList<SceneObject> objetos)
    {
        if (!NomeOk().IsMatch(nome)) return $"nome de prefab inválido: \"{nome}\" (letras, números, _ e -, até 32)";
        if (objetos.Count == 0) return "nada escolhido para o prefab";
        var ids = objetos.Select(o => o.Id).ToHashSet();
        List<SceneObject> raizes = [.. objetos.Where(o => o.ParentId is not { } p || !ids.Contains(p))];
        Vector3 pivo = raizes[0].Position;
        var copias = new List<SceneObject>();
        foreach (SceneObject o in objetos)
        {
            SceneObject c = o.CloneWithSameId();
            if (o.ParentId is not { } p || !ids.Contains(p))
            {
                c.ParentId = null; // a raiz do grupo fica solta e relativa à 1ª raiz
                c.Position = o.Position - pivo;
            }
            copias.Add(c);
        }
        SceneFile.SaveObjects(copias, PathOf(projectDir, nome));
        return null;
    }

    /// <summary>
    /// As cópias do prefab NOME com Ids novos, as raízes em volta de "em" (metros). Para pôr na cena: <see cref="SceneDocument.AddGroup"/>.
    /// </summary>
    public static List<SceneObject> Instantiate(string projectDir, string nome, Vector3 em)
    {
        List<SceneObject> lidos = SceneFile.Load(PathOf(projectDir, nome));
        var mapa = lidos.ToDictionary(o => o.Id, _ => Guid.NewGuid());
        var r = new List<SceneObject>();
        foreach (SceneObject o in lidos)
        {
            SceneObject c = o.CloneWithId(mapa[o.Id]);
            c.PrefabSource = nome;
            if (o.ParentId is { } p && mapa.TryGetValue(p, out Guid np))
            {
                c.ParentId = np;
            }
            else
            {
                c.ParentId = null;
                c.Position = o.Position + em;
            }
            r.Add(c);
        }
        return r;
    }

    /// <summary>
    /// Propaga alterações do prefab <paramref name="nome"/> para todas as cenas em <c>scenes/</c> que tenham objetos
    /// com <see cref="SceneObject.PrefabSource"/> igual, preservando posição, rotação, escala e parentesco de cada instância.
    /// </summary>
    public static (int CenasAtualizadas, int ObjetosAtualizados) PropagarParaProjeto(string projectDir, string nome)
    {
        string path = PathOf(projectDir, nome);
        if (!File.Exists(path)) return (0, 0);
        List<SceneObject> fonte = SceneFile.Load(path);
        if (fonte.Count == 0) return (0, 0);

        string scenesDir = Path.Combine(projectDir, "scenes");
        if (!Directory.Exists(scenesDir)) return (0, 0);

        int cenas = 0, objetos = 0;
        foreach (string cenaPath in Directory.GetFiles(scenesDir, "*.ps1scene.json", SearchOption.AllDirectories))
        {
            List<SceneObject> objs = SceneFile.Load(cenaPath);
            bool mudou = false;
            foreach (SceneObject o in objs)
            {
                if (!string.Equals(o.PrefabSource, nome, StringComparison.OrdinalIgnoreCase)) continue;
                SceneObject src = fonte.Count == 1
                    ? fonte[0]
                    : fonte.FirstOrDefault(f => string.Equals(f.Name, o.Name, StringComparison.OrdinalIgnoreCase)) ?? fonte[0];
                o.Mesh = src.Mesh.Clone();
                o.Texture = src.Texture;
                o.Collision = src.Collision;
                o.Surface = src.Surface;
                o.Material = src.Material;
                o.Reflexo = src.Reflexo;
                o.Mistura = src.Mistura;
                o.Decalque = src.Decalque;
                mudou = true;
                objetos++;
            }
            if (mudou)
            {
                SceneFile.SaveObjects(objs, cenaPath);
                cenas++;
            }
        }
        return (cenas, objetos);
    }
}
