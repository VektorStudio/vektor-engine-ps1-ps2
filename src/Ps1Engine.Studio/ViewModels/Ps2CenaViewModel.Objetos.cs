using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// A lista dos objetos da sala e as propriedades em números na 🏠 Cena do PS2 (07/11, o V4 do porte: o outliner e o painel
/// de propriedades do Viewport do PS1). Os números são os do jogo (metros, o Y para cima), com as regras do PS2: o giro só em
/// volta do eixo vertical e a escala igual nos 3 eixos. Cada mudança é um passo do desfazer.
/// </summary>
public sealed partial class Ps2CenaViewModel
{
    /// <summary>Os objetos da sala aberta (o nome do modelo e onde está).</summary>
    public ObservableCollection<string> Instancias { get; } = [];

    [ObservableProperty] private int _instanciaIndex = -1;
    [ObservableProperty] private double _objX;
    [ObservableProperty] private double _objY;
    [ObservableProperty] private double _objZ;
    [ObservableProperty] private double _objGiro;
    [ObservableProperty] private double _objEscala = 1;

    private bool _carregandoObj;

    /// <summary>A sala tem um objeto escolhido (os campos ficam ligados).</summary>
    public bool TemObjetoEscolhido => Documento.Active != null;

    /// <summary>Refaz a lista e os campos pelo documento (o viewport mudou a seleção ou mexeu num objeto).</summary>
    private void AtualizarInstancias()
    {
        _carregandoObj = true;
        try
        {
            var objs = Documento.Objects;
            var rotulos = objs.Select((o, i) => string.Create(CultureInfo.InvariantCulture,
                $"{i + 1}. {o.Name} ({o.Position.X:0.##}, {-o.Position.Y:0.##}, {o.Position.Z:0.##})")).ToList();
            if (!rotulos.SequenceEqual(Instancias))
            {
                Instancias.Clear();
                foreach (string r in rotulos) Instancias.Add(r);
            }
            var ativo = Documento.Active;
            InstanciaIndex = ativo == null ? -1 : objs.ToList().FindIndex(o => o.Id == ativo.Id);
            if (ativo != null)
            {
                ObjX = Math.Round(ativo.Position.X, 3);
                ObjY = Math.Round(-ativo.Position.Y, 3);
                ObjZ = Math.Round(ativo.Position.Z, 3);
                ObjGiro = Math.Round(ativo.RotationDegrees.Y, 1);
                ObjEscala = Math.Round(ativo.Scale.X, 3);
            }
            SincronizarExtraObjetoSelecionado(ativo);
            OnPropertyChanged(nameof(TemObjetoEscolhido));
        }
        finally
        {
            _carregandoObj = false;
        }
    }

    partial void OnInstanciaIndexChanged(int value)
    {
        if (_carregandoObj || value < 0 || value >= Documento.Objects.Count) return;
        Documento.SelectOnly(Documento.Objects[value].Id);
    }

    private void GuardarObjeto(string passo)
    {
        if (_carregandoObj || Documento.Active is not { } o) return;
        Documento.Checkpoint(passo);
        o.Position = new Vector3((float)ObjX, -(float)ObjY, (float)ObjZ);
        o.RotationDegrees = new Vector3(0, (float)ObjGiro, 0); // o PS2: só em volta do eixo vertical
        float e = (float)Math.Clamp(ObjEscala, 0.01, 100);
        o.Scale = new Vector3(e);                               // e igual nos 3 eixos
        Documento.NotifyChanged();
    }

    partial void OnObjXChanged(double value) => GuardarObjeto("Mover X");
    partial void OnObjYChanged(double value) => GuardarObjeto("Mover Y");
    partial void OnObjZChanged(double value) => GuardarObjeto("Mover Z");
    partial void OnObjGiroChanged(double value) => GuardarObjeto("Girar");
    partial void OnObjEscalaChanged(double value) => GuardarObjeto("Escala");
}
