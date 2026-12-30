using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Ps2;

/// <summary>Caixa bloqueadora conservadora (parede/edifício fechado) usada no cálculo offline de PVS entre chunks.</summary>
public sealed record OclusorPvs(string Nome, Vector3 Min, Vector3 Max);

/// <summary>Parâmetros do fatiador de mundo aberto (<c>world_baker</c>) para o PS2.</summary>
public sealed class OpcoesWorldBaker
{
    public float TamanhoChunkMetros { get; set; } = 16.0f;
    public float DistanciaVisivelMetros { get; set; } = 64.0f;
    public float DistanciaHlodMetros { get; set; } = 28.0f;
    public float RazaoHlod { get; set; } = 0.25f;
    public int MinTriangulosParaHlod { get; set; } = 12;
    public int OrcamentoChunkBytes { get; set; } = 512 * 1024;
    public bool PreservarQuinasHlod { get; set; } = true;
    /// <summary>Empacota seções de malha usando <c>VertCompacto20</c> (20 B/vértice, flag <see cref="Ps2WorldBaker.SecFlagVertCompacto"/>).</summary>
    public bool UsarVertCompacto20 { get; set; }
}

/// <summary>Resumo de um chunk espacial assado em <c>.vchk</c> alinhado em 128B (DMA/VIF).</summary>
public sealed record ChunkAssadoPs2(
    int Id,
    int CelulaX,
    int CelulaZ,
    string ArquivoVchk,
    float[] Min,
    float[] Max,
    float[] Centro,
    int TriangulosCheio,
    int TriangulosHlod,
    int BytesTotal,
    uint Crc32,
    bool EstouraOrcamento,
    IReadOnlyList<int> VisiveisIds);

/// <summary>Manifesto serializável (<c>manifesto_streaming.json</c>) lido pelo Editor, CLI e pipeline de streaming.</summary>
public sealed record ManifestoStreamingPs2(
    int Versao,
    float TamanhoChunkMetros,
    float DistanciaVisivelMetros,
    float DistanciaHlodMetros,
    int OrcamentoChunkBytes,
    int ParesVisiveis,
    int ParesBloqueados,
    int ParesTotais,
    int TriangulosEntrada,
    int TriangulosTotalHlod,
    double ReducaoHlodPercentual,
    IReadOnlyList<ChunkAssadoPs2> Chunks,
    IReadOnlyList<string> Alertas);

/// <summary>Resultado completo do bake de mundo aberto (chunks <c>.vchk</c> + PVS + HLOD + manifesto + Lua).</summary>
public sealed record ResultadoWorldBaker(
    string PastaSaida,
    string CaminhoManifestoJson,
    string CaminhoLuaHelper,
    IReadOnlyList<ChunkAssadoPs2> Chunks,
    int ParesVisiveis,
    int ParesBloqueados,
    int ParesTotais,
    int TriangulosEntrada,
    int TriangulosTotalHlod,
    double ReducaoHlodPercentual,
    IReadOnlyList<string> Alertas);

/// <summary>
/// Compilador offline de mundo aberto (<c>world_baker</c>) para o PlayStation 2:
/// <list type="bullet">
/// <item>Fatia a geometria em grade espacial XZ de chunks determinísticos (<c>.vchk</c>, magic <c>VCHK</c>,
/// cabeçalho de 32B, tabela de seções de 32B, offsets múltiplos de 128B, payload múltiplo de 16B QWC e CRC32 IEEE
/// compatível byte a byte com <c>Vkt_PakValidate</c> em <c>realismo_ps2.c</c>);</item>
/// <item>Calcula matriz PVS (Potentially Visible Set) conservadora e simétrica por feixe de raios contra oclusores AABB;</item>
/// <item>Gera automaticamente malhas HLOD simplificadas via <see cref="Otimizacao.ReduzirQualidade"/> em seção marcada com
/// <see cref="SecFlagDistantHlod"/>;</item>
/// <item>Emite <c>manifesto_streaming.json</c> e <c>streaming_pvs.lua</c> (zero alocação em tempo de quadro).</item>
/// </list>
/// </summary>
public static class Ps2WorldBaker
{
    public const uint MagicVchk = 0x4B484356u; // "VCHK" little-endian (idêntico a VKT_MAGIC_CHK)
    public const uint SecMeshVu1 = 1u;
    public const uint SecTexClut = 2u;
    public const uint SecCollision = 3u;
    public const uint SecEntities = 4u;
    public const uint SecAudioMeta = 5u;

