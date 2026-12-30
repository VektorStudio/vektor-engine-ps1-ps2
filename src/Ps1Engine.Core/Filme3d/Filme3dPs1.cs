using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Cutscenes;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Filme3d;

/// <summary>
/// O Filme 3D no PS1 (item 54d): o personagem do jogador é de peças rígidas (o <see cref="CharacterBuilder"/>), então o
/// filme vira um clipe <c>f3d_nome</c> dele com a pose de cada peça por quadro (o mesmo caminho dos clipes do Studio:
/// quatérnio + posição por peça, interpolados no console), a câmera vira pontos-chave da cena do <c>cutscenes.json</c>, o
/// áudio vira o som <c>F3Dnn</c> do banco e os passos, o som PASSO na hora de cada toque.
/// <para>
/// A pose: as peças viram um esqueleto de repouso (a origem de cada peça é a junta, no espaço do personagem com o Y para
/// cima) e passam pelo mesmo retarget do PS2 (<see cref="Ps2PoseAoVivo"/>, os ossos pelo nome: Quadril, Tronco, BraçoE...).
/// A mandíbula gira como o lip-sync do PS1 (<c>LipSync_ApplyJaw</c>: Rx(−giro) no espaço da peça, com o Y para baixo).
/// </para>
/// </summary>
public static class Filme3dPs1
{
    /// <summary>O prefixo do som do filme no banco do PS1 ("F3D01", "F3D02"... na ordem dos filmes com áudio).</summary>
    public const string PrefixoSom = "F3D";

    /// <summary>A primeira marca de clipe de filme nas cenas (o CutActorKey.clip; abaixo dela, os CLIP_* do main.c).</summary>
    public const int ClipeFilmeBase = 100;

    /// <summary>O personagem do jogador do PS1: o chamado "Jogador" ou o primeiro com o papel de jogador (como o jogo escolhe).</summary>
    public static (SceneObject Root, List<SceneObject> Objetos, string Arquivo)? Jogador(string projectDir)
    {
        string dir = Path.Combine(projectDir, CharacterBuilder.Folder);
        if (!Directory.Exists(dir)) return null;
        var todos = new List<(SceneObject, List<SceneObject>, string)>();
        foreach (string f in Directory.EnumerateFiles(dir, "*" + CharacterBuilder.Extension).OrderBy(x => x, StringComparer.Ordinal))
        {
            try
            {
                var (root, objs) = CharacterBuilder.Load(f);
                todos.Add((root, objs, f));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                // o .CHR que não abre fica de fora da escolha do jogador; o build do PS1 já reprova por ele (CharacterBuilder)
                System.Diagnostics.Trace.TraceWarning($"Filme 3D: o personagem {Path.GetFileName(f)} não abre ({ex.Message}).");
            }
        }
        // a mesma ordem do PlayerCharacter_Init do main.c: o chamado "Jogador", o primeiro com o papel e o primeiro que não é inimigo
        foreach (var t in todos)
            if (t.Item1.Name == "Jogador") return t;
        foreach (var t in todos)
            if (t.Item1.Profile?.Role == CharacterRole.Jogador) return t;
        if (todos.Count > 0 && todos[0].Item1.Profile?.Role != CharacterRole.Inimigo) return todos[0];
        return null;
    }

