using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using SkiaSharp;

namespace EngineTests.Comum;

// Comum aos testes do PS1 (tests/Ps1Engine.Tests) e do PS2 (tests/Ps2Engine.Tests): a esteira de IA é do Studio, não de uma plataforma.
/// <summary>
/// Um executor de IAs de mentira: responde como cada IA de verdade responde (o JSON do llama.cpp, a imagem do
/// stable-diffusion.cpp, a malha densa do TripoSR, a forma sem cor do Hunyuan3D-2mini, o WAV estéreo de 24 kHz do Kokoro), gravando os arquivos nos
/// caminhos pedidos. Serve para provar a esteira e o pós-processamento sem as IAs instaladas.
/// </summary>
internal sealed class IaExecutorFalso : IIaExecutor
{
    public List<(string Programa, IReadOnlyList<string> Args)> Chamadas { get; } = [];
    public string RespostaTexto { get; set; } =
        """{"nome": "Lanterna Velha", "descricao": "Uma lanterna enferrujada.", "prompt_imagem": "old rusty lantern", "material": "rusty iron", "falas": ["Ainda acende.", "Cheira a querosene."]} [end of text]""";
    public int? FalharCom { get; set; }

    /// <summary>O TripoSR falso entrega um boneco em pose T (o personagem por IA do PS2) em vez da esfera.</summary>
    public bool TripoBoneco { get; set; }

    /// <summary>O último pedido ao Stable Audio Open (o JSON que o trabalhador leria).</summary>
    public JsonElement? UltimoPedidoEfeito { get; private set; }

