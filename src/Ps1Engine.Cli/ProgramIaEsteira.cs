using System.Globalization;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli ia</c>: a esteira da Produção IA pela linha de comando (para um agente montar os assets de um jogo sem a
/// janela; item 48e):
/// <list type="bullet">
/// <item><c>objeto &lt;pasta&gt; [projeto] --nome N --imagem "prompt em inglês" [--material M] [--tipo Objeto|Item|Monstro...]
/// [--altura A] [--fala "texto"]... [--voz pf_dora] [--semente S] [--etapas imagens,modelagem,audio] [--motor flux|leve]
/// [--modelagem triposr|sf3d|hunyuan] [--esqueleto Humano] [--jogador] [--ator nome]</c>: a ficha escrita à mão (sem a ideação do Qwen) e as
/// etapas pedidas, em <c>assets/ia/&lt;pasta&gt;</c>; o personagem por IA do PS2 (<c>--tipo PersonagemIa</c> ou <c>MonstroIa</c>) vira o
/// jogador (<c>--jogador</c>) ou um ator do <c>atores.json</c> (<c>--ator nome</c>);</item>
/// <item><c>rig &lt;malha_ia.json&gt; &lt;imagem.png&gt; &lt;saida.glb&gt; [--esqueleto Humano] [--altura 1.75] [--nome N] [--vista frente|lado]</c>: só o rig e o .glb
/// do personagem por IA, de uma malha que a IA de modelagem já fez (<see cref="IaHumano"/>);</item>
/// <item><c>efeito &lt;nome&gt; "descrição em inglês" [projeto] [--segundos 2] [--semente S] [--passos 100]</c>: um efeito sonoro pelo
/// Stable Audio Open (<see cref="IaEfeitos"/>; no PS1 vira a amostra <c>ia:nome.wav</c> da aba Sons, no PS2 o VAG em assets/sons);</item>
/// <item><c>imagem "prompt" &lt;saida.png&gt; [projeto] [--semente S]</c>: uma imagem pelo motor de imagem da Produção IA.</item>
/// <item><c>diagnostico</c>: cada dependência (toolchains, ComfyUI e os fluxos, Blender, IAs locais, emuladores) como
/// INSTALADO, CONFIGURAR, FALTA ou INCOMPATÍVEL (<see cref="IaDiagnostico"/>, AG1).</item>
/// </list>
/// </summary>
public static partial class Program
{
    private static int ExecuteIa(string[] args)
    {
        string? motor = null;
        int im = Array.FindIndex(args, a => a.Equals("--motor", StringComparison.OrdinalIgnoreCase));
        if (im >= 0 && im + 1 < args.Length) motor = args[im + 1];
        IaFerramentas Ferramentas(string r)
        {
            IaFerramentas f = IaFerramentas.DoRepositorio(r);
            // as IAs instaladas em outra pasta (ex.: um worktree do git sem o tools/ia): PS1_IA_DIR, o mesmo dos trabalhadores
            if (Environment.GetEnvironmentVariable("PS1_IA_DIR") is { Length: > 0 } fora && Directory.Exists(fora)) f = new IaFerramentas(fora, f.Workers);
            f.MotorForcado = motor;
            int ig = Array.FindIndex(args, a => a.Equals("--modelagem", StringComparison.OrdinalIgnoreCase));
            if (ig >= 0 && ig + 1 < args.Length) f.MotorModelagemForcado = args[ig + 1].ToLowerInvariant();
            return f;
        }
        string acao = args.FirstOrDefault()?.ToLowerInvariant() ?? "";
        string[] rest = args.Skip(1).ToArray();
        string? Opt(string n)
        {
            int i = Array.FindIndex(rest, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
        }
        List<string> Todas(string n) => rest.Select((a, i) => (a, i)).Where(x => x.a.Equals(n, StringComparison.OrdinalIgnoreCase) && x.i + 1 < rest.Length).Select(x => rest[x.i + 1]).ToList();
        var livres = rest.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !rest[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
        string? root = RepoRoot();
        if (root == null)
        {
            Console.Error.WriteLine("ERRO: não achei a pasta do repositório (tools/ia).");
            return 1;
        }
        int semente = int.TryParse(Opt("--semente"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) ? s : 7;
        try
        {
            switch (acao)
            {
                case "objeto" when livres.Count >= 1 && Opt("--nome") is { } nome && Opt("--imagem") is { } imagem:
                {
                    string projeto = Path.GetFullPath(livres.Count > 1 ? livres[1] : Directory.GetCurrentDirectory());
                    string pasta = IaOrquestrador.Slug(livres[0]);
                    var ia = new IaOrquestrador(projeto, Ferramentas(root), new IaExecutorProcesso()) { Limite = TimeSpan.FromMinutes(30) };
                    ia.Progresso = new Progress<IaProgresso>(p => Console.WriteLine($"  {IaOrquestrador.Rotulo(p.Etapa)} {p.Fracao:P0} {p.Mensagem}"));
                    string dir = Path.Combine(IaOrquestrador.PastaIa(projeto), pasta);
                    Directory.CreateDirectory(dir);
                    var o = File.Exists(Path.Combine(dir, IaObjeto.FileName)) ? IaObjeto.Load(dir) : new IaObjeto();
                    o.Pasta = pasta;
                    o.Nome = nome;
                    o.Pedido = imagem;
                    o.Descricao = Opt("--descricao") ?? nome;
                    o.PromptImagem = imagem;
                    o.Material = Opt("--material") ?? "";
                    o.Semente = semente;
                    o.Voz = Opt("--voz") ?? o.Voz;
                    if (Opt("--tipo") is { } tipo)
                    {
                        if (!Enum.TryParse(tipo, true, out IaTipo t)) throw new IaException($"O tipo \"{tipo}\" não existe ({string.Join(", ", Enum.GetNames<IaTipo>())}).");
                        o.Tipo = t.ToString();
                    }
                    if (float.TryParse(Opt("--altura"), NumberStyles.Float, CultureInfo.InvariantCulture, out float alt)) o.AlturaMetros = alt;
                    if (Opt("--esqueleto") is { } esq) o.Esqueleto = esq;
                    else if (o.Esqueleto.Length == 0) o.Esqueleto = IaTipos.Esqueletos(o.Regra.Tipo).FirstOrDefault() ?? "";
                    List<string> falas = Todas("--fala");
                    if (falas.Count > 0) o.Falas = falas.Select((t, i) => new IaFala { Id = $"fala{i + 1}", Texto = t }).ToList();
                    if (!o.Feita(IaEtapa.Ideacao)) o.Marcar(IaEtapa.Ideacao);
                    o.Save(dir);
                    string[] etapas = (Opt("--etapas") ?? "imagens,modelagem,audio").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    foreach (string e in etapas)
                    {
                        Console.WriteLine($"[{e}] {o.Nome}...");
                        Task t = e switch
                        {
                            "imagens" => ia.ImagensAsync(o),
                            "modelagem" => ia.ModelarAsync(o),
                            "audio" => ia.AudioAsync(o),
                            _ => throw new IaException($"A etapa \"{e}\" não existe (imagens, modelagem, audio)."),
                        };
                        t.GetAwaiter().GetResult();
                    }
                    if (o.Personagem.Length > 0)
                    {
                        string glb = Path.Combine(dir, o.Personagem);
                        Console.WriteLine($"  personagem: {o.Faces} triângulos, {o.Ossos} ossos, {o.Animacoes.Count} animações ({string.Join(", ", o.Animacoes)}); esqueleto ajustado {o.Ajuste}");
                        if (rest.Contains("--jogador", StringComparer.OrdinalIgnoreCase)) Console.WriteLine("  jogador: " + IaHumano.UsarComoJogador(projeto, glb));
                        if (Opt("--ator") is { } ator) Console.WriteLine("  ator: " + IaHumano.UsarComoAtor(projeto, ia.GlbDeAtor(o), ator) + $" (atores.json, até {IaHumano.MaxTriangulosAtor} triângulos)");
                    }
                    Console.WriteLine($"[IA OBJETO OK] assets/ia/{pasta}: {o.Nome} ({o.Faces} faces, {o.Falas.Count} fala(s))");
                    return 0;
                }
                case "rig" when livres.Count >= 3:
                {
                    float alt = float.TryParse(Opt("--altura"), NumberStyles.Float, CultureInfo.InvariantCulture, out float a) ? a : 1.75f;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    // --ator: o tamanho de um ator do jogo (o mesmo do IaOrquestrador.GlbDeAtor: menos triângulos e a textura menor);
                    // --triangulos N: o limite da redução (o padrão é o do jogador ou o do ator; DT-130: o jogador do Farol com 2.000)
                    bool comoAtor = rest.Contains("--ator", StringComparer.OrdinalIgnoreCase);
                    int maxTri = int.TryParse(Opt("--triangulos"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int mt) ? mt
                        : comoAtor ? IaHumano.MaxTriangulosAtor : IaHumano.MaxTriangulos;
                    if (maxTri < 100 || maxTri > IaHumano.MaxTriangulos) throw new IaException($"--triangulos fora de 100 a {IaHumano.MaxTriangulos}.");
                    IaHumanoResultado r = IaHumano.Fazer(File.ReadAllText(livres[0]), File.ReadAllBytes(livres[1]), Opt("--esqueleto") ?? "Humano",
                        Opt("--nome") ?? Path.GetFileNameWithoutExtension(livres[2]), alt, maxTri,
                        vistaDeLado: Opt("--vista") is { } vista ? vista == "lado" : null, ladoTextura: comoAtor ? IaHumano.LadoTexturaAtor : IaHumano.LadoTextura);
                    string saida = Path.GetFullPath(livres[2]);
                    Directory.CreateDirectory(Path.GetDirectoryName(saida)!);
                    File.WriteAllBytes(saida, r.Glb);
                    if (r.TexturaPng != null) File.WriteAllBytes(Path.ChangeExtension(saida, ".png"), r.TexturaPng);
                    Console.WriteLine($"[IA RIG OK] {saida} em {sw.Elapsed.TotalSeconds:0.0} s: {IaHumano.Resumo(r)}");
                    return 0;
                }
                case "diagnostico":
                {
                    // AG1: cada dependência provada rodando; sai com 1 se alguma falta ou é incompatível
                    List<DependenciaDiagnosticada> d = IaDiagnostico.Diagnosticar(root, ia: Ferramentas(root));
                    Console.WriteLine(IaDiagnostico.Texto(d));
                    return d.Any(x => x.Estado is EstadoDependencia.Falta or EstadoDependencia.Incompativel) ? 1 : 0;
                }
                case "imagem" when livres.Count >= 2:
                {
                    string projeto = Path.GetFullPath(livres.Count > 2 ? livres[2] : Directory.GetCurrentDirectory());
                    var ia = new IaOrquestrador(projeto, Ferramentas(root), new IaExecutorProcesso()) { Limite = TimeSpan.FromMinutes(30) };
                    string saida = Path.GetFullPath(livres[1]);
                    Directory.CreateDirectory(Path.GetDirectoryName(saida)!);
                    ia.GerarImagemAsync(livres[0], semente, saida).GetAwaiter().GetResult();
                    Console.WriteLine($"[IA IMAGEM OK] {saida}");
                    return 0;
                }
                case "efeito" when livres.Count >= 2:
                {
                    string projeto = Path.GetFullPath(livres.Count > 2 ? livres[2] : Directory.GetCurrentDirectory());
                    double seg = double.TryParse(Opt("--segundos"), NumberStyles.Float, CultureInfo.InvariantCulture, out double sg) ? sg : 2.0;
                    int passos = int.TryParse(Opt("--passos"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int ps) ? ps : 100;
                    var gerador = new IaEfeitos(root, new IaExecutorProcesso());
                    EfeitoGerado r = gerador.GerarAsync(projeto, livres[0], new PedidoEfeito(livres[1], seg, semente, passos), l => Console.WriteLine("  " + l)).GetAwaiter().GetResult();
                    Console.WriteLine((r.Ok ? "[IA EFEITO OK] " : "[IA EFEITO FAIL] ") + r.Mensagem);
                    return r.Ok ? 0 : 1;
                }
                default:
                    Console.Error.WriteLine("Uso: ps1cli ia objeto <pasta> [projeto] --nome N --imagem \"prompt\" [--material M] [--tipo T] [--altura A] [--fala \"...\"]... [--voz V] [--semente S] [--etapas imagens,modelagem,audio] [--motor flux|leve] [--modelagem triposr|sf3d|hunyuan]");
                    Console.Error.WriteLine("     ps1cli ia objeto ... --tipo PersonagemIa|MonstroIa [--esqueleto Humano|Cão monstro|Aranha gigante|Corvo] [--jogador] [--ator nome]  (PS2)");
                    Console.Error.WriteLine("     ps1cli ia rig <malha_ia.json> <imagem.png> <saida.glb> [--esqueleto Humano] [--altura 1.75] [--nome N] [--ator] [--triangulos 4500]");
                    Console.Error.WriteLine("     ps1cli ia efeito <nome> \"descricao em ingles\" [projeto] [--segundos 2] [--semente S] [--passos 100]");
                    Console.Error.WriteLine("     ps1cli ia imagem \"prompt\" <saida.png> [projeto] [--semente S]");
                    return 2;
            }
        }
        catch (Exception ex) when (ex is IaException or IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException or InvalidDataException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
