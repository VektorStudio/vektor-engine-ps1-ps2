using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Sprites;
using Ps1Engine.Core.Textures;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// A folhagem no PS1 (item 8 das ferramentas estilo Blender, 04/11/2026): o menu ➕ Adicionar do Viewport abre o
/// <see cref="FolhagemWindow"/>; o Pôr na cena põe a malha dos cartões cruzados como cenário no chão, embaixo do alvo da
/// câmera (entra no TMD da sala, o jogador passa por ela), e uns poucos tufos como sprites da sala, que olham sempre para a
/// câmera (os sprites do rooms.json, até 32 por sala).
/// </summary>
public partial class MainWindow
{
    /// <summary>A janela da folhagem com as texturas da biblioteca e os atlas de sprite do projeto (o nome da pasta, como no rooms.json).</summary>
    internal FolhagemWindow AbrirFolhagem()
    {
        _textureLibrary = TextureLibrary.Scan(ProjectContext.ProjectDir);
        _texturePlan = null;
        return new FolhagemWindow(ps2: false, _textureLibrary, Ps1Sprites.Pastas(ProjectContext.ProjectDir).Select(p => Path.GetFileName(p)), (o, t, virados, atlas) => PorFolhagem(o, t, virados, atlas, out _));
    }

    /// <summary>
    /// Põe a folhagem na cena: a malha como cenário atravessável (com a textura, se houver) e os sprites virados na sala
    /// aberta. Devolve null (deu certo) ou o erro; <paramref name="objeto"/> = o objeto posto.
    /// </summary>
    internal string? PorFolhagem(FolhagemOpcoes o, TextureEntry? textura, int virados, string? atlas, out SceneObject? objeto)
    {
        objeto = null;
        if (o.Tufos <= 0) return "nenhum tufo.";
        RoomGraphNode? sala = ViewportRoom;
        if (virados > 0)
        {
            if (sala == null) return "os sprites virados vão para uma sala: abra a sala no Viewport (ou ponha 0 sprites).";
            if (string.IsNullOrEmpty(atlas)) return "escolha o atlas dos sprites virados (aba 🎭 Sprites), ou ponha 0 sprites.";
            int cabem = Ps1Sprites.MaxPorSala - sala.Sprites.Count;
            if (Math.Min(virados, o.Tufos) > cabem) return $"a sala já tem {sala.Sprites.Count} de {Ps1Sprites.MaxPorSala} sprites: cabem só mais {Math.Max(0, cabem)}.";
        }
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        var pe = new Vector3(at.X, 0, at.Z);
        SceneObject so = Scene.Add(Folhagem.Gerar(o), "Folhagem", pe, ObjectKind.Scenery);
        so.Collision = CollisionMode.Atravessavel;
        if (textura != null) Scene.SetTexture([so.Id], new ObjectTexture(textura.Name), "Textura da folhagem");
        int postos = 0;
        if (virados > 0 && sala != null && atlas != null)
        {
            foreach (TufoFolhagem t in Folhagem.Virados(o, virados))
            {
                sala.Sprites.Add(new WorldSpriteDef { Atlas = atlas, Pos = [pe.X + t.Pe.X, 0, pe.Z + t.Pe.Z], Altura = t.Altura });
                postos++;
            }
            SaveRoomGraphsCache();
            WriteWorldFile();
        }
        Scene.SelectOnly(so.Id);
        RefreshTexturePanel();
        UpdateStatus($"🌿 Folhagem: {so.Mesh.Triangles.Count} triângulos no cenário" + (postos > 0 ? $" e {postos} sprites virados na sala {sala!.Id}" : "") + (textura == null ? " (sem textura: escolha uma no painel Textura)." : "."));
        Viewport3D?.InvalidateVisual();
        objeto = so;
        return null;
    }
}
