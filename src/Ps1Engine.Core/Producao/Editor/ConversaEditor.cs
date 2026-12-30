using System.Globalization;
using System.Numerics;
using System.Text.Json;
using SkiaSharp;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>O que a conversa da textura devolve: a textura nova (já com o resto intacto) e a máscara usada.</summary>
public sealed record RepinturaResultado(byte[] Textura, byte[] Mascara, string PromptImagem, int TexelsMudados);

/// <summary>
/// A conversa do editor (itens 53c e 53d): a pessoa toca numa parte e escreve um pedido. As IAs locais só propõem; o
/// Studio confere e mostra antes de aplicar.
/// <list type="bullet">
/// <item><b>A malha</b> (<see cref="PedirOperacoesAsync"/>): o Qwen (llama.cpp, com a resposta presa ao esquema JSON)
/// devolve uma lista de <see cref="OperacaoMalha"/>, que <see cref="MalhaOps.Conferir"/> confere.</item>
/// <item><b>A textura</b> (<see cref="RepintarAsync"/>): a máscara sai do S,T dos triângulos da parte; o Qwen passa o pedido
/// para um pedido de imagem em inglês; o stable-diffusion.cpp (FLUX ou SD 1.5) repinta a imagem com a máscara
/// (<c>--init-img</c>, <c>--mask</c>, <c>--strength</c>); e o resultado é colado só dentro da máscara (fora dela, os texels
/// ficam iguais aos de antes, conferido).</item>
/// </list>
/// </summary>
public sealed class ConversaEditor(IaFerramentas f, IIaExecutor x)
{
    public TimeSpan Limite { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// O modelo de texto: o Qwen2.5-Coder-14B quando está instalado (o mesmo do script Lua do PS2; o pequeno errou as
    /// listas e não traduziu na prova com as IAs de verdade), senão o Qwen2.5-1.5B.
    /// </summary>
    public string ModeloTexto { get; set; } = File.Exists(f.Modelo(Ps2.Ps2ScriptIa.Modelo)) ? Ps2.Ps2ScriptIa.Modelo : IaFerramentas.ModeloTexto;

    /// <summary>De onde veio a última lista: "pelo texto" (o intérprete próprio) ou "pela IA" (o Qwen).</summary>
    public string UltimaOrigem { get; private set; } = "";

    private async Task<IaExecucao> Rodar(string programa, List<string> args, CancellationToken ct)
    {
        IaExecucao r = await x.RodarAsync(programa, args, null, Limite, ct).ConfigureAwait(false);
        if (r.Estourou) throw new IaException($"{Path.GetFileName(programa)} passou de {Limite.TotalMinutes:0} min e foi parado.");
        if (r.Saida != 0)
        {
            string last = string.Join(" | ", r.Erros.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(3));
            throw new IaException($"{Path.GetFileName(programa)} terminou com erro ({r.Saida}): {last}");
        }
        return r;
    }

    private async Task<string> Texto(string sistema, string usuario, string esquema, int semente, int max, CancellationToken ct)
    {
        string schema = Path.Combine(Path.GetTempPath(), $"ps1ed_esquema_{Guid.NewGuid():N}.json");
        File.WriteAllText(schema, esquema);
        try
        {
            string prompt = "<|im_start|>system\n" + sistema + "<|im_end|>\n<|im_start|>user\n" + usuario + "<|im_end|>\n<|im_start|>assistant\n";
            IaExecucao r = await Rodar(f.Llama, ["-m", f.Modelo(ModeloTexto), "-p", prompt, "-n", max.ToString(CultureInfo.InvariantCulture), "-no-cnv", "--no-display-prompt",
                "-jf", schema, "-s", semente.ToString(CultureInfo.InvariantCulture), "--temp", "0.3", "-ngl", "99"], ct).ConfigureAwait(false);
            return r.Texto;
        }
        finally
        {
            File.Delete(schema);
        }
    }

    /// <summary>O texto de sistema da conversa da malha: as operações, a parte tocada e as partes e regiões que existem.</summary>
    public static string SistemaMalha(PersonagemEditavel p, string alvo)
    {
        EsqueletoEditado e = p.Edicao;
        string ops = string.Join("; ", MalhaOps.Conhecidas.Select(kv => string.Create(CultureInfo.InvariantCulture, $"{kv.Key} = {kv.Value.Texto}, valor de {kv.Value.Min:0.##} a {kv.Value.Max:0.##}")));
        return "Voce edita um personagem 3D de um jogo de PlayStation. Responda so com JSON: uma lista de operacoes. " +
               "Use so estas operacoes: " + ops + ". " +
               "O campo alvo e o nome exato de uma parte ou regiao. A pessoa tocou em: " + alvo + ". " +
               "Partes: " + string.Join(", ", e.Ossos.Select(o => o.Nome)) + ". Regioes: " + string.Join(", ", e.Regioes.Select(r => r.Nome)) + ". " +
               "Use espelhar quando a pessoa pedir os dois lados. Nao invente nomes. Exemplos: " +
               "\"engrossa um pouco\" -> {\"operacoes\":[{\"op\":\"engrossar\",\"alvo\":\"" + alvo + "\",\"valor\":1.12}]}; " +
               "\"deixa os dois mais finos\" -> {\"operacoes\":[{\"op\":\"afinar\",\"alvo\":\"" + alvo + "\",\"valor\":0.85},{\"op\":\"espelhar\",\"alvo\":\"\",\"valor\":1}]}; " +
               "\"bem mais comprido\" -> {\"operacoes\":[{\"op\":\"alongar\",\"alvo\":\"" + alvo + "\",\"valor\":1.4}]}.";
    }

    /// <summary>
    /// 53d: o pedido escrito (ex.: "engrossa o bíceps") sobre a parte <paramref name="alvo"/> vira a lista de operações,
    /// que volta conferida: <paramref name="problemas"/> diz o que não vale (a lista não é aplicada aqui).
    /// </summary>
    public async Task<(List<OperacaoMalha> Ops, List<string> Problemas)> PedirOperacoesAsync(PersonagemEditavel p, string alvo, string pedido,
        BibliotecaPartes? biblioteca = null, int semente = 7, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(pedido)) throw new IaException("Escreva o que quer mudar na parte (ex.: \"engrossa o bíceps\").");
        // o intérprete próprio primeiro (as palavras comuns); a IA só quando ele não entende
        if (MalhaOps.Interpretar(pedido, alvo) is { } doTexto)
        {
            UltimaOrigem = "pelo texto";
            return (doTexto, MalhaOps.Conferir(p, doTexto, biblioteca));
        }
        UltimaOrigem = "pela IA";
        string saida = await Texto(SistemaMalha(p, alvo), pedido.Trim(), MalhaOps.Esquema(), semente, 500, ct).ConfigureAwait(false);
        List<OperacaoMalha> ops = MalhaOps.Ler(saida);
        // a parte tocada vale quando a IA deixa o alvo vazio
        ops = [.. ops.Select(o => o.Alvo.Length == 0 && o.Op is not ("espelhar" or "por_peca" or "tirar_peca") ? o with { Alvo = alvo } : o)];
        return (ops, MalhaOps.Conferir(p, ops, biblioteca));
    }

