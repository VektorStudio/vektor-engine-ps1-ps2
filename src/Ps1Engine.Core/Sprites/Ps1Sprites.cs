using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Sprites;

/// <summary>
/// Os sprites 2D no mundo 3D do jogo de PS1 (itens 45a, 45b e 45d): cada pasta de <c>assets/sprites/&lt;nome&gt;/</c> vira
/// uma TIM em <c>assets/textures/spr_NN.tim</c> (8 bits até 128 de lado; 4 bits no atlas de 256, que em 8 bits passaria
/// da página de textura da GPU) com a cor 0x0000 transparente, que o <see cref="Assets.AssetCdStager"/> leva para o CD e
/// põe na VRAM; e <c>src/sprites_data.c</c> com a tabela dos quadros e os sprites postos em cada sala (o "sprites" do
/// rooms.json). No jogo: projects/&lt;jogo&gt;/src/sprite3d.c.
/// </summary>
public static partial class Ps1Sprites
{
    /// <summary>Atlas no jogo (o SPR1_ATLAS_MAX do sprite3d.h).</summary>
    public const int MaxAtlas = 8;

    /// <summary>Sprites ao mesmo tempo (o SPR1_MAX): mais que isso numa sala, os de sobra não aparecem.</summary>
    public const int MaxPorSala = 32;

    /// <summary>O lado máximo do atlas em 8 bits (a página de textura da GPU tem 64 palavras = 128 texels de 8 bits).</summary>
    public const int Lado8Bits = 128;

