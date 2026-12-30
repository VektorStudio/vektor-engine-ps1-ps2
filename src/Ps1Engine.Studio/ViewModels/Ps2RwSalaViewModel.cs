using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Um ponto da vista de cima: uma cópia (ou o modelo sem cópias), com a caixa do modelo já girada.</summary>
public sealed record Ps2RwPontoVista(int Modelo, int Copia, double X, double Z, double Giro, bool Escolhido, (float X0, float Z0, float X1, float Z1)? Caixa);

/// <summary>
/// HE16 (22/11/2026): a sub-aba 🧱 Sala RenderWare da 🏠 Cena do PS2. Os .txd e os modelos (.dff ou .bsp) de uma sala, a
/// posição, as cópias e a sombra de cada modelo, a vista de cima e o orçamento do modo de sala (a arena de 4 MB e os
/// 256 KB de VRAM); o salvar grava o json, copia os arquivos para disco/RW e refaz o scripts/rw_gerado.lua. Toda a conta
/// fica no <see cref="Ps2RwSala"/> do Core; aqui só o estado da tela.
/// </summary>
public sealed partial class Ps2RwSalaViewModel : ObservableObject
{
    public string Pasta { get; }

    public ObservableCollection<string> Salas { get; } = [];
    public ObservableCollection<string> Texturas { get; } = [];
    public ObservableCollection<string> Modelos { get; } = [];
    public ObservableCollection<string> Copias { get; } = [];

    [ObservableProperty] private string? _salaEscolhida;
    [ObservableProperty] private string _sala = "";
    [ObservableProperty] private int _texturaIndex = -1, _modeloIndex = -1, _copiaIndex = -1;
    [ObservableProperty] private double _modeloX, _modeloY, _modeloZ;
    [ObservableProperty] private bool _sombra;
    [ObservableProperty] private double _uvVelU, _uvVelV, _matFxBrilho;
    [ObservableProperty] private double _copiaX, _copiaY, _copiaZ, _copiaGiro;
    [ObservableProperty] private string _orcamento = "";
    [ObservableProperty] private string _status = "";

    /// <summary>O documento que vai para o json.</summary>
    public Ps2RwSalaDoc Doc { get; private set; } = new();

    /// <summary>Os pontos da vista de cima; muda a cada <see cref="VistaMudou"/>.</summary>
    public IReadOnlyList<Ps2RwPontoVista> Pontos { get; private set; } = [];

    public event Action? VistaMudou;

    private readonly Dictionary<string, (float, float, float, float)?> _caixas = new(StringComparer.OrdinalIgnoreCase);
    private bool _sincronizando;

    public Ps2RwSalaViewModel(string pasta)
    {
        Pasta = pasta;
        AtualizarSalas();
        Refazer();
    }

    private Ps2RwModeloSala? ModeloAtual => ModeloIndex >= 0 && ModeloIndex < Doc.Modelos.Count ? Doc.Modelos[ModeloIndex] : null;

    private Ps2RwCopia? CopiaAtual => ModeloAtual is { } m && CopiaIndex >= 0 && CopiaIndex < m.Copias.Count ? m.Copias[CopiaIndex] : null;

