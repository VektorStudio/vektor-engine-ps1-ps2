using System.Diagnostics;
using System.Globalization;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Build;

/// <summary>Uma linguagem do jogo num console: o nome, a chave gravada no projeto, se dá para escolher e o porquê.</summary>
public sealed record LinguagemDoConsole(string Chave, string Nome, bool Disponivel, string Detalhe);

/// <summary>
/// CP6 (28/11/2026): as linguagens do código do jogo, pelo que é real em cada console. PS1: o C (PSn00bSDK), o roteiro
/// e a IA do Studio (as duas VMs) e os nós visuais que geram os dois. PS2: o C, o Lua e os nós que geram Lua. O C++ só é
/// oferecido quando o <c>g++</c> do toolchain compila uma prova de verdade (o relatório diz o tamanho do objeto e quanto
/// pesa a libstdc++). Python no console não é oferecido (seria um interpretador novo: item próprio com debate). A
/// escolha fica no <c>codigo/LINGUAGEM</c> do projeto.
/// </summary>
public static class LinguagensDoConsole
{
    public const string ArquivoEscolha = "LINGUAGEM";

    public static List<LinguagemDoConsole> Conferir(string repo, bool ps2, Func<string, IReadOnlyList<string>, (int Codigo, string Saida)>? rodar = null)
    {
        rodar ??= Rodar;
        var r = new List<LinguagemDoConsole>();
        string? gcc = ps2 ? new Ps2Ferramentas(repo).GccEe : new ToolchainManager(repo).CheckPs1().Gcc.Path;
        bool temGcc = gcc != null && File.Exists(gcc);
        r.Add(new("c", ps2 ? "C (ps2sdk)" : "C (PSn00bSDK)", temGcc, temGcc ? gcc! : "o compilador do console não foi achado"));
        if (ps2)
        {
            r.Add(new("lua", "Lua (o jogo.lua, umas 200 funções ps2.*)", true, "a engine já roda o Lua"));
            r.Add(new("nos", "Nós visuais (geram o Lua)", true, "o editor de nós do Studio"));
        }
        else
        {
            r.Add(new("roteiro", "Roteiro do Studio (eventos.ps1s)", true, "a VM do roteiro (script_vm.c)"));
            r.Add(new("ia", "IA do Studio (.ps1ia)", true, "a VM da IA (ai_vm.c) e os perfis prontos"));
            r.Add(new("nos", "Nós visuais (geram o roteiro e a IA)", true, "o editor de nós do Studio"));
        }
        r.Add(Cpp(gcc, ps2, rodar));
        r.Add(new("python", "Python no console", false, "não é oferecido: seria um interpretador novo no console (item próprio com debate)"));
        return r;
    }

    /// <summary>O C++: o g++ ao lado do gcc compila a prova (classe, método, sem exceções nem RTTI) e mede o objeto.</summary>
    public static LinguagemDoConsole Cpp(string? gcc, bool ps2, Func<string, IReadOnlyList<string>, (int Codigo, string Saida)> rodar)
    {
        string? gpp = gcc == null ? null : Path.Combine(Path.GetDirectoryName(gcc)!, Path.GetFileName(gcc).Replace("gcc", "g++", StringComparison.Ordinal));
        if (gpp == null || !File.Exists(gpp)) return new("cpp", "C++", false, "o toolchain não traz o g++");
        string dir = Path.Combine(Path.GetTempPath(), "cpp_prova_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            string cpp = Path.Combine(dir, "prova.cpp"), obj = Path.Combine(dir, "prova.o");
            File.WriteAllText(cpp, "struct Contador { int v; int dobro() const { return v * 2; } };\nextern \"C\" int prova(int x) { Contador c{x}; return c.dobro(); }\n");
            var (codigo, saida) = rodar(gpp, ["-c", "-O2", "-std=c++17", "-fno-exceptions", "-fno-rtti", "-Wall", "-Wextra", "-Werror", cpp, "-o", obj]);
            if (codigo != 0 || !File.Exists(obj)) return new("cpp", "C++", false, $"o {Path.GetFileName(gpp)} não compilou a prova: {saida.Trim()}");
            // a raiz do toolchain é a pasta de cima do bin/ (sem o bin/, não procura)
            string bin = Path.GetDirectoryName(gpp)!;
            string? lib = Path.GetFileName(bin) != "bin" ? null : Directory.EnumerateFiles(Path.GetDirectoryName(bin)!, "libstdc++.a",
                new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).FirstOrDefault();
            string libTxt = lib == null ? "sem a libstdc++ (só C++ sem a biblioteca padrão: nada de std::, new com exceção ou RTTI)"
                : $"a libstdc++ pesa {(new FileInfo(lib).Length / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture)} MB no disco (o linker leva só o que o jogo usa)";
            return new("cpp", "C++ (sem exceções nem RTTI)", true, $"o {Path.GetFileName(gpp)} compilou a prova ({new FileInfo(obj).Length} bytes de objeto); {libTxt}");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>A linguagem escolhida no projeto (o C quando não há escolha).</summary>
    public static string Escolhida(string projeto) =>
        File.Exists(Path.Combine(projeto, GanchosDoJogo.Pasta, ArquivoEscolha)) ? File.ReadAllText(Path.Combine(projeto, GanchosDoJogo.Pasta, ArquivoEscolha)).Trim() : "c";

    /// <summary>Grava a escolha; recusa a linguagem que não está disponível no console.</summary>
    public static void Escolher(string projeto, LinguagemDoConsole l)
    {
        if (!l.Disponivel) throw new InvalidOperationException($"{l.Nome} não está disponível: {l.Detalhe}");
        Directory.CreateDirectory(Path.Combine(projeto, GanchosDoJogo.Pasta));
        File.WriteAllText(Path.Combine(projeto, GanchosDoJogo.Pasta, ArquivoEscolha), l.Chave + "\n");
    }

    private static (int, string) Rodar(string exe, IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in args) psi.ArgumentList.Add(a);
        // o cc1plus acha as DLLs do toolchain pela pasta do programa
        psi.Environment["PATH"] = Path.GetDirectoryName(exe) + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        using Process p = Process.Start(psi) ?? throw new InvalidOperationException(exe + " não abriu");
        Task<string> o = p.StandardOutput.ReadToEndAsync(), e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(60_000))
        {
            p.Kill(true);
            return (-1, "passou de 60 s");
        }
        return (p.ExitCode, o.Result + e.Result);
    }
}
