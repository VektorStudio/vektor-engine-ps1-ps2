using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// O terreno por regra na aba 🗺 Mundo → 🏔 Terreno (GP1, 16/11/2026; <see cref="Ps2TerrenoGerador"/>): os controles do
/// lugar (a semente, os morros, o vale, o barranco, a estrada, os lugares planos e a inclinação máxima), o botão que grava
/// o <c>assets/terreno/altura.png</c> (a anterior fica guardada) e a prévia da imagem com o que foi medido na grade do jogo.
/// </summary>
public sealed partial class Ps2ProjetoViewModel
{
    [ObservableProperty] private decimal _terSemente = 1;
    [ObservableProperty] private decimal _terMorros = 30;
    [ObservableProperty] private decimal _terEscala = 24;
    [ObservableProperty] private decimal _terVale;
    [ObservableProperty] private decimal _terBarranco = 40;
    [ObservableProperty] private decimal _terLarguraBarranco = 10;
    [ObservableProperty] private decimal _terInclinacao = 24;
    [ObservableProperty] private decimal _terLarguraEstrada = 4;
    [ObservableProperty] private string _terEstrada = "";
    [ObservableProperty] private string _terPlanos = "";

    /// <summary>DS11 i (20/11/2026): a praia do gerador (AQ6) na tela: "lado,nivel,linha,largura,fundo" ou vazio (sem praia).</summary>
    [ObservableProperty] private string _terPraia = "";

    /// <summary>GP6 (20/11/2026): gravar também a cor.png (a estrada, a valeta, a areia e as encostas) com as cores da receita.</summary>
    [ObservableProperty] private bool _terCor;
    [ObservableProperty] private string _terRelatorio = "Gere o terreno pelas regras acima (a imagem atual, se houver, fica guardada).";
    [ObservableProperty] private Bitmap? _terPrevia;

    private bool _terReceitaLida;

    /// <summary>Uma vez por projeto aberto: os controles começam da receita gravada (o gerador.json), se houver.</summary>
    private void CarregarReceitaTerreno()
    {
        if (!_terReceitaLida)
        {
            _terReceitaLida = true;
            if (Ps2TerrenoGerador.LerReceita(Pasta) is { } r)
            {
                TerSemente = r.Semente;
                TerMorros = (decimal)Math.Round(r.Morros * 100, 1);
                TerEscala = (decimal)r.EscalaMorros;
                TerVale = (decimal)Math.Round(r.Vale * 100, 1);
                TerBarranco = (decimal)Math.Round(r.Barranco * 100, 1);
                TerLarguraBarranco = (decimal)r.LarguraBarranco;
                TerInclinacao = (decimal)r.InclinacaoMax;
                TerLarguraEstrada = (decimal)r.LarguraEstrada;
                TerEstrada = Ps2TerrenoTexto.DeEstrada(r.Estrada);
                TerPlanos = Ps2TerrenoTexto.DePlanos(r.Planos);
                TerPraia = Ps2TerrenoTexto.DePraia(r.Praia);
                TerCor = r.Cores != null;
            }
        }
        CarregarPreviaTerreno();
    }

    private void CarregarPreviaTerreno()
    {
        string? arq = Ps2Terreno.Fonte(Pasta);
        Bitmap? antiga = TerPrevia;
        try
        {
            if (arq == null) TerPrevia = null;
            else
            {
                using FileStream fs = File.OpenRead(arq);
                TerPrevia = new Bitmap(fs);
            }
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            TerPrevia = null;
        }
        if (!ReferenceEquals(antiga, TerPrevia)) antiga?.Dispose();
    }

    private Ps2TerrenoReceita ReceitaDaTela()
    {
        Ps2TerrenoReceita r = Ps2TerrenoGerador.LerReceita(Pasta) ?? new Ps2TerrenoReceita();
        return r with
        {
            Semente = (int)TerSemente,
            Morros = (float)TerMorros / 100f,
            EscalaMorros = (float)TerEscala,
            Vale = (float)TerVale / 100f,
            Barranco = (float)TerBarranco / 100f,
            LarguraBarranco = (float)TerLarguraBarranco,
            InclinacaoMax = (float)TerInclinacao,
            LarguraEstrada = (float)TerLarguraEstrada,
            Estrada = Ps2TerrenoTexto.Estrada(TerEstrada ?? ""),
            Planos = Ps2TerrenoTexto.Planos(TerPlanos ?? ""),
            // antes a tela mantinha a praia já gravada sem mostrar; agora o campo manda (vazio = sem praia)
            Praia = string.IsNullOrWhiteSpace(TerPraia) ? null : Ps2TerrenoTexto.Praia(TerPraia),
            // GP6: as cores gravadas na receita (as do jogo) ficam; ligado sem cores, as padrão
            Cores = TerCor ? r.Cores ?? new Ps2TerrenoCores() : null,
        };
    }

