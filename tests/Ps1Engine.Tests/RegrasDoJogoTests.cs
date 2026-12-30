using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.World;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// ⚖ Regras do jogo (PS1): as opções do game_flow.json sem campo no resto do Studio. Muda uma de cada tipo (marca,
/// número inteiro, número com vírgula e texto dos finais), grava, relê e confere que os outros campos ficaram iguais.
/// </summary>
[Collection("Studio")]
public sealed class RegrasDoJogoTests : IDisposable
{
    private readonly string _project = CliContractsTests.CopyGameProjectToTemp();

    public void Dispose()
    {
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private static T Controle<T>(RegrasDoJogoWindow w, string nome) where T : Control => (T)w.Controles[nome];

    [AvaloniaFact]
    public void EachKindOfOptionIsSavedAndReadBackWithoutTouchingTheRest()
    {
        string arquivo = GameFlowDef.PathIn(_project);
        GameFlowDef antes = GameFlowDef.Load(_project);
        var w = new RegrasDoJogoWindow(_project);

        // a janela mostra o que está no arquivo
        Assert.Equal(antes.JumpEnabled, Controle<CheckBox>(w, nameof(GameFlowDef.JumpEnabled)).IsChecked);
        Assert.Equal((decimal)Math.Round(antes.PlayerWalkSpeed, 2), Controle<NumericUpDown>(w, nameof(GameFlowDef.PlayerWalkSpeed)).Value);

        Controle<CheckBox>(w, nameof(GameFlowDef.FlashlightFunnel)).IsChecked = !antes.FlashlightFunnel;
        Controle<CheckBox>(w, nameof(GameFlowDef.JumpEnabled)).IsChecked = !antes.JumpEnabled;
        Controle<NumericUpDown>(w, nameof(GameFlowDef.WeaponItem)).Value = 5;
        Controle<NumericUpDown>(w, nameof(GameFlowDef.Granulacao)).Value = 40;
        Controle<NumericUpDown>(w, nameof(GameFlowDef.PlayerWalkSpeed)).Value = 1.2m;
        Controle<NumericUpDown>(w, nameof(GameFlowDef.PlayerRunSpeed)).Value = 3.5m;
        Controle<NumericUpDown>(w, nameof(GameFlowDef.StaminaSeconds)).Value = 7.5m;
        Controle<TextBox>(w, "OtherEndings1").Text = "FIM RUIM\r\nVOCE FUGIU SOZINHO\r\n";
        Controle<TextBox>(w, "OtherEndings2").Text = "FIM BOM";
        Assert.True(w.Gravar());
        Assert.Equal("✔ Gravado; vale no próximo build.", w.Status);

        GameFlowDef depois = GameFlowDef.Load(_project);
        Assert.Equal(!antes.FlashlightFunnel, depois.FlashlightFunnel);
        Assert.Equal(!antes.JumpEnabled, depois.JumpEnabled);
        Assert.Equal(5, depois.WeaponItem);
        Assert.Equal(40, depois.Granulacao);
        Assert.Equal(1.2f, depois.PlayerWalkSpeed);
        Assert.Equal(3.5f, depois.PlayerRunSpeed);
        Assert.Equal(7.5f, depois.StaminaSeconds);
        Assert.Equal(2, depois.OtherEndings.Count);
        Assert.Equal(["FIM RUIM", "VOCE FUGIU SOZINHO"], depois.OtherEndings[0]);
        Assert.Equal(["FIM BOM"], depois.OtherEndings[1]);

        // os campos que a janela não mexe ficaram iguais: o JSON de antes e o de depois, com os da janela postos de volta
        depois.FlashlightFunnel = antes.FlashlightFunnel;
        depois.JumpEnabled = antes.JumpEnabled;
        depois.WeaponItem = antes.WeaponItem;
        depois.Granulacao = antes.Granulacao;
        depois.PlayerWalkSpeed = antes.PlayerWalkSpeed;
        depois.PlayerRunSpeed = antes.PlayerRunSpeed;
        depois.StaminaSeconds = antes.StaminaSeconds;
        depois.OtherEndings = antes.OtherEndings;
        Assert.Equal(JsonSerializer.Serialize(antes), JsonSerializer.Serialize(depois));

        // uma janela nova lê o que foi gravado
        var outra = new RegrasDoJogoWindow(_project);
        Assert.Equal(5m, Controle<NumericUpDown>(outra, nameof(GameFlowDef.WeaponItem)).Value);
        Assert.Equal(7.5m, Controle<NumericUpDown>(outra, nameof(GameFlowDef.StaminaSeconds)).Value);
        Assert.Equal("FIM RUIM\nVOCE FUGIU SOZINHO", Controle<TextBox>(outra, "OtherEndings1").Text);
        Assert.Equal("", Controle<TextBox>(outra, "OtherEndings3").Text);
        Assert.True(File.Exists(arquivo));
    }

    [AvaloniaFact]
    public void WhatTheGameRefusesIsNotSaved()
    {
        string antes = File.ReadAllText(GameFlowDef.PathIn(_project));
        var w = new RegrasDoJogoWindow(_project);

        // correr mais devagar que andar
        Controle<NumericUpDown>(w, nameof(GameFlowDef.PlayerWalkSpeed)).Value = 3m;
        Controle<NumericUpDown>(w, nameof(GameFlowDef.PlayerRunSpeed)).Value = 2m;
        Assert.False(w.Gravar());
        Assert.StartsWith("✖", w.Status);

        // o final 2 sem o final 1 (o "final N" conta pela ordem)
        Controle<NumericUpDown>(w, nameof(GameFlowDef.PlayerRunSpeed)).Value = 4m;
        Controle<TextBox>(w, "OtherEndings2").Text = "FIM";
        Assert.False(w.Gravar());

        // uma linha mais larga que a fonte da BIOS
        Controle<TextBox>(w, "OtherEndings1").Text = new string('X', GameFlowDef.MaxColumns + 1);
        Assert.False(w.Gravar());
        Assert.Equal(antes, File.ReadAllText(GameFlowDef.PathIn(_project)));
    }
}
