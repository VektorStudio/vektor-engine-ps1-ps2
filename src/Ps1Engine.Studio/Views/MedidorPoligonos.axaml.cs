using Avalonia.Controls;
using Avalonia.Media;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio.Views;

/// <summary>O medidor de polígonos: o número, a barra até o limite e a cor do nível (verde, âmbar, vermelho).</summary>
public partial class MedidorPoligonos : UserControl
{
    public MedidorPoligonos()
    {
        InitializeComponent();
    }

    /// <summary>O último número mostrado (os testes olham).</summary>
    public int Poligonos { get; private set; } = -1;

    public BudgetLevel Nivel { get; private set; }

    /// <summary>Mostra o número de polígonos; -1 = sem sala aberta.</summary>
    public void Mostrar(int poligonos, string? sala = null)
    {
        Poligonos = poligonos;
        if (poligonos < 0)
        {
            Rotulo.Text = "△ sem sala";
            Barra.Value = 0;
            Nivel = BudgetLevel.Ok;
            return;
        }
        Nivel = Ps1Budget.NivelPoligonos(poligonos);
        string cor = Nivel switch { BudgetLevel.Ok => "#A6E3A1", BudgetLevel.Aviso => "#FAB387", _ => "#F38BA8" };
        Rotulo.Text = (sala != null ? sala + ": " : "") + $"△ {poligonos} / {Ps1Budget.PoligonosLimite}";
        Rotulo.Foreground = Barra.Foreground = Tema.Pincel(cor);
        Barra.Value = Math.Min(poligonos, Ps1Budget.PoligonosLimite);
    }
}
