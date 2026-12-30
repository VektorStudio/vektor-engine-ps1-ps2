namespace Ps1Engine.Cli.Contracts;

/// <summary>
/// Contrato canônico de resposta estruturada da CLI ps1cli para agentes de IA e ferramentas externas.
/// </summary>
/// <typeparam name="T">Tipo dos dados de payload da resposta.</typeparam>
public sealed class CliResponse<T>
{
    public string Command { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string Target { get; set; } = string.Empty; // "PlayStation1" | "PlayStation2"
    public int ExitCode { get; set; }
    public T? Data { get; set; }
    public List<CliDiagnosticError> Errors { get; set; } = [];
    public HardwareTelemetry Telemetry { get; set; } = new();
}
