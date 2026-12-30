using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Painel visual para o World Baker do PS2 (<see cref="Ps2WorldBaker"/>):
/// fatia o cenário em chunks espaciais XZ, calcula PVS conservador, gera HLODs,
/// exporta <c>.vchk</c> alinhados em 128B (DMA/VIF + CRC-32 IEEE) e gera <c>streaming_pvs.lua</c>.
/// </summary>
public sealed class Ps2WorldBakePanel : UserControl
{
    private readonly string _pasta;
    private readonly TextBox _tamanhoChunk;
    private readonly TextBox _distVisivel;
    private readonly TextBox _distHlod;
    private readonly TextBox _razaoHlod;
    private readonly CheckBox _preservarQuinas;
    private readonly CheckBox _usarVertCompacto;
    private readonly TextBox _vertsEstimativa;
    private readonly TextBlock _vertCompactoInfo;
    private readonly TextBlock _resumo;
    private readonly TextBox _logBox;

    private const string SnippetVertCompactoC99 =
        """
        #include "vert_compacto.h"

        /* 64 B -> 20 B por vertice (-68.75% RAM/DMA). escala_pos = 1024.0f (1 mm ate +/-32 m) */
        VertCompacto20 vc;
        float pos[3] = { 1.0f, 0.5f, -0.25f };
        float nrm[3] = { 0.0f, 1.0f, 0.0f };
        uint8_t cor[4] = { 128, 128, 128, 128 };
        float uv[2] = { 0.5f, 0.5f };
        VertCompacto_Empacotar(pos, nrm, cor, uv, 1024.0f, &vc);
        """;

    public event Action<string>? StatusMudou;

