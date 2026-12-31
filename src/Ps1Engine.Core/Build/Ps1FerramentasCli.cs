using System.Diagnostics;
using System.Text;

namespace Ps1Engine.Core.Build;

/// <summary>Uma ferramenta do ps1cli com botão no Studio: os argumentos ({projeto} vira a pasta do jogo aberto).</summary>
/// <param name="Id">o nome curto (para os testes e o nome do botão)</param>
/// <param name="Rotulo">o texto do botão</param>
/// <param name="Dica">o que ela faz, em uma frase</param>
/// <param name="Args">os argumentos do ps1cli</param>
/// <param name="Muda">true quando grava arquivos do projeto (o Studio pede para reabrir o que mudou)</param>
/// <param name="Demorada">true quando pode levar minutos (a IA local)</param>
public sealed record FerramentaCli(string Id, string Rotulo, string Dica, string[] Args, bool Muda = false, bool Demorada = false);

/// <summary>O resultado de uma ferramenta: o código de saída do ps1cli e o que ele escreveu.</summary>
public sealed record ResultadoFerramenta(int Codigo, string Saida)
{
    public bool Ok => Codigo == 0;
}

/// <summary>
/// FR3 (20/11/2026, docs/STUDIO_LACUNAS_PS1.md): as ferramentas do ps1cli que só existiam no terminal, com botão no Studio
/// do PS1. O botão roda o próprio ps1cli de <c>tools/bin</c> (refeito a cada turno pela regra 26) e mostra a saída: a
/// lógica fica num lugar só e o botão faz exatamente o que o comando faz.
/// </summary>
public static class Ps1FerramentasCli
{
    public const string Projeto = "{projeto}";

    public static IReadOnlyList<FerramentaCli> Todas { get; } =
    [
        new("prova", "🏁 Provar que o jogo termina", "Confere, pelos eventos, que dá para chegar ao final sem ficar preso (ps1cli prova).", ["prova", Projeto]),
        new("simular", "🤖 Simular o jogo sem emulador", "A prova do final e o robô andando em todas as salas com a colisão do jogo (ps1cli simular).", ["simular", Projeto]),
        new("regras", "⚖ Conferir as regras clássicas", "O jogo e os assets contra as regras do regras_classicas.json (ps1cli regras).", ["regras", Projeto]),
        new("alinhar", "📐 Achar o que flutua ou enterra", "Lista os objetos das salas que flutuam ou estão enterrados, sem mudar nada (ps1cli alinhar).", ["alinhar", Projeto]),
        new("alinhar_aplicar", "📐 Corrigir o que flutua ou enterra", "Apoia no chão os objetos achados pelo alinhador e grava as salas (ps1cli alinhar --aplicar).", ["alinhar", Projeto, "--aplicar"], Muda: true),
        new("animacoes", "🏃 Dar as animações novas aos personagens", "Os personagens do projeto ganham os clipes que o modelo tem e eles não (ps1cli animacoes).", ["animacoes", Projeto], Muda: true),
        new("paleta_sala", "🎨 Refazer as paletas das salas", "Refaz os grupos de textura com a paleta comum do paletas.json (ps1cli texturas paleta-sala).", ["texturas", "paleta-sala", Projeto], Muda: true),
        new("texturas_padrao", "🧱 Gerar as texturas padrão", "Refaz o pacote das texturas padrão do Studio em tools/texture_packs (ps1cli texturas gerar-padrao).", ["texturas", "gerar-padrao"]),
        new("idioma_iniciar", "🌐 Juntar os textos para traduzir", "Cria ou arruma o traducao_en.json com os textos que o jogo mostra; rode depois de um build (ps1cli idioma iniciar).", ["idioma", "iniciar", Projeto], Muda: true),
        // DS12 (28/11/2026): a biblioteca de samplers, a do Studio inteiro (biblioteca/samplers), não só do projeto
        new("samplers_simular", "🎚 Ver como a biblioteca de samplers ficaria", "Mostra para onde cada amostra iria, sem mover nada (ps1cli samplers simular).", ["samplers", "simular"]),
        new("samplers_organizar", "🎚 Organizar a biblioteca de samplers", "Move as amostras para biblioteca/samplers por tipo e grava o catálogo; volta com ps1cli samplers desfazer (ps1cli samplers organizar).", ["samplers", "organizar"], Muda: true),
        new("idioma_traduzir", "🌐 Traduzir pela IA local", "A IA local traduz para o inglês o que falta no traducao_en.json; pode levar minutos (ps1cli idioma traduzir).", ["idioma", "traduzir", Projeto], Muda: true, Demorada: true),
    ];

    public static FerramentaCli? Achar(string id) => Todas.FirstOrDefault(f => f.Id == id);

    /// <summary>Os argumentos com a pasta do projeto no lugar de {projeto}.</summary>
    public static string[] Argumentos(FerramentaCli f, string projeto) => [.. f.Args.Select(a => a == Projeto ? projeto : a)];

    /// <summary>O ps1cli em bin/ (Lite canônico) ou tools/bin/, ou null se não existe.</summary>
    public static string? AcharPs1cli(string raiz)
    {
        string exeName = OperatingSystem.IsWindows() ? "ps1cli.exe" : "ps1cli";
        var candidatos = new List<string>();
        if (AtualizarEngine.LiteHomePs1() is { } liteHome)
        {
            candidatos.Add(Path.Combine(liteHome, "bin", exeName));
            candidatos.Add(Path.Combine(liteHome, "tools", "bin", exeName));
        }
        candidatos.Add(Path.Combine(AppContext.BaseDirectory, "bin", exeName));
        candidatos.Add(Path.Combine(AppContext.BaseDirectory, "tools", "bin", exeName));
        candidatos.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "tools", "bin", exeName));
        candidatos.Add(Path.Combine(raiz, "bin", exeName));
        candidatos.Add(Path.Combine(raiz, "tools", "bin", exeName));
        return candidatos.FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Roda a ferramenta e devolve o código e a saída (o stdout e o stderr na ordem em que chegam). Cada linha também vai
    /// para <paramref name="linha"/>, para a tela mostrar enquanto roda. Sem o ps1cli, devolve o código 127 e o aviso.
    /// </summary>
    public static async Task<ResultadoFerramenta> RodarAsync(string raiz, FerramentaCli f, string projeto, Action<string>? linha = null, CancellationToken cancelar = default)
    {
        string? exe = AcharPs1cli(raiz);
        if (exe == null)
            return new ResultadoFerramenta(127, $"o ps1cli não está em {Path.Combine(raiz, "tools", "bin")}: rode python tools/atualizar_executaveis.py");
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = raiz,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string a in Argumentos(f, projeto)) psi.ArgumentList.Add(a);
        var saida = new StringBuilder();
        void Anotar(string? l)
        {
            if (l == null) return;
            lock (saida) saida.AppendLine(l);
            linha?.Invoke(l);
        }
        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => Anotar(e.Data);
        p.ErrorDataReceived += (_, e) => Anotar(e.Data);
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try
        {
            await p.WaitForExitAsync(cancelar).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            return new ResultadoFerramenta(-1, saida + "(parado)");
        }
        p.WaitForExit(); // espera o fim da leitura das duas saídas
        lock (saida) return new ResultadoFerramenta(p.ExitCode, saida.ToString());
    }
}