    /// <summary>
    /// 29/10: o personagem do filme: o jogador ("") ou o chamado <paramref name="nome"/> (characters/ primeiro; depois os
    /// inimigos e NPCs das cenas das salas, como o <see cref="CharacterBuilder.Build"/> acha).
    /// </summary>
    public static (SceneObject Root, List<SceneObject> Objetos)? Personagem(string projectDir, string nome)
    {
        if (nome.Length == 0) return Jogador(projectDir) is var (r0, o0, _) ? (r0, o0) : null;
        string dir = Path.Combine(projectDir, CharacterBuilder.Folder);
        if (Directory.Exists(dir))
            foreach (string f in Directory.EnumerateFiles(dir, "*" + CharacterBuilder.Extension).OrderBy(x => x, StringComparer.Ordinal))
            {
                try
                {
                    var (root, objs) = CharacterBuilder.Load(f);
                    if (root.Name == nome) return (root, objs);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Trace.TraceWarning($"Filme 3D: o personagem {Path.GetFileName(f)} não abre ({ex.Message}).");
                }
            }
        if (World.WorldFile.TryLoadQuiet(projectDir, []) is { } mundo)
            foreach (World.WorldRoomDef sala in mundo.Rooms)
            {
                string cena = Path.Combine(projectDir, sala.Scene.Length > 0 ? sala.Scene : World.WorldRoomDef.DefaultScenePath(sala.Id));
                if (!File.Exists(cena)) continue;
                List<SceneObject> objs;
                try
                {
                    objs = SceneFile.Load(cena);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
                {
                    continue;
                }
                if (objs.FirstOrDefault(o => o.Clips != null && o.Name == nome) is { } root) return (root, objs);
            }
        return null;
    }

    /// <summary>A rotação e a posição de uma peça (sem a escala, que já vai nos vértices do PS1).</summary>
    private static Matrix4x4 Rigida(Matrix4x4 m)
    {
        Matrix4x4.Decompose(m, out _, out Quaternion q, out Vector3 t);
        return Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(t);
    }

    /// <summary>
    /// Do espaço do PS1 (Y para baixo, o personagem olhando +Z, a esquerda dele em −X) para o da captura (Y para cima,
    /// olhando +Z, a esquerda em +X): meia volta em torno do Z (x → −x, y → −y). É um giro, não um espelho: virar só o Y
    /// trocaria a mão esquerda pela direita. Ele mesmo desfaz a volta.
    /// </summary>
    private static readonly Matrix4x4 VirarY = Matrix4x4.CreateScale(-1, -1, 1);

    /// <summary>
    /// O esqueleto de repouso das peças: o nome e o pai de cada peça (na ordem do <see cref="CharacterRig.ModelSpace"/>, sem
    /// a raiz), a matriz de cada peça (o espaço da peça → o do personagem com o Y para cima; só rotação e posição) e a
    /// junta (a origem da peça).
    /// </summary>
    public static (Ps2PersRepouso Repouso, List<SceneObject> Pecas) RepousoDasPecas(IReadOnlyList<SceneObject> objs, SceneObject root)
    {
        var ms = CharacterRig.ModelSpace(objs, root, null, 0);
        var pecas = ms.Select(x => x.Part).ToList();
        string[] nomes = [.. pecas.Select(p => p.Name ?? "")];
        int[] pais = [.. pecas.Select(p => pecas.FindIndex(q => q.Id == p.ParentId))];
        Matrix4x4[] m = [.. ms.Select(x => Rigida(x.Model) * VirarY)];
        Vector3[] j = [.. m.Select(x => x.Translation)];
        return (new Ps2PersRepouso(nomes, pais, m, j), pecas);
    }

    /// <summary>
    /// Os clipes dos filmes para o jogador do PS1 (chamado pelo <see cref="CharacterBuilder.Build"/>): o nome
    /// <c>f3d_nome</c> e, por quadro (29,97 por segundo no NTSC: o clipe de 30 poses por segundo avança pelos quadros de
    /// vídeo, 1 pose a cada 2), a matriz de cada peça no espaço do personagem (Y para baixo, sem a escala).
    /// </summary>
    public static List<(string Nome, List<Dictionary<Guid, Matrix4x4>> Quadros)> Clipes(string projectDir, IReadOnlyList<SceneObject> objs, SceneObject root, List<string> problemas) =>
        Clipes(projectDir, objs, root, problemas, true);

    /// <summary>
    /// 29/10: os clipes dos filmes deste personagem: os do jogador (<paramref name="ehJogador"/>, o filme sem
    /// <see cref="Filme3dDef.Personagem"/>) e os que dizem o nome dele; o nome do clipe é o <see cref="Filme3dDef.ClipeNome"/>
    /// ou <c>f3d_nome</c>.
    /// </summary>
    public static List<(string Nome, List<Dictionary<Guid, Matrix4x4>> Quadros)> Clipes(string projectDir, IReadOnlyList<SceneObject> objs, SceneObject root, List<string> problemas, bool ehJogador)
    {
        var r = new List<(string, List<Dictionary<Guid, Matrix4x4>>)>();
        if (!File.Exists(Filme3dArquivo.Caminho(projectDir))) return r;
        Filme3dArquivo arq = Filme3dArquivo.Ler(projectDir);
        if (arq.Filmes.Count == 0) return r;
        var (erros, _) = arq.Validar(projectDir);
        foreach (Filme3dDef f in arq.Filmes)
        {
            if (!(f.Personagem.Length == 0 ? ehJogador : f.Personagem == root.Name)) continue;
            List<string> deste = [.. erros.Where(e => e.StartsWith($"o filme \"{f.Nome}\"", StringComparison.Ordinal))];
            if (deste.Count > 0)
            {
                problemas.AddRange(deste.Select(e => "Filme 3D: " + e));
                continue;
            }
            if (Montar(projectDir, f, objs, root, problemas) is not var (_, no, pecas)) continue;
            var quadros = new List<Dictionary<Guid, Matrix4x4>>(no.Count);
            foreach (Matrix4x4[] m in no)
            {
                var d = new Dictionary<Guid, Matrix4x4>();
                for (int b = 0; b < pecas.Count; b++) d[pecas[b].Id] = Rigida(m[b] * VirarY);
                quadros.Add(d);
            }
            r.Add((f.ClipeNome.Length > 0 ? f.ClipeNome : Filme3dExportar.Clipe(f), quadros));
        }
        return r;
    }

    /// <summary>O filme assado e as matrizes de cada peça por quadro (no espaço com o Y para cima), com a mandíbula.</summary>
    public static (Filme3dAssado Assado, List<Matrix4x4[]> Matrizes, List<SceneObject> Pecas)? Montar(string projectDir, Filme3dDef f, IReadOnlyList<SceneObject> objs,
        SceneObject root, List<string> problemas)
    {
        // 29/10: o filme que é só o clipe de um personagem não tem câmera: sem a distância do celular, assa sem ela
        if (f.SoClipe && f.Camera == CameraFilme.Celular && !(f.DistanciaM > 0))
        {
            f = f.Clone();
            f.Camera = CameraFilme.Jogo;
        }
        var (rep, pecas) = RepousoDasPecas(objs, root);
        Ps2PoseAoVivo? pose = Ps2PoseAoVivo.DoRepouso(rep, root.Name ?? "personagem", problemas);
        if (pose == null) return null;
        try
        {
            Psmov3d t = Psmov3d.Ler(Filme3dArquivo.Tomada(projectDir, f));
            Filme3dAssado a = Filme3dAssar.Assar(t, f, ModoVideo.Ntsc);
            // o rosto do PS1 é a mandíbula (o lip-sync gira a peça): sem alvos de morph; o giro com o sinal do PS1
            Filme3dDef semRosto = f.Clone();
            semRosto.Rosto = false;
            Filme3dNoPersonagem no = Filme3dPersonagem.Aplicar(a, semRosto, pose, []);
            int jaw = Filme3dPersonagem.OssoDaMandibula(rep.Nomes);
            int iJaw = a.Nomes.ToList().IndexOf("jawOpen");
            if (f.Rosto && jaw >= 0 && iJaw >= 0)
                for (int k = 0; k < a.Quadros.Count; k++)
                    if (a.Quadros[k].Feicoes is { } fe && !float.IsNaN(fe[iJaw]))
                    {
                        int ab = (int)MathF.Round(Math.Clamp(fe[iJaw], 0f, 1f) * LipSync.AberturaMax);
                        Filme3dPersonagem.GirarOsso(no.Matrizes[k], rep.Pais, Vector3.Zero, jaw, -ab * (LipSync.MandibulaGraus * MathF.PI / 180f) / LipSync.AberturaMax);
                    }
            // 31/10 (DT-334): o ator anda (o filme com cena; o clipe de personagem fica no lugar: o jogo é que anda com ele)
            if (a.TemTranslacao && !f.SoClipe)
                for (int k = 0; k < a.Quadros.Count && k < no.Matrizes.Count; k++)
                {
                    Matrix4x4 anda = Matrix4x4.CreateTranslation(a.Quadros[k].Desloca);
                    for (int b = 0; b < no.Matrizes[k].Length; b++) no.Matrizes[k][b] *= anda;
                }
            return (a, no.Matrizes, pecas);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            problemas.Add($"Filme 3D \"{f.Nome}\": {ex.Message}.");
            return null;
        }
    }

    /// <summary>
    /// As chaves da trilha 🔉 Música pelas falas da tomada (<see cref="Filme3dExportar.Falas"/>, a mesma do PS2): o
    /// <see cref="Filme3dDef.VolumeNaFala"/> no começo de cada fala e 100 % no fim, até o limite de chaves da cena. Sem o
    /// áudio da tomada, nenhuma.
    /// </summary>
    public static List<MusicCue> MusicaNasFalas(string projectDir, Filme3dDef f, float duracao)
    {
        var r = new List<MusicCue>();
        try
        {
            Psmov3d t = Psmov3d.Ler(Filme3dArquivo.Tomada(projectDir, f));
            if (t.AudioBytes == 0) return r;
            Filme3dAssado a = Filme3dAssar.Assar(t, f.Camera == CameraFilme.Celular && !(f.DistanciaM > 0) ? Semcamera(f) : f, ModoVideo.Ntsc);
            Filme3dDef soAudio = f.Clone();
            soAudio.Foley = false;
            if (Filme3dExportar.Audio(t, a, soAudio, null, []) is not { } pcm) return r;
            foreach (var (ini, fim) in Filme3dExportar.Falas(pcm, t.TaxaAudio))
            {
                if (r.Count + 2 > CutsceneDef.MaxMusic || ini >= duracao) break;
                r.Add(new MusicCue { Time = (float)Math.Round(ini, 3), Volume = Math.Clamp(f.VolumeNaFala, 0, 100) });
                r.Add(new MusicCue { Time = (float)Math.Round(Math.Min(fim, duracao), 3), Volume = 100 });
            }
        }
        catch (IOException)
        {
            // sem a tomada ou o áudio: a cena fica sem as chaves (o resto do filme vai igual)
        }
        catch (InvalidDataException)
        {
            // o mesmo caso acima
        }
        catch (ArgumentException)
        {
            // o mesmo caso acima
        }
        return r;
    }

    /// <summary>O id do som do filme no banco (F3D01...) pela ordem dos filmes com áudio; nulo se o filme não tem áudio.</summary>
    public static string? IdDoSom(Filme3dArquivo arq, Filme3dDef f, string projectDir)
    {
        int k = 0;
        foreach (Filme3dDef x in arq.Filmes)
        {
            if (!x.Audio) continue;
            string tom = Filme3dArquivo.Tomada(projectDir, x);
            if (!File.Exists(tom)) continue;
            k++;
            if (x.Nome == f.Nome) return string.Create(CultureInfo.InvariantCulture, $"{PrefixoSom}{k:00}");
        }
        return null;
    }

    /// <summary>
    /// Os sons dos filmes para o banco do PS1 (chamado pelo <see cref="GameSounds.Build"/>): o id (F3D01...) e o PCM mono
    /// a <see cref="Filme3dExportar.TaxaSomPs1"/> do trecho do corte (sem o foley: no PS1 os passos são o som PASSO da cena).
    /// </summary>
    public static List<(string Id, short[] Pcm)> Sons(string projectDir, List<string> problemas)
    {
        var r = new List<(string, short[])>();
        if (!File.Exists(Filme3dArquivo.Caminho(projectDir))) return r;
        Filme3dArquivo arq = Filme3dArquivo.Ler(projectDir);
        foreach (Filme3dDef f in arq.Filmes)
        {
            if (IdDoSom(arq, f, projectDir) is not { } id) continue;
            try
            {
                Psmov3d t = Psmov3d.Ler(Filme3dArquivo.Tomada(projectDir, f));
                if (t.AudioBytes == 0) continue;
                Filme3dAssado a = Filme3dAssar.Assar(t, f.Camera == CameraFilme.Celular && !(f.DistanciaM > 0) ? Semcamera(f) : f, ModoVideo.Ntsc);
                Filme3dDef soAudio = f.Clone();
                soAudio.Foley = false;
                if (Filme3dExportar.Audio(t, a, soAudio, null, []) is { } pcm)
                    r.Add((id, GameSounds.Resample(pcm, (uint)t.TaxaAudio, Filme3dExportar.TaxaSomPs1)));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException)
            {
                problemas.Add($"Filme 3D \"{f.Nome}\": o áudio não saiu ({ex.Message}).");
            }
        }
        return r;
    }

    private static Filme3dDef Semcamera(Filme3dDef f)
    {
        Filme3dDef c = f.Clone();
        c.Camera = CameraFilme.Jogo;
        return c;
    }

    // ------------------------------------------------------------------ a câmera em pontos-chave

    /// <summary>
    /// A posição e a direção da câmera da cena no espaço do PS1 (Y para baixo): a do espaço da âncora (Y para cima, o ator
    /// olhando +Z) com a meia volta em torno do Z (x → −x, y → −y, a mesma das peças), girada pelos graus da âncora (o mesmo RotY do jogador e do objeto Câmera) e levada ao ponto da âncora.
    /// O giro e a inclinação saem da direção pela conta do <see cref="CutsceneMath.CameraWorld"/> (a câmera olha para +Z:
    /// frente = (cos p · sen g, −sen p, cos p · cos g)).
    /// </summary>
    public static CameraKey Chave(float t, Vector3 pos, Vector3 alvo, Filme3dDef f)
    {
        Matrix4x4 giro = Matrix4x4.CreateRotationY(f.AncoraYaw * MathF.PI / 180f);
        Vector3 Ps1(Vector3 v) => Vector3.Transform(new Vector3(-v.X, -v.Y, v.Z), giro);
        Vector3 p = Ps1(pos) + new Vector3(f.AncoraX, 0, f.AncoraZ);
        Vector3 d = Ps1(alvo - pos);
        if (d.LengthSquared() < 1e-12f) d = Vector3.UnitZ;
        d = Vector3.Normalize(d);
        float yaw = MathF.Atan2(d.X, d.Z) * 180f / MathF.PI, pitch = MathF.Asin(Math.Clamp(-d.Y, -1f, 1f)) * 180f / MathF.PI;
        return new CameraKey { Time = t, Position = [p.X, p.Y, p.Z], Yaw = yaw, Pitch = pitch, Ease = CutsceneEase.Linear };
    }

    /// <summary>
    /// A trajetória da câmera em até <paramref name="max"/> pontos-chave lineares (a cena do PS1 leva até
    /// <see cref="CutsceneDef.MaxKeys"/>): o método de Ramer-Douglas-Peucker no tempo, com a tolerância subindo até caber.
    /// A distância é o erro da posição (m) mais o do giro e da inclinação (1 grau = 1 cm).
    /// </summary>
    public static List<CameraKey> Simplificar(IReadOnlyList<CameraKey> todas, int max = CutsceneDef.MaxKeys)
    {
        if (todas.Count <= max) return [.. todas];
        float Erro(CameraKey a, CameraKey b, CameraKey x)
        {
            float u = b.Time > a.Time ? (x.Time - a.Time) / (b.Time - a.Time) : 0;
            Vector3 pa = new(a.Position[0], a.Position[1], a.Position[2]), pb = new(b.Position[0], b.Position[1], b.Position[2]), px = new(x.Position[0], x.Position[1], x.Position[2]);
            float ep = Vector3.Distance(Vector3.Lerp(pa, pb, u), px);
            float ey = MathF.Abs(CutsceneMath.LerpAngle(a.Yaw, b.Yaw, u) - x.Yaw);
            ey = MathF.Min(ey, 360 - ey);
            float ei = MathF.Abs(a.Pitch + (b.Pitch - a.Pitch) * u - x.Pitch);
            return ep + (ey + ei) * 0.01f;
        }
        List<int> Rdp(float eps)
        {
            var manter = new bool[todas.Count];
            manter[0] = manter[^1] = true;
            var pilha = new Stack<(int, int)>();
            pilha.Push((0, todas.Count - 1));
            while (pilha.Count > 0)
            {
                var (i, j) = pilha.Pop();
                float pior = -1;
                int k = -1;
                for (int x = i + 1; x < j; x++)
                {
                    float e = Erro(todas[i], todas[j], todas[x]);
                    if (e > pior)
                    {
                        pior = e;
                        k = x;
                    }
                }
                if (k >= 0 && pior > eps)
                {
                    manter[k] = true;
                    pilha.Push((i, k));
                    pilha.Push((k, j));
                }
            }
            return [.. Enumerable.Range(0, todas.Count).Where(x => manter[x])];
        }
        float lo = 0, hi = 1;
        while (Rdp(hi).Count > max) hi *= 2;
        for (int it = 0; it < 30; it++)
        {
            float mid = (lo + hi) / 2;
            if (Rdp(mid).Count > max) lo = mid;
            else hi = mid;
        }
        return [.. Rdp(hi).Select(i => todas[i])];
    }

    // ------------------------------------------------------------------ modo 1 e modo 2 no PS1: a cena

    /// <summary>O id da cena do filme no <c>cutscenes.json</c> (A-Z, 0-9 e _, até 16).</summary>
    public static string IdDaCena(Filme3dDef f) => ("F3D_" + f.Nome.ToUpperInvariant()) is var s && s.Length > 16 ? s[..16] : s;

    /// <summary>
    /// Grava (ou troca) a cena do filme no <c>cutscenes.json</c>. Em tempo real (<paramref name="videoId"/> nulo): o jogador
    /// na âncora com o clipe <c>f3d_nome</c>, a câmera em pontos-chave, o som do filme no começo e o PASSO em cada toque dos
    /// pés (até o limite de sons da cena). Em vídeo: a cena toca o vídeo <paramref name="videoId"/> do <c>videos.json</c>.
    /// A sala e a área vêm da cena que já existia (o usuário ajusta na aba Cenas); sem ela, a sala 1 e a área de 1 m em volta
    /// da âncora. Devolve a cena.
    /// </summary>
    public static CutsceneDef Cena(string projectDir, Filme3dDef f, Filme3dAssado a, string? videoId)
    {
        CutscenesFile file = CutscenesFile.Load(projectDir);
        string id = IdDaCena(f);
        CutsceneDef? velha = file.Cutscenes.FirstOrDefault(c => c.Id == id);
        var c = new CutsceneDef
        {
            Id = id, Name = "Filme 3D: " + f.Nome, Room = velha?.Room ?? 1, Trigger = velha?.Trigger ?? CutsceneTrigger.Area,
            AreaMin = velha?.AreaMin ?? [f.AncoraX - 1, -2, f.AncoraZ - 1], AreaMax = velha?.AreaMax ?? [f.AncoraX + 1, 0, f.AncoraZ + 1],
            Once = velha?.Once ?? true, Skippable = true, Letterbox = true,
            Duration = (float)Math.Clamp(Math.Round(a.Segundos, 3), 0.5, CutsceneDef.MaxDuration),
        };
        if (videoId != null) c.Video = videoId;
        else
        {
            if (f.Camera != CameraFilme.Jogo)
                c.Camera = Simplificar([.. a.Quadros.Select(q => Chave((float)q.T, q.CamPos, q.CamAlvo, f))]);
            else
                c.Camera = [Chave(0, new Vector3(f.CameraFixa[0], f.CameraFixa[1], f.CameraFixa[2]), new Vector3(f.CameraFixa[3], f.CameraFixa[4], f.CameraFixa[5]), f)];
            float[] p = [f.AncoraX, 0, f.AncoraZ];
            c.Actor = [new ActorKey { Time = 0, Position = p, Yaw = f.AncoraYaw, Clip = Filme3dExportar.Clipe(f) }, new ActorKey { Time = c.Duration, Position = [.. p], Yaw = f.AncoraYaw, Clip = Filme3dExportar.Clipe(f) }];
            Filme3dArquivo arq = Filme3dArquivo.Ler(projectDir);
            if (f.Audio && IdDoSom(arq, f, projectDir) is { } som) c.Sounds.Add(new SoundCue { Time = 0, Sound = som });
            if (f.Foley)
                foreach (double tp in Filme3dExportar.Passos(a))
                {
                    if (c.Sounds.Count >= CutsceneDef.MaxSounds) break;
                    c.Sounds.Add(new SoundCue { Time = (float)tp, Sound = "PASSO" });
                }
        }
        // DT-333 (23/10): a música nas falas. Com "Música baixa na fala", as chaves da trilha 🔉 Música saem das falas da
        // tomada (o volume da fala no começo de cada uma, 100 % no fim); desligado, fica a trilha que o usuário pôs à mão
        // na cena (regravar o filme não apaga)
        c.Music = f.Ducking && videoId == null ? MusicaNasFalas(projectDir, f, c.Duration) : [.. (velha?.Music ?? []).Select(k => k.Clone())];
        c.Fades = [new FadeClip { Start = 0, End = Math.Min(0.5f, c.Duration), Kind = FadeKind.DoPreto }];
        // a pista do flash (item 57) no tempo real: o fade "do branco" da cena (cutscene.c soma o branco e ele some até o
        // fim); no vídeo (o STR), o flash já vem pintado nos quadros
        if (videoId == null)
            foreach (FlashFilme fl in f.Flashes.OrderBy(x => x.T))
            {
                if (c.Fades.Count >= CutsceneDef.MaxFades) break;
                float ini = (float)Math.Min(fl.T, c.Duration - 0.05), fimFl = (float)Math.Min(fl.T + fl.Segundos, c.Duration);
                if (fimFl > ini) c.Fades.Add(new FadeClip { Start = ini, End = fimFl, Kind = FadeKind.DoBranco });
            }
        file.Cutscenes.RemoveAll(x => x.Id == id);
        file.Cutscenes.Add(c);
        file.Save(projectDir);
        return c;
    }

    /// <summary>O id do vídeo do filme no <c>videos.json</c> (até 8, o nome do arquivo do CD).</summary>
    public static string IdDoVideo(Filme3dArquivo arq, Filme3dDef f) =>
        string.Create(CultureInfo.InvariantCulture, $"F3DV{arq.Filmes.FindIndex(x => x.Nome == f.Nome) + 1:00}");

    /// <summary>
    /// O modo 2 no PS1: o vídeo de origem (o MP4 no tamanho e na cor do PS1, já desenhado) entra no <c>videos.json</c>
    /// (320x240, 30 quadros por segundo, som XA de 37800 Hz) para o build converter em STR pelo psxavenc, e a cena do filme
    /// passa a tocar esse vídeo. Devolve o id do vídeo.
    /// </summary>
    public static string RegistrarVideo(string projectDir, Filme3dDef f, string mp4Relativo)
    {
        Filme3dArquivo arq = Filme3dArquivo.Ler(projectDir);
        string id = IdDoVideo(arq, f);
        VideosFile v = VideosFile.Load(projectDir);
        v.Videos.RemoveAll(x => x.Id == id);
        v.Videos.Add(new VideoDef { Id = id, Name = "Filme 3D: " + f.Nome, Source = mp4Relativo.Replace('\\', '/'), Width = 320, Height = 240, Fps = 30, AudioRate = 37800, Stereo = false, Skippable = true });
        v.Save(projectDir);
        return id;
    }
}
