namespace Ps1Engine.Cli.Contracts;

/// <summary>
/// Estrutura de diagnóstico de erro formatada para consumo de agentes de IA com sugestão de correção automática.
/// </summary>
public sealed class CliDiagnosticError
{
    public string Code { get; set; } = string.Empty;
    public string File { get; set; } = string.Empty;
    public int Line { get; set; }
    public int Column { get; set; }
    public string Severity { get; set; } = "fatal_rule_violation";
    public string Message { get; set; } = string.Empty;
    public string FixSuggestion { get; set; } = string.Empty;
}
