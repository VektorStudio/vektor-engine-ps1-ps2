using System;
using System.IO;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Studio;

/// <summary>
/// Contexto único de caminhos do Studio (bug R-23). Antes, cada tela montava
/// Directory.GetCurrentDirectory() + "projects/MeuJogoPS1"; aberto pelo lançador (diretório de trabalho
/// tools/bin/studio), o Studio operava numa cópia velha do projeto que existia dentro da publicação.
/// </summary>
public static class ProjectContext
{
    /// <summary>Raiz do repositório (pasta com Ps1EngineStudio.sln), ou null se o Studio rodar fora dele.</summary>
    public static string? WorkspaceRoot { get; private set; }

    /// <summary>O projeto veio do --project (abre direto, sem a tela inicial).</summary>
    public static bool ProjetoExplicito { get; private set; }

    /// <summary>Projeto de jogo ativo (caminho absoluto).</summary>
    public static string ProjectDir { get; private set; } = string.Empty;

    /// <summary>Raiz padrão para projetos no modo Lite quando o Studio roda fora do repositório.</summary>
    public static string LiteProjectsRoot()
    {
        if (WorkspaceRoot != null) return WorkspaceRoot;
        string? env = Environment.GetEnvironmentVariable("VEKTOR_LITE_PROJECTS_DIR");
        if (!string.IsNullOrWhiteSpace(env)) return Path.GetFullPath(env);
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VektorEngineLite");
    }

    /// <summary>Configura a partir dos argumentos (--project &lt;dir&gt;) e fixa o diretório de trabalho na raiz do repositório.</summary>
    public static void Initialize(string[] args)
    {
        WorkspaceRoot = WorkspaceLocator.FindRoot(AppContext.BaseDirectory);
        if (WorkspaceRoot != null)
        {
            Directory.SetCurrentDirectory(WorkspaceRoot);
        }

        string? explicitProject = null;
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i].Equals("--project", StringComparison.OrdinalIgnoreCase))
            {
                explicitProject = args[i + 1];
            }
        }
        bool isLite = Environment.GetEnvironmentVariable("PS1ENGINE_LITE") == "1" ||
                      Environment.GetEnvironmentVariable("PS2ENGINE_LITE") == "1";
        string fallbackRoot = WorkspaceRoot ?? (isLite ? LiteProjectsRoot() : Directory.GetCurrentDirectory());
        ProjetoExplicito = explicitProject != null;
        ProjectDir = explicitProject != null
            ? Path.GetFullPath(explicitProject)
            : Path.GetFullPath(Path.Combine(fallbackRoot, Ps1ProjectBuilder.DefaultProjectRelativePath));
    }

    public static void SetProject(string dir) => ProjectDir = Path.GetFullPath(dir);
}
