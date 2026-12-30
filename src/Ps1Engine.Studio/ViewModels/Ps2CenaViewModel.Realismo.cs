using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// Controles manuais de iluminação indireta GI/PRT (SH1) e flags de raycast/acústica/material GS por objeto
/// na aba 🏠 Cena do PS2. Cada sala pode ter até <see cref="Ps2Cena.SondasPorSala"/> sondas manuais
/// posicionadas exatamente onde o desenvolvedor deseja rebote colorido, sombra de contato e AO.
/// </summary>
public sealed partial class Ps2CenaViewModel
{
    private readonly record struct ExtraObjetoCena(bool RecebeGi, bool BloqueiaRaio, bool AbafaSom, float AbafaPeso, string MaterialGs, float BlinnForca, float BlinnBrilho, float BumpForca)
    {
        public static readonly ExtraObjetoCena Padrao = new(true, true, false, 0.60f, "", 0f, 32f, 0f);
    }

    private readonly Dictionary<Guid, ExtraObjetoCena> _extrasObj = [];

    public static IReadOnlyList<string> MateriaisGsOpcoes { get; } =
    [
        "",
        .. Ps2RealismoEngine.CatalogoMateriaisGs().Select(m => m.Id)
    ];

    [ObservableProperty] private bool _objRecebeGi = true;
    [ObservableProperty] private bool _objBloqueiaRaio = true;
    [ObservableProperty] private bool _objAbafaSom;
    [ObservableProperty] private double _objAbafaPeso = 0.60;
    [ObservableProperty] private string _objMaterialGs = "";
    [ObservableProperty] private double _objBlinnForca;
    [ObservableProperty] private double _objBlinnBrilho = 32.0;
    [ObservableProperty] private double _objBumpForca;

