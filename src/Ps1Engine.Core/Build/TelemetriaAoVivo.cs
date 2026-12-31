using System.Globalization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Build;

/// <summary>
/// A telemetria do jogo rodando (22/10): os números que o próprio jogo do PS1 manda pelo TTY a cada 60 quadros
/// (<c>PrintPerf</c> do <c>main.c</c>), lidos do log do DuckStation pelo <see cref="EmulatorLog"/>:
/// <list type="bullet">
/// <item><c>PERF quadro=Q cpu=C linhas gpu=G linhas (de 263) sala=S tri desenhados=D de T</c>: o custo do quadro em linhas
/// de varredura (263 por quadro de 60 Hz no NTSC; o Timer 1 do console), a sala e os triângulos;</item>
/// <item><c>PERFPARTS</c>: o custo de cada parte (sala, jogador, inimigos, barra) quando se está jogando;</item>
/// <item><c>STACK quadro=Q usada=U livre=L bytes</c>: a pilha.</item>
/// </list>
/// O FPS medido é a conta dos quadros do jogo entre dois PERF pelo relógio do PC (a hora em que a linha foi lida): só vale
/// com o emulador a 100% da velocidade. O FPS "pela CPU" é o que o custo do quadro permite (60 se cabe em 263 linhas, 30 em
/// 526, 20 em 789). A GPU do PERF é quanto a GPU ainda desenhou depois que a CPU acabou o quadro (a GPU desenha o quadro
/// anterior enquanto a CPU monta o próximo, DT-412): 0 quer dizer que a CPU é que pesa.
/// </summary>
public sealed partial class TelemetriaAoVivo
{
    public const int LinhasPorQuadro = 263;
    public const int Historico = 60;
    // pares PERF lidos a menos disso um do outro (o log lido de uma vez) não dão FPS
    private static readonly TimeSpan IntervaloMinimo = TimeSpan.FromMilliseconds(400);

    private (uint Quadro, TimeSpan Hora)? _ref;

    public bool TemDados { get; private set; }
    public uint Quadro { get; private set; }
    public uint CpuLinhas { get; private set; }
    public uint GpuLinhas { get; private set; }
    public uint Sala { get; private set; }
    public uint TriDesenhados { get; private set; }
    public uint TriCarregados { get; private set; }
    public uint? PilhaUsada { get; private set; }
    public uint? PilhaLivre { get; private set; }
    public double? FpsMedido { get; private set; }
    /// <summary>O custo de cada parte (sala, jogador, inimigos, barra), em linhas; vazio fora do jogo.</summary>
    public IReadOnlyDictionary<string, uint> Partes => _partes;
    public IReadOnlyList<uint> HistoricoCpu => _cpu;
    public IReadOnlyList<double> HistoricoFps => _fps;
    public IReadOnlyList<uint> HistoricoTri => _tri;

    private readonly Dictionary<string, uint> _partes = [];
    private readonly List<uint> _cpu = [];
    private readonly List<double> _fps = [];
    private readonly List<uint> _tri = [];

    [GeneratedRegex(@"PS1ENGINE:PERF quadro=(\d+) cpu=(\d+) linhas gpu=(\d+) linhas \(de \d+\) sala=(\d+) tri desenhados=(\d+) de (\d+)")]
    private static partial Regex PerfRe();

    [GeneratedRegex(@"PS1ENGINE:STACK quadro=\d+ usada=(\d+) livre=(\d+)")]
    private static partial Regex StackRe();

    [GeneratedRegex(@"PS1ENGINE:PERFPARTS quadro=\d+ sala=(\d+) linhas/\d+ tri jogador=(\d+) linhas/\d+ tri inimigos=(\d+) linhas/\d+ tri barra=(\d+) linhas")]
    private static partial Regex PartesRe();

    /// <summary>Lê uma linha do TTY (com ou sem o "I/TTY: " do emulador) na hora <paramref name="agora"/>; true se era da telemetria.</summary>
    public bool Ler(string linha, TimeSpan agora)
    {
        Match m = PerfRe().Match(linha);
        if (m.Success)
        {
            uint U(int g) => uint.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
            uint q = U(1);
            // o quadro voltou (o jogo reiniciou): recomeça a conta do FPS
            if (_ref is { } r0 && q <= r0.Quadro) _ref = null;
            if (_ref is not { } r)
            {
                _ref = (q, agora);
            }
            else if (agora - r.Hora >= IntervaloMinimo)
            {
                FpsMedido = (q - r.Quadro) / (agora - r.Hora).TotalSeconds;
                _ref = (q, agora);
                Somar(_fps, FpsMedido.Value);
            }
            (Quadro, CpuLinhas, GpuLinhas, Sala, TriDesenhados, TriCarregados) = (q, U(2), U(3), U(4), U(5), U(6));
            Somar(_cpu, CpuLinhas);
            Somar(_tri, TriDesenhados);
            TemDados = true;
            return true;
        }
        m = StackRe().Match(linha);
        if (m.Success)
        {
            PilhaUsada = uint.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            PilhaLivre = uint.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            return true;
        }
        m = PartesRe().Match(linha);
        if (m.Success)
        {
            string[] nomes = ["sala", "jogador", "inimigos", "barra"];
            for (int i = 0; i < nomes.Length; i++) _partes[nomes[i]] = uint.Parse(m.Groups[i + 1].Value, CultureInfo.InvariantCulture);
            return true;
        }
        return false;
    }

    private static void Somar<T>(List<T> l, T v)
    {
        l.Add(v);
        if (l.Count > Historico) l.RemoveAt(0);
    }

    /// <summary>O FPS que o custo da CPU permite com o vsync do NTSC: 60, 30, 20, 15...</summary>
    public static int FpsPelaCpu(uint linhas) => 60 / (int)Math.Max(1, (linhas + LinhasPorQuadro - 1) / LinhasPorQuadro);

    public string TextoCpu() => !TemDados ? "— esperando o PERF do jogo"
        : $"{CpuLinhas} de {LinhasPorQuadro} linhas ({100.0 * CpuLinhas / LinhasPorQuadro:0}%)";

    public string TextoGpu() => !TemDados ? "— esperando o PERF do jogo"
        : $"{TriDesenhados} de {TriCarregados} tri · {(GpuLinhas == 0 ? "GPU folgada" : "GPU +" + GpuLinhas + " linhas")}";

    public string TextoFps() => !TemDados ? "— esperando o PERF do jogo"
        : $"{(FpsMedido is { } f ? f.ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + " medidos" : "medindo...")} · o quadro dá {FpsPelaCpu(CpuLinhas + GpuLinhas)}";

    public string? TextoPilha() => PilhaUsada is { } u && PilhaLivre is { } l ? $"pilha {u} B usada, {l} B livre" : null;

    public string TextoPartes() => _partes.Count == 0 ? ""
        : string.Join(" · ", _partes.Select(p => $"{p.Key} {p.Value}"));
}
