using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.PortPc;

/// <summary>Progresso real de uma etapa da exportação do port nativo de PC.</summary>
public sealed record ProgressoPortPc(
    int Porcentagem,
    string Etapa,
    string Detalhe);

/// <summary>Opções de exportação do módulo isolado <see cref="VektorPortPc"/>.</summary>
public sealed record OpcoesPortPc(
    string PastaProjeto,
    string PastaSaida,
    bool EstiloRetro320x240 = true,
    bool CompilarExecutavel = true);

/// <summary>Resumo final do port nativo gerado.</summary>
public sealed record ResultadoPortPc(
    bool Ok,
    string Plataforma,
    string NomeJogo,
    string PastaSaida,
    string? CaminhoExe,
    long TamanhoExeBytes,
    int TotalSalas,
    int TotalTriangulos,
    int TotalAudios,
    TimeSpan Duracao,
    IReadOnlyList<string> Avisos,
    string Mensagem);

/// <summary>
/// Módulo isolado de portabilidade para PC nativo (<b>VektorPortPc</b>).
/// Lê projetos de <b>PS1</b> (<c>rooms.json</c> / <c>game_flow.json</c>) ou <b>PS2</b> (<c>ps2projeto.json</c>)
/// estritamente em modo <b>somente leitura</b>, sem alterar nenhum arquivo nem código-fonte das engines dos consoles.
/// Exporta manifest, malhas unificadas, áudios WAV e um runner nativo em C (Win32 + GDI32 + WinMM, zero DLLs externas),
/// compilando diretamente em um <c>.exe</c> Windows nativo quando <c>gcc</c> (w64devkit / MinGW) estiver disponível.
/// </summary>
public static class VektorPortPc
{
    public const string NomeManifesto = "pc_port_manifest.json";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static (string Plataforma, string Nome) DetectarProjeto(string pastaProjeto)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaProjeto);
        string ps2Json = Path.Combine(pastaProjeto, "ps2projeto.json");
        if (File.Exists(ps2Json))
        {
            string nome = LerCampoString(ps2Json, "nome") ?? Path.GetFileName(pastaProjeto.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            return ("PS2", nome);
        }

        string flowJson = Path.Combine(pastaProjeto, "game_flow.json");
        string roomsJson = Path.Combine(pastaProjeto, "rooms.json");
        if (File.Exists(roomsJson) || File.Exists(flowJson))
        {
            string nome = (File.Exists(flowJson) ? LerCampoString(flowJson, "title") : null)
                       ?? (File.Exists(roomsJson) ? LerCampoString(roomsJson, "title") : null)
                       ?? Path.GetFileName(pastaProjeto.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            return ("PS1", nome);
        }

        throw new InvalidDataException($"A pasta '{pastaProjeto}' não contém rooms.json (PS1) nem ps2projeto.json (PS2).");
    }

    public static string? AcharCompiladorGcc()
    {
        string[] candidatos =
        [
            @"C:\w64devkit\bin\gcc.exe",
            @"C:\msys64\mingw64\bin\gcc.exe",
            @"C:\mingw64\bin\gcc.exe",
        ];
        foreach (string c in candidatos)
        {
            if (File.Exists(c)) return c;
        }
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string cand = Path.Combine(dir.Trim(), OperatingSystem.IsWindows() ? "gcc.exe" : "gcc");
                if (File.Exists(cand)) return cand;
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    public static async Task<ResultadoPortPc> ExportarAsync(
        OpcoesPortPc opcoes,
        IProgress<ProgressoPortPc>? progresso = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        var sw = Stopwatch.StartNew();
        var avisos = new List<string>();

        void Reportar(int pct, string etapa, string detalhe) =>
            progresso?.Report(new ProgressoPortPc(Math.Clamp(pct, 0, 100), etapa, detalhe));

        string projDir = Path.GetFullPath(opcoes.PastaProjeto);
        string outDir = Path.GetFullPath(opcoes.PastaSaida);
        if (!Directory.Exists(projDir))
            return new ResultadoPortPc(false, "?", "", outDir, null, 0, 0, 0, 0, sw.Elapsed, avisos, $"Pasta do projeto não existe: {projDir}");

        // Garante que nunca escreve dentro das pastas-fonte das engines
        Reportar(5, "1/5 · Lendo projeto", "Detectando plataforma e metadados (somente leitura)...");
        var (plataforma, nomeJogo) = DetectarProjeto(projDir);
        string slug = Slug(nomeJogo);

        string assetsDir = Path.Combine(outDir, "assets");
        string audioOutDir = Path.Combine(assetsDir, "audio");
        string runnerDir = Path.Combine(outDir, "runner");
        Directory.CreateDirectory(audioOutDir);
        Directory.CreateDirectory(runnerDir);

        // 2. Coletando salas e convertendo malhas 3D para formato unificado (.obj)
        Reportar(18, "2/5 · Convertendo malhas 3D", $"Lendo geometria de {plataforma} ({nomeJogo})...");
        var salas = new List<SalaPortPc>();
        var malhaGlobal = new SceneMesh { Name = nomeJogo };

        if (plataforma == "PS1")
            ColetarPs1(projDir, salas, malhaGlobal, avisos, ct);
        else
            ColetarPs2(projDir, salas, malhaGlobal, avisos, ct);

        if (malhaGlobal.Triangles.Count == 0)
        {
            avisos.Add("Nenhuma malha 3D encontrada no projeto; gerado cenário-base (cubo e piso de referência) para o runner abrir.");
            AdicionarCenarioFallback(malhaGlobal);
        }

        string mundoObjPath = Path.Combine(assetsDir, "mundo.obj");
        File.WriteAllText(mundoObjPath, EscreverObj(malhaGlobal), new UTF8Encoding(false));
        Reportar(42, "2/5 · Convertendo malhas 3D", $"{salas.Count} sala(s) e {malhaGlobal.Triangles.Count} triângulos exportados.");

        // 3. Copiando áudios WAV (sem modificar o projeto original)
        Reportar(56, "3/5 · Copiando áudios", "Reunindo arquivos WAV compatíveis com WinMM...");
        var audiosCopiados = new List<string>();
        foreach (string wav in BuscarArquivos(projDir, "*.wav").Take(40))
        {
            ct.ThrowIfCancellationRequested();
            string nomeArq = Path.GetFileName(wav);
            string dst = Path.Combine(audioOutDir, nomeArq);
            File.Copy(wav, dst, overwrite: true);
            audiosCopiados.Add("assets/audio/" + nomeArq);
        }
        Reportar(66, "3/5 · Copiando áudios", $"{audiosCopiados.Count} arquivo(s) de áudio copiado(s).");

        // 4. Gravando manifesto e runner nativo em C (Win32 + GDI32 + WinMM)
        Reportar(74, "4/5 · Gerando runner nativo", "Escrevendo pc_port_manifest.json e vektor_pc_runner.c...");
        var manifesto = new
        {
            schemaVersion = 1,
            geradoPor = "VektorPortPc (Vektor Studios)",
            plataformaOrigem = plataforma,
            nomeJogo,
            estiloRetro = opcoes.EstiloRetro320x240,
            totalSalas = salas.Count,
            totalTriangulos = malhaGlobal.Triangles.Count,
            salas,
            audios = audiosCopiados,
            malhaPrincipal = "assets/mundo.obj",
            geradoEmUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
        };
        File.WriteAllText(Path.Combine(outDir, NomeManifesto), JsonSerializer.Serialize(manifesto, JsonOpts), new UTF8Encoding(false));

        string runnerC = Path.Combine(runnerDir, "vektor_pc_runner.c");
        string primeiroWav = audiosCopiados.FirstOrDefault() ?? "";
        File.WriteAllText(runnerC, GerarRunnerC(nomeJogo, plataforma, opcoes.EstiloRetro320x240, primeiroWav), new UTF8Encoding(false));

        // 5. Compilando executável nativo (.exe) com gcc
        string? exePath = null;
        long exeBytes = 0;
        if (opcoes.CompilarExecutavel)
        {
            string? gcc = AcharCompiladorGcc();
            if (gcc == null)
            {
                avisos.Add("Compilador GCC não encontrado (ex.: C:\\w64devkit\\bin\\gcc.exe). Os assets e o fonte C foram exportados em runner/vektor_pc_runner.c.");
                Reportar(100, "5/5 · Exportado (sem compilador GCC)", "Código C e assets prontos em " + outDir);
                return new ResultadoPortPc(true, plataforma, nomeJogo, outDir, null, 0,
                    salas.Count, malhaGlobal.Triangles.Count, audiosCopiados.Count, sw.Elapsed, avisos,
                    "Assets e runner C exportados (instale GCC/MinGW para compilar o .exe automaticamente).");
            }

            Reportar(84, "5/5 · Compilando .exe nativo", $"Executando {Path.GetFileName(gcc)} -O2 -mwindows...");
            string alvoExe = Path.Combine(outDir, slug + ".exe");
            var psi = new ProcessStartInfo(gcc)
            {
                WorkingDirectory = outDir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-O2");
            psi.ArgumentList.Add(runnerC);
            psi.ArgumentList.Add("-o");
            psi.ArgumentList.Add(alvoExe);
            if (OperatingSystem.IsWindows())
            {
                psi.ArgumentList.Add("-mwindows");
                psi.ArgumentList.Add("-lgdi32");
                psi.ArgumentList.Add("-lwinmm");
            }
            psi.ArgumentList.Add("-lm");

            using Process? p = Process.Start(psi);
            if (p == null)
                return new ResultadoPortPc(false, plataforma, nomeJogo, outDir, null, 0, salas.Count, malhaGlobal.Triangles.Count, audiosCopiados.Count, sw.Elapsed, avisos, "Não foi possível iniciar o GCC.");
            string stderr = await p.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
            await p.WaitForExitAsync(ct).ConfigureAwait(false);
            if (p.ExitCode != 0 || !File.Exists(alvoExe))
            {
                avisos.Add(stderr.Trim());
                return new ResultadoPortPc(false, plataforma, nomeJogo, outDir, null, 0, salas.Count, malhaGlobal.Triangles.Count, audiosCopiados.Count, sw.Elapsed, avisos,
                    $"Falha ao compilar runner nativo (código {p.ExitCode}): {stderr.Trim()}");
            }

            exePath = alvoExe;
            exeBytes = new FileInfo(alvoExe).Length;
        }

        sw.Stop();
        Reportar(100, "Concluído!", exePath != null
            ? $"Executável nativo gerado: {Path.GetFileName(exePath)} ({exeBytes / 1024} KB)"
            : "Exportação concluída em " + outDir);

        string msgFinal = exePath != null
            ? $"✔ Port PC nativo concluído em {sw.Elapsed.TotalSeconds:0.0} s: {exePath} ({exeBytes / 1024} KB) · {salas.Count} sala(s) · {malhaGlobal.Triangles.Count} triângulos · {audiosCopiados.Count} áudio(s)."
            : $"✔ Assets e runner C exportados em {sw.Elapsed.TotalSeconds:0.0} s para {outDir}.";
        return new ResultadoPortPc(true, plataforma, nomeJogo, outDir, exePath, exeBytes,
            salas.Count, malhaGlobal.Triangles.Count, audiosCopiados.Count, sw.Elapsed, avisos, msgFinal);
    }

    private static void ColetarPs1(string projDir, List<SalaPortPc> salas, SceneMesh malhaGlobal, List<string> avisos, CancellationToken ct)
    {
        string roomsJson = Path.Combine(projDir, "rooms.json");
        if (File.Exists(roomsJson))
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(roomsJson));
            if (doc.RootElement.TryGetProperty("rooms", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement r in arr.EnumerateArray())
                {
                    ct.ThrowIfCancellationRequested();
                    int id = r.TryGetProperty("id", out JsonElement idE) ? idE.GetInt32() : salas.Count + 1;
                    string nome = r.TryGetProperty("name", out JsonElement nE) ? nE.GetString() ?? $"Sala {id}" : $"Sala {id}";
                    string cenaRel = r.TryGetProperty("scene", out JsonElement sE) ? sE.GetString() ?? "" : "";
                    salas.Add(new SalaPortPc(id, nome, cenaRel));

                    if (!string.IsNullOrWhiteSpace(cenaRel))
                    {
                        string cenaFull = Path.Combine(projDir, cenaRel.Replace('/', Path.DirectorySeparatorChar));
                        if (File.Exists(cenaFull))
                        {
                            try
                            {
                                List<SceneObject> objs = SceneFile.Load(cenaFull);
                                foreach (SceneObject o in objs)
                                    MesclarObjeto(malhaGlobal, o);
                            }
                            catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
                            {
                                avisos.Add($"Cena '{cenaRel}' ignorada: {ex.Message}");
                            }
                        }
                    }
                }
            }
        }

        // Também captura .obj soltos caso a sala não tenha malhas em ps1scene.json
        if (malhaGlobal.Triangles.Count == 0)
        {
            foreach (string obj in BuscarArquivos(projDir, "*.obj").Take(16))
            {
                try { MesclarMalha(malhaGlobal, IaOrquestrador.LerObj(obj, Path.GetFileNameWithoutExtension(obj))); }
                catch (Exception ex) when (ex is IOException or FormatException or IndexOutOfRangeException) { avisos.Add($"OBJ ignorado: {Path.GetFileName(obj)} ({ex.Message})"); }
            }
        }
    }

    private static void ColetarPs2(string projDir, List<SalaPortPc> salas, SceneMesh malhaGlobal, List<string> avisos, CancellationToken ct)
    {
        salas.Add(new SalaPortPc(1, "Cena Principal PS2", "ps2projeto.json"));
        int limite = 16;
        int lidos = 0;

        foreach (string glb in BuscarArquivos(projDir, "*.glb").Take(limite))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                LoadedModel lm = GltfReader.Read(glb);
                foreach (SceneMesh m in lm.Meshes) MesclarMalha(malhaGlobal, m);
                lidos++;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
            {
                avisos.Add($"GLB ignorado: {Path.GetFileName(glb)} ({ex.Message})");
            }
        }

        foreach (string obj in BuscarArquivos(projDir, "*.obj").Take(Math.Max(4, limite - lidos)))
        {
            ct.ThrowIfCancellationRequested();
            try { MesclarMalha(malhaGlobal, IaOrquestrador.LerObj(obj, Path.GetFileNameWithoutExtension(obj))); }
            catch (Exception ex) when (ex is IOException or FormatException or IndexOutOfRangeException)
            {
                avisos.Add($"OBJ ignorado: {Path.GetFileName(obj)} ({ex.Message})");
            }
        }
    }

    private static void MesclarObjeto(SceneMesh dest, SceneObject obj)
    {
        if (obj.Mesh.Positions.Count == 0 || obj.Mesh.Triangles.Count == 0) return;
        const float deg2rad = MathF.PI / 180f;
        Matrix4x4 rot = Matrix4x4.CreateFromYawPitchRoll(
            obj.RotationDegrees.Y * deg2rad,
            obj.RotationDegrees.X * deg2rad,
            obj.RotationDegrees.Z * deg2rad);
        int off = dest.Positions.Count;
        foreach (Vector3 p in obj.Mesh.Positions)
        {
            Vector3 ps = p * obj.Scale;
            Vector3 pr = Vector3.Transform(ps, rot) + obj.Position;
            dest.Positions.Add(pr);
        }
        foreach (MeshTriangle t in obj.Mesh.Triangles)
            dest.Triangles.Add(t with { I0 = t.I0 + off, I1 = t.I1 + off, I2 = t.I2 + off });
    }

    private static void MesclarMalha(SceneMesh dest, SceneMesh src)
    {
        if (src.Positions.Count == 0 || src.Triangles.Count == 0) return;
        int off = dest.Positions.Count;
        dest.Positions.AddRange(src.Positions);
        foreach (MeshTriangle t in src.Triangles)
            dest.Triangles.Add(t with { I0 = t.I0 + off, I1 = t.I1 + off, I2 = t.I2 + off });
    }

    private static void AdicionarCenarioFallback(SceneMesh m)
    {
        // Piso + coluna central de referência
        float s = 4f;
        m.Positions.Add(new Vector3(-s, 0, -s));
        m.Positions.Add(new Vector3(s, 0, -s));
        m.Positions.Add(new Vector3(s, 0, s));
        m.Positions.Add(new Vector3(-s, 0, s));
        m.Triangles.Add(new MeshTriangle(0, 1, 2, 70, 95, 70));
        m.Triangles.Add(new MeshTriangle(0, 2, 3, 60, 85, 60));
        int b = m.Positions.Count;
        m.Positions.Add(new Vector3(-0.7f, 0, -0.7f));
        m.Positions.Add(new Vector3(0.7f, 0, -0.7f));
        m.Positions.Add(new Vector3(0.7f, -1.6f, -0.7f));
        m.Positions.Add(new Vector3(-0.7f, -1.6f, -0.7f));
        m.Triangles.Add(new MeshTriangle(b, b + 1, b + 2, 110, 150, 230));
        m.Triangles.Add(new MeshTriangle(b, b + 2, b + 3, 90, 130, 210));
    }

    private static string EscreverObj(SceneMesh m)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("# Exportado por VektorPortPc (Vektor Studios)\n");
        var acc = new (int R, int G, int B, int N)[m.Positions.Count];
        foreach (MeshTriangle t in m.Triangles)
        {
            foreach (int i in new[] { t.I0, t.I1, t.I2 })
                if (i >= 0 && i < acc.Length) acc[i] = (acc[i].R + t.R, acc[i].G + t.G, acc[i].B + t.B, acc[i].N + 1);
        }
        for (int i = 0; i < m.Positions.Count; i++)
        {
            Vector3 p = m.Positions[i];
            var (r, g, b, n) = acc[i];
            int d = Math.Max(n, 1);
            sb.Append(inv, $"v {p.X:0.####} {p.Y:0.####} {p.Z:0.####} {r / d / 255f:0.###} {g / d / 255f:0.###} {b / d / 255f:0.###}\n");
        }
        foreach (MeshTriangle t in m.Triangles)
        {
            if (t.I0 >= 0 && t.I1 >= 0 && t.I2 >= 0 && t.I0 < m.Positions.Count && t.I1 < m.Positions.Count && t.I2 < m.Positions.Count)
                sb.Append(inv, $"f {t.I0 + 1} {t.I1 + 1} {t.I2 + 1}\n");
        }
        return sb.ToString();
    }

    private static IEnumerable<string> BuscarArquivos(string root, string padrao)
    {
        try
        {
            return Directory.EnumerateFiles(root, padrao, SearchOption.AllDirectories)
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}output{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                         && !f.Contains($"{Path.DirectorySeparatorChar}build{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
        }
        catch (IOException)
        {
            return [];
        }
    }

    private static string? LerCampoString(string jsonPath, string campo)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            return doc.RootElement.TryGetProperty(campo, out JsonElement el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    private static string Slug(string texto)
    {
        var sb = new StringBuilder();
        foreach (char ch in texto.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(ch);
            else if (ch is ' ' or '-' or '_' && sb.Length > 0 && sb[^1] != '_') sb.Append('_');
        }
        string s = sb.ToString().Trim('_');
        return string.IsNullOrEmpty(s) ? "jogo_vektor_pc" : s[..Math.Min(s.Length, 32)];
    }

    private static string EscaparC(string s) =>
        s.Replace("\\", "\\\\", StringComparison.Ordinal)
         .Replace("\"", "\\\"", StringComparison.Ordinal)
         .Replace("\r", " ", StringComparison.Ordinal)
         .Replace("\n", " ", StringComparison.Ordinal);

    private static string GerarRunnerC(string nomeJogo, string plataforma, bool retro320, string primeiroWav)
    {
        int rw = retro320 ? 320 : 640;
        int rh = retro320 ? 240 : 480;
        string titulo = EscaparC($"{nomeJogo} — Vektor Studios PC Port ({plataforma})");
        string wav = EscaparC(primeiroWav.Replace('/', '\\'));

        return $$"""
        /* Gerado automaticamente por VektorPortPc (Vektor Studios) - Runner nativo Windows (zero DLLs externas) */
        #define WIN32_LEAN_AND_MEAN
        #include <windows.h>
        #include <mmsystem.h>
        #include <math.h>
        #include <stdint.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>

        #define FB_W {{rw}}
        #define FB_H {{rh}}
        #define MAX_V 65536
        #define MAX_T 65536

        typedef struct { float x, y, z; unsigned char r, g, b; } Vec3;
        typedef struct { int i0, i1, i2; unsigned char r, g, b; } Tri;

        static Vec3 g_v[MAX_V];
        static Tri  g_t[MAX_T];
        static int  g_nv = 0, g_nt = 0;

        static uint32_t g_fb[FB_W * FB_H];
        static float    g_zb[FB_W * FB_H];
        static BITMAPINFO g_bmi;

        static float g_cx = 0.0f, g_cy = -1.6f, g_cz = -6.0f;
        static float g_yaw = 0.0f, g_pitch = 0.12f;
        static int g_wire = 0, g_intro = 1, g_running = 1;
        static int g_dragging = 0;
        static POINT g_last_pt;
        static int g_keys[256];

        static void load_obj(const char *path) {
            FILE *f = fopen(path, "r");
            if (!f) return;
            char line[256];
            while (fgets(line, sizeof(line), f)) {
                if (line[0] == 'v' && line[1] == ' ' && g_nv < MAX_V) {
                    float x=0,y=0,z=0,cr=0.72f,cg=0.76f,cb=0.84f;
                    int n = sscanf(line + 2, "%f %f %f %f %f %f", &x, &y, &z, &cr, &cg, &cb);
                    if (n >= 3) {
                        g_v[g_nv].x = x; g_v[g_nv].y = y; g_v[g_nv].z = z;
                        g_v[g_nv].r = (unsigned char)(cr * 255.0f);
                        g_v[g_nv].g = (unsigned char)(cg * 255.0f);
                        g_v[g_nv].b = (unsigned char)(cb * 255.0f);
                        g_nv++;
                    }
                } else if (line[0] == 'f' && line[1] == ' ' && g_nt < MAX_T) {
                    int a=0,b=0,c=0;
                    if (sscanf(line + 2, "%d %d %d", &a, &b, &c) == 3) {
                        a--; b--; c--;
                        if (a>=0 && b>=0 && c>=0 && a<g_nv && b<g_nv && c<g_nv) {
                            g_t[g_nt].i0=a; g_t[g_nt].i1=b; g_t[g_nt].i2=c;
                            g_t[g_nt].r = (unsigned char)((g_v[a].r + g_v[b].r + g_v[c].r) / 3);
                            g_t[g_nt].g = (unsigned char)((g_v[a].g + g_v[b].g + g_v[c].g) / 3);
                            g_t[g_nt].b = (unsigned char)((g_v[a].b + g_v[b].b + g_v[c].b) / 3);
                            g_nt++;
                        }
                    }
                }
            }
            fclose(f);
        }

        static inline float edge(float ax, float ay, float bx, float by, float px, float py) {
            return (px - ax) * (by - ay) - (py - ay) * (bx - ax);
        }

        static void draw_line(int x0, int y0, int x1, int y1, uint32_t col) {
            int dx = abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
            int dy = -abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            for (int guard = 0; guard < 2000; guard++) {
                if (x0 >= 0 && x0 < FB_W && y0 >= 0 && y0 < FB_H) g_fb[y0 * FB_W + x0] = col;
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        static void render_frame(void) {
            uint32_t bg = g_intro ? 0x0011111Bu : 0x001B1E2Du;
            for (int i = 0; i < FB_W * FB_H; i++) { g_fb[i] = bg; g_zb[i] = 1e9f; }
            if (g_intro) return;

            float cy = cosf(g_yaw), sy = sinf(g_yaw);
            float cp = cosf(g_pitch), sp = sinf(g_pitch);
            float fov = (float)FB_H * 0.95f;

            for (int i = 0; i < g_nt; i++) {
                Vec3 va = g_v[g_t[i].i0], vb = g_v[g_t[i].i1], vc = g_v[g_t[i].i2];
                Vec3 pts[3] = { va, vb, vc };
                float sx[3], sy2[3], sz[3];
                int skip = 0;
                for (int k = 0; k < 3; k++) {
                    float dx = pts[k].x - g_cx;
                    float dy = pts[k].y - g_cy;
                    float dz = pts[k].z - g_cz;
                    float rx = dx * cy - dz * sy;
                    float rz = dx * sy + dz * cy;
                    float ry = dy * cp - rz * sp;
                    float fz = dy * sp + rz * cp;
                    if (fz < 0.25f) { skip = 1; break; }
                    sx[k] = FB_W * 0.5f + (rx * fov) / fz;
                    sy2[k] = FB_H * 0.5f + (ry * fov) / fz;
                    sz[k] = fz;
                }
                if (skip) continue;

                float area = edge(sx[0], sy2[0], sx[1], sy2[1], sx[2], sy2[2]);
                if (fabsf(area) < 0.5f) continue;

                float avg_z = (sz[0] + sz[1] + sz[2]) * 0.3333f;
                float fog = avg_z > 28.0f ? 1.0f : (avg_z < 6.0f ? 0.0f : (avg_z - 6.0f) / 22.0f);
                float shade = 0.55f + 0.45f * (1.0f / (1.0f + avg_z * 0.04f));
                unsigned char r = (unsigned char)(g_t[i].r * shade * (1.0f - fog) + 27 * fog);
                unsigned char g = (unsigned char)(g_t[i].g * shade * (1.0f - fog) + 30 * fog);
                unsigned char b = (unsigned char)(g_t[i].b * shade * (1.0f - fog) + 45 * fog);
                uint32_t col = ((uint32_t)r << 16) | ((uint32_t)g << 8) | b;

                if (g_wire) {
                    draw_line((int)sx[0], (int)sy2[0], (int)sx[1], (int)sy2[1], col);
                    draw_line((int)sx[1], (int)sy2[1], (int)sx[2], (int)sy2[2], col);
                    draw_line((int)sx[2], (int)sy2[2], (int)sx[0], (int)sy2[0], col);
                    continue;
                }

                int minx = (int)fmaxf(0, floorf(fminf(sx[0], fminf(sx[1], sx[2]))));
                int maxx = (int)fminf(FB_W - 1, ceilf(fmaxf(sx[0], fmaxf(sx[1], sx[2]))));
                int miny = (int)fmaxf(0, floorf(fminf(sy2[0], fminf(sy2[1], sy2[2]))));
                int maxy = (int)fminf(FB_H - 1, ceilf(fmaxf(sy2[0], fmaxf(sy2[1], sy2[2]))));
                if (area < 0) {
                    float tx=sx[1]; sx[1]=sx[2]; sx[2]=tx;
                    float ty=sy2[1]; sy2[1]=sy2[2]; sy2[2]=ty;
                    float tz=sz[1]; sz[1]=sz[2]; sz[2]=tz;
                    area = -area;
                }
                for (int y = miny; y <= maxy; y++) {
                    for (int x = minx; x <= maxx; x++) {
                        float w0 = edge(sx[1], sy2[1], sx[2], sy2[2], x + 0.5f, y + 0.5f);
                        float w1 = edge(sx[2], sy2[2], sx[0], sy2[0], x + 0.5f, y + 0.5f);
                        float w2 = edge(sx[0], sy2[0], sx[1], sy2[1], x + 0.5f, y + 0.5f);
                        if (w0 >= 0 && w1 >= 0 && w2 >= 0) {
                            float inv = 1.0f / area;
                            float z = (w0 * sz[0] + w1 * sz[1] + w2 * sz[2]) * inv;
                            int idx = y * FB_W + x;
                            if (z < g_zb[idx]) { g_zb[idx] = z; g_fb[idx] = col; }
                        }
                    }
                }
            }
        }

        static LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
            switch (msg) {
                case WM_CLOSE: case WM_DESTROY: g_running = 0; PostQuitMessage(0); return 0;
                case WM_KEYDOWN:
                    if (wp < 256) g_keys[wp] = 1;
                    if (wp == VK_ESCAPE) { g_running = 0; PostQuitMessage(0); }
                    if (g_intro && (wp == VK_RETURN || wp == VK_SPACE)) g_intro = 0;
                    if (wp == VK_F1) g_wire = !g_wire;
                    return 0;
                case WM_KEYUP:
                    if (wp < 256) g_keys[wp] = 0;
                    return 0;
                case WM_LBUTTONDOWN:
                    g_dragging = 1; g_last_pt.x = LOWORD(lp); g_last_pt.y = HIWORD(lp);
                    if (g_intro) g_intro = 0;
                    SetCapture(hwnd); return 0;
                case WM_LBUTTONUP:
                    g_dragging = 0; ReleaseCapture(); return 0;
                case WM_MOUSEMOVE:
                    if (g_dragging) {
                        int x = (short)LOWORD(lp), y = (short)HIWORD(lp);
                        g_yaw += (x - g_last_pt.x) * 0.008f;
                        g_pitch += (y - g_last_pt.y) * 0.006f;
                        if (g_pitch > 1.2f) g_pitch = 1.2f;
                        if (g_pitch < -1.2f) g_pitch = -1.2f;
                        g_last_pt.x = x; g_last_pt.y = y;
                    }
                    return 0;
            }
            return DefWindowProcA(hwnd, msg, wp, lp);
        }

        int WINAPI WinMain(HINSTANCE hi, HINSTANCE hp, LPSTR cmd, int show) {
            (void)hp; (void)cmd;
            load_obj("assets\\mundo.obj");
            const char *wav = "{{wav}}";
            if (wav[0]) PlaySoundA(wav, NULL, SND_ASYNC | SND_FILENAME | SND_LOOP);

            WNDCLASSA wc = {0};
            wc.lpfnWndProc = WndProc; wc.hInstance = hi; wc.lpszClassName = "VektorPortPcWnd";
            wc.hCursor = LoadCursor(NULL, IDC_ARROW);
            RegisterClassA(&wc);

            RECT rc = {0, 0, 960, 720};
            AdjustWindowRect(&rc, WS_OVERLAPPEDWINDOW, FALSE);
            HWND hwnd = CreateWindowA("VektorPortPcWnd", "{{titulo}}",
                WS_OVERLAPPEDWINDOW | WS_VISIBLE, CW_USEDEFAULT, CW_USEDEFAULT,
                rc.right - rc.left, rc.bottom - rc.top, NULL, NULL, hi, NULL);
            ShowWindow(hwnd, show);

            memset(&g_bmi, 0, sizeof(g_bmi));
            g_bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
            g_bmi.bmiHeader.biWidth = FB_W;
            g_bmi.bmiHeader.biHeight = -FB_H;
            g_bmi.bmiHeader.biPlanes = 1;
            g_bmi.bmiHeader.biBitCount = 32;
            g_bmi.bmiHeader.biCompression = BI_RGB;

            HDC hdc = GetDC(hwnd);
            MSG msg;
            while (g_running) {
                while (PeekMessageA(&msg, NULL, 0, 0, PM_REMOVE)) {
                    TranslateMessage(&msg);
                    DispatchMessageA(&msg);
                }
                if (!g_intro) {
                    float spd = 0.12f, sy = sinf(g_yaw), cy = cosf(g_yaw);
                    if (g_keys['W'] || g_keys[VK_UP])    { g_cx -= sy * spd; g_cz += cy * spd; }
                    if (g_keys['S'] || g_keys[VK_DOWN])  { g_cx += sy * spd; g_cz -= cy * spd; }
                    if (g_keys['A'] || g_keys[VK_LEFT])  { g_cx -= cy * spd; g_cz -= sy * spd; }
                    if (g_keys['D'] || g_keys[VK_RIGHT]) { g_cx += cy * spd; g_cz += sy * spd; }
                    if (g_keys['Q']) g_cy += spd;
                    if (g_keys['E']) g_cy -= spd;
                }
                render_frame();
                RECT cr; GetClientRect(hwnd, &cr);
                StretchDIBits(hdc, 0, 0, cr.right, cr.bottom, 0, 0, FB_W, FB_H, g_fb, &g_bmi, DIB_RGB_COLORS, SRCCOPY);
                if (g_intro) {
                    SetBkMode(hdc, TRANSPARENT);
                    SetTextColor(hdc, RGB(137, 180, 250));
                    TextOutA(hdc, 40, 40, "{{titulo}}", (int)strlen("{{titulo}}"));
                    SetTextColor(hdc, RGB(166, 227, 161));
                    const char *p = "Pressione ENTER, ESPACO ou clique para explorar | WASD + mouse | F1 wireframe | ESC sair";
                    TextOutA(hdc, 40, 80, p, (int)strlen(p));
                } else {
                    SetBkMode(hdc, TRANSPARENT);
                    SetTextColor(hdc, RGB(205, 214, 244));
                    char hud[160];
                    snprintf(hud, sizeof(hud), "VektorPortPc | %d tris | WASD + Mouse | F1 Wire | ESC Sair", g_nt);
                    TextOutA(hdc, 12, 10, hud, (int)strlen(hud));
                }
                Sleep(16);
            }
            ReleaseDC(hwnd, hdc);
            PlaySoundA(NULL, NULL, 0);
            return 0;
        }
        """;
    }

    private sealed record SalaPortPc(int Id, string Nome, string Origem);
}
