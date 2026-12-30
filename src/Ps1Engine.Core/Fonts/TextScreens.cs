using Ps1Engine.Core.Video;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Fonts;

/// <summary>As telas do jogo que têm texto, para a prévia da aba Fontes e títulos.</summary>
public enum TextScreen
{
    Inicio,
    Mensagem,
    Dica,
    Legenda,
    Final,
    Abertura,
    Livre,
}

/// <summary>
/// Prévia das telas com texto nos mesmos lugares do jogo (main.c, interaction.c, cutscene.c): cada uso com o estilo
/// dele, ou a fonte da BIOS (FntOpen em 16,16: coluna c em x = 16 + 8c, linha r em y = 16 + 8r) quando o uso não tem
/// estilo. A fonte da BIOS não vem no projeto: a prévia a imita com a Press Start 2P de 8 px em cinza (só para ver o
/// lugar e o tamanho; a forma das letras da BIOS é outra).
/// </summary>
public static class TextScreens
{
    public static readonly string[] Names = ["Tela de início", "Mensagem (Interagir)", "Dica do botão", "Legenda de cena", "Tela do final", "Abertura do estúdio", "Texto livre"];

    private static readonly GameFontDef BiosLike = new() { Id = "BIOS", Source = "pacote:pressstart2p/PressStart2P-Regular.ttf", Size = 8 };
    private static readonly byte[] GameBg = [20, 24, 30];

    private static readonly Dictionary<string, FontAtlas> Cache = new(StringComparer.Ordinal);