    public Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente, TimeSpan limite, CancellationToken cancelar,
        Action<string>? linha = null)
    {
        cancelar.ThrowIfCancellationRequested();
        Chamadas.Add((programa, argumentos));
        if (FalharCom is { } code) return Task.FromResult(new IaExecucao(code, "", "linha 1\nERRO: sem memória na placa de vídeo\n", false));
        string exe = Path.GetFileName(programa);
        string Arg(string k) => argumentos[argumentos.ToList().IndexOf(k) + 1];
        if (exe.StartsWith("llama", StringComparison.Ordinal)) return Task.FromResult(new IaExecucao(0, RespostaTexto, "", false));
        if (exe.StartsWith("sd", StringComparison.Ordinal))
        {
            for (int i = 1; i <= 4; i++) linha?.Invoke($"  |=========>    | {i}/4 - 3.10s/it"); // a barra do stable-diffusion.cpp
            File.WriteAllBytes(Arg("-o"), Imagem(512, Arg("-p").Contains("texture", StringComparison.Ordinal)));
            return Task.FromResult(new IaExecucao(0, "", "", false));
        }
        string script = Path.GetFileName(argumentos[0]);
        if (script == "triposr_malha.py")
        {
            linha?.Invoke("PROGRESSO 0.35 modelo carregado");
            File.WriteAllText(Arg("--saida"), TripoBoneco ? MalhaBoneco() : MalhaDensa());
            return Task.FromResult(new IaExecucao(0, """{"ok": true}""", "", false));
        }
        if (script == "sf3d_malha.py")
        {
            linha?.Invoke("PROGRESSO 0.3 gerando a malha (placa)");
            File.WriteAllText(Arg("--saida"), MalhaComUv(int.Parse(Arg("--vertices"), CultureInfo.InvariantCulture)));
            File.WriteAllBytes(Arg("--textura"), Imagem(512, true));
            linha?.Invoke("SF3D OK");
            return Task.FromResult(new IaExecucao(0, "SF3D OK", "", false));
        }
        if (script == "hunyuan_forma.py")
        {
            // o Hunyuan3D-2mini de verdade (DT-140): só a forma, sem cor (a cor sai da imagem, no Studio); com --json, nos
            // eixos do TripoSR; imprime o PROGRESSO e o "HUNYUAN OK" como o trabalhador
            if (!argumentos.Contains("--json")) return Task.FromResult(new IaExecucao(2, "", "o Studio pede a malha em --json", false));
            linha?.Invoke("PROGRESSO 0.3 gerando a forma");
            var no = System.Text.Json.Nodes.JsonNode.Parse(TripoBoneco ? MalhaBoneco() : MalhaDensa())!.AsObject();
            no.Remove("colors");
            File.WriteAllText(Arg("--saida"), no.ToJsonString());
            linha?.Invoke("HUNYUAN OK");
            return Task.FromResult(new IaExecucao(0, "HUNYUAN OK", "", false));
        }
        if (script == "stableaudio_efeitos.py")
        {
            using JsonDocument p = JsonDocument.Parse(File.ReadAllText(argumentos[1]));
            UltimoPedidoEfeito = p.RootElement.Clone();
            File.WriteAllBytes(argumentos[2], WavEstereo(44100, p.RootElement.GetProperty("segundos").GetDouble()));
            linha?.Invoke("STABLEAUDIO OK");
            return Task.FromResult(new IaExecucao(0, "STABLEAUDIO OK", "", false));
        }
        if (script == "kokoro_falas.py")
        {
            using JsonDocument p = JsonDocument.Parse(File.ReadAllText(Arg("--pedido")));
            string dir = p.RootElement.GetProperty("saida").GetString()!;
            foreach (JsonElement f in p.RootElement.GetProperty("falas").EnumerateArray())
            {
                File.WriteAllBytes(Path.Combine(dir, f.GetProperty("id").GetString()! + ".wav"), WavEstereo(24000, 1.0));
            }
            return Task.FromResult(new IaExecucao(0, """{"ok": true}""", "", false));
        }
        return Task.FromResult(new IaExecucao(1, "", "programa desconhecido", false));
    }

    /// <summary>Imagem colorida (gradiente + círculo) num fundo branco: bem mais de 16 cores.</summary>
    internal static byte[] Imagem(int side, bool textura)
    {
        using var bmp = new SKBitmap(side, side);
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int dx = x - side / 2, dy = y - side / 2;
                bool inside = textura || dx * dx + dy * dy < side * side / 9;
                bmp.SetPixel(x, y, inside ? new SKColor((byte)(x * 255 / side), (byte)(y * 255 / side), (byte)((x + y) * 127 / side)) : SKColors.White);
            }
        }
        using SKData d = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return d.ToArray();
    }

    /// <summary>Uma esfera de ~2000 triângulos com cor por vértice, Y para cima (como o trabalhador do TripoSR grava).</summary>
    internal static string MalhaDensa()
    {
        var pos = new List<float>();
        var faces = new List<int>();
        var cols = new List<int>();
        const int rings = 24, segs = 40;
        for (int r = 0; r <= rings; r++)
        {
            double th = Math.PI * r / rings;
            for (int s = 0; s < segs; s++)
            {
                double ph = 2 * Math.PI * s / segs;
                pos.AddRange([(float)(0.3 * Math.Sin(th) * Math.Cos(ph)), (float)(0.5 * Math.Cos(th)), (float)(0.3 * Math.Sin(th) * Math.Sin(ph))]);
                cols.AddRange([200, 100 + r * 4, 50]);
            }
        }
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segs; s++)
            {
                int a = r * segs + s, b = r * segs + (s + 1) % segs, c = (r + 1) * segs + s, d = (r + 1) * segs + (s + 1) % segs;
                faces.AddRange([a, c, b, b, c, d]);
            }
        }
        return JsonSerializer.Serialize(new { positions = pos, faces, colors = cols, up = "y" });
    }

    /// <summary>
    /// Um boneco de caixas em pose T (pernas separadas, tronco, cabeça e os braços abertos na horizontal), com 1 de
    /// altura e cor por vértice, nos eixos que o trabalhador do TripoSR grava: Y para cima, a frente da imagem em +X e o
    /// lado esquerdo da imagem em +Z. Cada face das caixas é dividida em 6×6 (uns 4.700 triângulos).
    /// </summary>
    /// <remarks>Com <paramref name="bracosCaidos"/> os braços descem colados ao tronco até a coxa (fora da pose T: o caso
    /// da DT-231, em que o ajuste pelas medidas não acha o tronco na barriga).</remarks>
    internal static string MalhaBoneco(bool bracosCaidos = false)
    {
        var pos = new List<float>();
        var faces = new List<int>();
        var cols = new List<int>();
        // as caixas no espaço do jogo de PS2 (Y para cima, a frente em +Z, a esquerda do boneco em +X): min, max, cor
        var caixas = new List<(Vector3 A, Vector3 B, (int, int, int) C)>();
        foreach (float s in new[] { -1f, 1f })
        {
            caixas.Add((new Vector3(s * 0.08f - 0.05f, 0, -0.05f), new Vector3(s * 0.08f + 0.05f, 0.48f, 0.05f), (50, 60, 110))); // a perna
            caixas.Add((new Vector3(s * 0.08f - 0.05f, 0, 0.05f), new Vector3(s * 0.08f + 0.05f, 0.04f, 0.10f), (90, 60, 30))); // o pé
            if (bracosCaidos) caixas.Add((new Vector3(s > 0 ? 0.155f : -0.215f, 0.40f, -0.03f), new Vector3(s > 0 ? 0.215f : -0.155f, 0.82f, 0.03f), (60, 80, 120))); // o braço caído
            else caixas.Add((new Vector3(s > 0 ? 0.15f : -0.48f, 0.76f, -0.03f), new Vector3(s > 0 ? 0.48f : -0.15f, 0.82f, 0.03f), (60, 80, 120))); // o braço
        }
        caixas.Add((new Vector3(-0.15f, 0.48f, -0.08f), new Vector3(0.15f, 0.84f, 0.08f), (60, 80, 120))); // o tronco
        caixas.Add((new Vector3(-0.07f, 0.84f, -0.08f), new Vector3(0.07f, 1f, 0.08f), (200, 160, 120))); // a cabeça
        const int n = 6;
        foreach (var (a, b, c) in caixas)
        {
            // as 6 faces: (eixo da normal, sinal)
            for (int eixo = 0; eixo < 3; eixo++)
            {
                foreach (int sinal in new[] { -1, 1 })
                {
                    int u = (eixo + 1) % 3, v = (eixo + 2) % 3;
                    int base0 = pos.Count / 3;
                    for (int i = 0; i <= n; i++)
                    {
                        for (int j = 0; j <= n; j++)
                        {
                            var q = new float[3];
                            q[eixo] = sinal > 0 ? b[eixo] : a[eixo];
                            q[u] = a[u] + (b[u] - a[u]) * i / n;
                            q[v] = a[v] + (b[v] - a[v]) * j / n;
                            // do espaço do jogo para o do trabalhador: (x, y, z) → (z, y, -x)
                            pos.AddRange([q[2], q[1], -q[0]]);
                            cols.AddRange([c.Item1, c.Item2, c.Item3]);
                        }
                    }
                    for (int i = 0; i < n; i++)
                    {
                        for (int j = 0; j < n; j++)
                        {
                            int p0 = base0 + i * (n + 1) + j, p1 = p0 + n + 1, p2 = p0 + 1, p3 = p1 + 1;
                            // a volta para fora (a mesma conta do Primitives: a normal (b-a)x(c-a) para fora)
                            if (sinal > 0) faces.AddRange([p0, p1, p2, p2, p1, p3]);
                            else faces.AddRange([p0, p2, p1, p2, p3, p1]);
                        }
                    }
                }
            }
        }
        return JsonSerializer.Serialize(new { positions = pos, faces, colors = cols, up = "y" });
    }

    /// <summary>
    /// Uma esfera de uns <paramref name="vertices"/> vértices com a UV de cada canto (como o trabalhador do Stable Fast 3D
    /// grava: 6 números por face, V de cima para baixo), Y para cima, sem cores.
    /// </summary>
    internal static string MalhaComUv(int vertices)
    {
        int segs = Math.Max(4, (int)Math.Sqrt(vertices * 2.0)), rings = Math.Max(2, vertices / segs);
        var pos = new List<float>();
        var faces = new List<int>();
        var uvs = new List<float>();
        for (int r = 0; r <= rings; r++)
        {
            double th = Math.PI * r / rings;
            for (int s = 0; s <= segs; s++)
            {
                double ph = 2 * Math.PI * s / segs;
                pos.AddRange([(float)(0.3 * Math.Sin(th) * Math.Cos(ph)), (float)(0.5 * Math.Cos(th)), (float)(0.3 * Math.Sin(th) * Math.Sin(ph))]);
            }
        }
        int W = segs + 1;
        float U(int i) => (i % W) / (float)segs;
        float V(int i) => (i / W) / (float)rings;
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segs; s++)
            {
                int a = r * W + s, b = a + 1, c = a + W, d = c + 1;
                foreach (int[] t in new[] { new[] { a, c, b }, new[] { b, c, d } })
                {
                    faces.AddRange(t);
                    foreach (int i in t) uvs.AddRange([U(i), V(i)]);
                }
            }
        }
        return JsonSerializer.Serialize(new { positions = pos, faces, uvs, up = "y" });
    }

    internal static byte[] WavEstereo(int rate, double seconds)
    {
        int n = (int)(rate * seconds);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + n * 4);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)2);
        w.Write(rate);
        w.Write(rate * 4);
        w.Write((short)4);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(n * 4);
        for (int i = 0; i < n; i++)
        {
            short v = (short)(8000 * Math.Sin(2 * Math.PI * 440 * i / rate));
            w.Write(v);
            w.Write(v);
        }
        w.Flush();
        return ms.ToArray();
    }
}
