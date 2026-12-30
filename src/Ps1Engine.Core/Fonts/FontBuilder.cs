using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Fonts;

public sealed record FontBuildResult(List<string> Problems, List<string> Log, Dictionary<string, FontAtlas> Atlases)
{
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Gera as fontes do projeto: assets/fonts/&lt;id&gt;.tim (atlas de 4 bits; o AssetCdStager põe na VRAM depois das
/// texturas) e include/font_data.h + src/font_data.c (letras, estilos, usos e a conferência do autoteste FONTTEST).
/// </summary>
public static class FontBuilder
{
    public static FontBuildResult Build(string projectDir)
    {
        var problems = new List<string>();
        var log = new List<string>();
        var atlases = new Dictionary<string, FontAtlas>(StringComparer.Ordinal);
        FontsFile file;
        try
        {
            file = FontsFile.Load(projectDir);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new FontBuildResult([$"fonts.json inválido: {ex.Message}"], log, atlases);
        }
        problems.AddRange(file.Validate().Select(p => "Fontes: " + p + "."));
        if (problems.Count > 0) return new FontBuildResult(problems, log, atlases);
        string dir = Path.Combine(projectDir, "assets", "fonts");
        Directory.CreateDirectory(dir);
        foreach (GameFontDef f in file.Fonts)
        {
            string? src = FontAtlas.ResolveSource(projectDir, f.Source);
            if (src == null)
            {
                problems.Add($"Fontes: '{f.Id}': o arquivo '{f.Source}' não existe.");
                continue;
            }
            try
            {
                FontAtlas a = FontAtlas.Build(src, f);
                atlases[f.Id] = a;
                string tim = Path.Combine(dir, f.Id.ToLowerInvariant() + ".tim");
                byte[] data = a.ToTim();
                if (!File.Exists(tim) || !File.ReadAllBytes(tim).AsSpan().SequenceEqual(data)) File.WriteAllBytes(tim, data);
                log.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Fonte {f.Id}: {Path.GetFileName(src)} {f.Size} px, {a.Glyphs.Count} letras, atlas {a.Width}x{a.Height} ({a.Width * a.Height / 2 / 1024.0:0.0} KB de VRAM)."));
            }
            catch (InvalidDataException ex)
            {
                problems.Add($"Fontes: '{f.Id}': {ex.Message}.");
            }
        }
        // .tim de fontes apagadas saem (senão iriam para o CD)
        foreach (string t in Directory.GetFiles(dir, "*.tim"))
        {
            if (file.Fonts.All(f => !string.Equals(f.Id, Path.GetFileNameWithoutExtension(t), StringComparison.OrdinalIgnoreCase))) File.Delete(t);
        }
        if (problems.Count == 0) WriteCode(projectDir, file, atlases);
        return new FontBuildResult(problems, log, atlases);
    }

    public const string Header = """
/* Gerado pelo PS1 Engine Studio (FontBuilder) a partir do fonts.json. Não edite à mão. */
#ifndef FONT_DATA_H
#define FONT_DATA_H

#include <stdint.h>

/* Letra no atlas (4 bits): posição e tamanho no atlas, deslocamento até a linha de base e o avanço (pixels). */
typedef struct { uint16_t code; uint8_t u, v, w, h; int8_t xoff, yoff; uint8_t adv, pad; } FontGlyph;

typedef struct {
    const char *id;
    const char *cd_path;        /* \ASSETS\FONTS\<ID>.TIM;1 */
    uint8_t line_h, ascent;
    uint16_t glyph_count;       /* em ordem de código (busca binária) */
    const FontGlyph *glyphs;
} GameFont;

#define TEXT_ALIGN_LEFT   0
#define TEXT_ALIGN_CENTER 1
#define TEXT_ALIGN_RIGHT  2
#define TEXT_FX_NONE      0
#define TEXT_FX_FADE      1
#define TEXT_FX_TYPE      2
#define TEXT_FX_BLINK     3
#define TEXT_FX_SLIDE     4
#define TEXT_FX_SHAKE     5
#define TEXT_FX_WAVE      6
#define TEXT_FONT_BIOS    255

typedef struct {
    uint8_t font;               /* índice em g_Fonts, ou TEXT_FONT_BIOS */
    uint8_t align, scale, effect;
    uint8_t r, g, b, r2, g2, b2; /* cor (em cima) e cor de baixo do degradê */
    uint8_t gradient, shadow, sr, sg, sb;
    int8_t letter, line;        /* espaço extra entre letras e linhas */
    uint8_t pad;
    uint16_t speed;             /* letras/s (máquina de escrever) ou ms (aparecer, piscar, deslizar) */
} TextStyle;

/* Usos (TextUse do Studio): o estilo de cada um, ou -1 = a fonte da BIOS (como antes) */
#define TEXT_USE_TITLE    0
#define TEXT_USE_START    1
#define TEXT_USE_FOOTER   2
#define TEXT_USE_MESSAGE  3
#define TEXT_USE_PROMPT   4
#define TEXT_USE_SUBTITLE 5
#define TEXT_USE_ENDING   6
#define TEXT_USE_SPLASH   7
#define TEXT_USE_COUNT    8

extern const GameFont g_Fonts[];
extern const uint32_t g_FontCount;
extern const TextStyle g_TextStyles[];
extern const uint32_t g_TextStyleCount;
extern const int8_t g_TextUse[TEXT_USE_COUNT];

/* Conferência do autoteste FONTTEST: um texto num estilo (desenhado em 40,40 num fundo preto), a largura que o
 * Studio mede, a cor (0..255) de um pixel do meio de uma letra (x, y a partir do ponto de desenho) e, no retângulo
 * box_w x box_h a partir do ponto de desenho, quantos pixels acendem e a soma das cores de 15 bits deles.
 * style = -1: sem fonte. */
typedef struct {
    int32_t style; const char *text; int32_t width; int32_t px, py; uint8_t rgb[3]; uint8_t pad;
    int32_t box_w, box_h; uint32_t lit, sum;
} FontCheck;
extern const FontCheck g_FontCheck;

#endif

""";

    private static void WriteCode(string projectDir, FontsFile file, Dictionary<string, FontAtlas> atlases)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("/* Gerado pelo PS1 Engine Studio (FontBuilder) a partir do fonts.json. Não edite à mão. */\n#include \"font_data.h\"\n\n");
        for (int i = 0; i < file.Fonts.Count; i++)
        {
            FontAtlas a = atlases[file.Fonts[i].Id];
            sb.Append(ci, $"static const FontGlyph s_f{i}_glyphs[{a.Glyphs.Count}] = {{\n");
            foreach (FontGlyph g in a.Glyphs) sb.Append(ci, $"    {{ {g.Code}, {g.U}, {g.V}, {g.W}, {g.H}, {g.XOff}, {g.YOff}, {g.Advance}, 0 }},\n");
            sb.Append("};\n");
        }
        sb.Append(ci, $"const GameFont g_Fonts[{Math.Max(1, file.Fonts.Count)}] = {{\n");
        for (int i = 0; i < file.Fonts.Count; i++)
        {
            GameFontDef f = file.Fonts[i];
            FontAtlas a = atlases[f.Id];
            sb.Append(ci, $"    {{ \"{f.Id}\", \"\\\\ASSETS\\\\FONTS\\\\{f.Id}.TIM;1\", {a.LineHeight}, {a.Ascent}, {a.Glyphs.Count}, s_f{i}_glyphs }},\n");
        }
        if (file.Fonts.Count == 0) sb.Append("    { \"\", \"\", 8, 8, 0, 0 },\n");
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_FontCount = {file.Fonts.Count};\n\n");
        sb.Append(ci, $"const TextStyle g_TextStyles[{Math.Max(1, file.Styles.Count)}] = {{\n");
        foreach (TextStyleDef s in file.Styles)
        {
            int font = s.Font == "BIOS" ? 255 : file.Fonts.FindIndex(f => f.Id == s.Font);
            sb.Append(ci, $"    {{ {font}, {(int)s.Align}, {s.Scale}, {(int)s.Effect}, {s.Color[0]}, {s.Color[1]}, {s.Color[2]}, {s.Color2[0]}, {s.Color2[1]}, {s.Color2[2]}, ");
            sb.Append(ci, $"{(s.Gradient ? 1 : 0)}, {(s.Shadow ? 1 : 0)}, {s.ShadowColor[0]}, {s.ShadowColor[1]}, {s.ShadowColor[2]}, {s.LetterSpacing}, {s.LineSpacing}, 0, {s.Speed} }}, /* {s.Id} */\n");
        }
        if (file.Styles.Count == 0) sb.Append("    { 255, 0, 1, 0, 255, 255, 255, 255, 255, 255, 0, 0, 0, 0, 0, 0, 0, 0, 0 },\n");
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_TextStyleCount = {file.Styles.Count};\n");
        var uses = Enumerable.Range(0, 8).Select(u => file.Uses.TryGetValue((TextUse)u, out string? id) ? file.Styles.FindIndex(s => s.Id == id) : -1);
        sb.Append(ci, $"const int8_t g_TextUse[TEXT_USE_COUNT] = {{ {string.Join(", ", uses)} }};\n\n");
        // conferência: o 1º estilo com fonte própria e sem degradê nem efeito, num texto com acento
        int check = file.Styles.FindIndex(s => s.Font != "BIOS" && !s.Gradient && s.Effect == TextEffect.Nenhum && atlases.ContainsKey(s.Font));
        if (check >= 0)
        {
            TextStyleDef st = file.Styles[check].Clone();
            st.Shadow = false;
            st.Align = TextAlign.Esquerda;
            FontAtlas a = atlases[st.Font];
            const string text = "Ação";
            int width = a.LineWidth(FontAtlas.Codes(text), st);
            // um pixel do meio da 1ª letra com preenchimento cheio (índice 15 ou o maior que houver)
            FontGlyph g = a.Find('A')!.Value;
            int best = -1, bx = 0, by = 0;
            for (int y = 0; y < g.H; y++)
            {
                for (int x = 0; x < g.W; x++)
                {
                    int idx = a.Pixels[(g.V + y) * a.Width + g.U + x];
                    if (idx > best)
                    {
                        (best, bx, by) = (idx, x, y);
                    }
                }
            }
            int px = g.XOff * st.Scale + bx * st.Scale, py = (a.Ascent + g.YOff) * st.Scale + by * st.Scale;
            var frame = new Video.RgbFrame(320, 240);
            a.Draw(frame, text, st, 40, 40);
            int pi = ((40 + py) * 320 + 40 + px) * 3;
            // o texto todo: pixels acesos e a soma das cores de 15 bits (o jogo lê a tela de volta e compara)
            int boxW = Math.Min(320 - 40, width + 16), boxH = Math.Min(240 - 40, (a.LineHeight + 4) * st.Scale);
            uint lit = 0, sum = 0;
            for (int y = 0; y < boxH; y++)
            {
                for (int x = 0; x < boxW; x++)
                {
                    int i = ((40 + y) * 320 + 40 + x) * 3;
                    int r5 = (frame.Pixels[i] * 31 + 127) / 255, g5 = (frame.Pixels[i + 1] * 31 + 127) / 255, b5 = (frame.Pixels[i + 2] * 31 + 127) / 255;
                    int c15 = r5 | (g5 << 5) | (b5 << 10);
                    if (c15 == 0) continue;
                    lit++;
                    sum += (uint)c15;
                }
            }
            sb.Append(ci, $"const FontCheck g_FontCheck = {{ {check}, \"{FontAtlas.CString(text)}\", {width}, {px}, {py}, {{ {frame.Pixels[pi]}, {frame.Pixels[pi + 1]}, {frame.Pixels[pi + 2]} }}, 0, {boxW}, {boxH}, {lit}u, {sum}u }};\n");
        }
        else
        {
            sb.Append("const FontCheck g_FontCheck = { -1, \"\", 0, 0, 0, { 0, 0, 0 }, 0, 0, 0, 0u, 0u };\n");
        }
        void Write(string rel, string text)
        {
            string p = Path.Combine(projectDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            if (!File.Exists(p) || File.ReadAllText(p) != text) File.WriteAllText(p, text);
        }
        Write(Path.Combine("include", "font_data.h"), Header.Replace("\r\n", "\n", StringComparison.Ordinal));
        Write(Path.Combine("src", "font_data.c"), sb.ToString());
    }
}
