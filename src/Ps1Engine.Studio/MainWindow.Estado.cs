using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Ps1Engine.Studio;

/// <summary>MainWindow — Desfazer, Refazer e Salvar (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Desfazer, Refazer e Salvar

    // DSU1 (16/11/2026): saiu a pilha de "snapshots" de uma entidade em Q16.16 que não existia no jogo (o painel
    // Propriedades, os sliders e o "Último Snapshot (Pilha: 1/32)" da barra). O Desfazer agora é só o de verdade: o da
    // cena do Viewport e o do Editor C/C++. Nas outras abas ele diz que não há o que desfazer ali.

    /// <summary>O selo da barra de cima: "Salvo" ou "Alterações pendentes".</summary>
    private void UpdateStateUi()
    {
        if (StateStatusText == null) return;
        StateStatusText.Text = _hasUnsavedChanges ? "* Alterações pendentes" : "✔ Salvo";
        StateStatusText.Foreground = _hasUnsavedChanges ? Tema.Pincel("#F9E2AF") : Tema.Pincel("#A6E3A1");
    }

    private void OnSaveStateClick(object? sender, RoutedEventArgs e)
    {
        int saved = SaveEditorBuffersToProject(out List<string> errors);
        foreach (string err in errors)
        {
            AppendLog($"✖ Falha ao salvar {err}");
        }
        if (errors.Count == 0)
        {
            _hasUnsavedChanges = false;
            UpdateStateUi();
        }
        AppendLog(saved == 0 && errors.Count == 0
            ? "Nenhum arquivo do editor foi modificado; nada a salvar."
            : $"{saved} arquivo(s) do editor gravado(s) em '{ProjectContext.ProjectDir}'.");
    }

    /// <summary>DSU2: o "💾 Salvar tudo" da barra, do menu e o Ctrl+S gravam tudo o que o aviso de fechar grava.</summary>
    private void OnSalvarTudoClick(object? sender, RoutedEventArgs e) => SaveAllProjectChanges();

    /// <summary>Aba "📝 Editor" aberta (antes o teste era SelectedIndex == 1, que é o Grafo de Salas).</summary>
    private bool IsEditorTabActive => AbaAtual is { } t && ReferenceEquals(t, CodeTab);

    private const string NadaParaDesfazer = "Nada para desfazer nesta aba: o Desfazer vale na cena do Viewport 3D e no Editor C/C++.";

    private void OnUndoClick(object? sender, RoutedEventArgs e)
    {
        if (IsEditorTabActive || (CodeEditor != null && CodeEditor.IsKeyboardFocusWithin))
        {
            CodeEditorUndo();
        }
        else if (IsViewportTabActive)
        {
            ViewportSceneUndo(); // cena 3D do viewport
        }
        else
        {
            UpdateStatus(NadaParaDesfazer);
        }
    }

    private void OnRedoClick(object? sender, RoutedEventArgs e)
    {
        if (IsEditorTabActive || (CodeEditor != null && CodeEditor.IsKeyboardFocusWithin))
        {
            CodeEditorRedo();
        }
        else if (IsViewportTabActive)
        {
            ViewportSceneRedo();
        }
        else
        {
            UpdateStatus(NadaParaDesfazer);
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (ctrl && e.Key == Key.Z)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                OnRedoClick(sender, e);
            }
            else
            {
                OnUndoClick(sender, e);
            }
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.Y)
        {
            OnRedoClick(sender, e);
            e.Handled = true;
        }
        // DSU2 (16/11/2026): o menu mostrava Ctrl+S, Ctrl+N e Ctrl+O, mas nenhum estava ligado (o InputGesture do
        // MenuItem só desenha o texto). O editor de cenas trata o Ctrl+S dele antes de chegar aqui.
        else if (ctrl && e.Key == Key.S)
        {
            SaveAllProjectChanges();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.N)
        {
            OnNewProjectClick(sender, e);
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.O)
        {
            OnOpenProjectClick(sender, e);
            e.Handled = true;
        }
    }

    #endregion
}