    /// <summary>Gera o terreno com os controles da tela.</summary>
    [RelayCommand]
    private async Task GerarTerreno()
    {
        if (Aguarde()) return;
        Ps2TerrenoReceita r;
        try
        {
            r = ReceitaDaTela();
        }
        catch (FormatException e)
        {
            Status = "✖ Terreno: " + e.Message;
            return;
        }
        Ocupado = true;
        Status = "⏳ Gerando o terreno pelas regras...";
        Ps2TerrenoGerado? g = null;
        string? erro = null;
        try
        {
            g = await Task.Run(() => Ps2TerrenoGerador.Gerar(Pasta, r));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            erro = e.Message;
        }
        _ui(() =>
        {
            Ocupado = false;
            if (g == null)
            {
                Status = "✖ O terreno não foi gerado: " + erro;
                return;
            }
            AtualizarConteudo();
            CarregarPreviaTerreno();
            TerRelatorio = $"Semente {r.Semente}: de {g.Minimo:0.00} a {g.Maximo:0.00} m (desnível {g.Desnivel:0.00} m); a inclinação máxima "
                + $"medida na grade do jogo é {g.InclinacaoMaxMedida:0.0}° (pedida {g.InclinacaoPedida:0.#}°)."
                + (g.Anterior != null ? $"\nA imagem anterior ficou em assets/terreno/{Path.GetFileName(g.Anterior)}." : "")
                + (g.Cor != null ? "\nA cor do chão foi para assets/terreno/cor.png" + (g.CorAnterior != null ? $" (a anterior em {Path.GetFileName(g.CorAnterior)})." : ".") : "")
                + string.Concat(g.Avisos.Select(a => "\n⚠ " + a));
            Status = "✔ Terreno gerado em assets/terreno/altura.png (o próximo build leva).";
        });
    }

    /// <summary>O lado do terreno em metros (o do ps2projeto.json; 64 sem ele).</summary>
    private float TerTamanho()
    {
        Ps2ProjetoInfo? pi = Ps2Projeto.Info(Pasta);
        return pi is { TerrenoTamanho: > 0 } ? pi.TerrenoTamanho : 64f;
    }

    private static string Metros(float v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// GP10 (20/11/2026): o clique na vista de cima do terreno (u, v de 0 a 1; a linha de cima é −Z, como a imagem). Sem
    /// o Shift, o ponto entra no fim da estrada; com o Shift, vira um lugar plano de 2,5 m de raio na altura do chão ali
    /// (a frente de uma porta, o pátio). Devolve o ponto em metros.
    /// </summary>
    public (float X, float Z) TerrenoClique(double u, double v, bool plano)
    {
        float tam = TerTamanho();
        float x = (float)Math.Round((Math.Clamp(u, 0, 1) - 0.5) * tam * 2) / 2f; // de meio em meio metro
        float z = (float)Math.Round((Math.Clamp(v, 0, 1) - 0.5) * tam * 2) / 2f;
        if (plano)
        {
            Ps2TerrenoDados? d = Ps2Terreno.Ler(Pasta, []);
            float alt = d != null ? Ps2Terreno.Altura(d, x, z) : 0f;
            string novo = $"{Metros(x)},{Metros(z)},2.5,{alt.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}";
            TerPlanos = string.IsNullOrWhiteSpace(TerPlanos) ? novo : TerPlanos.TrimEnd(' ', ';') + "; " + novo;
            Status = $"⬛ Lugar plano em ({Metros(x)}, {Metros(z)}) na altura {alt:0.##} m (o raio e a altura podem ser trocados no texto).";
        }
        else
        {
            string novo = $"{Metros(x)},{Metros(z)}";
            TerEstrada = string.IsNullOrWhiteSpace(TerEstrada) ? novo : TerEstrada.TrimEnd(' ', ';') + "; " + novo;
            Status = $"🛣 Ponto da estrada em ({Metros(x)}, {Metros(z)}). Gere o terreno para ver.";
        }
        return (x, z);
    }

    /// <summary>GP10: as marcas da vista de cima (u, v de 0 a 1): os pontos da estrada em ordem e os lugares planos (com o
    /// raio em fração do lado). O texto que não abre não marca nada.</summary>
    public (List<(double U, double V)> Estrada, List<(double U, double V, double Raio)> Planos) TerrenoMarcas()
    {
        float tam = TerTamanho();
        double U(float m) => m / tam + 0.5;
        var e = new List<(double, double)>();
        var p = new List<(double, double, double)>();
        try { e.AddRange(Ps2TerrenoTexto.Estrada(TerEstrada ?? "").Select(q => (U(q[0]), U(q[1])))); }
        catch (FormatException ex) { System.Diagnostics.Trace.TraceWarning($"[Terreno] Estrada com texto inválido: {ex.Message}"); }
        try { p.AddRange(Ps2TerrenoTexto.Planos(TerPlanos ?? "").Select(q => (U(q.X), U(q.Z), (double)(q.Raio / tam)))); }
        catch (FormatException ex) { System.Diagnostics.Trace.TraceWarning($"[Terreno] Planos com texto inválido: {ex.Message}"); }
        return (e, p);
    }

    /// <summary>GP10: tira o último ponto da estrada.</summary>
    [RelayCommand]
    private void TerTirarPonto()
    {
        var partes = (TerEstrada ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (partes.Count == 0) return;
        partes.RemoveAt(partes.Count - 1);
        TerEstrada = string.Join("; ", partes);
    }

    /// <summary>GP10: apaga a estrada.</summary>
    [RelayCommand]
    private void TerLimparEstrada() => TerEstrada = "";

    /// <summary>Uma semente nova e o terreno gerado com ela (os outros controles ficam).</summary>
    [RelayCommand]
    private async Task SementeNovaTerreno()
    {
        if (Ocupado) { Aguarde(); return; }
        TerSemente = Random.Shared.Next(1, 100000);
        await GerarTerreno();
    }
}