    public const uint SecFlagResidentVram = 0x01u;
    public const uint SecFlagDoubleBuf = 0x02u;
    public const uint SecFlagDistantHlod = 0x04u;
    public const uint SecFlagVertCompacto = 0x08u;

    private static readonly JsonSerializerOptions s_jsonOpts = new() { WriteIndented = true };

    /// <summary>
    /// Fatia <paramref name="malha"/> em chunks espaciais XZ, calcula PVS conservador contra <paramref name="oclusores"/>,
    /// gera HLOD por chunk e grava arquivos <c>.vchk</c>, <c>manifesto_streaming.json</c> e <c>streaming_pvs.lua</c>.
    /// </summary>
    public static ResultadoWorldBaker AssarMundo(
        SceneMesh malha,
        string pastaSaida,
        IReadOnlyList<OclusorPvs>? oclusores = null,
        OpcoesWorldBaker? opcoes = null)
    {
        ArgumentNullException.ThrowIfNull(malha);
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaSaida);

        OpcoesWorldBaker op = opcoes ?? new OpcoesWorldBaker();
        float tamChunk = Math.Max(2.0f, op.TamanhoChunkMetros);
        float distVis = Math.Max(tamChunk, op.DistanciaVisivelMetros);
        float distHlod = Math.Clamp(op.DistanciaHlodMetros, tamChunk * 0.5f, distVis);
        float razaoHlod = Math.Clamp(op.RazaoHlod, 0.05f, 0.90f);
        int minTrisHlod = Math.Max(4, op.MinTriangulosParaHlod);
        int orcamento = Math.Max(4096, op.OrcamentoChunkBytes);

        Directory.CreateDirectory(pastaSaida);
        var alertas = new List<string>();
        IReadOnlyList<OclusorPvs> caixas = oclusores ?? [];

        // 1. Agrupa triângulos por célula espacial XZ usando o centroide da face
        var grupos = new Dictionary<(int Cx, int Cz), List<MeshTriangle>>();
        foreach (MeshTriangle t in malha.Triangles)
        {
            if (t.I0 < 0 || t.I1 < 0 || t.I2 < 0 ||
                t.I0 >= malha.Positions.Count || t.I1 >= malha.Positions.Count || t.I2 >= malha.Positions.Count)
                continue;
            Vector3 c = (malha.Positions[t.I0] + malha.Positions[t.I1] + malha.Positions[t.I2]) / 3f;
            int cx = (int)MathF.Floor(c.X / tamChunk);
            int cz = (int)MathF.Floor(c.Z / tamChunk);
            if (!grupos.TryGetValue((cx, cz), out var lista))
                grupos[(cx, cz)] = lista = [];
            lista.Add(t);
        }

        // Ordenação determinística (cz, cx) -> IDs estáveis entre builds
        List<(int Cx, int Cz, SceneMesh Cheio, SceneMesh Hlod, Vector3 Min, Vector3 Max, Vector3 Centro)> celulas = [];
        int trisHlodTotal = 0;

        foreach (var kv in grupos.OrderBy(k => k.Key.Cz).ThenBy(k => k.Key.Cx))
        {
            SceneMesh chunkCheio = ExtrairSubMalha(malha, kv.Value, $"chunk_{kv.Key.Cx}_{kv.Key.Cz}");
            var (mn, mx) = chunkCheio.Bounds();
            Vector3 centro = (mn + mx) * 0.5f;

            SceneMesh chunkHlod = chunkCheio;
            if (chunkCheio.Triangles.Count >= minTrisHlod)
            {
                int alvo = Math.Max(4, (int)MathF.Round(chunkCheio.Triangles.Count * razaoHlod));
                if (alvo < chunkCheio.Triangles.Count)
                {
                    SceneMesh red = Otimizacao.ReduzirQualidade(
                        chunkCheio,
                        alvo,
                        preservarQuinas: op.PreservarQuinasHlod,
                        preservarUvSeams: true);
                    if (red.Triangles.Count > 0 && red.Triangles.Count < chunkCheio.Triangles.Count)
                        chunkHlod = red;
                }
            }
            trisHlodTotal += chunkHlod.Triangles.Count;
            celulas.Add((kv.Key.Cx, kv.Key.Cz, chunkCheio, chunkHlod, mn, mx, centro));
        }

        int n = celulas.Count;
        var visivel = new bool[n, n];
        int paresTotais = 0;
        int paresVisiveis = 0;
        int paresBloqueados = 0;

