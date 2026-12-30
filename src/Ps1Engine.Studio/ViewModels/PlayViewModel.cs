using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>O que a aba ▶ Jogar pede para a janela fazer (a janela liga ao emulador de verdade; os testes, a um falso).</summary>
public sealed class PlayActions
{
    /// <summary>Compila e abre o jogo encaixado (record: build de gravação). Devolve o problema, ou null se abriu.</summary>
    public required Func<bool, Task<string?>> Start { get; init; }

    public required Action Stop { get; init; }

    /// <summary>F6: manda a sala, as texturas e os scripts para o jogo. Devolve a mensagem.</summary>
    public required Func<Task<string>> Update { get; init; }

    /// <summary>Para a gravação: o caminho da fita, ou a mensagem do problema (começando com "✖").</summary>
    public required Func<Task<string>> StopRecording { get; init; }

    public required Func<Task<TapeReplayResult?>> Replay { get; init; }

    /// <summary>Põe a última fita no disco como a demonstração (item 58, 4b); devolve a mensagem.</summary>
    public required Func<string> UseAsDemo { get; init; }

    /// <summary>As linhas novas do jogo (PS1ENGINE:...) no log do emulador.</summary>
    public required Func<IReadOnlyList<string>> ReadLog { get; init; }

    public required Action<string> OpenFile { get; init; }
}

/// <summary>
/// Aba ▶ Jogar (MVVM): jogar dentro do Studio com o DuckStation encaixado (Views/PlayPanel.axaml), atualizar ao vivo
/// (F6), gravar e repetir a partida (TapeSession) e ver os autotestes e marcadores do jogo chegando em tempo real.
/// Ideia do "jogar e testar dentro do editor" do PSoXide; código próprio.
/// </summary>
public sealed partial class PlayViewModel : ObservableObject
{
    public const int MaxLines = 400;
    private readonly PlayActions _a;

    public ObservableCollection<string> Lines { get; } = [];

    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private bool _isRecording;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _status = "Aperte ▶ Jogar: o jogo compila e abre aqui dentro.";
    [ObservableProperty] private int _okCount;
    [ObservableProperty] private int _failCount;
    [ObservableProperty] private string? _lastChart;

    public PlayViewModel(PlayActions actions)
    {
        _a = actions ?? throw new ArgumentNullException(nameof(actions));
    }

    public bool CanStart => !IsRunning && !Busy;

    public bool CanUseRunning => IsRunning && !Busy;

    partial void OnIsRunningChanged(bool value) => NotifyButtons();

    partial void OnBusyChanged(bool value) => NotifyButtons();

    partial void OnIsRecordingChanged(bool value) => NotifyButtons();

    partial void OnLastChartChanged(string? value) => OpenChartCommand.NotifyCanExecuteChanged();

    private void NotifyButtons()
    {
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanUseRunning));
        PlayCommand.NotifyCanExecuteChanged();
        RecordCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        UpdateCommand.NotifyCanExecuteChanged();
        StopRecordingCommand.NotifyCanExecuteChanged();
        ReplayCommand.NotifyCanExecuteChanged();
    }

    private bool CanStartNow() => CanStart;

    private bool CanUseRunningNow() => CanUseRunning;

    private bool CanStopRecording() => CanUseRunning && IsRecording;

    private bool CanReplay() => !IsRunning && !Busy;

    private bool CanOpenChart() => LastChart != null;

    [RelayCommand(CanExecute = nameof(CanStartNow))]
    private Task Play() => StartAsync(false);

    [RelayCommand(CanExecute = nameof(CanStartNow))]
    private Task Record() => StartAsync(true);

    private async Task StartAsync(bool record)
    {
        Busy = true;
        Status = record ? "Compilando o build de gravação..." : "Compilando e abrindo o jogo...";
        try
        {
            Lines.Clear();
            OkCount = FailCount = 0;
            string? problem = await _a.Start(record);
            if (problem != null)
            {
                Status = "✖ " + problem;
                return;
            }
            IsRunning = true;
            IsRecording = record;
            Status = record ? "⏺ Gravando: jogue a partir da tela de início; ⏹ Parar gravação guarda a fita." : "▶ Jogando. F6 manda as mudanças da sala para o jogo sem reiniciar.";
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseRunningNow))]
    private void Stop()
    {
        _a.Stop();
        IsRunning = false;
        IsRecording = false;
        Status = "⏹ Parado.";
    }

    [RelayCommand(CanExecute = nameof(CanUseRunningNow))]
    private async Task Update()
    {
        Busy = true;
        try
        {
            Status = await _a.Update();
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStopRecording))]
    private async Task StopRecording()
    {
        Busy = true;
        try
        {
            string r = await _a.StopRecording();
            Status = r.StartsWith('✖') ? r : "✔ Fita guardada: " + r + " (🔁 Repetir sem janela confere e mostra o gráfico).";
            if (!r.StartsWith('✖'))
            {
                _a.Stop();
                IsRunning = false;
                IsRecording = false;
            }
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanReplay))]
    private async Task Replay()
    {
        Busy = true;
        Status = "🔁 Repetindo a última fita sem janela (pode levar alguns minutos)...";
        try
        {
            TapeReplayResult? r = await _a.Replay();
            if (r == null)
            {
                Status = "✖ Nenhuma fita no projeto: grave uma com ⏺ Gravar partida.";
                return;
            }
            LastChart = r.ChartPath;
            Status = (r.Ok ? "✔ " : "✖ ") + r.Detail + (r.Summary.Length > 0 ? " — " + r.Summary : "");
            if (r.ChartPath != null) _a.OpenFile(r.ChartPath);
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanReplay))]
    private void UseAsDemo() => Status = _a.UseAsDemo();

    [RelayCommand(CanExecute = nameof(CanOpenChart))]
    private void OpenChart()
    {
        if (LastChart != null) _a.OpenFile(LastChart);
    }

    [RelayCommand]
    private void ClearLog()
    {
        Lines.Clear();
        OkCount = FailCount = 0;
    }

    /// <summary>Chamado a cada ~0,5 s pela janela: traz as linhas novas do jogo e conta os autotestes.</summary>
    public void Poll()
    {
        if (!IsRunning) return;
        foreach (string l in _a.ReadLog())
        {
            Lines.Add(l);
            if (l.Contains(" OK", StringComparison.Ordinal) && l.Contains("TEST", StringComparison.Ordinal)) OkCount++;
            if (l.Contains(" FAIL", StringComparison.Ordinal)) FailCount++;
        }
        while (Lines.Count > MaxLines) Lines.RemoveAt(0);
    }

    /// <summary>O emulador fechou por fora (a pessoa fechou a janela): volta ao estado parado.</summary>
    public void EmulatorExited()
    {
        IsRunning = false;
        IsRecording = false;
        Status = "O emulador fechou.";
    }
}