    /// <summary>O atlas de uma fonte (guardado enquanto o arquivo e os campos não mudam). null = o arquivo não existe ou não abre.</summary>
    public static FontAtlas? Atlas(string projectDir, GameFontDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        string? path = FontAtlas.ResolveSource(projectDir, def.Source);
        if (path == null) return null;
        string key = string.Join('|', path, File.GetLastWriteTimeUtc(path).Ticks, def.Size, def.Bold, def.Smooth, def.Outline, string.Join(',', def.OutlineColor));
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out FontAtlas? a)) return a;
        }
        try
        {
            FontAtlas built = FontAtlas.Build(path, def);
            lock (Cache)
            {
                if (Cache.Count > 64) Cache.Clear();
                Cache[key] = built;
            }
            return built;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>O estilo de um uso que o jogo desenha com fonte própria (senão null: fonte da BIOS).</summary>
    public static (TextStyleDef Style, FontAtlas Atlas)? UseStyle(string projectDir, FontsFile file, TextUse use)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!file.Uses.TryGetValue(use, out string? id)) return null;
        return StyleById(projectDir, file, id);
    }

    public static (TextStyleDef Style, FontAtlas Atlas)? StyleById(string projectDir, FontsFile file, string? id)
    {
        ArgumentNullException.ThrowIfNull(file);
        TextStyleDef? st = file.Styles.Find(s => s.Id == id);
        GameFontDef? f = st == null ? null : file.Fonts.Find(x => x.Id == st.Font);
        FontAtlas? a = f == null ? null : Atlas(projectDir, f);
        return st != null && a != null ? (st, a) : null;
    }

    public static RgbFrame Render(string projectDir, TextScreen screen, FontsFile file, GameFlowDef flow, int tMs, string freeText = "", string? freeStyle = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(flow);
        var f = new RgbFrame(320, 240);
        FontAtlas? bios = Atlas(projectDir, BiosLike);
        var biosStyle = new TextStyleDef { Font = "BIOS", Color = [150, 150, 150], Align = TextAlign.Esquerda };

        void Bg(byte[] c) => f.Fill(0, 0, 320, 240, c[0], c[1], c[2]);
        // fonte da BIOS: na linha row, coluna col (ou centrada nas 36 colunas)
        void Bios(string text, int row, int col = -1)
        {
            if (bios == null) return;
            string s = GameFlowDef.ForBiosFont(text);
            if (col < 0) col = Math.Max(0, (36 - s.Length) / 2);
            bios.Draw(f, s, biosStyle, 16 + col * 8, 16 + row * 8);
        }
        // um uso com estilo, como o Text_DrawUse: x pelo alinhamento, y = topo ou o meio do bloco
        bool Use(TextUse use, IReadOnlyList<string> lines, int y, bool centerY, int t)
        {
            if (UseStyle(projectDir, file, use) is not var (st, a)) return false;
            string text = string.Join('\n', lines);
            int x = st.Align switch { TextAlign.Esquerda => 24, TextAlign.Direita => 296, _ => 160 };
            if (centerY) y -= text.Split('\n').Length * Math.Max(1, (a.LineHeight + st.LineSpacing) * st.Scale) / 2;
            a.Draw(f, text, st, x, y, t);
            return true;
        }

        switch (screen)
        {
            case TextScreen.Inicio:
            {
                Bg([0, 0, 0]);
                bool blinkOn = tMs / 500 % 2 == 0;
                if (!Use(TextUse.Titulo, [flow.Title], 16 + 8 * 8 + 4, true, tMs)) Bios(flow.Title, 8);
                var start = UseStyle(projectDir, file, TextUse.AperteStart);
                if (start is { } s && (s.Style.Effect != TextEffect.Nenhum || blinkOn)) Use(TextUse.AperteStart, [flow.PressStart], 16 + 15 * 8 + 4, true, tMs);
                else if (start == null && blinkOn) Bios(flow.PressStart, 15);
                if (!Use(TextUse.Rodape, [flow.Footer], 16 + 23 * 8 + 4, true, tMs)) Bios(flow.Footer, 23);
                break;
            }
            case TextScreen.Mensagem:
            {
                Bg(GameBg);
                // caixa preta semitransparente (B/2 + F/2 com F preto: metade do fundo)
                for (int y = 168; y < 232; y++)
                {
                    for (int x = 8; x < 312; x++)
                    {
                        int i = (y * 320 + x) * 3;
                        for (int k = 0; k < 3; k++) f.Pixels[i + k] /= 2;
                    }
                }
                string[] lines = ["VOCÊ ACHOU UMA CHAVE VELHA.", "Está enferrujada, mas serve."];
                if (!Use(TextUse.Mensagem, lines, 174, false, tMs))
                {
                    for (int i = 0; i < lines.Length; i++) Bios(lines[i], 19 + i, 1);
                }
                break;
            }
            case TextScreen.Dica:
                Bg(GameBg);
                if (!Use(TextUse.Dica, ["QUADRADO: PEGAR"], 212, true, tMs)) Bios("QUADRADO: PEGAR", 24);
                break;
            case TextScreen.Legenda:
            {
                Bg(GameBg);
                f.Fill(0, 0, 320, 28, 0, 0, 0);
                f.Fill(0, 212, 320, 240, 0, 0, 0);
                string[] lines = ["MARIA:", "Ouvi um barulho lá em cima.", "Vamos ver o que é?"];
                if (!Use(TextUse.Legenda, lines, 176, false, tMs))
                {
                    for (int i = 0; i < lines.Length; i++) Bios(lines[i], 20 + i, 1);
                }
                break;
            }
            case TextScreen.Final:
            {
                Bg([0, 0, 0]);
                List<string> ending = flow.EndingLines is { Count: > 0 } e ? e : ["FIM"];
                var spaced = new List<string>();
                foreach (string l in ending)
                {
                    if (spaced.Count > 0) spaced.Add(string.Empty);
                    spaced.Add(l);
                }
                if (!Use(TextUse.Final, spaced, 120, true, tMs))
                {
                    int top = ending.Count < 24 ? (24 - ending.Count * 2) / 2 : 0;
                    for (int i = 0; i < ending.Count; i++) Bios(ending[i], top + i * 2);
                }
                break;
            }
            case TextScreen.Abertura:
            {
                Bg([0, 0, 0]);
                List<string> lines = flow.SplashLines is { Count: > 0 } sl ? sl : ["© 2026 Seu Estúdio", "Feito com a Vektor Engine"];
                if (!Use(TextUse.Abertura, lines, 184, false, tMs))
                {
                    for (int i = 0; i < lines.Count; i++) Bios(lines[i], 21 + i);
                }
                break;
            }
            default:
            {
                Bg([0, 0, 0]);
                string text = freeText.Length > 0 ? freeText : "Ação! Çá é ã õ";
                if (StyleById(projectDir, file, freeStyle) is var (st, a))
                {
                    int x = st.Align switch { TextAlign.Esquerda => 24, TextAlign.Direita => 296, _ => 160 };
                    int h = text.Split('\n').Length * Math.Max(1, (a.LineHeight + st.LineSpacing) * st.Scale);
                    a.Draw(f, text, st, x, 120 - h / 2, tMs);
                }
                else
                {
                    string[] lines = text.Split('\n');
                    for (int i = 0; i < lines.Length; i++) Bios(lines[i], 13 - lines.Length / 2 + i);
                }
                break;
            }
        }
        return f;
    }
}