        // 2. Matriz PVS conservadora e simétrica entre todos os pares de chunks
        for (int i = 0; i < n; i++)
        {
            visivel[i, i] = true;
            for (int j = i + 1; j < n; j++)
            {
                paresTotais++;
                float dist = Vector3.Distance(celulas[i].Centro, celulas[j].Centro);
                bool podeVer;
                if (dist > distVis)
                {
                    podeVer = false;
                }
                else
                {
                    podeVer = FeixeEncontraLinhaLivre(
                        celulas[i].Min, celulas[i].Max,
                        celulas[j].Min, celulas[j].Max,
                        caixas);
                }

                visivel[i, j] = podeVer;
                visivel[j, i] = podeVer;
                if (podeVer) paresVisiveis++;
                else paresBloqueados++;
            }
        }

        // 3. Serialização de cada chunk em arquivo .vchk (128B-align, QWC-16B, CRC32 IEEE)
        var chunksOut = new List<ChunkAssadoPs2>(n);
        for (int i = 0; i < n; i++)
        {
            var cel = celulas[i];
            var pvsLista = new List<int>();
            for (int j = 0; j < n; j++)
                if (visivel[i, j]) pvsLista.Add(j);

            string nomeArq = string.Create(CultureInfo.InvariantCulture, $"chunk_{cel.Cx}_{cel.Cz}.vchk");
            string caminhoArq = Path.Combine(pastaSaida, nomeArq);

            bool compactoCheio = op.UsarVertCompacto20 && cel.Cheio.Positions.Count <= 65535;
            bool compactoHlod = op.UsarVertCompacto20 && cel.Hlod.Positions.Count <= 65535;
            byte[] secCheio = compactoCheio ? SerializarMalhaChunkCompacto(cel.Cheio) : SerializarMalhaChunk(cel.Cheio);
            byte[] secHlod = compactoHlod ? SerializarMalhaChunkCompacto(cel.Hlod) : SerializarMalhaChunk(cel.Hlod);
            byte[] secCol = SerializarCaixaColisao(cel.Min, cel.Max, (uint)(i + 1));
            byte[] secEnt = SerializarPvsChunk(i, cel.Cx, cel.Cz, pvsLista);

            (uint Tipo, uint Flags, byte[] Dados)[] secoes =
            [
                (SecMeshVu1, SecFlagDoubleBuf | (compactoCheio ? SecFlagVertCompacto : 0u), secCheio),
                (SecMeshVu1, SecFlagDistantHlod | (compactoHlod ? SecFlagVertCompacto : 0u), secHlod),
                (SecCollision, 0u, secCol),
                (SecEntities, 0u, secEnt)
            ];

            byte[] vchk = MontarContenedorVchk(secoes, out uint crc);
            File.WriteAllBytes(caminhoArq, vchk);

            bool estoura = vchk.Length > orcamento;
            if (estoura)
            {
                alertas.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Chunk {nomeArq} ({vchk.Length / 1024} KB) ultrapassou o orçamento de streaming ({orcamento / 1024} KB)."));
            }

            chunksOut.Add(new ChunkAssadoPs2(
                Id: i,
                CelulaX: cel.Cx,
                CelulaZ: cel.Cz,
                ArquivoVchk: nomeArq,
                Min: [MathF.Round(cel.Min.X, 3), MathF.Round(cel.Min.Y, 3), MathF.Round(cel.Min.Z, 3)],
                Max: [MathF.Round(cel.Max.X, 3), MathF.Round(cel.Max.Y, 3), MathF.Round(cel.Max.Z, 3)],
                Centro: [MathF.Round(cel.Centro.X, 3), MathF.Round(cel.Centro.Y, 3), MathF.Round(cel.Centro.Z, 3)],
                TriangulosCheio: cel.Cheio.Triangles.Count,
                TriangulosHlod: cel.Hlod.Triangles.Count,
                BytesTotal: vchk.Length,
                Crc32: crc,
                EstouraOrcamento: estoura,
                VisiveisIds: pvsLista));
        }

        int trisEntrada = malha.Triangles.Count;
        double reducaoPct = trisEntrada > 0
            ? Math.Round(Math.Max(0.0, (1.0 - (double)trisHlodTotal / trisEntrada) * 100.0), 1)
            : 0.0;

        var manifesto = new ManifestoStreamingPs2(
            Versao: 1,
            TamanhoChunkMetros: tamChunk,
            DistanciaVisivelMetros: distVis,
            DistanciaHlodMetros: distHlod,
            OrcamentoChunkBytes: orcamento,
            ParesVisiveis: paresVisiveis,
            ParesBloqueados: paresBloqueados,
            ParesTotais: paresTotais,
            TriangulosEntrada: trisEntrada,
            TriangulosTotalHlod: trisHlodTotal,
            ReducaoHlodPercentual: reducaoPct,
            Chunks: chunksOut,
            Alertas: alertas);

