using System.Globalization;
using System.Text;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Os sprites 2D no mundo 3D do jogo de PS2 (itens 45a e 45d): cada pasta de <c>assets/sprites/&lt;nome&gt;/</c> (os quadros
/// em PNG e o <c>sprite.json</c> opcional) vira um atlas de 8 bits em <c>src/sprites_ia.c</c>: os índices, a paleta de 256
/// cores na ordem CSM1 do GS (a cor 0 com o alfa 0, as outras com 0x80) e a tabela dos quadros. No jogo:
/// <c>ps2.sprite("nome", x, y, z)</c> (engines/ps2/modelo3d/src/sprite3d.c).
/// </summary>
public static class Ps2Sprites
{
    /// <summary>Atlas no jogo (o SPR_ATLAS_MAX do sprite3d.h).</summary>
    public const int MaxAtlas = 8;

    /// <summary>As pastas de atlas do projeto (em ordem de nome).</summary>
    public static List<string> Pastas(string projectDir)
    {
        string dir = Path.Combine(projectDir, "assets", "sprites");
        return Directory.Exists(dir)
            ? [.. Directory.GetDirectories(dir).Where(d => Directory.GetFiles(d, "*.png").Length > 0).Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>A paleta do atlas para o GS: 256 cores R | G&lt;&lt;8 | B&lt;&lt;16 | A&lt;&lt;24, na ordem CSM1; a 0 transparente.</summary>
    public static uint[] Clut(IReadOnlyList<Assets.Textures.RgbaColor> paleta)
    {
        var clut = new uint[256];
        for (int i = 1; i < paleta.Count && i < 256; i++)
            clut[Ps2Projeto.PosicaoClut(i)] = paleta[i].R | ((uint)paleta[i].G << 8) | ((uint)paleta[i].B << 16) | (0x80u << 24);
        return clut;
    }

    /// <summary>Gera <c>src/sprites_ia.c</c>. Devolve quantos atlas entraram (o que não abre ou passa do limite fica de fora, com o motivo).</summary>
    public static int Gerar(string projectDir, List<string> problemas)
    {
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Sprites.Gerar): os atlas dos sprites 2D (assets/sprites). Não edite. */\n");
        sb.Append("#include \"sprite3d.h\"\n\n");
        var entradas = new List<string>();
        foreach (string pasta in Pastas(projectDir))
        {
            string nome = Path.GetFileName(pasta);
            if (entradas.Count >= MaxAtlas)
            {
                problemas.Add($"sprite '{nome}' ficou de fora: o jogo aceita até {MaxAtlas} atlas.");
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
            var (idx, pal) = atlas.Indexar(256);
            uint[] clut = Clut(pal);
            int i = entradas.Count;
            sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_spr{i}_tex[{idx.Length}] __attribute__((aligned(16))) = {{");
            sb.Append(string.Join(",", idx.Select(b => b.ToString(CultureInfo.InvariantCulture))));
            sb.Append("};\n");
            sb.Append(CultureInfo.InvariantCulture, $"static const unsigned int s_spr{i}_clut[256] __attribute__((aligned(16))) = {{");
            sb.Append(string.Join(",", clut.Select(c => "0x" + c.ToString("X8", CultureInfo.InvariantCulture))));
            sb.Append("};\n");
            sb.Append(CultureInfo.InvariantCulture, $"static const unsigned short s_spr{i}_ret[{atlas.Quadros.Count * 4}] = {{");
            sb.Append(string.Join(",", atlas.Quadros.Select(q => string.Create(CultureInfo.InvariantCulture, $"{q.X},{q.Y},{q.Largura},{q.Altura}"))));
            sb.Append("};\n");
            int fps = atlas.Quadros.Count > 1 ? info.Fps : 0;
            string modo = info.Modo == "esferico" ? "SPR_ESFERICO" : "SPR_CILINDRICO";
            int direcoes = info.Direcoes;
            if (direcoes > 1 && atlas.Quadros.Count % direcoes != 0)
            {
                problemas.Add($"sprite '{nome}': {atlas.Quadros.Count} quadros não se dividem em {direcoes} direções; vai sem direções.");
                direcoes = 1;
            }
            if (direcoes > 1) fps = atlas.Quadros.Count / direcoes > 1 ? info.Fps : 0;
            entradas.Add(string.Create(CultureInfo.InvariantCulture,
                $"    {{ \"{Ps2Projeto.CUtf8(nome)}\", {atlas.Lado}, s_spr{i}_tex, s_spr{i}_clut, {atlas.Quadros.Count}, s_spr{i}_ret, {info.Altura.ToString("0.0###", CultureInfo.InvariantCulture)}f, {fps}, {modo}, {direcoes} }},"));
        }
        if (entradas.Count > 0) sb.Append('\n');
        sb.Append(CultureInfo.InvariantCulture, $"const Ps2SpriteIa g_SpritesIa[{Math.Max(1, entradas.Count)}] = {{\n");
        sb.Append(entradas.Count == 0 ? "    { \"\", 0, 0, 0, 0, 0, 0.0f, 0, 0, 1 },\n" : string.Join("\n", entradas) + "\n");
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_SpritesIaCount = {entradas.Count};\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "sprites_ia.c"), sb.ToString());
        return entradas.Count;
    }
}
