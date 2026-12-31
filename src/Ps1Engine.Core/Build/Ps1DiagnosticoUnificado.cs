using System.Text.Json;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Build;

public enum GravidadeDiagnostico
{
    Erro,
    Aviso,
    Info,
}

public sealed record ItemDiagnosticoPs1(
    GravidadeDiagnostico Gravidade,
    string Categoria,
    string Mensagem,
    string AbaAlvo,
    string? Alvo = null);

/// <summary>
/// Varredura unificada de pré-build (somente leitura): salas, malhas, personagens, sons e VRAM num único relatório com
/// indicação de para qual aba pular para corrigir.
/// </summary>
public static class Ps1DiagnosticoUnificado
{
    public static List<ItemDiagnosticoPs1> Analisar(string projectDir)
    {
        var itens = new List<ItemDiagnosticoPs1>();
        if (string.IsNullOrWhiteSpace(projectDir) || !Directory.Exists(projectDir))
        {
            itens.Add(new(GravidadeDiagnostico.Erro, "Projeto", "Pasta do projeto não encontrada.", "registro"));
            return itens;
        }

        // 1. Mundo / Salas / Cenas / Roteiro
        var worldProblems = new List<string>();
        WorldFile? world = WorldFile.TryLoadQuiet(projectDir, worldProblems);
        foreach (string wp in worldProblems)
            itens.Add(new(GravidadeDiagnostico.Erro, "Mundo", wp, "salas"));

        try
        {
            GameFlowDef flow = GameFlowDef.Load(projectDir);
            foreach (string fp in flow.Validate(world))
                itens.Add(new(GravidadeDiagnostico.Erro, "Roteiro", fp, "salas"));
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            itens.Add(new(GravidadeDiagnostico.Erro, "Roteiro", $"game_flow.json inválido: {ex.Message}", "registro"));
        }

        if (world != null)
        {
            foreach (WorldRoomDef r in world.Rooms)
            {
                string cenaRel = string.IsNullOrWhiteSpace(r.Scene) ? WorldRoomDef.DefaultScenePath(r.Id) : r.Scene;
                string cenaPath = Path.Combine(projectDir, cenaRel.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(cenaPath))
                {
                    itens.Add(new(GravidadeDiagnostico.Erro, $"Sala {r.Id}", $"Cena da sala '{r.Name}' não encontrada ({cenaRel}).", "viewport", r.Name));
                    continue;
                }
                AnalisarCena(cenaPath, $"Sala {r.Id} ({r.Name})", 1800, itens);
            }
        }
        else
        {
            string scenesDir = Path.Combine(projectDir, "scenes");
            if (Directory.Exists(scenesDir))
            {
                foreach (string f in Directory.GetFiles(scenesDir, "*.ps1scene.json"))
                    AnalisarCena(f, Path.GetFileName(f), 1800, itens);
            }
        }

        // 2. Personagens (characters/*.ps1char.json)
        string charsDir = Path.Combine(projectDir, "characters");
        if (Directory.Exists(charsDir))
        {
            foreach (string f in Directory.GetFiles(charsDir, "*.ps1char.json"))
            {
                try
                {
                    List<SceneObject> objs = SceneFile.Load(f);
                    int tris = objs.Sum(o => o.Mesh.Triangles.Count);
                    if (tris > CharacterBuilder.MaxTriangles)
                    {
                        itens.Add(new(GravidadeDiagnostico.Erro, "Personagem",
                            $"{Path.GetFileName(f)}: {tris} triângulos (limite do PS1: {CharacterBuilder.MaxTriangles}).", "personagem", f));
                    }
                    int deg = objs.Sum(o => MeshOps.Check(o.Mesh).Degenerate);
                    if (deg > 0)
                    {
                        itens.Add(new(GravidadeDiagnostico.Aviso, "Personagem",
                            $"{Path.GetFileName(f)}: {deg} triângulo(s) degenerado(s).", "viewport", f));
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
                {
                    itens.Add(new(GravidadeDiagnostico.Erro, "Personagem", $"{Path.GetFileName(f)}: {ex.Message}", "personagem", f));
                }
            }
        }

        // 3. Texturas & VRAM (1024x512)
        try
        {
            TexturePlan plan = TexturePlan.Build(projectDir);
            foreach (string tp in plan.Problems)
                itens.Add(new(GravidadeDiagnostico.Erro, "VRAM", tp, "vram"));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            itens.Add(new(GravidadeDiagnostico.Erro, "VRAM", ex.Message, "vram"));
        }

        // 4. Sons (sounds.json)
        try
        {
            SoundsFile sounds = SoundsFile.LoadOrDefaults(projectDir);
            foreach (SoundSlot slot in GameSounds.Slots)
            {
                if (!sounds.Slots.TryGetValue(slot.Id, out SoundChoice? choice) || string.IsNullOrWhiteSpace(choice.Sample))
                    continue;
                string sample = choice.Sample;
                if (sample.StartsWith(IaEfeitos.Prefixo, StringComparison.Ordinal))
                {
                    if (IaEfeitos.Resolver(sample, projectDir) is not { } iaPath || !File.Exists(iaPath))
                        itens.Add(new(GravidadeDiagnostico.Erro, "Sons", $"Espaço '{slot.Name}': amostra '{sample}' não encontrada em {IaEfeitos.PastaPs1}/.", "sons", slot.Id));
                }
                else if (sample.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(sample))
                {
                    string full = Path.IsPathRooted(sample) ? sample : Path.Combine(projectDir, sample.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(full))
                        itens.Add(new(GravidadeDiagnostico.Aviso, "Sons", $"Espaço '{slot.Name}': arquivo '{sample}' não encontrado.", "sons", slot.Id));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            itens.Add(new(GravidadeDiagnostico.Erro, "Sons", $"sounds.json inválido: {ex.Message}", "sons"));
        }

        if (itens.Count == 0)
        {
            itens.Add(new(GravidadeDiagnostico.Info, "Preflight", "✔ Nenhum problema estrutural encontrado no projeto.", "registro"));
        }

        return [.. itens.OrderBy(i => i.Gravidade)];
    }

    private static void AnalisarCena(string cenaPath, string rotulo, int limiteTrisAviso, List<ItemDiagnosticoPs1> itens)
    {
        try
        {
            List<SceneObject> objs = SceneFile.Load(cenaPath);
            int totalTris = 0;
            int totalDeg = 0;
            foreach (SceneObject o in objs)
            {
                if (o.Hidden) continue;
                totalTris += o.Mesh.Triangles.Count;
                totalDeg += MeshOps.Check(o.Mesh).Degenerate;
            }
            if (totalTris > limiteTrisAviso)
            {
                itens.Add(new(GravidadeDiagnostico.Aviso, "Geometria",
                    $"{rotulo}: {totalTris} triângulos ativos (acima de {limiteTrisAviso} pode pesar na GTE).", "viewport", cenaPath));
            }
            if (totalDeg > 0)
            {
                itens.Add(new(GravidadeDiagnostico.Aviso, "Geometria",
                    $"{rotulo}: {totalDeg} triângulo(s) degenerado(s) (área zero).", "viewport", cenaPath));
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            itens.Add(new(GravidadeDiagnostico.Erro, "Cena", $"{rotulo}: {ex.Message}", "viewport", cenaPath));
        }
    }
}