        string manifestoPath = Path.Combine(pastaSaida, "manifesto_streaming.json");
        File.WriteAllText(manifestoPath, JsonSerializer.Serialize(manifesto, s_jsonOpts), new UTF8Encoding(false));

        string luaPath = Path.Combine(pastaSaida, "streaming_pvs.lua");
        File.WriteAllText(luaPath, GerarLuaStreamingPvs(manifesto), new UTF8Encoding(false));

        return new ResultadoWorldBaker(
            Path.GetFullPath(pastaSaida),
            Path.GetFullPath(manifestoPath),
            Path.GetFullPath(luaPath),
            chunksOut,
            paresVisiveis,
            paresBloqueados,
            paresTotais,
            trisEntrada,
            trisHlodTotal,
            reducaoPct,
            alertas);
    }

    /// <summary>
    /// Valida integridade binária de um chunk <c>.vchk</c> com as mesmas regras de <c>Vkt_PakValidate</c> em <c>realismo_ps2.c</c>.
    /// </summary>
    public static (bool Valido, string Diagnostico) ValidarChunkVchk(ReadOnlySpan<byte> chk)
    {
        if (chk.Length < 32) return (false, "Arquivo menor que o cabeçalho VktPakHeader (32 bytes).");
        if ((chk.Length & 127) != 0) return (false, $"Tamanho total ({chk.Length}) não é múltiplo de 128 bytes.");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(chk[0..4]);
        if (magic != MagicVchk) return (false, $"Magic inválido: 0x{magic:X8} (esperado 0x{MagicVchk:X8} 'VCHK').");

        ushort verMaj = BinaryPrimitives.ReadUInt16LittleEndian(chk[4..6]);
        if (verMaj != 1) return (false, $"Versão principal incompatível: {verMaj}.");

        uint secCount = BinaryPrimitives.ReadUInt32LittleEndian(chk[8..12]);
        uint totalBytes = BinaryPrimitives.ReadUInt32LittleEndian(chk[12..16]);
        uint crcGravado = BinaryPrimitives.ReadUInt32LittleEndian(chk[16..20]);

        if (secCount > 1024u) return (false, $"section_count excessivo ({secCount}).");
        if (totalBytes != (uint)chk.Length) return (false, $"total_bytes ({totalBytes}) difere do arquivo ({chk.Length}).");

        uint tableEnd = 32u + secCount * 32u;
        if (tableEnd > totalBytes) return (false, "Tabela de seções ultrapassa o arquivo.");

        uint crcCalc = Ps2RealismoEngine.Crc32Vkt(chk[32..]);
        if (crcCalc != crcGravado) return (false, $"CRC32 divergente: gravado 0x{crcGravado:X8} != calculado 0x{crcCalc:X8}.");

        for (int i = 0; i < secCount; i++)
        {
            ReadOnlySpan<byte> s = chk.Slice(32 + i * 32, 32);
            uint off = BinaryPrimitives.ReadUInt32LittleEndian(s[8..12]);
            uint sz = BinaryPrimitives.ReadUInt32LittleEndian(s[12..16]);
            uint pad = BinaryPrimitives.ReadUInt32LittleEndian(s[16..20]);
            if ((off & 127u) != 0u) return (false, $"Seção {i} desalinhada: offset {off} não é múltiplo de 128.");
            if ((pad & 15u) != 0u || pad < sz) return (false, $"Seção {i} com padded_size inválido ({pad} < {sz} ou não múltiplo de 16).");
            if (off < tableEnd) return (false, $"Seção {i} sobrepõe a tabela de cabeçalho ({off} < {tableEnd}).");
            if (off + pad > totalBytes) return (false, $"Seção {i} estoura o fim do chunk.");
        }

        return (true, string.Create(CultureInfo.InvariantCulture, $"VCHK íntegro: {totalBytes} bytes (128B-align), {secCount} seções QWC-16B, CRC32=0x{crcCalc:X8}."));
    }

    /// <summary>
    /// Monta uma malha agregada a partir das salas de um projeto PS2 (<c>cena.json</c>) e executa <see cref="AssarMundo"/>.
    /// Usa caixas <c>Colide &amp;&amp; BloqueiaRaio</c> grandes como oclusores conservadores.
    /// </summary>
    public static ResultadoWorldBaker AssarProjetoPs2(string projectDir, string? pastaSaida = null, OpcoesWorldBaker? opcoes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        string outDir = pastaSaida ?? Path.Combine(projectDir, "build", "streaming_chunks");
        var malha = new SceneMesh { Name = "mundo_ps2" };
        var oclusores = new List<OclusorPvs>();

        if (Directory.Exists(projectDir) && Ps2Projeto.EhPs2(projectDir))
        {
            List<SalaCena> salas = Ps2Cena.Ler(projectDir);
            foreach (SalaCena s in salas)
            {
                foreach (ObjetoCena o in s.Objetos)
                {
                    float r = Math.Max(0.25f, o.Escala * 0.5f);
                    AdicionarCaixa(malha, new Vector3(o.X - r, o.Y, o.Z - r), new Vector3(o.X + r, o.Y + r * 2f, o.Z + r), 180, 180, 188);
                    if (o.Colide && o.BloqueiaRaio && r >= 1.5f)
                        oclusores.Add(new OclusorPvs(o.Modelo, new Vector3(o.X - r, o.Y, o.Z - r), new Vector3(o.X + r, o.Y + r * 2f, o.Z + r)));
                }
            }
        }

        if (malha.Triangles.Count == 0)
            AdicionarCaixa(malha, new Vector3(-2f, 0f, -2f), new Vector3(2f, 2f, 2f), 160, 160, 168);

        return AssarMundo(malha, outDir, oclusores, opcoes);
    }

    /// <summary>Gera um helper Lua determinístico (zero alocação por quadro) para consultar chunks ativos e HLOD.</summary>
    public static string GerarLuaStreamingPvs(ManifestoStreamingPs2 manifesto)
    {
        ArgumentNullException.ThrowIfNull(manifesto);
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("-- Gerado automaticamente pelo Ps2WorldBaker (world_baker / PVS + HLOD)");
        sb.AppendLine("-- Uso: local ativos, hlods = StreamingPvs.consultar(px, pz)");
        sb.AppendLine("local StreamingPvs = {");
        sb.AppendLine(ci, $"    tamanho_chunk = {manifesto.TamanhoChunkMetros:0.00},");
        sb.AppendLine(ci, $"    dist_visivel = {manifesto.DistanciaVisivelMetros:0.00},");
        sb.AppendLine(ci, $"    dist_hlod = {manifesto.DistanciaHlodMetros:0.00},");
        sb.AppendLine("    chunks = {");
        foreach (ChunkAssadoPs2 c in manifesto.Chunks)
        {
            string pvs = string.Join(", ", c.VisiveisIds.Select(id => (id + 1).ToString(ci)));
            sb.AppendLine(ci, $"        [{c.Id + 1}] = {{ id = {c.Id}, arq = \"{c.ArquivoVchk}\", cx = {c.Centro[0]:0.000}, cy = {c.Centro[1]:0.000}, cz = {c.Centro[2]:0.000}, minx = {c.Min[0]:0.000}, maxx = {c.Max[0]:0.000}, minz = {c.Min[2]:0.000}, maxz = {c.Max[2]:0.000}, tris = {c.TriangulosCheio}, hlod_tris = {c.TriangulosHlod}, bytes = {c.BytesTotal}, pvs = {{ {pvs} }} }},");
        }
        sb.AppendLine("    },");
        sb.AppendLine("    _ativos = {},");
        sb.AppendLine("    _hlods = {},");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("function StreamingPvs.achar_chunk(px, pz)");
        sb.AppendLine("    local melhor, melhor_d2 = nil, 1e30");
        sb.AppendLine("    for i = 1, #StreamingPvs.chunks do");
        sb.AppendLine("        local c = StreamingPvs.chunks[i]");
        sb.AppendLine("        if px >= c.minx and px <= c.maxx and pz >= c.minz and pz <= c.maxz then");
        sb.AppendLine("            return c");
        sb.AppendLine("        end");
        sb.AppendLine("        local dx, dz = px - c.cx, pz - c.cz");
        sb.AppendLine("        local d2 = dx * dx + dz * dz");
        sb.AppendLine("        if d2 < melhor_d2 then melhor_d2, melhor = d2, c end");
        sb.AppendLine("    end");
        sb.AppendLine("    return melhor");
        sb.AppendLine("end");
        sb.AppendLine();
        sb.AppendLine("function StreamingPvs.consultar(px, pz)");
        sb.AppendLine("    local a, h = StreamingPvs._ativos, StreamingPvs._hlods");
        sb.AppendLine("    local na, nh = 0, 0");
        sb.AppendLine("    local atual = StreamingPvs.achar_chunk(px, pz)");
        sb.AppendLine("    if not atual then return a, 0, h, 0 end");
        sb.AppendLine("    local dh2 = StreamingPvs.dist_hlod * StreamingPvs.dist_hlod");
        sb.AppendLine("    for i = 1, #atual.pvs do");
        sb.AppendLine("        local v = StreamingPvs.chunks[atual.pvs[i]]");
        sb.AppendLine("        local dx, dz = v.cx - px, v.cz - pz");
        sb.AppendLine("        if (dx * dx + dz * dz) <= dh2 then");
        sb.AppendLine("            na = na + 1; a[na] = v.id");
        sb.AppendLine("        else");
        sb.AppendLine("            nh = nh + 1; h[nh] = v.id");
        sb.AppendLine("        end");
        sb.AppendLine("    end");
        sb.AppendLine("    return a, na, h, nh");
        sb.AppendLine("end");
        sb.AppendLine();
        sb.AppendLine("return StreamingPvs");
        return sb.ToString();
    }

    private static SceneMesh ExtrairSubMalha(SceneMesh origem, List<MeshTriangle> tris, string nome)
    {
        var r = new SceneMesh { Name = nome, SourceImage = origem.SourceImage };
        var mapa = new Dictionary<int, int>();
        int Map(int i)
        {
            if (!mapa.TryGetValue(i, out int n))
            {
                n = r.Positions.Count;
                mapa[i] = n;
                r.Positions.Add(origem.Positions[i]);
            }
            return n;
        }
        foreach (MeshTriangle t in tris)
            r.Triangles.Add(t with { I0 = Map(t.I0), I1 = Map(t.I1), I2 = Map(t.I2) });
        return r;
    }

    private static bool FeixeEncontraLinhaLivre(
        Vector3 minA, Vector3 maxA,
        Vector3 minB, Vector3 maxB,
        IReadOnlyList<OclusorPvs> oclusores)
    {
        if (oclusores.Count == 0) return true;

        Span<Vector3> ptsA = stackalloc Vector3[5];
        Span<Vector3> ptsB = stackalloc Vector3[5];
        PreencherAmostras(minA, maxA, ptsA);
        PreencherAmostras(minB, maxB, ptsB);

        // PVS conservador: se QUALQUER raio do feixe estiver livre, mantém visível (evita pop-in de parede).
        for (int i = 0; i < ptsA.Length; i++)
        {
            for (int j = 0; j < ptsB.Length; j++)
            {
                Vector3 de = ptsA[i];
                Vector3 ate = ptsB[j];
                bool bloqueado = false;
                for (int k = 0; k < oclusores.Count; k++)
                {
                    if (SegmentoCruzaAabb(de, ate, oclusores[k].Min, oclusores[k].Max))
                    {
                        bloqueado = true;
                        break;
                    }
                }
                if (!bloqueado) return true;
            }
        }
        return false;
    }

    private static void PreencherAmostras(Vector3 mn, Vector3 mx, Span<Vector3> dst)
    {
        Vector3 c = (mn + mx) * 0.5f;
        Vector3 ext = (mx - mn) * 0.35f;
        dst[0] = c;
        dst[1] = new Vector3(c.X - ext.X, c.Y, c.Z - ext.Z);
        dst[2] = new Vector3(c.X + ext.X, c.Y, c.Z - ext.Z);
        dst[3] = new Vector3(c.X - ext.X, c.Y, c.Z + ext.Z);
        dst[4] = new Vector3(c.X + ext.X, c.Y, c.Z + ext.Z);
    }

    private static bool SegmentoCruzaAabb(Vector3 de, Vector3 ate, Vector3 mn, Vector3 mx)
    {
        // Se uma das pontas está dentro do oclusor, não trata como bloqueio externo conservador
        if (PontoDentro(de, mn, mx) || PontoDentro(ate, mn, mx)) return false;

        Vector3 dir = ate - de;
        float t0 = 0f;
        float t1 = 1f;

        if (!Slab(de.X, dir.X, mn.X, mx.X, ref t0, ref t1)) return false;
        if (!Slab(de.Y, dir.Y, mn.Y, mx.Y, ref t0, ref t1)) return false;
        if (!Slab(de.Z, dir.Z, mn.Z, mx.Z, ref t0, ref t1)) return false;
        return t0 <= t1;
    }

    private static bool PontoDentro(Vector3 p, Vector3 mn, Vector3 mx) =>
        p.X >= mn.X && p.X <= mx.X && p.Y >= mn.Y && p.Y <= mx.Y && p.Z >= mn.Z && p.Z <= mx.Z;

    private static bool Slab(float o, float d, float mn, float mx, ref float t0, ref float t1)
    {
        if (MathF.Abs(d) < 1e-6f) return o >= mn && o <= mx;
        float inv = 1f / d;
        float a = (mn - o) * inv;
        float b = (mx - o) * inv;
        if (a > b) (a, b) = (b, a);
        t0 = MathF.Max(t0, a);
        t1 = MathF.Min(t1, b);
        return t0 <= t1;
    }

    private static byte[] SerializarMalhaChunk(SceneMesh m)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(m.Positions.Count);
        bw.Write(m.Triangles.Count);
        bw.Write(0);
        bw.Write(0);
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = m.Positions[i];
            bw.Write(p.X);
            bw.Write(p.Y);
            bw.Write(p.Z);
            bw.Write(1.0f);
        }
        for (int i = 0; i < m.Triangles.Count; i++)
        {
            MeshTriangle t = m.Triangles[i];
            bw.Write(t.I0);
            bw.Write(t.I1);
            bw.Write(t.I2);
            bw.Write(t.R);
            bw.Write(t.G);
            bw.Write(t.B);
            bw.Write((byte)255);
        }
        while (ms.Length % 16 != 0) bw.Write((byte)0);
        return ms.ToArray();
    }

    /// <summary>
    /// Serializa a malha do chunk no layout compacto <c>VertCompacto20</c> (20 bytes/vértice, compatível byte-a-byte com
    /// <c>vert_compacto.h</c>): cabeçalho 16 B (<c>vertexCount</c>, <c>triCount</c>, <c>escalaPos</c>, <c>flags=1</c>) +
    /// vértices 20 B + índices <c>uint16</c>.
    /// </summary>
    private static byte[] SerializarMalhaChunkCompacto(SceneMesh m)
    {
        float maxAbs = 1.0f;
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = m.Positions[i];
            maxAbs = MathF.Max(maxAbs, MathF.Max(MathF.Abs(p.X), MathF.Max(MathF.Abs(p.Y), MathF.Abs(p.Z))));
        }
        float escalaPos = Math.Clamp(32760.0f / maxAbs, 1.0f, 1024.0f);

        var normais = new Vector3[m.Positions.Count];
        var cores = new (int R, int G, int B, int C)[m.Positions.Count];
        var uvs = new Vector2[m.Positions.Count];
        var uvTem = new bool[m.Positions.Count];
        foreach (MeshTriangle t in m.Triangles)
        {
            if (t.I0 < 0 || t.I1 < 0 || t.I2 < 0 ||
                t.I0 >= m.Positions.Count || t.I1 >= m.Positions.Count || t.I2 >= m.Positions.Count)
                continue;
            Vector3 n = Vector3.Cross(m.Positions[t.I1] - m.Positions[t.I0], m.Positions[t.I2] - m.Positions[t.I0]);
            if (n.LengthSquared() > 1e-12f) n = Vector3.Normalize(n);
            foreach (int idx in (ReadOnlySpan<int>)[t.I0, t.I1, t.I2])
            {
                normais[idx] += n;
                cores[idx] = (cores[idx].R + t.R, cores[idx].G + t.G, cores[idx].B + t.B, cores[idx].C + 1);
            }
            if (t.Uv is { } tuv)
            {
                if (!uvTem[t.I0]) { uvs[t.I0] = tuv.A; uvTem[t.I0] = true; }
                if (!uvTem[t.I1]) { uvs[t.I1] = tuv.B; uvTem[t.I1] = true; }
                if (!uvTem[t.I2]) { uvs[t.I2] = tuv.C; uvTem[t.I2] = true; }
            }
        }

        static short Q15(float v) => (short)Math.Clamp((int)MathF.Round(v * 32767.0f), short.MinValue, short.MaxValue);
        static short Q12(float v) => (short)Math.Clamp((int)MathF.Round(v * 4096.0f), short.MinValue, short.MaxValue);
        static short P16(float v, float s) => (short)Math.Clamp((int)MathF.Round(v * s), short.MinValue, short.MaxValue);

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write((uint)m.Positions.Count);
        bw.Write((uint)m.Triangles.Count);
        bw.Write(escalaPos);
        bw.Write(1u); // flags = 1 (VertCompacto20)

        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = m.Positions[i];
            Vector3 n = normais[i].LengthSquared() > 1e-12f ? Vector3.Normalize(normais[i]) : Vector3.UnitY;
            byte r = cores[i].C > 0 ? (byte)Math.Clamp(cores[i].R / cores[i].C, 0, 255) : (byte)128;
            byte g = cores[i].C > 0 ? (byte)Math.Clamp(cores[i].G / cores[i].C, 0, 255) : (byte)128;
            byte b = cores[i].C > 0 ? (byte)Math.Clamp(cores[i].B / cores[i].C, 0, 255) : (byte)128;
            Vector2 uv = uvs[i];

            bw.Write(P16(p.X, escalaPos));
            bw.Write(P16(p.Y, escalaPos));
            bw.Write(P16(p.Z, escalaPos));
            bw.Write(Q15(n.X));
            bw.Write(Q15(n.Y));
            bw.Write(Q15(n.Z));
            bw.Write(r);
            bw.Write(g);
            bw.Write(b);
            bw.Write((byte)128);
            bw.Write(Q12(uv.X));
            bw.Write(Q12(uv.Y));
        }

        foreach (MeshTriangle t in m.Triangles)
        {
            bw.Write((ushort)Math.Clamp(t.I0, 0, ushort.MaxValue));
            bw.Write((ushort)Math.Clamp(t.I1, 0, ushort.MaxValue));
            bw.Write((ushort)Math.Clamp(t.I2, 0, ushort.MaxValue));
        }
        while (ms.Length % 16 != 0) bw.Write((byte)0);
        return ms.ToArray();
    }

    private static byte[] SerializarCaixaColisao(Vector3 mn, Vector3 mx, uint id)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        // VktRayBox16 (32 bytes = 2 qwords alinhados a 16B)
        bw.Write(mn.X);
        bw.Write(mn.Y);
        bw.Write(mn.Z);
        bw.Write(3u);
        bw.Write(mx.X);
        bw.Write(mx.Y);
        bw.Write(mx.Z);
        bw.Write(id);
        return ms.ToArray();
    }

    private static byte[] SerializarPvsChunk(int id, int cx, int cz, List<int> visiveis)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(id);
        bw.Write(cx);
        bw.Write(cz);
        bw.Write(visiveis.Count);
        foreach (int vid in visiveis) bw.Write(vid);
        while (ms.Length % 16 != 0) bw.Write((byte)0);
        return ms.ToArray();
    }

    private static byte[] MontarContenedorVchk((uint Tipo, uint Flags, byte[] Dados)[] secoes, out uint crc)
    {
        int headerAndTable = 32 + secoes.Length * 32;
        int cursor = Alinhar(headerAndTable, 128);
        var offsets = new int[secoes.Length];
        var padded = new int[secoes.Length];

        for (int i = 0; i < secoes.Length; i++)
        {
            cursor = Alinhar(cursor, 128);
            offsets[i] = cursor;
            padded[i] = Math.Max(16, Alinhar(secoes[i].Dados.Length, 16));
            cursor += padded[i];
        }

        int totalBytes = Alinhar(cursor, 128);
        var buf = new byte[totalBytes];

        for (int i = 0; i < secoes.Length; i++)
        {
            Span<byte> ent = buf.AsSpan(32 + i * 32, 32);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[0..4], secoes[i].Tipo);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[4..8], secoes[i].Flags);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[8..12], (uint)offsets[i]);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[12..16], (uint)secoes[i].Dados.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[16..20], (uint)padded[i]);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[20..24], 0u);
            secoes[i].Dados.CopyTo(buf.AsSpan(offsets[i], secoes[i].Dados.Length));
        }

        crc = Ps2RealismoEngine.Crc32Vkt(buf.AsSpan(32));
        Span<byte> hdr = buf.AsSpan(0, 32);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[0..4], MagicVchk);
        BinaryPrimitives.WriteUInt16LittleEndian(hdr[4..6], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(hdr[6..8], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[8..12], (uint)secoes.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[12..16], (uint)totalBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[16..20], crc);
        return buf;
    }

    private static void AdicionarCaixa(SceneMesh m, Vector3 mn, Vector3 mx, byte r, byte g, byte b)
    {
        int i = m.Positions.Count;
        m.Positions.AddRange([
            new(mn.X, mn.Y, mn.Z), new(mx.X, mn.Y, mn.Z),
            new(mx.X, mx.Y, mn.Z), new(mn.X, mx.Y, mn.Z),
            new(mn.X, mn.Y, mx.Z), new(mx.X, mn.Y, mx.Z),
            new(mx.X, mx.Y, mx.Z), new(mn.X, mx.Y, mx.Z)
        ]);
        int[] f = [0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 0, 4, 7, 0, 7, 3, 1, 2, 6, 1, 6, 5];
        for (int k = 0; k < f.Length; k += 3)
            m.Triangles.Add(new MeshTriangle(i + f[k], i + f[k + 1], i + f[k + 2], r, g, b));
    }

    private static int Alinhar(int valor, int alinhamento) =>
        (valor + alinhamento - 1) & ~(alinhamento - 1);
}