    public ObservableCollection<string> Sondas { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemSondaEscolhida))]
    private int _sondaIndex = -1;

    [ObservableProperty] private string _sondaNome = "sonda";
    [ObservableProperty] private double _sondaX;
    [ObservableProperty] private double _sondaY = 1.4;
    [ObservableProperty] private double _sondaZ;
    [ObservableProperty] private double _sondaRaio = 6.0;
    [ObservableProperty] private bool _sondaUsaRebote = true;
    [ObservableProperty] private bool _sondaUsaAo = true;
    [ObservableProperty] private string _sondasStatus = "";

    private bool _carregandoSonda;

    public bool TemSondaEscolhida => SondaIndex is >= 0;

    private void CarregarExtraObjeto(SceneObject so, ObjetoCena o) =>
        _extrasObj[so.Id] = new ExtraObjetoCena(o.RecebeGi, o.BloqueiaRaio, o.AbafaSom, Math.Clamp(o.AbafaPeso <= 0f ? 0.60f : o.AbafaPeso, 0.05f, 0.95f), o.MaterialGs ?? "", o.BlinnForca, Math.Clamp(o.BlinnBrilho <= 0f ? 32f : o.BlinnBrilho, 2f, 128f), o.BumpForca);

    private ExtraObjetoCena ExtraDoObjeto(SceneObject so) =>
        _extrasObj.TryGetValue(so.Id, out ExtraObjetoCena ex) ? ex : ExtraObjetoCena.Padrao;

    private void SincronizarExtraObjetoSelecionado(SceneObject? ativo)
    {
        ExtraObjetoCena ex = ativo != null ? ExtraDoObjeto(ativo) : ExtraObjetoCena.Padrao;
        ObjRecebeGi = ex.RecebeGi;
        ObjBloqueiaRaio = ex.BloqueiaRaio;
        ObjAbafaSom = ex.AbafaSom;
        ObjAbafaPeso = Math.Round(ex.AbafaPeso, 2);
        ObjMaterialGs = ex.MaterialGs;
        ObjBlinnForca = Math.Round(ex.BlinnForca, 2);
        ObjBlinnBrilho = Math.Round(ex.BlinnBrilho, 1);
        ObjBumpForca = Math.Round(ex.BumpForca, 2);
    }

    private void GuardarExtraObjeto()
    {
        if (_carregandoObj || Documento.Active is not { } ativo) return;
        _extrasObj[ativo.Id] = new ExtraObjetoCena(
            ObjRecebeGi, ObjBloqueiaRaio, ObjAbafaSom,
            (float)Math.Clamp(ObjAbafaPeso <= 0 ? 0.60 : ObjAbafaPeso, 0.05, 0.95),
            (ObjMaterialGs ?? "").Trim(),
            (float)Math.Clamp(ObjBlinnForca, 0, 2),
            (float)Math.Clamp(ObjBlinnBrilho, 2, 128),
            (float)Math.Clamp(ObjBumpForca, 0, 2));
        Validar();
    }

    partial void OnObjRecebeGiChanged(bool value) => GuardarExtraObjeto();
    partial void OnObjBloqueiaRaioChanged(bool value) => GuardarExtraObjeto();
    partial void OnObjAbafaSomChanged(bool value) => GuardarExtraObjeto();
    partial void OnObjAbafaPesoChanged(double value) => GuardarExtraObjeto();
    partial void OnObjMaterialGsChanged(string value)
    {
        if (!_carregandoObj && !string.IsNullOrWhiteSpace(value) && ObjBlinnForca <= 0.001 && ObjBumpForca <= 0.001)
        {
            PerfilBlinnBumpPs2 p = Ps2BlinnBump.CalcularPerfilBlinn(value);
            bool antes = _carregandoObj;
            _carregandoObj = true;
            ObjBlinnForca = Math.Round(p.Forca, 2);
            ObjBlinnBrilho = Math.Round(p.Brilho, 1);
            ObjBumpForca = Math.Round(p.Bump, 2);
            _carregandoObj = antes;
        }
        GuardarExtraObjeto();
    }
    partial void OnObjBlinnForcaChanged(double value) => GuardarExtraObjeto();
    partial void OnObjBlinnBrilhoChanged(double value) => GuardarExtraObjeto();
    partial void OnObjBumpForcaChanged(double value) => GuardarExtraObjeto();

    [RelayCommand]
    public void GerarBlinnBumpObjeto()
    {
        try
        {
            string? modelo = Documento.Active is { } ativo && _modeloDaMalha.TryGetValue(ativo.Mesh, out string? m) ? m : null;
            string? tex = ResolverTexturaDoModelo(modelo);
            ResultadoBlinnBumpPs2 r = Ps2BlinnBump.ExportarPacoteProjeto(
                Pasta, ObjMaterialGs, tex,
                (float)Math.Clamp(ObjBlinnForca, 0, 2),
                (float)Math.Clamp(ObjBlinnBrilho, 2, 128),
                (float)Math.Clamp(ObjBumpForca, 0, 2));
            string extraNorm = r.CaminhoNormalPng != null ? $" + normal map ({Path.GetFileName(r.CaminhoNormalPng)})" : "";
            Status = string.Create(CultureInfo.InvariantCulture,
                $"✔ Blinn-Phong + Bump gerado: matcap_blinn_64.png ({r.BytesVramMatcap / 1024} KB VRAM){extraNorm} + build/blinn_bump_ia.h.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            Status = "✖ Falha ao gerar Blinn-Phong/Bump: " + e.Message;
        }
    }

    private string? ResolverTexturaDoModelo(string? modelo)
    {
        if (string.IsNullOrWhiteSpace(modelo)) return null;
        string ia = Ps1Engine.Core.Producao.IaOrquestrador.PastaIa(Pasta);
        if (!Directory.Exists(ia)) return null;
        string direto = Path.Combine(ia, modelo, "textura.png");
        if (File.Exists(direto)) return direto;
        foreach (string dir in Directory.GetDirectories(ia).Order(StringComparer.Ordinal))
        {
            string objJson = Path.Combine(dir, Ps1Engine.Core.Producao.IaObjeto.FileName);
            if (!File.Exists(objJson)) continue;
            try
            {
                if (Ps1Engine.Core.Producao.IaObjeto.Load(dir) is { } o && string.Equals(o.Nome, modelo, StringComparison.Ordinal))
                {
                    string cand = Path.Combine(dir, "textura.png");
                    if (File.Exists(cand)) return cand;
                }
            }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
            {
                System.Diagnostics.Trace.TraceWarning($"Ps2Cena: ignorando '{objJson}' inválido ao buscar textura: {e.Message}");
            }
        }
        return null;
    }

    private static string RotuloSonda(SondaPrtCena sp)
    {
        string nome = string.IsNullOrWhiteSpace(sp.Nome) ? "sonda" : sp.Nome.Trim();
        string flags = (sp.UsaRebote ? "rebote" : "") + (sp.UsaRebote && sp.UsaAo ? "+" : "") + (sp.UsaAo ? "AO" : "");
        if (flags.Length == 0) flags = "direta";
        return string.Create(CultureInfo.InvariantCulture,
            $"🌐 {nome} ({sp.X:0.#}, {sp.Y:0.#}, {sp.Z:0.#}) r={sp.Raio:0.#}m [{flags}]");
    }

    private void AtualizarSondas()
    {
        Sondas.Clear();
        foreach (SondaPrtCena sp in Atual?.Sondas ?? []) Sondas.Add(RotuloSonda(sp));
        SondaIndex = Sondas.Count > 0 ? 0 : -1;
        PortasMudaram?.Invoke();
    }

    /// <summary>Caixas das sondas PRT/SH1 manuais para sobreposição no viewport 3D (eixos do Studio: Y para baixo).</summary>
    public IEnumerable<(Vector3 Min, Vector3 Max, string Rotulo)> CaixasSondas()
    {
        foreach (SondaPrtCena sp in Atual?.Sondas ?? [])
        {
            var c = new Vector3(sp.X, -sp.Y, sp.Z);
            string nome = string.IsNullOrWhiteSpace(sp.Nome) ? "PRT" : sp.Nome.Trim();
            yield return (c - new Vector3(0.22f), c + new Vector3(0.22f), "🌐 " + nome);
        }
    }

    partial void OnSondaIndexChanged(int value)
    {
        if (_trocandoRotulo) return;
        SondaPrtCena? sp = Atual is { } s && value >= 0 && value < s.Sondas.Count ? s.Sondas[value] : null;
        _carregandoSonda = true;
        SondaNome = sp?.Nome ?? "sonda";
        SondaX = sp?.X ?? 0;
        SondaY = sp?.Y ?? 1.4;
        SondaZ = sp?.Z ?? 0;
        SondaRaio = sp?.Raio ?? 6.0;
        SondaUsaRebote = sp?.UsaRebote ?? true;
        SondaUsaAo = sp?.UsaAo ?? true;
        _carregandoSonda = false;
    }

    private void GuardarSonda()
    {
        if (_carregandoSonda || _trocandoRotulo || Atual is not { } s || SondaIndex < 0 || SondaIndex >= s.Sondas.Count) return;
        SondaPrtCena sp = s.Sondas[SondaIndex];
        sp.Nome = string.IsNullOrWhiteSpace(SondaNome) ? "sonda" : SondaNome.Trim();
        sp.X = (float)SondaX;
        sp.Y = (float)SondaY;
        sp.Z = (float)SondaZ;
        sp.Raio = (float)Math.Clamp(SondaRaio, 0.25, 64.0);
        sp.UsaRebote = SondaUsaRebote;
        sp.UsaAo = SondaUsaAo;
        string rotulo = RotuloSonda(sp);
        if (SondaIndex < Sondas.Count && Sondas[SondaIndex] != rotulo)
        {
            int i = SondaIndex;
            _trocandoRotulo = true;
            Sondas[i] = rotulo;
            SondaIndex = i;
            _trocandoRotulo = false;
        }
        PortasMudaram?.Invoke();
        Validar();
    }

    partial void OnSondaNomeChanged(string value) => GuardarSonda();
    partial void OnSondaXChanged(double value) => GuardarSonda();
    partial void OnSondaYChanged(double value) => GuardarSonda();
    partial void OnSondaZChanged(double value) => GuardarSonda();
    partial void OnSondaRaioChanged(double value) => GuardarSonda();
    partial void OnSondaUsaReboteChanged(bool value) => GuardarSonda();
    partial void OnSondaUsaAoChanged(bool value) => GuardarSonda();

    [RelayCommand]
    public void NovaSonda()
    {
        if (Atual is not { } s)
        {
            Status = "Crie ou escolha uma sala antes de pôr uma sonda PRT.";
            return;
        }
        if (s.Sondas.Count >= Ps2Cena.SondasPorSala)
        {
            Status = $"✖ A sala já tem {Ps2Cena.SondasPorSala} sondas PRT (o limite por sala).";
            return;
        }
        var nova = new SondaPrtCena
        {
            Nome = $"sonda{s.Sondas.Count + 1}",
            X = Documento.Active != null ? MathF.Round(Documento.Active.Position.X, 2) : 0f,
            Y = 1.4f,
            Z = Documento.Active != null ? MathF.Round(Documento.Active.Position.Z, 2) : 0f,
            Raio = 6.0f,
            UsaRebote = true,
            UsaAo = true
        };
        s.Sondas.Add(nova);
        AtualizarSondas();
        SondaIndex = s.Sondas.Count - 1;
        SondasStatus = $"Sonda '{nova.Nome}' adicionada. Posicione X/Y/Z, ajuste o raio e clique em 🔥 Assar GI PRT.";
        Validar();
    }

    [RelayCommand]
    public void GerarGradeSondas()
    {
        if (Atual is not { } s)
        {
            Status = "Crie ou escolha uma sala antes de gerar a grade de sondas.";
            return;
        }
        s.Sondas = Ps2RealismoEngine.GerarSondasIniciais(s);
        AtualizarSondas();
        SondasStatus = $"⚡ Grade inicial de {s.Sondas.Count} sondas gerada em '{s.Nome}'. Edite cada ponto manualmente como quiser.";
        Validar();
    }

    [RelayCommand]
    public void ApagarSonda()
    {
        if (Atual is not { } s || SondaIndex < 0 || SondaIndex >= s.Sondas.Count) return;
        string removida = s.Sondas[SondaIndex].Nome;
        s.Sondas.RemoveAt(SondaIndex);
        AtualizarSondas();
        SondasStatus = $"Sonda '{removida}' removida.";
        Validar();
    }

    [RelayCommand]
    public void AssarGiPrt()
    {
        try
        {
            Salvar();
            ResultadoBakePrtPs2 r = Ps2RealismoEngine.AssarIluminacaoPrtRaytracing(Pasta, 24);
            SondasStatus = string.Create(CultureInfo.InvariantCulture,
                $"✔ Bake GI/PRT pronto: {r.SondasGeradas} sonda(s) ({r.SondasManuais} manuais, {r.SondasAuto} auto), {r.BloqueadoresUsados} bloqueador(es), {r.RaiosTracadosTotal} raios, AO={r.AoMedioGlobal:0.00}. Exportado para build/gi_prt_sondas.json e scripts/jogo.lua.");
            Status = SondasStatus;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
        {
            SondasStatus = "✖ Falha ao assar GI/PRT: " + e.Message;
            Status = SondasStatus;
        }
    }
}
