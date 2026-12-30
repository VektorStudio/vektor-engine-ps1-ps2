using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio;

/// <summary>
/// A captura de movimento no Studio do PS1 (item 14 do pedido 2, 04/11/2026): o botão 📷 Captura da linha do tempo grava
/// pela webcam (o tools/captura_webcam/webcam_bvh.py; desde 05/11/2026 com a duração à escolha, o temporizador falado e a prévia) ou abre um .bvh/.glb, e o <see cref="CapturaPs1"/> põe
/// a animação como um clipe novo do personagem escolhido (um passo de desfazer).
/// </summary>
public partial class MainWindow
{
    private async void OnCapturaClick(object? sender, RoutedEventArgs e)
    {
        if (ActiveCharacter == null)
        {
            UpdateStatus("📷 Captura: escolha um personagem no Viewport.");
            return;
        }
        var menu = new Avalonia.Controls.ContextMenu();
        // (05/11/2026) a duração à escolha, o temporizador falado e a prévia (igual ao app do celular)
        var cam = new Avalonia.Controls.MenuItem { Header = $"🎥 Gravar pela webcam ({_webcamSegundos} s, ⏱ {_webcamTemporizador} s)" };
        cam.Click += async (_, _) => await GravarWebcam();
        var dur = new Avalonia.Controls.MenuItem { Header = "⏲ Duração da gravação" };
        foreach (int s in Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.DuracoesMovimento)
        {
            var i = new Avalonia.Controls.MenuItem { Header = (s == _webcamSegundos ? "✔ " : "    ") + $"{s} s" };
            i.Click += (_, _) => _webcamSegundos = s;
            dur.Items.Add(i);
        }
        var tmp = new Avalonia.Controls.MenuItem { Header = "⏱ Temporizador antes de gravar" };
        foreach (int s in Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.Temporizadores)
        {
            var i = new Avalonia.Controls.MenuItem { Header = (s == _webcamTemporizador ? "✔ " : "    ") + $"{s} s" };
            i.Click += (_, _) => _webcamTemporizador = s;
            tmp.Items.Add(i);
        }
        var arq = new Avalonia.Controls.MenuItem { Header = "📂 Abrir uma captura (.bvh, .glb)..." };
        arq.Click += async (_, _) =>
        {
            IReadOnlyList<IStorageFile> f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "A captura de movimento",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Captura") { Patterns = ["*.bvh", "*.glb"] }],
            });
            if (f.Count > 0 && f[0].TryGetLocalPath() is { } p) PorCaptura(p);
        };
        var celTomada = new Avalonia.Controls.MenuItem { Header = "📱 Importar tomada do celular (.psmov3d / .skel32 → animação)..." };
        celTomada.Click += async (_, _) => await ImportarTomadaCelularAsync();
        var celZip = new Avalonia.Controls.MenuItem { Header = "📦 Importar pacote .zip do celular (PS2Scan3D)..." };
        celZip.Click += async (_, _) => await ImportarPacoteCelularZipAsync();
        menu.Items.Add(cam);
        menu.Items.Add(dur);
        menu.Items.Add(tmp);
        menu.Items.Add(arq);
        menu.Items.Add(celTomada);
        menu.Items.Add(celZip);
        menu.Open(sender as Avalonia.Controls.Control ?? this);
        await Task.CompletedTask;
    }

    /// <summary>(05/11/2026) A duração da gravação pela webcam e o temporizador antes dela (o menu do 📷 Captura).</summary>
    private int _webcamSegundos = 10, _webcamTemporizador = 3;

    /// <summary>Grava pela webcam num .bvh (o <see cref="Ps1Engine.Core.Ps2.Captura.WebcamMovimento"/>: a prévia, a
    /// contagem falada e o MediaPipe) e põe a captura no personagem.</summary>
    private async Task GravarWebcam()
    {
        string? raiz = Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.Repo(RepoRoot());
        if (raiz == null)
        {
            var ev = Ps1Engine.Core.Common.CatalogoErrosEngine.Captura(
                Ps1Engine.Core.Common.CatalogoErrosEngine.CapScriptsAusentes,
                Ps1Engine.Core.Common.SeveridadeDiagnostico.Erro,
                "Captura pela webcam indisponível",
                "Scripts tools/captura_webcam não encontrados ou ambiente MediaPipe não instalado.",
                Path.Combine(RepoRoot() ?? AppContext.BaseDirectory, "tools", "captura_webcam"),
                "Instale o ambiente opcional de captura pela webcam ou importe um clipe (.bvh ou .glb).");
            Ps1Engine.Core.Common.DiagnosticoEngine.Emitir(ev, Program.ModoAtual());
            UpdateStatus($"⚠ [{ev.Codigo}] {ev.OQueFalhou}", "#F9E2AF");
            return;
        }
        var w = new Ps1Engine.Core.Ps2.Captura.WebcamMovimento(raiz, new Ps1Engine.Core.Producao.IaExecutorProcesso())
        {
            Segundos = _webcamSegundos, Temporizador = _webcamTemporizador,
        };
        string saida = Path.Combine(Path.GetTempPath(), $"captura_{DateTime.Now:yyyyMMdd_HHmmss}.bvh");
        UpdateStatus($"🎥 A prévia da webcam abre agora: fique de corpo inteiro; depois da contagem de {w.Temporizador} s, grava {w.Segundos} s (Esc para).");
        var (ok, msg) = await w.GravarAsync(saida);
        if (!ok)
        {
            UpdateStatus("✖ Webcam: " + msg, "#F38BA8");
            return;
        }
        PorCaptura(saida);
    }

    /// <summary>Põe a 1ª animação de uma captura (.bvh ou .glb) como um clipe novo do personagem escolhido; devolve o erro ou null.</summary>
    internal string? PorCaptura(string arquivo)
    {
        if (ActiveCharacter is not { } root) return Falha("📷 Captura: escolha um personagem no Viewport.");
        EsqueletoAnim fonte;
        try
        {
            fonte = Retarget.Ler(arquivo);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or System.Text.Json.JsonException)
        {
            return Falha($"✖ Captura: {Path.GetFileName(arquivo)} não abre ({ex.Message}).");
        }
        var problemas = new List<string>();
        var objs = new List<SceneObject> { root };
        objs.AddRange(CharacterRig.Parts(Scene, root));
        string nome = "captura " + (root.Clips?.Count(c => c.Name.StartsWith("captura", StringComparison.Ordinal)) + 1 ?? 1);
        if (CapturaPs1.Clipe(fonte, 0, objs, root, nome, problemas) is not { } clipe) return Falha("✖ Captura: " + string.Join(" ", problemas));
        Scene.SetClips(root.Id, [.. root.Clips ?? [], clipe], "Captura de movimento");
        _animClipIndex = (Scene.Find(root.Id)?.Clips?.Count ?? 1) - 1;
        UpdateStatus($"📷 Captura '{nome}': {clipe.FrameCount} quadros em {clipe.Tracks.Count} peças ({Path.GetFileName(arquivo)}).");
        Viewport3D?.InvalidateVisual();
        return null;

        string Falha(string m)
        {
            UpdateStatus(m, "#F38BA8");
            return m;
        }
    }

    private async Task ImportarTomadaCelularAsync()
    {
        IReadOnlyList<IStorageFile> f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Tomada do celular (PS2Scan3D)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Captura PS2Scan3D") { Patterns = ["*.psmov3d", "*.skel32"] }],
        });
        if (f.Count == 0 || f[0].TryGetLocalPath() is not { } caminho) return;
        ImportarTomadaCelular(caminho);
    }

    internal string? ImportarTomadaCelular(string psmov3dOuSkel32)
    {
        try
        {
            string bvh = Ps1Engine.Core.Filme3d.Filme3dParaBvh.ConverterArquivo(psmov3dOuSkel32);
            string tempBvh = Path.Combine(Path.GetTempPath(), Path.GetFileNameWithoutExtension(psmov3dOuSkel32) + ".bvh");
            File.WriteAllText(tempBvh, bvh);
            return PorCaptura(tempBvh);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException)
        {
            string m = $"✖ Tomada do celular: {ex.Message}";
            UpdateStatus(m, "#F38BA8");
            return m;
        }
    }

    private async Task ImportarPacoteCelularZipAsync()
    {
        IReadOnlyList<IStorageFile> f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Pacote .zip enviado pelo celular (PS2Scan3D)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("ZIP do PS2Scan3D") { Patterns = ["*.zip"] }],
        });
        if (f.Count == 0 || f[0].TryGetLocalPath() is not { } zipPath) return;
        string sessaoDir = Path.Combine(ProjectContext.ProjectDir, "assets", "captura", Path.GetFileNameWithoutExtension(zipPath));
        try
        {
            System.IO.Compression.ZipFile.ExtractToDirectory(zipPath, sessaoDir, overwriteFiles: true);
            string? anim = Directory.GetFiles(sessaoDir, "*.psmov3d", SearchOption.AllDirectories).FirstOrDefault()
                           ?? Directory.GetFiles(sessaoDir, "*.skel32", SearchOption.AllDirectories).FirstOrDefault();
            if (anim != null)
            {
                ImportarTomadaCelular(anim);
            }
            else
            {
                AppendLog($"📦 Sessão do celular extraída em {sessaoDir}. Para reconstruir malha 3D no PS1 use: ps1cli ps2 modelo-exato \"{sessaoDir}\" --ps1 \"{ProjectContext.ProjectDir}\"");
                UpdateStatus($"📦 Sessão extraída em assets/captura/{Path.GetFileName(sessaoDir)}", "#A6E3A1");
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            UpdateStatus("✖ ZIP do celular: " + ex.Message, "#F38BA8");
        }
    }
}
