using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Common;

/// <summary>A plataforma de um projeto do Studio: cada uma com a sua engine, nunca misturadas (DT-87).</summary>
public enum Plataforma
{
    PS1,
    PS2,
}

/// <summary>Um projeto que o Studio sabe abrir.</summary>
public sealed record ProjetoStudio(Plataforma Plataforma, string Caminho, string Nome);

/// <summary>
/// As escolhas do projeto novo de PS2 (item 46), as mesmas do <c>ps2projeto.json</c>: quem desenha (vu1, ee ou ps2gl), a
/// tela (32 ou 16 bits; a de 16 não vale com o ps2gl) e o menu antes do jogo.
/// </summary>
public sealed record OpcoesPs2(string Desenho = "vu1", string Tela = "32", bool Menu = false);

/// <summary>
/// A tela inicial do Studio (DT-87): continuar o último projeto, abrir uma pasta ou criar um projeto novo, com os blocos
/// PS1 e PS2 separados (cada um com a sua engine) e depois 2D ou 3D. Só a regra; a tela é a InicioWindow do Studio.
/// </summary>
public static class StudioInicio
{
    /// <summary>O 2D está pronto (item 51d/51e, item 46): a engine 2D do PS1 (projects/MeuJogoPS1_2D) e a do PS2 (engines/ps2/modelo2d).</summary>
    public const bool Tem2D = true;

    /// <summary>A plataforma da pasta (o ps2projeto.json marca o PS2), ou nulo se não é um projeto do Studio.</summary>
    public static Plataforma? PlataformaDe(string pasta)
    {
        if (!Directory.Exists(pasta)) return null;
        if (Ps2Projeto.EhPs2(pasta)) return Plataforma.PS2;
        return File.Exists(Path.Combine(pasta, "Makefile")) && Directory.Exists(Path.Combine(pasta, "src")) ? Plataforma.PS1 : null;
    }

    private static string Absoluto(string root, string caminho) => Path.GetFullPath(Path.IsPathRooted(caminho) ? caminho : Path.Combine(root, caminho));

    /// <summary>O último projeto aberto (o da plataforma usada por último), se a pasta ainda existir.</summary>
    public static ProjetoStudio? Ultimo(EngineConfig c, string root) => Ultimo(c, root, null);

    /// <summary>
    /// O último projeto de uma plataforma só (os executáveis PS1EngineStudio e PS2EngineStudio, 21/10); null = o último
    /// aberto, de qualquer uma.
    /// </summary>
    public static ProjetoStudio? Ultimo(EngineConfig c, string root, Plataforma? so)
    {
        bool ps2 = so == Plataforma.PS2 ? c.LastPs2ProjectPath.Length > 0
                 : so != Plataforma.PS1 && string.Equals(c.LastPlatform, "PS2", StringComparison.OrdinalIgnoreCase) && c.LastPs2ProjectPath.Length > 0;
        if (so == Plataforma.PS2 && !ps2) return null;
        string caminho = ps2 ? c.LastPs2ProjectPath : c.LastProjectPath;
        if (string.IsNullOrWhiteSpace(caminho)) return null;
        string abs = Absoluto(root, caminho);
        Plataforma? p = PlataformaDe(abs);
        return p == null ? null : new ProjetoStudio(p.Value, abs, Path.GetFileName(abs.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
    }

    /// <summary>Guarda o projeto aberto como o último (e a plataforma dele).</summary>
    public static void Lembrar(EngineConfig c, ProjetoStudio p)
    {
        if (p.Plataforma == Plataforma.PS2) c.LastPs2ProjectPath = p.Caminho;
        else c.LastProjectPath = p.Caminho;
        c.LastPlatform = p.Plataforma.ToString();
    }

    /// <summary>
    /// Cria um projeto novo de 3D: no PS1, a cópia do jogo de referência (ou do jogo pronto "Casa fechada") em
    /// projects/; no PS2, o modelo3d da engine de PS2 em projects_ps2/. Lança <see cref="ArgumentException"/> para nome
    /// inválido e <see cref="IOException"/> se já existir.
    /// </summary>
    public static ProjetoStudio Criar(string root, Plataforma plataforma, string nome, bool casaFechada = false, OpcoesPs2? ps2 = null, bool doisD = false)
    {
        if (plataforma == Plataforma.PS2 && ps2 != null && !doisD) ConferirOpcoesPs2(ps2); // antes de criar a pasta
        string caminho = plataforma == Plataforma.PS2
            ? Ps2Projeto.Criar(new Ps2Ferramentas(root), Path.Combine(root, "projects_ps2"), nome, doisD ? "modelo2d" : "modelo3d")
            : ProjectTemplate.Create(root, nome, doisD ? ProjectStarter.Jogo2d : casaFechada ? ProjectStarter.CasaFechada : ProjectStarter.Referencia);
        // as opções do PS2 (o desenho, a tela, o menu) são da engine 3D: o 2D desenha pelo GS, com o menu do núcleo 2D
        if (plataforma == Plataforma.PS2 && ps2 != null && !doisD) AplicarOpcoesPs2(caminho, ps2);
        return new ProjetoStudio(plataforma, Path.GetFullPath(caminho), nome);
    }

    /// <summary>Recusa (<see cref="ArgumentException"/>) as escolhas que o PS2 não aceita.</summary>
    public static void ConferirOpcoesPs2(OpcoesPs2 ps2)
    {
        if (!Ps2Projeto.Desenhos.Contains(ps2.Desenho)) throw new ArgumentException($"o desenho \"{ps2.Desenho}\" não existe; use {string.Join(", ", Ps2Projeto.Desenhos)}.");
        if (ps2.Tela is not ("32" or "16")) throw new ArgumentException("a tela é de 32 ou de 16 bits.");
        if (ps2.Tela == "16" && ps2.Desenho == "ps2gl") throw new ArgumentException("a tela de 16 bits não vale com o desenho ps2gl (ele cuida do GS): escolha vu1 ou ee.");
    }

    /// <summary>Grava as escolhas no ps2projeto.json do projeto de PS2.</summary>
    public static void AplicarOpcoesPs2(string projeto, OpcoesPs2 ps2)
    {
        ConferirOpcoesPs2(ps2);
        Ps2ProjetoInfo info = Ps2Projeto.Info(projeto) ?? throw new IOException($"{projeto} não tem o ps2projeto.json.");
        info.Desenho = ps2.Desenho;
        info.Tela = ps2.Tela;
        info.Menu = ps2.Menu;
        Ps2Projeto.Salvar(projeto, info);
    }

    /// <summary>
    /// Os projetos em desenvolvimento de uma plataforma (item 46): as pastas de projects/ (PS1) ou de projects_ps2/ (PS2)
    /// que são projetos dela, por ordem de nome. A plataforma vem do próprio projeto, nunca uma no lugar da outra.
    /// </summary>
    public static List<ProjetoStudio> Listar(string root, Plataforma plataforma)
    {
        string dir = Path.Combine(root, plataforma == Plataforma.PS2 ? "projects_ps2" : "projects");
        if (!Directory.Exists(dir)) return [];
        return [.. Directory.GetDirectories(dir)
            .Where(d => PlataformaDe(d) == plataforma)
            .Select(d => new ProjetoStudio(plataforma, Path.GetFullPath(d), Path.GetFileName(d)))
            .OrderBy(p => p.Nome, StringComparer.OrdinalIgnoreCase)];
    }
}