    [GeneratedRegex("^spr_[0-9][0-9]\\.tim$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TimGerada();

    public static string Tim(int i) => $"spr_{i:00}.tim";

    public static string CdPath(int i) => $"\\ASSETS\\TEXTURES\\SPR_{i:00}.TIM;1";

    /// <summary>As pastas de atlas do projeto (as que têm algum PNG), em ordem de nome.</summary>
    public static List<string> Pastas(string projectDir)
    {
        string dir = Path.Combine(projectDir, "assets", "sprites");
        return Directory.Exists(dir)
            ? [.. Directory.GetDirectories(dir).Where(d => Directory.GetFiles(d, "*.png").Length > 0).Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>
    /// Gera as TIM e o <c>src/sprites_data.c</c>. Devolve quantos atlas entraram; o que não abre, passa do limite ou
    /// aponta para um atlas que não existe fica de fora, com o motivo.
    /// </summary>
    public static int Gerar(string projectDir, List<string> problemas)
    {
        string texDir = Path.Combine(projectDir, "assets", "textures");
        // as TIM geradas antes (só as do padrão spr_NN.tim) saem: um atlas apagado não fica ocupando a VRAM
        if (Directory.Exists(texDir))
        {
            foreach (string f in Directory.GetFiles(texDir).Where(f => TimGerada().IsMatch(Path.GetFileName(f)))) File.Delete(f);
        }
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps1Sprites.Gerar): os atlas dos sprites 2D (assets/sprites) e os sprites de cada\n");
        sb.Append(" * sala (o \"sprites\" do rooms.json). Não edite. */\n#include \"sprite3d.h\"\n\n");
        var entradas = new List<string>();
        var indice = new Dictionary<string, (int I, int Quadros)>(StringComparer.Ordinal); // Quadros = os de uma direção
        foreach (string pasta in Pastas(projectDir))
        {
            string nome = Path.GetFileName(pasta);
            if (entradas.Count >= MaxAtlas)
            {
                problemas.Add($"sprite '{nome}' ficou de fora: o jogo de PS1 aceita até {MaxAtlas} atlas.");
                continue;
            }
            SpriteAtlas atlas;
            try
            {
                atlas = SpriteAtlas.DaPasta(pasta);
            }
            catch (InvalidDataException e)
            {
                problemas.Add($"sprite '{nome}' ficou de fora: {e.Message}.");
                continue;
            }
            SpriteInfo info = SpriteInfo.Ler(pasta, problemas);
            int i = entradas.Count;
            TimBppMode bpp = atlas.Lado <= Lado8Bits ? TimBppMode.Bpp8 : TimBppMode.Bpp4;
            if (bpp == TimBppMode.Bpp4)
                problemas.Add($"sprite '{nome}': o atlas tem {atlas.Lado}x{atlas.Lado} e vai em 4 bits (16 cores) no PS1; em 8 bits ele passaria da página de textura (até {Lado8Bits} de lado).");
            Directory.CreateDirectory(texDir);
            File.WriteAllBytes(Path.Combine(texDir, Tim(i)), TimTextureCompiler.Compile(atlas.Lado, atlas.Lado, atlas.Pixels, bpp));
            sb.Append(ci, $"static const uint16_t s_spr{i}_ret[{atlas.Quadros.Count * 4}] = {{");
            sb.Append(string.Join(",", atlas.Quadros.Select(q => string.Create(ci, $"{q.X},{q.Y},{q.Largura},{q.Altura}"))));
            sb.Append("};\n");
            int fps = atlas.Quadros.Count > 1 ? info.Fps : 0;
            string modo = info.Modo == "esferico" ? "SPR1_ESFERICO" : "SPR1_CILINDRICO";
            int direcoes = info.Direcoes;
            if (direcoes > 1 && atlas.Quadros.Count % direcoes != 0)
            {
                problemas.Add($"sprite '{nome}': {atlas.Quadros.Count} quadros não se dividem em {direcoes} direções; vai sem direções.");
                direcoes = 1;
            }
            if (direcoes > 1) fps = atlas.Quadros.Count / direcoes > 1 ? info.Fps : 0;
            entradas.Add(string.Create(ci,
                $"    {{ \"{CText.Literal(nome)}\", \"{CdPath(i).Replace("\\", "\\\\", StringComparison.Ordinal)}\", {atlas.Quadros.Count}, s_spr{i}_ret, {WorldBuilder.ToUnits(info.Altura)}, {fps}, {modo}, {direcoes} }},"));
            indice[nome] = (i, atlas.Quadros.Count / direcoes);
        }
        if (entradas.Count > 0) sb.Append('\n');
        sb.Append(ci, $"const SpriteAtlasDef g_SpriteAtlas[{Math.Max(1, entradas.Count)}] = {{\n");
        sb.Append(entradas.Count == 0 ? "    { \"\", \"\", 0, 0, 0, 0, 0, 1 },\n" : string.Join("\n", entradas) + "\n");
        sb.Append(ci, $"}};\nconst uint32_t g_SpriteAtlasCount = {entradas.Count};\n\n");

        var postos = new List<string>();
        WorldFile? mundo = WorldFile.TryLoadQuiet(projectDir, problemas);
        foreach (WorldRoomDef sala in mundo?.Rooms ?? [])
        {
            int naSala = 0;
            foreach (WorldSpriteDef s in sala.Sprites)
            {
                if (!indice.TryGetValue(s.Atlas, out var a))
                {
                    problemas.Add($"sala {sala.Id}: o sprite usa o atlas '{s.Atlas}', que não existe em assets/sprites (ou ficou de fora); não entra.");
                    continue;
                }
                if (s.Pos.Length != 3)
                {
                    problemas.Add($"sala {sala.Id}: o sprite '{s.Atlas}' precisa de 3 valores em pos; não entra.");
                    continue;
                }
                if (++naSala > MaxPorSala)
                {
                    problemas.Add($"sala {sala.Id}: mais de {MaxPorSala} sprites; os de sobra não aparecem no PS1.");
                    continue;
                }
                int quadro = Math.Clamp(s.Quadro, 0, a.Quadros - 1);
                int fps = s.Fps < 0 ? 255 : Math.Clamp(s.Fps, 0, 60);
                postos.Add(string.Create(ci,
                    $"    {{ {sala.Id}, {a.I}, {quadro}, {WorldBuilder.ToUnits(s.Pos[0])}, {WorldBuilder.ToUnits(s.Pos[1])}, {WorldBuilder.ToUnits(s.Pos[2])}, {(s.Altura > 0 ? WorldBuilder.ToUnits(s.Altura) : 0)}, {fps}, {Graus(s.Frente)} }},"));
            }
        }
        sb.Append(ci, $"const SpritePosto g_SpritePostos[{Math.Max(1, postos.Count)}] = {{\n");
        sb.Append(postos.Count == 0 ? "    { 0, 0, 0, 0, 0, 0, 0, 0, 0 },\n" : string.Join("\n", postos) + "\n");
        sb.Append(ci, $"}};\nconst uint32_t g_SpritePostosCount = {postos.Count};\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "sprites_data.c"), sb.ToString());
        return entradas.Count;
    }

    /// <summary>A frente em graus inteiros de 0 a 359 (o C guarda em 16 bits).</summary>
    private static int Graus(float g) => float.IsFinite(g) ? (((int)MathF.Round(g) % 360) + 360) % 360 : 0;
}