    public Ps2WorldBakePanel(string pasta)
    {
        _pasta = pasta;
        Name = "Ps2WorldBakeRaiz";

        _tamanhoChunk = new TextBox { Text = "16", Width = 80 };
        _distVisivel = new TextBox { Text = "64", Width = 80 };
        _distHlod = new TextBox { Text = "28", Width = 80 };
        _razaoHlod = new TextBox { Text = "0.25", Width = 80 };
        _preservarQuinas = new CheckBox { Content = "Preservar quinas no HLOD", IsChecked = true };
        _usarVertCompacto = new CheckBox { Content = "Gravar VertCompacto20 nos chunks .vchk (20 B/vértice, −68.8%)", IsChecked = false };
        _vertsEstimativa = new TextBox { Text = "10000", Width = 90 };
        _vertCompactoInfo = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        _vertsEstimativa.LostFocus += (_, _) => AtualizarEstimativaVertCompacto();
        _vertsEstimativa.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) AtualizarEstimativaVertCompacto(); };
        AtualizarEstimativaVertCompacto();
        _resumo = new TextBlock { Text = "Pronto para assar chunks .vchk (128B + CRC-32 + PVS + HLOD).", TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };
        _logBox = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 200,
            FontFamily = Temas.Tema.FonteMono,
            FontSize = 12
        };

        var btnAssar = new Button { Content = "🗺 Assar mundo (.vchk + PVS + HLOD)" };
        btnAssar.Classes.Add("acao");
        btnAssar.Click += (_, _) => ExecutarBake();

        var btnAbrir = new Button { Content = "📂 Abrir pasta streaming" };
        btnAbrir.Click += (_, _) => AbrirPasta();

        var btnTelemetria = new Button { Content = "📊 Ler Telemetria (VCHK/OBB/VERT)" };
        btnTelemetria.Click += (_, _) => LerTelemetria();

        var btnCopiarVert = new Button { Content = "📋 Copiar C99 (VertCompacto20)" };
        btnCopiarVert.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb)
            {
                await cb.SetTextAsync(SnippetVertCompactoC99);
                _resumo.Text = "📋 Snippet C99 VertCompacto20 copiado (vert_compacto.h).";
            }
        };

        var vertCard = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#181825")),
            BorderBrush = new SolidColorBrush(Color.Parse("#313244")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8),
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = "📦 Formato Compacto VertCompacto20 (64 B → 20 B, −68.8% RAM/DMA)", FontWeight = FontWeight.SemiBold },
                    new WrapPanel
                    {
                        Children =
                        {
                            Campo("Vértices da cena:", _vertsEstimativa),
                            btnCopiarVert
                        }
                    },
                    _usarVertCompacto,
                    _vertCompactoInfo,
                    new TextBlock
                    {
                        Text = "Ativo: o baker grava seções de malha marcadas com VCHK_FLAG_VERT_COMPACTO (0x08), compatíveis com VchkStream_EhVertCompacto() e VertCompacto_Desempacotar() em streaming_vchk.c.",
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 11,
                        Opacity = 0.72
                    }
                }
            }
        };

        var opcoesRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) };
        opcoesRow.Children.Add(Campo("Chunk (m):", _tamanhoChunk));
        opcoesRow.Children.Add(Campo("PVS dist (m):", _distVisivel));
        opcoesRow.Children.Add(Campo("HLOD dist (m):", _distHlod));
        opcoesRow.Children.Add(Campo("Razão HLOD:", _razaoHlod));

        var botoes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 8) };
        botoes.Children.Add(btnAssar);
        botoes.Children.Add(btnAbrir);
        botoes.Children.Add(btnTelemetria);

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(12),
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = "World Baker PS2 — Chunks .vchk, PVS & HLOD", FontSize = 16, FontWeight = FontWeight.Bold },
                    new TextBlock
                    {
                        Text = "Empacota a cena em chunks .vchk alinhados em 128 bytes para o loader assíncrono IOP→EE (streaming_vchk.c), com tabela de visibilidade PVS, HLOD automático e manifesto_streaming.json.",
                        TextWrapping = TextWrapping.Wrap,
                        Opacity = 0.8
                    },
                    opcoesRow,
                    _preservarQuinas,
                    vertCard,
                    botoes,
                    _resumo,
                    _logBox
                }
            }
        };
    }

    private static StackPanel Campo(string rotulo, Control ctl) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 4,
        Margin = new Thickness(0, 0, 14, 6),
        Children =
        {
            new TextBlock { Text = rotulo, VerticalAlignment = VerticalAlignment.Center },
            ctl
        }
    };

    private static float LerFloat(string? s, float padrao) =>
        float.TryParse((s ?? "").Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) && v > 0 ? v : padrao;

    private void ExecutarBake()
    {
        try
        {
            var opts = new OpcoesWorldBaker
            {
                TamanhoChunkMetros = LerFloat(_tamanhoChunk.Text, 16f),
                DistanciaVisivelMetros = LerFloat(_distVisivel.Text, 64f),
                DistanciaHlodMetros = LerFloat(_distHlod.Text, 28f),
                RazaoHlod = Math.Clamp(LerFloat(_razaoHlod.Text, 0.25f), 0.05f, 1.0f),
                PreservarQuinasHlod = _preservarQuinas.IsChecked == true,
                UsarVertCompacto20 = _usarVertCompacto.IsChecked == true
            };

            var res = Ps2WorldBaker.AssarProjetoPs2(_pasta, opcoes: opts);
            var sb = new StringBuilder();
            sb.AppendLine(CultureInfo.InvariantCulture, $"Chunks gerados: {res.Chunks.Count}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"Pares PVS visíveis: {res.ParesVisiveis} | bloqueados: {res.ParesBloqueados}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"Pasta de saída: {Path.Combine(_pasta, "disco", "STREAM")}");
            sb.AppendLine();
            foreach (var c in res.Chunks.Take(64))
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"  [{c.Id}] ({c.CelulaX},{c.CelulaZ}) {c.ArquivoVchk}  tri={c.TriangulosCheio} hlod={c.TriangulosHlod}  {c.BytesTotal}B  CRC=0x{c.Crc32:X8}  PVS={c.VisiveisIds.Count}{(c.EstouraOrcamento ? " [ESTOURO]" : "")}");
            }
            if (res.Chunks.Count > 64) sb.AppendLine(CultureInfo.InvariantCulture, $"  ... +{res.Chunks.Count - 64} chunk(s)");
            int vertsEst = res.Chunks.Sum(c => c.TriangulosCheio) * 3;
            if (vertsEst > 0)
            {
                _vertsEstimativa.Text = vertsEst.ToString(CultureInfo.InvariantCulture);
                AtualizarEstimativaVertCompacto();
            }
            _logBox.Text = sb.ToString();
            _resumo.Text = $"✔ Bake concluído: {res.Chunks.Count} chunk(s), {res.ParesVisiveis} pares PVS visíveis, {res.ParesBloqueados} bloqueados.";
            StatusMudou?.Invoke(_resumo.Text);
        }
        catch (Exception ex)
        {
            _resumo.Text = $"✖ Falha no bake: {ex.Message}";
            _logBox.Text = ex.ToString();
            StatusMudou?.Invoke(_resumo.Text);
        }
    }

    private void LerTelemetria()
    {
        string[] candidatos =
        [
            Path.Combine(_pasta, "build", "ps2engine.log"),
            Path.Combine(_pasta, "ps2engine.log"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Play Data Files", "vfs", "host", "ps2engine.log")
        ];
        foreach (string c in candidatos)
        {
            if (!File.Exists(c)) continue;
            var linhas = File.ReadLines(c)
                .Where(l => l.Contains("PS2ENGINE:VCHKSTATS", StringComparison.Ordinal)
                         || l.Contains("PS2ENGINE:VCHKSTREAMTEST", StringComparison.Ordinal)
                         || l.Contains("PS2ENGINE:OBBTEST", StringComparison.Ordinal)
                         || l.Contains("PS2ENGINE:VERTCOMPACTOTEST", StringComparison.Ordinal))
                .TakeLast(16)
                .ToList();
            if (linhas.Count > 0)
            {
                _resumo.Text = $"✔ Telemetria lida de {Path.GetFileName(c)} ({linhas.Count} linha(s)).";
                _logBox.Text = string.Join(Environment.NewLine, linhas);
                return;
            }
        }
        _resumo.Text = "Nenhum registro VCHKSTATS/OBBTEST/VERTCOMPACTOTEST encontrado ainda. Rode o jogo no PCSX2/Play!/console para gerar telemetria.";
    }

    private void AtualizarEstimativaVertCompacto()
    {
        if (!long.TryParse((_vertsEstimativa.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long verts) || verts < 0)
            verts = 0;
        double padraoKiB = (verts * 64.0) / 1024.0;
        double compactKiB = (verts * 20.0) / 1024.0;
        double econKiB = padraoKiB - compactKiB;
        _vertCompactoInfo.Text = string.Create(CultureInfo.InvariantCulture,
            $"{verts:N0} vértices → Padrão (64 B): {padraoKiB:F1} KiB | VertCompacto20 (20 B): {compactKiB:F1} KiB | Economia: {econKiB:F1} KiB (−68.8%)");
    }

    private void AbrirPasta()
    {
        string dir = Path.Combine(_pasta, "disco", "STREAM");
        if (!Directory.Exists(dir)) dir = _pasta;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
        catch { }
    }
}