    /// <summary>
    /// A máscara da parte na textura (<paramref name="lado"/>×<paramref name="lado"/>, 0..1): os triângulos com peso
    /// médio acima de 0,3 na região ou no osso de edição, alargada 2 texels e com a borda suave.
    /// </summary>
    public static float[] Mascara(PersonagemEditavel p, string alvo, int lado)
    {
        EsqueletoEditado e = p.Edicao;
        float[] w = e.Regiao(alvo) is int r and >= 0 ? e.PesoRegiao(r, p.Pos)
            : e.Osso(alvo) is int b and >= 0 ? e.PesoParte(b, p.Pos.Count)
            : throw new IaException($"\"{alvo}\" não é uma parte nem uma região deste personagem.");
        var m = new float[lado * lado];
        for (int t = 0; t < p.Tris.Count; t++)
        {
            if (p.St[t] is not { } s) continue;
            var (a, bb, c) = p.Tris[t];
            if ((w[a] + w[bb] + w[c]) / 3 <= 0.3f) continue;
            PaletaFaixas.Rasterizar(s[0] * lado, s[1] * lado, s[2] * lado, lado, (xx, yy) => m[yy * lado + xx] = 1);
        }
        // alarga 2 texels (as costuras do S,T) e suaviza a borda (uma média 3×3, duas vezes)
        for (int passo = 0; passo < 2; passo++)
        {
            var n = (float[])m.Clone();
            for (int y = 0; y < lado; y++)
                for (int xx = 0; xx < lado; xx++)
                    if (m[y * lado + xx] < 1)
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int qx = xx + dx, qy = y + dy;
                                if (qx >= 0 && qy >= 0 && qx < lado && qy < lado && m[qy * lado + qx] >= 1) n[y * lado + xx] = 1;
                            }
            m = n;
        }
        for (int passo = 0; passo < 2; passo++)
        {
            var n = new float[m.Length];
            for (int y = 0; y < lado; y++)
                for (int xx = 0; xx < lado; xx++)
                {
                    float s = 0;
                    int k = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int qx = xx + dx, qy = y + dy;
                            if (qx < 0 || qy < 0 || qx >= lado || qy >= lado) continue;
                            s += m[qy * lado + qx];
                            k++;
                        }
                    n[y * lado + xx] = MathF.Max(m[y * lado + xx] >= 1 && passo == 0 ? 1 : 0, s / k);
                }
            m = n;
        }
        return m;
    }

    private static byte[] Png(SKBitmap b)
    {
        using SKImage im = SKImage.FromBitmap(b);
        using SKData d = im.Encode(SKEncodedImageFormat.Png, 100);
        return d.ToArray();
    }

    /// <summary>
    /// 53c: repinta só a textura da parte <paramref name="alvo"/> pelo pedido (ex.: "camisa rasgada"). <paramref name="forca"/>
    /// é o quanto a IA de imagem muda (o <c>--strength</c>, de 0,2 a 1). Devolve a textura nova (não aplica).
    /// </summary>
    public async Task<RepinturaResultado> RepintarAsync(PersonagemEditavel p, string alvo, string pedido, int semente = 7, float forca = 0.75f, CancellationToken ct = default)
    {
        if (p.Textura == null) throw new IaException("Este personagem não tem textura (os prontos do Studio usam a cor de cada triângulo): use as cores das faixas ou a conversa da malha.");
        if (string.IsNullOrWhiteSpace(pedido)) throw new IaException("Escreva o que quer pintar (ex.: \"cicatriz no rosto\").");
        forca = Math.Clamp(forca, 0.2f, 1f);
        using SKBitmap orig = SKBitmap.Decode(p.Textura) ?? throw new IaException("A textura não abre.");
        int lado = orig.Width;
        float[] mask = Mascara(p, alvo, lado);
        if (mask.All(v => v <= 0)) throw new IaException($"A parte \"{alvo}\" não tem triângulos com textura.");
        // o pedido de imagem em inglês (o Qwen traduz e enxuga)
        const string esq = "{\"type\":\"object\",\"properties\":{\"prompt\":{\"type\":\"string\",\"maxLength\":160}},\"required\":[\"prompt\"]}";
        const string sistema = "Voce traduz pedidos do portugues para o INGLES, para uma IA de imagem. Responda so com JSON. O prompt tem de estar " +
            "em INGLES (nenhuma palavra em portugues), palavras simples, descrevendo a textura de uma parte de um personagem (sem cenario). " +
            "Exemplo: Parte: Peito. Pedido: camisa rasgada -> {\"prompt\":\"torn shirt on the chest\"}. " +
            "Exemplo: Parte: Rosto. Pedido: cicatriz na bochecha -> {\"prompt\":\"face with a scar on the cheek\"}.";
        string saida = await Texto(sistema, $"Parte: {alvo}. Pedido: {pedido.Trim()}", esq, semente, 120, ct).ConfigureAwait(false);
        string promptIa;
        try
        {
            int a = saida.IndexOf('{'), b = saida.LastIndexOf('}');
            using JsonDocument d = JsonDocument.Parse(saida[a..(b + 1)]);
            promptIa = d.RootElement.GetProperty("prompt").GetString()?.Trim() ?? "";
        }
        catch (Exception ex) when (ex is JsonException or ArgumentOutOfRangeException or KeyNotFoundException)
        {
            throw new IaException("A IA de texto não devolveu o pedido de imagem.");
        }
        if (promptIa.Length == 0) throw new IaException("A IA de texto devolveu um pedido de imagem vazio.");
        promptIa += ", game character texture, hand painted, same lighting";
        // a imagem de entrada e a máscara em 512 (o tamanho que a IA de imagem usa)
        string dir = Path.Combine(Path.GetTempPath(), $"ps1ed_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string ini = Path.Combine(dir, "entrada.png"), msk = Path.Combine(dir, "mascara.png"), outp = Path.Combine(dir, "saida.png");
            using (SKBitmap g = orig.Resize(new SKImageInfo(512, 512), SKFilterQuality.High)) File.WriteAllBytes(ini, Png(g));
            using (var mb = new SKBitmap(lado, lado))
            {
                for (int i = 0; i < mask.Length; i++)
                {
                    byte v = (byte)Math.Clamp(mask[i] * 255, 0, 255);
                    mb.SetPixel(i % lado, i / lado, new SKColor(v, v, v));
                }
                using SKBitmap g = mb.Resize(new SKImageInfo(512, 512), SKFilterQuality.High);
                File.WriteAllBytes(msk, Png(g));
            }
            List<string> args = IaOrquestrador.ArgsImagem(f, promptIa, semente, outp);
            args.AddRange(["-i", ini, "--mask", msk, "--strength", forca.ToString("0.00", CultureInfo.InvariantCulture)]);
            await Rodar(f.Sd, args, ct).ConfigureAwait(false);
            if (!File.Exists(outp)) throw new IaException("A IA de imagem terminou sem gravar a imagem.");
            using SKBitmap gerada0 = SKBitmap.Decode(File.ReadAllBytes(outp)) ?? throw new IaException("A imagem da IA não abre.");
            using SKBitmap gerada = gerada0.Resize(new SKImageInfo(lado, lado), SKFilterQuality.High);
            // a colagem: dentro da máscara a nova, fora a velha (exata)
            using var r = new SKBitmap(lado, lado);
            int mudados = 0;
            for (int i = 0; i < mask.Length; i++)
            {
                int xx = i % lado, yy = i / lado;
                SKColor o = orig.GetPixel(xx, yy);
                if (mask[i] <= 0)
                {
                    r.SetPixel(xx, yy, o);
                    continue;
                }
                SKColor nn = gerada.GetPixel(xx, yy);
                Vector3 v = Vector3.Lerp(new Vector3(o.Red, o.Green, o.Blue), new Vector3(nn.Red, nn.Green, nn.Blue), mask[i]);
                var c = new SKColor((byte)MathF.Round(v.X), (byte)MathF.Round(v.Y), (byte)MathF.Round(v.Z), o.Alpha);
                if (c != o) mudados++;
                r.SetPixel(xx, yy, c);
            }
            using var mOut = new SKBitmap(lado, lado);
            for (int i = 0; i < mask.Length; i++)
            {
                byte v = (byte)Math.Clamp(mask[i] * 255, 0, 255);
                mOut.SetPixel(i % lado, i / lado, new SKColor(v, v, v));
            }
            return new RepinturaResultado(Png(r), Png(mOut), promptIa, mudados);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }
}
