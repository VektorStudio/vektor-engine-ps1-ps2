using Ps1Engine.Core.Input;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Capas;

/// <summary>Uma linha da página de comandos do manual: a ação e os botões.</summary>
public sealed record LinhaComando(string Acao, string Botoes);

/// <summary>
/// A página de comandos do manual (item 48b) e as áreas reservadas da capa (item 48a). Os comandos vêm do projeto: no PS1,
/// do <c>controls.json</c> (o mesmo mapa que o jogo usa); no PS2, do <c>"comandos"</c> do <c>ps2projeto.json</c> (os do
/// jogo, que o script define), depois dos da engine (andar, pular, girar a câmera e pausar).
/// </summary>
public static class CapaComandos
{
    /// <summary>Os comandos fixos da engine de PS2 (o texto de ajuda do modelo3d e a pausa do pausa.c).</summary>
    public static readonly IReadOnlyList<LinhaComando> EnginePs2 =
    [
        new("Andar", "Direcional"),
        new("Pular", "✕ Xis"),
        new("Girar a câmera", "L1 / R1"),
        new("Pausar", "START"),
    ];

    /// <summary>Os comandos do projeto, na ordem do jogo (vazio se o projeto não tem nenhum).</summary>
    public static List<LinhaComando> DoProjeto(string projectDir)
    {
        if (Ps2Projeto.Info(projectDir) is { } ps2)
        {
            var r = new List<LinhaComando>(EnginePs2);
            foreach (var (acao, botoes) in ps2.Comandos)
            {
                if (string.IsNullOrWhiteSpace(acao)) continue;
                r.RemoveAll(l => string.Equals(l.Acao, acao.Trim(), StringComparison.OrdinalIgnoreCase)); // o do jogo vale mais
                r.Add(new LinhaComando(acao.Trim(), botoes.Trim()));
            }
            return r;
        }
        ControlsFile f = ControlsFile.LoadOrDefaults(projectDir);
        return [.. GameControls.Actions.Where(a => f.Bindings.GetValueOrDefault(a.Id) is { Count: > 0 }).Select(a => new LinhaComando(a.Label, GameControls.Describe(f, a.Id)))];
    }

    /// <summary>
    /// A página "COMANDOS" dentro da margem do modelo: o título e uma linha por comando (a ação à esquerda, os botões à
    /// direita). A letra diminui (até 6 pt) quando são muitas linhas.
    /// </summary>
    public static CapaPagina Pagina(CapaModelo modelo, IReadOnlyList<LinhaComando> linhas, string fundo = "#101018", string titulo = "COMANDOS")
    {
        CapaArea m = modelo.Areas.FirstOrDefault(a => a.Nome == "margem") ?? new CapaArea("página", 0, 0, modelo.Largura, modelo.Altura);
        var p = new CapaPagina { Fundo = fundo };
        p.Elementos.Add(new CapaElemento { Tipo = "texto", X = m.X, Y = m.Y, L = m.L, A = 12, Texto = titulo, Fonte = 18, Negrito = true, Alinhar = "centro" });
        if (linhas.Count == 0) return p;
        const float pt = 0.3528f; // 1 ponto em milímetros
        float topo = m.Y + 16, alto = m.A - 16;
        float passo = Math.Min(alto / linhas.Count, 7f);
        float fonte = Math.Max(6f, Math.Min(11f, passo / pt * 0.7f));
        for (int i = 0; i < linhas.Count; i++)
        {
            float y = topo + i * passo;
            p.Elementos.Add(new CapaElemento { Tipo = "texto", X = m.X, Y = y, L = m.L * 0.55f, A = passo, Texto = linhas[i].Acao, Fonte = fonte });
            p.Elementos.Add(new CapaElemento { Tipo = "texto", X = m.X + m.L * 0.55f, Y = y, L = m.L * 0.45f, A = passo, Texto = linhas[i].Botoes, Fonte = fonte, Negrito = true, Alinhar = "direita" });
        }
        return p;
    }

    /// <summary>As áreas reservadas do modelo (o logo do console e o selo), onde o usuário põe os arquivos que tem direito de usar.</summary>
    public static IReadOnlyList<CapaArea> Reservadas(CapaModelo modelo) => [.. modelo.Areas.Where(a => a.Reservada)];

    /// <summary>Uma imagem do tamanho exato de uma área (48a: a tarja ou o selo escolhidos pelo usuário).</summary>
    public static CapaElemento ImagemNaArea(CapaArea a, string arquivo) => new() { Tipo = "imagem", X = a.X, Y = a.Y, L = a.L, A = a.A, Arquivo = arquivo };

    /// <summary>As regiões impressas na capa (48a): o texto vai no pé da tarja do logo do console.</summary>
    public static readonly IReadOnlyList<string> Regioes = ["NTSC U/C", "NTSC J", "PAL"];

    /// <summary>O texto da região no pé da 1ª área reservada do logo (ou no alto da página, sem ela).</summary>
    public static CapaElemento TextoRegiao(CapaModelo modelo, string regiao)
    {
        CapaArea? t = modelo.Areas.FirstOrDefault(a => a.Reservada && a.Nome.Contains("logo", StringComparison.Ordinal));
        return t is { } a
            ? new CapaElemento { Tipo = "texto", X = a.X, Y = a.Y + a.A - 6, L = a.L, A = 6, Texto = regiao, Fonte = 7, Negrito = true, Alinhar = "centro" }
            : new CapaElemento { Tipo = "texto", X = 4, Y = 2, L = 30, A = 6, Texto = regiao, Fonte = 7, Negrito = true };
    }
}
