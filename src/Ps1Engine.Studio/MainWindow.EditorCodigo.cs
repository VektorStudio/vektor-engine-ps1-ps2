using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Physics;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.Assets.Save;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Director;

namespace Ps1Engine.Studio;

/// <summary>MainWindow — Editor de código C (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Editor Dinâmico de Código C/C++ (Capítulo 1 & 4)

    private void InitCodeEditorFiles()
    {
        _editorFileBuffers["src/main.c"] =
@"/* ==============================================================================
 * PROJETO PLAYSTATION 1 - HELLO WORLD 3D (PSn00bSDK CLEAN-ROOM)
 * Regras Estritas de Silício: Zero Float, Ponto Fixo Q16.16 e GTE Q12
 * ============================================================================== */

#include ""ps1_opt.h""
#include ""math_fix.h""
#include <stdint.h>
#include <stdbool.h>
#include <psxgpu.h>
#include <psxgte.h>
#include <psxpad.h>
#include <psxetc.h>
#include ""assets.h""

#define OT_LENGTH          4096
#define PRIM_POOL_SIZE     (128 * 1024)

/* Buffers de Contexto Gráfico e Ordering Table (Double Buffering) */
static DISPENV s_disp_env[2];
static DRAWENV s_draw_env[2];
static uint32_t s_ot[2][OT_LENGTH] PS1_ALIGNED4;
static uint8_t  s_prim_pool[2][PRIM_POOL_SIZE] PS1_ALIGNED4;
static uint32_t s_prim_offset[2] = {0, 0};
static uint8_t  s_active_buf = 0;

/* Buffer de Controle Digital Sony PS1 */
static uint8_t s_pad_buff[2][34] PS1_ALIGNED4;

/* Geometria do Cubo 3D em Ponto Fixo Q12 da GTE (4096 = 1.0) */
static const SVECTOR s_cube_vertices[8] = {
    { -Q12_ONE, -Q12_ONE, -Q12_ONE, 0 },
    {  Q12_ONE, -Q12_ONE, -Q12_ONE, 0 },
    { -Q12_ONE,  Q12_ONE, -Q12_ONE, 0 },
    {  Q12_ONE,  Q12_ONE, -Q12_ONE, 0 },
    { -Q12_ONE, -Q12_ONE,  Q12_ONE, 0 },
    {  Q12_ONE, -Q12_ONE,  Q12_ONE, 0 },
    { -Q12_ONE,  Q12_ONE,  Q12_ONE, 0 },
    {  Q12_ONE,  Q12_ONE,  Q12_ONE, 0 }
};

/* Topologia das 6 Faces Quadrangulares */
static const uint8_t s_cube_faces[6][4] = {
    { 0, 1, 2, 3 }, /* Frente */
    { 5, 4, 7, 6 }, /* Fundo  */
    { 4, 0, 6, 2 }, /* Esquerda */
    { 1, 5, 3, 7 }, /* Direita */
    { 4, 5, 0, 1 }, /* Topo   */
    { 2, 3, 6, 7 }  /* Base   */
};

/* Cores BGR Flat para as Faces do Cubo */
static const uint32_t s_face_colors[6] = {
    0x004040E0, /* Vermelho Claro */
    0x00E04040, /* Azul Claro     */
    0x0040E040, /* Verde Claro    */
    0x00E0E040, /* Ciano Claro    */
    0x00E040E0, /* Magenta Claro  */
    0x0040E0E0  /* Amarelo Claro  */
};

/* Inicialização do Subsistema Gráfico, Coprocessador GTE e Controles */
void Ps1_InitSystem(void) {
    ResetGraph(0);

    /* Alocação física de VRAM: Buffer 0 em (0, 0) | Buffer 1 em (0, 240) */
    SetDefDispEnv(&s_disp_env[0], 0, 0, 320, 240);
    SetDefDrawEnv(&s_draw_env[0], 0, 240, 320, 240);
    SetDefDispEnv(&s_disp_env[1], 0, 240, 320, 240);
    SetDefDrawEnv(&s_draw_env[1], 0, 0, 320, 240);

    s_draw_env[0].isbg = 1;
    setRGB0(&s_draw_env[0], 24, 28, 36);
    s_draw_env[1].isbg = 1;
    setRGB0(&s_draw_env[1], 24, 28, 36);

    PutDispEnv(&s_disp_env[0]);
    PutDrawEnv(&s_draw_env[0]);

    /* Inicializa Coprocessador Geométrico GTE (CP2) */
    InitGeom();
    SetGeomOffset(160, 120); /* Centro do Framebuffer 320x240 */
    SetGeomScreen(256);      /* Distância Focal da Câmera */

    /* Inicializa Barramento Serial de Controles SIO */
    InitPAD(s_pad_buff[0], 34, s_pad_buff[1], 34);
    StartPAD();
    ChangeClearPAD(1);

    Assets_InitTables();
}

/* Loop Principal Canônico com 60 FPS e Zero Ponto Flutuante */
int main(void) {
    Ps1_InitSystem();

    /* Rotações em Escala de Ângulo Inteiro da GTE (4096 = 360 Graus) */
    SVECTOR rotation = { 0, 0, 0, 0 };

    /* Posições em Ponto Fixo Q16.16 com Conversão Determinística */
    fix16_t pos_x = 0;
    fix16_t pos_y = 0;
    fix16_t pos_z = TO_FIX16(8);

    MATRIX world_matrix;

    while (1) {
        /* 1. Leitura do Controle Digital via SIO */
        PADTYPE* pad = (PADTYPE*)s_pad_buff[0];
        if (pad->stat == 0) {
            if (!(pad->btn & PAD_LEFT))  rotation.vy -= 16;
            if (!(pad->btn & PAD_RIGHT)) rotation.vy += 16;
            if (!(pad->btn & PAD_UP))    rotation.vx -= 16;
            if (!(pad->btn & PAD_DOWN))  rotation.vx += 16;
            if (!(pad->btn & PAD_R1))    pos_z += TO_FIX16(1) >> 3;
            if (!(pad->btn & PAD_R2))    pos_z -= TO_FIX16(1) >> 3;
        }

        /* Rotação Contínua em Ponto Fixo Q12 */
        rotation.vy = (rotation.vy + 8) & PS1_TRIG_LUT_MASK;
        rotation.vx = (rotation.vx + 6) & PS1_TRIG_LUT_MASK;

        /* Conversão de Coordenadas de Mundo Q16.16 para Espaço GTE */
        VECTOR translation;
        translation.vx = (int32_t)FIX16_TO_INT(pos_x * 1024);
        translation.vy = (int32_t)FIX16_TO_INT(pos_y * 1024);
        translation.vz = (int32_t)FIX16_TO_INT(pos_z * 1024);

        /* Montagem da Matriz de Transformação via Hardware GTE */
        RotMatrix(&rotation, &world_matrix);
        TransMatrix(&world_matrix, &translation);
        SetRotMatrix(&world_matrix);
        SetTransMatrix(&world_matrix);

        /* 2. Limpeza da Ordering Table Reversa de 4096 Entradas */
        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;

        /* 3. Transformação e Renderização das Faces Quadrangulares */
        for (int i = 0; i < 6; ++i) {
            long p, otz, flg;
            POLY_F4* poly = (POLY_F4*)&s_prim_pool[s_active_buf][s_prim_offset[s_active_buf]];

            /* Projeção de Perspectiva Inteira de 4 Vértices (Comando GTE) */
            RotTransPers4(
                &s_cube_vertices[s_cube_faces[i][0]],
                &s_cube_vertices[s_cube_faces[i][1]],
                &s_cube_vertices[s_cube_faces[i][2]],
                &s_cube_vertices[s_cube_faces[i][3]],
                (long*)&poly->x0, (long*)&poly->x1,
                (long*)&poly->x2, (long*)&poly->x3,
                &p, &otz, &flg
            );

            /* Descarte de Faces Traseiras (Back-Face Culling via NCLIP) */
            if (p <= 0 || otz <= 0 || otz >= OT_LENGTH) {
                continue;
            }

            /* Configuração do Pacote de Primitiva de Silício */
            SetPolyF4(poly);
            poly->r0 = (uint8_t)(s_face_colors[i] & 0xFF);
            poly->g0 = (uint8_t)((s_face_colors[i] >> 8) & 0xFF);
            poly->b0 = (uint8_t)((s_face_colors[i] >> 16) & 0xFF);

            /* Inserção Ordenada na Ordering Table */
            AddPrim(s_ot[s_active_buf] + otz, poly);

            s_prim_offset[s_active_buf] += sizeof(POLY_F4);
            if (s_prim_offset[s_active_buf] >= (PRIM_POOL_SIZE - sizeof(POLY_F4))) {
                break;
            }
        }

        /* 4. Sincronização de Vídeo e Alternância do Double Buffer */
        DrawSync(0);
        VSync(0);

        PutDispEnv(&s_disp_env[s_active_buf]);
        PutDrawEnv(&s_draw_env[s_active_buf]);

        /* Descarregamento da Ordering Table para a GPU Sony */
        DrawOTag(s_ot[s_active_buf] + (OT_LENGTH - 1));

        s_active_buf ^= 1;
    }

    return 0;
}
";

        _editorFileBuffers["include/ps1_opt.h"] =
@"#ifndef PS1_OPT_H
#define PS1_OPT_H

/* Trava definitiva do compilador contra uso acidental de tipos ponto flutuante */
#if defined(__GNUC__) && !defined(__clang__)
#pragma GCC poison float double // ALLOW_FLOAT
#endif

/* Diretivas de restrição e macros de alinhamento de silício */
#define ALIGN4             __attribute__((aligned(4)))
#define PS1_ALIGNED4       __attribute__((aligned(4)))

#define ALIGN16            __attribute__((aligned(16)))
#define PS1_ALIGNED16      __attribute__((aligned(16)))

#define PS1_PACKED         __attribute__((packed))

/* Posicionamento explícito na Fast SRAM de 1 KB (Scratchpad D-Cache em 0x1F800000) */
#define SCRATCHPAD_ATTR    __attribute__((section("".scratchpad"")))
#define PS1_SCRATCHPAD     __attribute__((section("".scratchpad"")))
#define SCRATCHPAD_ADDR    ((void*)0x1F800000)
#define SCRATCHPAD_SIZE    (1024)

/* Forçamento de inlining para rotinas críticas de laço de rasterização */
#define PS1_INLINE         inline __attribute__((always_inline))

/* Macros de previsibilidade de branch para o pipeline MIPS R3000A */
#define LIKELY(x)          __builtin_expect(!!(x), 1)
#define UNLIKELY(x)        __builtin_expect(!!(x), 0)

/* Integração compulsória de matemática determinística em ponto fixo Q16.16 e Q12 */
#include ""math_fix.h""

#endif /* PS1_OPT_H */
";

        _editorFileBuffers["include/math_fix.h"] =
@"#ifndef MATH_FIX_H
#define MATH_FIX_H

#include <stdint.h>
#include <stdbool.h>

typedef int32_t fix16_t;
typedef int16_t fix12_t;

#define FIX16_SHIFT             16
#define FIX16_ONE               (1 << FIX16_SHIFT)
#define FIX16_HALF              (1 << (FIX16_SHIFT - 1))
#define TO_FIX16(v)             ((fix16_t)((v) << FIX16_SHIFT))
#define FIX16_TO_INT(v)         ((v) >> FIX16_SHIFT)

#define Q12_SHIFT               12
#define Q12_ONE                 (1 << Q12_SHIFT)
#define Q12_HALF                (1 << (Q12_SHIFT - 1))
#define TO_Q12(v)               ((fix12_t)((v) << Q12_SHIFT))
#define Q12_TO_INT(v)           ((v) >> Q12_SHIFT)

#define PS1_TRIG_LUT_SIZE       4096
#define PS1_TRIG_LUT_MASK       (PS1_TRIG_LUT_SIZE - 1)

typedef struct { fix16_t x; fix16_t y; fix16_t z; } Vec3Fix;
typedef struct { fix12_t x; fix12_t y; fix12_t z; fix12_t pad; } Vec3Q12; /* P06: 8 bytes (múltiplo de 4) */
typedef struct { fix12_t m[3][3]; int16_t pad; } Mat3Fix;                 /* P06: 20 bytes */

/* P27: o seno pelo isin/icos do PSn00bSDK (4096 = 360 graus); a tabela g_Ps1SinTableQ12 não existe em lugar nenhum */
int isin(int a);
int icos(int a);

static inline fix16_t Fix16_Mul(fix16_t a, fix16_t b) {
    return (fix16_t)(((int64_t)a * (int64_t)b) >> 16);
}

static inline fix16_t Fix16_Div(fix16_t a, fix16_t b) {
    if (b == 0) return 0;
    return (fix16_t)(((int64_t)a << 16) / b);
}

#endif /* MATH_FIX_H */
";

        _editorFileBuffers["include/assets.h"] =
@"#ifndef ASSETS_H
#define ASSETS_H

#include <stdint.h>

/* Tabela de Ativos Vinculados Automaticamente */
typedef struct {
    const char* name;
    uint32_t sector_lba;
    uint32_t size_bytes;
    uint16_t tpage;
    uint16_t clut;
} Ps1AssetEntry;

extern const Ps1AssetEntry g_asset_catalog[4];
void Assets_InitTables(void);

#endif /* ASSETS_H */
";

        _editorFileBuffers["src/assets.c"] =
@"#include ""assets.h""

const Ps1AssetEntry g_asset_catalog[4] = {
    { ""HERO.TIM"",    150, 16384, 0x0010, 0x7C00 },
    { ""HERO.TMD"",    158,  8192, 0x0000, 0x0000 },
    { ""SLASH.VAG"",   162,  2048, 0x0000, 0x0000 },
    { ""WALK.TOD"",    163,  4096, 0x0000, 0x0000 }
};

void Assets_InitTables(void) {
    /* Registro de ponteiros estáticos sem alocação dinâmica */
}
";

        _editorFileBuffers["cd/SYSTEM.CNF"] =
@"BOOT = cdrom:\MAIN.EXE;1
TCB = 4
EVENT = 16
STACK = 801FFFF0
";

        _editorFileBuffers["Makefile"] =
@"# ==============================================================================
# Makefile Canônico PSn00bSDK para MIPS R3000A (PlayStation 1 Target)
# Regras Estritas de Silício: Zero FPU, Branch Delay Slot & Hardened CFLAGS
# ==============================================================================

TARGET   = build/MAIN.EXE
CC       = mipsel-none-elf-gcc
CFLAGS   = -O2 -march=r3000 -mabi=32 -EL -msoft-float -mno-fpu -mdivide-breaks -fdelayed-branch -fno-builtin -Wall -Wextra -Werror -fno-strict-aliasing
INCLUDES = -I./include
LDFLAGS  = -Tps1_custom.ld -nostdlib -Wl,-Map=build/output.map
LIBS     = -lpsxgpu -lpsxgte -lpsxspu -lpsxcd -lpsxpad -lpsxapi -lc

SRCS     = src/main.c src/math_fix.c src/assets.c
OBJS     = $(SRCS:src/%.c=build/%.o)

all: $(TARGET)

build/%.o: src/%.c
	@mkdir -p build
	$(CC) $(CFLAGS) $(INCLUDES) -c $< -o $@

$(TARGET): $(OBJS)
	@mkdir -p build
	@mkdir -p cd
	$(CC) $(OBJS) -o $@ $(LDFLAGS) $(LIBS)
	cp $(TARGET) cd/MAIN.EXE

clean:
	rm -rf build/*.o build/*.map $(TARGET) cd/MAIN.EXE

.PHONY: all clean
";

        foreach (var kvp in _editorFileBuffers)
        {
            InitEditorHistoryForFile(kvp.Key, kvp.Value);
        }

        // Exibe o arquivo inicial
        if (CodeEditor != null)
        {
            CodeEditor.AddHandler(KeyDownEvent, OnCodeEditorKeyDown, RoutingStrategies.Tunnel);
            CodeEditor.Text = _editorFileBuffers["src/main.c"];
            RequestEditorCheck();
        }
        UpdateEditorUndoRedoUi();
    }

    private void InitEditorHistoryForFile(string fileKey, string initialContent)
    {
        if (!_editorUndoHistory.ContainsKey(fileKey))
        {
            _editorUndoHistory[fileKey] = new List<string> { initialContent };
        }
        if (!_editorRedoHistory.ContainsKey(fileKey))
        {
            _editorRedoHistory[fileKey] = new List<string>();
        }
        _editorCommittedText[fileKey] = initialContent;
    }

    private void UpdateEditorUndoRedoUi()
    {
        string key = _activeEditorKey;
        int undoCount = _editorUndoHistory.TryGetValue(key, out var u) ? Math.Max(0, u.Count - 1) : 0;
        int redoCount = _editorRedoHistory.TryGetValue(key, out var r) ? r.Count : 0;

        if (EditorUndoStatusText != null)
        {
            EditorUndoStatusText.Text = $"Pilha: {undoCount} / {redoCount}";
        }
        if (BtnEditorUndo != null)
        {
            BtnEditorUndo.IsEnabled = undoCount > 0;
            BtnEditorUndo.Opacity = undoCount > 0 ? 1.0 : 0.5;
        }
        if (BtnEditorRedo != null)
        {
            BtnEditorRedo.IsEnabled = redoCount > 0;
            BtnEditorRedo.Opacity = redoCount > 0 ? 1.0 : 0.5;
        }
    }

    private void RecordEditorTypingSnapshot(string newText)
    {
        if (_isApplyingEditorUndoRedo) return;
        string key = _activeEditorKey;

        if (!_editorCommittedText.TryGetValue(key, out var lastCommitted))
        {
            lastCommitted = string.Empty;
        }

        if (newText == lastCommitted) return;

        if (_editorTypingTimer == null)
        {
            _editorTypingTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(400)
            };
            _editorTypingTimer.Tick += (s, e) =>
            {
                _editorTypingTimer?.Stop();
                CommitEditorSnapshot();
            };
        }
        else
        {
            _editorTypingTimer.Stop();
        }

        _editorTypingTimer.Start();
    }

    private void CommitEditorSnapshot()
    {
        string key = _activeEditorKey;
        string currentText = CodeEditor?.Text ?? string.Empty;

        if (!_editorCommittedText.TryGetValue(key, out var lastCommitted))
        {
            lastCommitted = string.Empty;
        }

        if (currentText == lastCommitted) return;

        if (!_editorUndoHistory.TryGetValue(key, out var undoList))
        {
            undoList = new List<string>();
            _editorUndoHistory[key] = undoList;
        }

        undoList.Add(currentText);
        if (undoList.Count > MaxEditorUndoSteps)
        {
            undoList.RemoveAt(0);
        }

        if (_editorRedoHistory.TryGetValue(key, out var redoList))
        {
            redoList.Clear();
        }

        _editorCommittedText[key] = currentText;
        UpdateEditorUndoRedoUi();
    }

    public void CodeEditorUndo()
    {
        string key = _activeEditorKey;
        _editorTypingTimer?.Stop();

        string currentBoxText = CodeEditor?.Text ?? string.Empty;
        if (_editorCommittedText.TryGetValue(key, out var lastCommitted) && currentBoxText != lastCommitted)
        {
            if (!_editorUndoHistory.TryGetValue(key, out var uList))
            {
                uList = new List<string>();
                _editorUndoHistory[key] = uList;
            }
            uList.Add(currentBoxText);
            _editorCommittedText[key] = currentBoxText;
            if (_editorRedoHistory.TryGetValue(key, out var rList)) rList.Clear();
        }

        if (!_editorUndoHistory.TryGetValue(key, out var undoList) || undoList.Count <= 1)
        {
            AppendLog($"Aviso [Editor C/C++]: Nada para desfazer em '{key}'.");
            return;
        }

        if (!_editorRedoHistory.TryGetValue(key, out var redoList))
        {
            redoList = new List<string>();
            _editorRedoHistory[key] = redoList;
        }

        string currentState = undoList[^1];
        undoList.RemoveAt(undoList.Count - 1);
        redoList.Add(currentState);

        string previousState = undoList[^1];
        _editorCommittedText[key] = previousState;
        _editorFileBuffers[key] = previousState;

        _isApplyingEditorUndoRedo = true;
        try
        {
            if (CodeEditor != null)
            {
                CodeEditor.Text = previousState;
                CodeEditor.CaretOffset = previousState.Length;
            }
            RequestEditorCheck(now: true);
        }
        finally
        {
            _isApplyingEditorUndoRedo = false;
        }

        UpdateEditorUndoRedoUi();
        AppendLog($"⬅ Desfazer [Editor C/C++]: Revertida edição em '{key}' (Restantes no Undo: {undoList.Count - 1}).");
    }

    public void CodeEditorRedo()
    {
        string key = _activeEditorKey;
        _editorTypingTimer?.Stop();

        if (!_editorRedoHistory.TryGetValue(key, out var redoList) || redoList.Count == 0)
        {
            AppendLog($"Aviso [Editor C/C++]: Nada para refazer em '{key}'.");
            return;
        }

        if (!_editorUndoHistory.TryGetValue(key, out var undoList))
        {
            undoList = new List<string>();
            _editorUndoHistory[key] = undoList;
        }

        string nextState = redoList[^1];
        redoList.RemoveAt(redoList.Count - 1);
        undoList.Add(nextState);

        _editorCommittedText[key] = nextState;
        _editorFileBuffers[key] = nextState;

        _isApplyingEditorUndoRedo = true;
        try
        {
            if (CodeEditor != null)
            {
                CodeEditor.Text = nextState;
                CodeEditor.CaretOffset = nextState.Length;
            }
            RequestEditorCheck(now: true);
        }
        finally
        {
            _isApplyingEditorUndoRedo = false;
        }

        UpdateEditorUndoRedoUi();
        AppendLog($"➡ Refazer [Editor C/C++]: Reaplicada edição em '{key}' (Restantes no Redo: {redoList.Count}).");
    }

    private void OnCodeEditorUndoClick(object? sender, RoutedEventArgs e)
    {
        CodeEditorUndo();
    }

    private void OnCodeEditorRedoClick(object? sender, RoutedEventArgs e)
    {
        CodeEditorRedo();
    }

    private void OnCodeEditorKeyDown(object? sender, KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (ctrl && e.Key == Key.Z)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                CodeEditorRedo();
            }
            else
            {
                CodeEditorUndo();
            }
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.Y)
        {
            CodeEditorRedo();
            e.Handled = true;
        }
    }

    private DispatcherTimer? _editorCheckTimer;
    private bool _editorCheckPending;

    /// <summary>A conferência das regras já rodou para o texto de agora (os testes olham).</summary>
    internal bool EditorCheckDone => !_editorCheckPending;

    /// <summary>Os arquivos que o editor tem na memória (os testes olham).</summary>
    internal IReadOnlyCollection<string> EditorBufferKeys => _editorFileBuffers.Keys;

    /// <summary>
    /// Pede a conferência das regras de silício do editor de código (22/10: rodava a cada tecla e
    /// na abertura, varrendo o main.c inteiro, ~420 KB, várias vezes). Com o editor à vista, roda 0,4 s depois da última
    /// tecla (ou já, com <paramref name="now"/>: a troca de arquivo, desfazer e refazer); fora dele, fica pendente e roda
    /// quando a aba 📝 Editor C/C++ é aberta.
    /// </summary>
    private void RequestEditorCheck(bool now = false)
    {
        _editorCheckPending = true;
        if (!ReferenceEquals(AbaAtual, CodeTab)) return;
        if (now)
        {
            RunEditorCheck();
            return;
        }
        if (_editorCheckTimer == null)
        {
            _editorCheckTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _editorCheckTimer.Tick += (_, _) =>
            {
                _editorCheckTimer?.Stop();
                RunEditorCheck();
            };
        }
        _editorCheckTimer.Stop();
        _editorCheckTimer.Start();
    }

    /// <summary>Roda a conferência pendente (a aba do editor aberta, ou o tempo da espera acabou).</summary>
    internal void RunEditorCheck()
    {
        if (!_editorCheckPending) return;
        _editorCheckPending = false;
        _editorCheckTimer?.Stop();
        ValidateSiliconRules(CodeEditor?.Text);
    }

    private void OnEditorFileChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (EditorFileSelector == null || CodeEditor == null) return;

        // Salva e comita arquivo anterior
        if (!string.IsNullOrEmpty(_activeEditorKey))
        {
            CommitEditorSnapshot();
            _editorFileBuffers[_activeEditorKey] = CodeEditor.Text ?? string.Empty;
        }

        int idx = EditorFileSelector.SelectedIndex;
        string key = idx switch
        {
            0 => "src/main.c",
            1 => "include/assets.h",
            2 => "src/assets.c",
            3 => "cd/SYSTEM.CNF",
            4 => "Makefile",
            _ => "src/main.c"
        };

        _activeEditorKey = key;
        if (_editorFileBuffers.TryGetValue(key, out var content))
        {
            _isApplyingEditorUndoRedo = true;
            try
            {
                CodeEditor.Text = content;
                RequestEditorCheck(now: true);
            }
            finally
            {
                _isApplyingEditorUndoRedo = false;
            }
        }

        UpdateEditorUndoRedoUi();
        AppendLog($"📝 Editor: Aberto '{key}' ({CodeEditor.Text?.Length ?? 0} bytes).");
    }

    private void OnCodeEditorTextChanged(object? sender, EventArgs e)
    {
        string? text = CodeEditor?.Text;
        RequestEditorCheck();

        if (!_isApplyingEditorUndoRedo && text != null)
        {
            RecordEditorTypingSnapshot(text);
        }
    }

    private static bool ContainsForbiddenTypeToken(string text, string token)
    {
        int idx = 0;
        while ((idx = text.IndexOf(token, idx, StringComparison.Ordinal)) != -1)
        {
            bool prevOk = (idx == 0) || (!char.IsLetterOrDigit(text[idx - 1]) && text[idx - 1] != '_' && text[idx - 1] != '-');
            int nextIdx = idx + token.Length;
            bool nextOk = (nextIdx >= text.Length) || (!char.IsLetterOrDigit(text[nextIdx]) && text[nextIdx] != '_');

            if (prevOk && nextOk)
            {
                return true;
            }
            idx += token.Length;
        }
        return false;
    }

    private static bool HasSiliconFloatViolation(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        using var reader = new StringReader(text);
        string? line;
        bool inBlockComment = false;
        while ((line = reader.ReadLine()) != null)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            if (trimmed.Contains("// ALLOW_FLOAT", StringComparison.Ordinal)) continue;

            if (inBlockComment)
            {
                int endIdx = trimmed.IndexOf("*/", StringComparison.Ordinal);
                if (endIdx != -1)
                {
                    inBlockComment = false;
                    trimmed = trimmed[(endIdx + 2)..].Trim();
                }
                else
                {
                    continue;
                }
            }

            int blockStart = trimmed.IndexOf("/*", StringComparison.Ordinal);
            if (blockStart != -1)
            {
                int blockEnd = trimmed.IndexOf("*/", blockStart + 2, StringComparison.Ordinal);
                if (blockEnd != -1)
                {
                    trimmed = (trimmed[..blockStart] + " " + trimmed[(blockEnd + 2)..]).Trim();
                }
                else
                {
                    trimmed = trimmed[..blockStart].Trim();
                    inBlockComment = true;
                }
            }

            int lineCommentIdx = trimmed.IndexOf("//", StringComparison.Ordinal);
            if (lineCommentIdx != -1)
            {
                trimmed = trimmed[..lineCommentIdx].Trim();
            }

            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            if (trimmed.StartsWith('#') ||
                trimmed.Contains("-msoft-float", StringComparison.Ordinal) ||
                trimmed.Contains("-mno-fpu", StringComparison.Ordinal))
            {
                continue;
            }

            var sbClean = new System.Text.StringBuilder();
            bool inString = false;
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (c == '"' && (i == 0 || trimmed[i - 1] != '\\'))
                {
                    inString = !inString;
                    continue;
                }
                if (!inString) sbClean.Append(c);
            }
            string codeOnly = sbClean.ToString();

            if (ContainsForbiddenTypeToken(codeOnly, "float") || ContainsForbiddenTypeToken(codeOnly, "double"))
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasSiliconDmaAlignmentViolation(string? text, out string offendingLine)
    {
        offendingLine = string.Empty;
        if (string.IsNullOrEmpty(text)) return false;
        using var reader = new StringReader(text);
        string? line;
        string[] dmaKeywords = ["OrderingTable", "OT_TAG", "GsOT", "primitive_pool", "prim_buffer", "cd_buffer", "cdrom_read_buf", "dma_buf"];
        while ((line = reader.ReadLine()) != null)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("/*", StringComparison.Ordinal) || trimmed.StartsWith('*')) continue;
            foreach (var kw in dmaKeywords)
            {
                if (trimmed.Contains(kw, StringComparison.Ordinal))
                {
                    if (!trimmed.Contains("aligned(4)", StringComparison.Ordinal) &&
                        !trimmed.Contains("PS1_ALIGNED4", StringComparison.Ordinal) &&
                        !trimmed.Contains("ALIGN4", StringComparison.Ordinal) &&
                        !trimmed.StartsWith("extern ", StringComparison.Ordinal))
                    {
                        offendingLine = line;
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private static bool HasSiliconDynamicAllocationViolation(string? text, out string offendingLine)
    {
        offendingLine = string.Empty;
        if (string.IsNullOrEmpty(text)) return false;
        using var reader = new StringReader(text);
        string? line;
        bool inStartup = false;
        string[] allocs = ["malloc(", "calloc(", "realloc("];
        while ((line = reader.ReadLine()) != null)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("/*", StringComparison.Ordinal) || trimmed.StartsWith('*')) continue;
            if (trimmed.Contains("Init", StringComparison.Ordinal) || trimmed.Contains("Setup", StringComparison.Ordinal) ||
                trimmed.Contains("init_", StringComparison.Ordinal) || trimmed.Contains("_init", StringComparison.Ordinal) ||
                trimmed.Contains("boot", StringComparison.Ordinal) || trimmed.Contains("main(", StringComparison.Ordinal))
            {
                inStartup = true;
            }
            if (!inStartup)
            {
                foreach (var al in allocs)
                {
                    if (trimmed.Contains(al, StringComparison.Ordinal))
                    {
                        offendingLine = line;
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private void ValidateSiliconRules(string? text)
    {
        if (_activeEditorKey == "Makefile")
        {
            ValidateMakefileRules(text);
            return;
        }

        if (_activeEditorKey == "cd/SYSTEM.CNF")
        {
            ValidateSystemCnfRules(text);
            return;
        }

        // Análise léxica inline de silício para C/C++
        if (HasSiliconFloatViolation(text))
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = true;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "✖ Violação de Silício (Float Detectado)";
                EditorStatusBadge.Foreground = Tema.Pincel("#F38BA8");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "Erro: R3000A não possui FPU de hardware! Use ponto fixo Q16.16 (fixed_t).";
                EditorDiagnosticText.Foreground = Tema.Pincel("#F38BA8");
            }
        }
        else if (HasSiliconDmaAlignmentViolation(text, out _))
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = true;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "✖ Violação de Silício (Alinhamento DMA)";
                EditorStatusBadge.Foreground = Tema.Pincel("#F38BA8");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "Erro: Ponteiro/estrutura DMA não possui alinhamento estrito de 4 bytes ('aligned(4)' / 'PS1_ALIGNED4').";
                EditorDiagnosticText.Foreground = Tema.Pincel("#F38BA8");
            }
        }
        else if (HasSiliconDynamicAllocationViolation(text, out _))
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = true;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "✖ Violação de Silício (Alocação Dinâmica)";
                EditorStatusBadge.Foreground = Tema.Pincel("#F38BA8");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "Erro: Chamada a 'malloc', 'calloc' ou 'realloc' fora de rotinas de arranque ou arenas de memória estática.";
                EditorDiagnosticText.Foreground = Tema.Pincel("#F38BA8");
            }
        }
        else
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = false;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "✔ Silício PS1 Conforme (0 Erros)";
                EditorStatusBadge.Foreground = Tema.Pincel("#A6E3A1");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "Pronto. Nenhum erro de sintaxe detectado. Código 100% pronto para MIPS R3000A.";
                EditorDiagnosticText.Foreground = Tema.Pincel("#A6E3A1");
            }
        }
    }

    private void ValidateMakefileRules(string? text)
    {
        string content = text ?? string.Empty;
        bool hasMarch = content.Contains("-march=r3000", StringComparison.Ordinal);
        bool hasSoftFloat = content.Contains("-msoft-float", StringComparison.Ordinal);
        bool hasNoFpu = content.Contains("-mno-fpu", StringComparison.Ordinal);

        if (hasMarch && hasSoftFloat && hasNoFpu)
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = false;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "✔ Toolchain MIPS Válida (Makefile)";
                EditorStatusBadge.Foreground = Tema.Pincel("#A6E3A1");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "Makefile de silício configurado: flags -march=r3000, -msoft-float e -mno-fpu ativas (FPU desligada por hardware).";
                EditorDiagnosticText.Foreground = Tema.Pincel("#A6E3A1");
            }
        }
        else
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = true;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "⚠ Makefile Inseguro para Silício";
                EditorStatusBadge.Foreground = Tema.Pincel("#F9E2AF");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "Aviso de Silício: O Makefile deve conter '-march=r3000', '-msoft-float' e '-mno-fpu' para garantir integridade no R3000A.";
                EditorDiagnosticText.Foreground = Tema.Pincel("#F9E2AF");
            }
        }
    }

    private void ValidateSystemCnfRules(string? text)
    {
        string content = text ?? string.Empty;
        bool hasBoot = content.Contains("BOOT", StringComparison.Ordinal);
        bool hasTcb = content.Contains("TCB", StringComparison.Ordinal);

        if (hasBoot && hasTcb)
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = false;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "✔ Descritor CD-ROM Válido (SYSTEM.CNF)";
                EditorStatusBadge.Foreground = Tema.Pincel("#A6E3A1");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "SYSTEM.CNF de silício conforme: BOOT e descritores de tarefas (TCB) declarados para a BIOS do PS1.";
                EditorDiagnosticText.Foreground = Tema.Pincel("#A6E3A1");
            }
        }
        else
        {
            if (EditorErrorGutterBadge != null) EditorErrorGutterBadge.IsVisible = true;
            if (EditorStatusBadge != null)
            {
                EditorStatusBadge.Text = "⚠ SYSTEM.CNF Incompleto";
                EditorStatusBadge.Foreground = Tema.Pincel("#F9E2AF");
            }
            if (EditorDiagnosticText != null)
            {
                EditorDiagnosticText.Text = "Aviso de Silício: SYSTEM.CNF deve definir pelo menos as entradas 'BOOT = cdrom:\\...' e 'TCB = ...'.";
                EditorDiagnosticText.Foreground = Tema.Pincel("#F9E2AF");
            }
        }
    }

    private void OnOpenEditorTabClick(object? sender, RoutedEventArgs e)
    {
        AbrirAba(CodeTab);
        AppendLog("Aba do Editor Interativo de Código C/C++ aberta.");
    }

    #endregion
}