    /// <summary>As salas que o projeto já conhece: as dos rw_salas/*.json e as do cena.json.</summary>
    public void AtualizarSalas()
    {
        var nomes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Ps2RwSalaDoc d in Ps2RwSala.Todas(Pasta)) nomes.Add(d.Sala);
        try
        {
            foreach (SalaCena s in Ps2Cena.Ler(Pasta)) nomes.Add(s.Nome);
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            // sem o cena.json (ou quebrado): só as salas RenderWare
            System.Diagnostics.Trace.TraceWarning($"[Ps2RwSalaViewModel] cena.json indisponível: {e.Message}");
        }
        Salas.Clear();
        foreach (string n in nomes.Where(n => n.Length > 0)) Salas.Add(n);
    }

    partial void OnSalaEscolhidaChanged(string? value)
    {
        if (value != null) Abrir(value);
    }

    /// <summary>Abre a sala (o json dela, ou uma sala vazia com o nome).</summary>
    public void Abrir(string sala)
    {
        string json = Ps2RwSala.CaminhoJson(Pasta, sala);
        try
        {
            Doc = File.Exists(json) ? Ps2RwSala.Ler(json) : new Ps2RwSalaDoc { Sala = sala };
            Status = File.Exists(json) ? $"Aberta: {Path.GetFileName(json)}." : $"A sala \"{sala}\" ainda não tem modelos RenderWare.";
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            Doc = new Ps2RwSalaDoc { Sala = sala };
            Status = $"✖ {Path.GetFileName(json)}: {e.Message}";
        }
        _sincronizando = true;
        Sala = Doc.Sala;
        _sincronizando = false;
        ModeloIndex = -1;
        Refazer();
        if (Doc.Modelos.Count > 0) ModeloIndex = 0;
    }

    [RelayCommand]
    private void Nova()
    {
        Doc = new Ps2RwSalaDoc { Sala = Sala };
        ModeloIndex = -1;
        Refazer();
        Status = "Sala nova: adicione os .txd e os modelos.";
    }

    partial void OnSalaChanged(string value)
    {
        if (!_sincronizando) Doc.Sala = value.Trim();
        AtualizarOrcamento();
    }

    // ------------------------------------------------------------------ as listas

    /// <summary>Adiciona um .txd ou um modelo (.dff ou .bsp), pela extensão.</summary>
    public void Adicionar(string arquivo)
    {
        string? ext = Ps2RwSala.Extensao(arquivo);
        if (ext == null)
        {
            Status = $"✖ {Path.GetFileName(arquivo)}: só .dff, .bsp ou .txd.";
            return;
        }
        string rel = Ps2RwSala.Relativo(Pasta, Path.GetFullPath(arquivo));
        if (ext == "TXD")
        {
            if (Doc.Texturas.Any(t => Ps2RwSala.Resolver(Pasta, t.Arquivo).Equals(Path.GetFullPath(arquivo), StringComparison.OrdinalIgnoreCase)))
            {
                Status = $"{Path.GetFileName(arquivo)} já está na sala.";
                return;
            }
            Doc.Texturas.Add(new Ps2RwTxdSala { Arquivo = rel });
        }
        else Doc.Modelos.Add(new Ps2RwModeloSala { Arquivo = rel });
        try
        {
            Ps2RwSala.Nomear(Pasta, Doc);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            if (ext == "TXD") Doc.Texturas.RemoveAt(Doc.Texturas.Count - 1);
            else Doc.Modelos.RemoveAt(Doc.Modelos.Count - 1);
            Status = "✖ " + e.Message;
            return;
        }
        Refazer();
        if (ext != "TXD") ModeloIndex = Doc.Modelos.Count - 1;
        Status = $"Adicionado: {Path.GetFileName(arquivo)} (no disco: RW/{(ext == "TXD" ? Doc.Texturas[^1].Disco : Doc.Modelos[^1].Disco)}).";
    }

    [RelayCommand]
    private void TirarTextura()
    {
        if (TexturaIndex < 0 || TexturaIndex >= Doc.Texturas.Count) return;
        Doc.Texturas.RemoveAt(TexturaIndex);
        Refazer();
    }

    [RelayCommand]
    private void TirarModelo()
    {
        if (ModeloAtual == null) return;
        Doc.Modelos.RemoveAt(ModeloIndex);
        ModeloIndex = -1;
        Refazer();
    }

    /// <summary>Uma cópia nova do modelo escolhido: no lugar dado, ou ao lado da última.</summary>
    public void AdicionarCopia(double? x = null, double? z = null)
    {
        if (ModeloAtual is not { } m)
        {
            Status = "Escolha um modelo na lista antes de pôr as cópias.";
            return;
        }
        if (m.Copias.Count >= Ps2RwSala.CopiasMax)
        {
            Status = $"A engine aceita até {Ps2RwSala.CopiasMax} cópias de um modelo.";
            return;
        }
        Ps2RwCopia? ult = m.Copias.Count > 0 ? m.Copias[^1] : null;
        var c = new Ps2RwCopia
        {
            X = Math.Round(x ?? (ult != null ? ult.X + 2 : m.X), 2),
            Y = ult?.Y ?? m.Y,
            Z = Math.Round(z ?? ult?.Z ?? m.Z, 2),
            Giro = ult?.Giro ?? 0,
        };
        m.Copias.Add(c);
        ListarCopias();
        CopiaIndex = m.Copias.Count - 1;
        AtualizarOrcamento();
        AtualizarVista();
    }

    [RelayCommand]
    private void NovaCopia() => AdicionarCopia();

    [RelayCommand]
    private void TirarCopia()
    {
        if (ModeloAtual is not { } m || CopiaAtual == null) return;
        m.Copias.RemoveAt(CopiaIndex);
        CopiaIndex = -1;
        ListarCopias();
        AtualizarOrcamento();
        AtualizarVista();
    }

    /// <summary>O clique na vista de cima: põe uma cópia; com Shift, muda a posição do modelo.</summary>
    public void CliqueVista(double x, double z, bool shift)
    {
        if (ModeloAtual is not { } m)
        {
            Status = "Escolha um modelo na lista: o clique na vista põe uma cópia dele.";
            return;
        }
        if (shift)
        {
            (ModeloX, ModeloZ) = (Math.Round(x, 2), Math.Round(z, 2));
            m.X = ModeloX;
            m.Z = ModeloZ;
            AtualizarVista();
            return;
        }
        AdicionarCopia(x, z);
    }

    partial void OnModeloIndexChanged(int value)
    {
        _sincronizando = true;
        if (ModeloAtual is { } m)
            (ModeloX, ModeloY, ModeloZ, Sombra, UvVelU, UvVelV, MatFxBrilho) = (m.X, m.Y, m.Z, m.Sombra, m.UvVelU, m.UvVelV, m.MatFxBrilho);
        _sincronizando = false;
        ListarCopias();
        CopiaIndex = -1;
        AtualizarVista();
    }

    partial void OnCopiaIndexChanged(int value)
    {
        _sincronizando = true;
        if (CopiaAtual is { } c) (CopiaX, CopiaY, CopiaZ, CopiaGiro) = (c.X, c.Y, c.Z, c.Giro);
        _sincronizando = false;
        AtualizarVista();
    }

    partial void OnModeloXChanged(double value) => MudouModelo();
    partial void OnModeloYChanged(double value) => MudouModelo();
    partial void OnModeloZChanged(double value) => MudouModelo();
    partial void OnSombraChanged(bool value) => MudouModelo();
    partial void OnUvVelUChanged(double value) => MudouModelo();
    partial void OnUvVelVChanged(double value) => MudouModelo();
    partial void OnMatFxBrilhoChanged(double value) => MudouModelo();

    private void MudouModelo()
    {
        if (_sincronizando || ModeloAtual is not { } m) return;
        (m.X, m.Y, m.Z, m.Sombra, m.UvVelU, m.UvVelV, m.MatFxBrilho) = (ModeloX, ModeloY, ModeloZ, Sombra, UvVelU, UvVelV, MatFxBrilho);
        AtualizarVista();
    }

    partial void OnCopiaXChanged(double value) => MudouCopia();
    partial void OnCopiaYChanged(double value) => MudouCopia();
    partial void OnCopiaZChanged(double value) => MudouCopia();
    partial void OnCopiaGiroChanged(double value) => MudouCopia();

    private void MudouCopia()
    {
        if (_sincronizando || CopiaAtual is not { } c) return;
        (c.X, c.Y, c.Z, c.Giro) = (CopiaX, CopiaY, CopiaZ, CopiaGiro);
        if (CopiaIndex >= 0 && CopiaIndex < Copias.Count)
        {
            int i = CopiaIndex;
            _sincronizando = true;
            Copias[i] = TextoCopia(i, c);
            CopiaIndex = i;
            _sincronizando = false;
        }
        AtualizarVista();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"));

    private static string TextoCopia(int i, Ps2RwCopia c) => $"{i + 1}: {F(c.X)}; {F(c.Y)}; {F(c.Z)} · {F(c.Giro)}°";

    private void ListarCopias()
    {
        Copias.Clear();
        if (ModeloAtual is { } m)
            for (int i = 0; i < m.Copias.Count; i++) Copias.Add(TextoCopia(i, m.Copias[i]));
    }

    /// <summary>Refaz as listas, o orçamento e a vista a partir do documento.</summary>
    private void Refazer()
    {
        int mi = ModeloIndex;
        Texturas.Clear();
        foreach (Ps2RwTxdSala t in Doc.Texturas) Texturas.Add($"RW/{t.Disco} ← {Path.GetFileName(t.Arquivo)}");
        Modelos.Clear();
        foreach (Ps2RwModeloSala m in Doc.Modelos) Modelos.Add($"RW/{m.Disco} ← {Path.GetFileName(m.Arquivo)}");
        ModeloIndex = -1;
        if (mi >= 0 && mi < Doc.Modelos.Count) ModeloIndex = mi;
        AtualizarOrcamento();
        AtualizarVista();
    }

    private void AtualizarOrcamento()
    {
        try
        {
            Orcamento = Ps2RwSala.Texto(Ps2RwSala.Orcamento(Pasta, Doc));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Orcamento = "✖ " + e.Message;
        }
    }

    private (float X0, float Z0, float X1, float Z1)? Caixa(Ps2RwModeloSala m)
    {
        string a = Ps2RwSala.Resolver(Pasta, m.Arquivo);
        if (!_caixas.TryGetValue(a, out var c)) _caixas[a] = c = Ps2RwSala.Caixa(a);
        return c;
    }

    private void AtualizarVista()
    {
        var o = new List<Ps2RwPontoVista>();
        for (int i = 0; i < Doc.Modelos.Count; i++)
        {
            Ps2RwModeloSala m = Doc.Modelos[i];
            var cx = Caixa(m);
            if (m.Copias.Count == 0) o.Add(new Ps2RwPontoVista(i, -1, m.X, m.Z, 0, i == ModeloIndex, cx));
            for (int k = 0; k < m.Copias.Count; k++)
                o.Add(new Ps2RwPontoVista(i, k, m.Copias[k].X, m.Copias[k].Z, m.Copias[k].Giro, i == ModeloIndex && (CopiaIndex < 0 || CopiaIndex == k), cx));
        }
        Pontos = o;
        VistaMudou?.Invoke();
    }

    // ------------------------------------------------------------------ salvar

    [RelayCommand]
    public void Salvar()
    {
        if (Doc.Sala.Trim().Length == 0)
        {
            Status = "✖ Escreva o nome da sala (o mesmo do entrar_sala) antes de salvar.";
            return;
        }
        try
        {
            Ps2RwSalaResultado r = Ps2RwSala.Salvar(Pasta, Doc);
            Refazer();
            AtualizarSalas();
            Status = $"💾 Salvo: {Ps2RwSala.Relativo(Pasta, r.Json)}, {r.Copiados.Count} arquivo(s) em disco/RW e scripts/{Ps2RwSala.ArquivoLua}."
                     + (r.Orcamento.Avisos.Count > 0 ? $" ⚠ {r.Orcamento.Avisos.Count} aviso(s) no orçamento." : "");
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            Status = "✖ " + e.Message;
        }
    }
}
