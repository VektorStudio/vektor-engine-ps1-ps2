using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Cli;

/// <summary><c>ps1cli ps2 console ...</c>: o jogo num PS2 de verdade pela rede (ver <see cref="Ps2Console"/>).</summary>
public static partial class Program
{
    private static int ExecuteConsolePs2(string[] rest, Ps2Ferramentas f, string root)
    {
        const string uso = "Uso: ps1cli ps2 console preparar <pasta> --ip IP [--mascara M] [--gateway G]\n"
                         + "     ps1cli ps2 console cartao <imagem.ps2|pcsx2> --ip IP [--mascara M] [--gateway G]\n"
                         + "     ps1cli ps2 console enviar <IP> [projeto] [--sem-build] [--seconds N] [--until MARCADOR]\n"
                         + "     ps1cli ps2 console reiniciar <IP>\n"
                         + "     ps1cli ps2 console depurar <IP> [projeto] [--sem-build] [--seconds N]   (o GDB pelo ps2gdb: só para depurar)";
        string? Opt(string n)
        {
            int i = Array.FindIndex(rest, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
        }
        var a = rest.Where((x, i) => !x.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !rest[i - 1].StartsWith("--", StringComparison.Ordinal) || rest[i - 1] == "--sem-build")).ToList();
        if (a.Count < 2)
        {
            Console.Error.WriteLine(uso);
            return 2;
        }
        string acao = a[0].ToLowerInvariant();
        string ip = Opt("--ip") ?? "", mascara = Opt("--mascara") ?? "255.255.255.0";
        string gateway = Opt("--gateway") ?? (ip.Count(c => c == '.') == 3 ? ip[..ip.LastIndexOf('.')] + ".1" : "");
        try
        {
            switch (acao)
            {
                case "preparar":
                {
                    foreach (string arq in Ps2Console.Preparar(f, Path.GetFullPath(a[1]), ip, mascara, gateway)) Console.WriteLine("  " + arq);
                    Console.WriteLine($"[PS2 CONSOLE OK] copie a pasta para o PS2 (pendrive ou cartão, pelo uLaunchELF) e abra o PS2LINK.ELF; depois: ps1cli ps2 console enviar {ip}");
                    return 0;
                }
                case "cartao":
                {
                    string img = a[1].Equals("pcsx2", StringComparison.OrdinalIgnoreCase) ? Ps2Pcsx2.Cartao1(f) : Path.GetFullPath(a[1]);
                    Ps2Cartao c = File.Exists(img) ? Ps2Cartao.Abrir(img) : Ps2Cartao.Formatar();
                    Ps2Console.InstalarNoCartao(f, c, ip, mascara, gateway);
                    c.Salvar(img);
                    Console.WriteLine($"[PS2 CONSOLE OK] ps2link em {img}:{Ps2Console.PastaNoCartao} (IP {ip}); abra mc0:{Ps2Console.PastaNoCartao}/PS2LINK.ELF no console");
                    return 0;
                }
                case "enviar":
                {
                    string alvo = a[1];
                    string projeto = Path.GetFullPath(a.Count > 2 ? a[2] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
                    string elf = Path.Combine(projeto, "build", "jogo.elf");
                    if (!rest.Contains("--sem-build"))
                    {
                        Ps2Build b = Ps2Projeto.Compilar(f, projeto);
                        foreach (string p in b.Problemas) Console.WriteLine("  ! " + p);
                        if (!b.Ok)
                        {
                            Console.WriteLine("[PS2 BUILD FALHOU]");
                            return 1;
                        }
                    }
                    int seconds = int.TryParse(Opt("--seconds"), out int s) ? Math.Clamp(s, 5, 600) : 60;
                    string ate = Opt("--until") ?? "PS2ENGINE:FRAME 300";
                    Ps2Execucao r = Ps2Console.Enviar(f, alvo, elf, TimeSpan.FromSeconds(seconds), ate);
                    foreach (string l in r.Linhas) Console.WriteLine("  " + l);
                    if (r.Problema != null) Console.WriteLine("  ! " + r.Problema);
                    bool chegou = r.Linhas.Any(l => l.StartsWith(ate, StringComparison.Ordinal));
                    bool falhou = r.Linhas.Any(l => l.Contains(" FAIL", StringComparison.Ordinal));
                    Console.WriteLine(chegou && !falhou ? $"[PS2 CONSOLE OK] o jogo rodou no PS2 {alvo} e chegou em '{ate}'" : "[PS2 CONSOLE FALHOU]");
                    return chegou && !falhou ? 0 : 1;
                }
                case "depurar":
                {
                    string alvo = a[1];
                    string projeto = Path.GetFullPath(a.Count > 2 ? a[2] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
                    string elf = Path.Combine(projeto, "build", "jogo.elf");
                    if (!rest.Contains("--sem-build"))
                    {
                        Ps2Build b = Ps2Projeto.Compilar(f, projeto, depurar: true);
                        foreach (string p in b.Problemas) Console.WriteLine("  ! " + p);
                        if (!b.Ok)
                        {
                            Console.WriteLine("[PS2 BUILD FALHOU]");
                            return 1;
                        }
                    }
                    int seconds = int.TryParse(Opt("--seconds"), out int s) ? Math.Clamp(s, 5, 600) : 60;
                    Console.WriteLine("  O ps2gdb tem licença só não comercial: este build é só para depurar (não distribua).");
                    string? erro = Ps2Console.Depurar(f, alvo, elf, TimeSpan.FromSeconds(seconds));
                    if (erro != null) Console.WriteLine("  ! " + erro);
                    Console.WriteLine(erro == null ? "[PS2 CONSOLE OK] sessão do GDB encerrada" : "[PS2 CONSOLE FALHOU]");
                    return erro == null ? 0 : 1;
                }
                case "reiniciar":
                {
                    var (ok, saida) = Ps2Console.Reiniciar(f, a[1]);
                    if (saida.Length > 0) Console.WriteLine("  " + saida);
                    Console.WriteLine(ok ? "[PS2 CONSOLE OK] ps2link reiniciado" : "[PS2 CONSOLE FALHOU]");
                    return ok ? 0 : 1;
                }
                default:
                    Console.Error.WriteLine(uso);
                    return 2;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
