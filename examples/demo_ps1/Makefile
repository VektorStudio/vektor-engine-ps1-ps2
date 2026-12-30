# ==============================================================================
# Makefile Canônico PSn00bSDK para MIPS R3000A (PlayStation 1 Target)
# Regras Estritas de Silício: Zero FPU, Branch Delay Slot & Hardened CFLAGS
# ==============================================================================

TARGET_ELF = build/MAIN.ELF
TARGET     = build/MAIN.EXE
CC         = mipsel-none-elf-gcc
ELF2EXE   ?= ../../tools/elf2exe.exe
PYTHON    ?= python
CDROM_MASTER ?= ../../tools/cdrom_master.py
# SDK único do repositório (PSn00bSDK clean-room, DT-27): fontes compartilhadas, objetos compilados neste projeto
SDK_DIR   ?= ../../sdk
# P07 (14/11/2026): a engine única do PS1 (engines/ps1), do mesmo jeito que o SDK: as fontes num lugar só, os objetos
# compilados neste projeto. O projeto guarda só o que é dele: os dados gerados pelo Studio (src/*_data.c e os headers de
# include/) e o include/jogo_config.h (os #define deste jogo, lidos pela engine pelo jogo_config_engine.h).
ENGINE_DIR ?= ../../engines/ps1
CFLAGS     = -O2 -march=r3000 -mabi=32 -EL -msoft-float -mno-hard-float -mno-gpopt -nostdlib -mno-fpu -mdivide-breaks -fdelayed-branch -fno-builtin -Wall -Wextra -Werror -fno-strict-aliasing -Wdouble-promotion -D__NO_FLOAT__
# -fstack-usage/-fcallgraph-info=su: o GCC grava build/*.su e build/*.ci (pilha de cada função e o grafo de chamadas),
# lidos pela checagem de pilha (gate "pilha" e a regra de peso do Studio). Não mudam o código gerado.
# 29/10 (DT-438): o modo demonstração só entra com a fita no disco (cd/DEMO.BIN): sem ela, os 43 KB do buffer ficam livres
DEMO_CFLAGS = $(if $(wildcard cd/DEMO.BIN),-DPS1_DEMO,)
# 16/11 (AU, PS1-A01-OPT-002, aval do usuário): uma seção por função e por variável, para o --gc-sections do linker
# tirar o que ninguém chama (sem as duas opções cada .c era uma seção só). Medido: 36.864 bytes a menos no MeuJogoPS1.
SECOES_CFLAGS = -ffunction-sections -fdata-sections
COMPILE_CFLAGS = $(filter-out -mno-fpu -mno-hard-float,$(CFLAGS)) -std=c99 -ffreestanding -MMD -MP -fstack-usage -fcallgraph-info=su $(SECOES_CFLAGS) $(DEMO_CFLAGS) $(EXTRA_CFLAGS)
INCLUDES   = -I./include -I$(ENGINE_DIR)/include -I$(SDK_DIR)/include
LDFLAGS    = -Tps1_custom.ld -nostdlib -Wl,--gc-sections -Wl,-Map=build/output.map -lgcc

# 01/11: os discos para o console. O final (make FINAL=1, output/game_final.cue) é o jogo que vai para o jogador:
# sem os autotestes da partida (PS1_FINAL). O de análise (make DIARIO=1, output/game_analise.cue) é o mesmo jogo
# final com o diário no cartão de memória (diario.c: erros, quadros lentos, trocas de sala e o tempo de cada
# carregamento) e o printf passando por ele. O game.cue sem nada é o build do gate (com os autotestes).
ifeq ($(DIARIO),1)
COMPILE_CFLAGS += -DPS1_FINAL -DPS1_DIARIO
LDFLAGS += -Wl,--wrap=printf
ISO_NOME ?= game_analise
endif
ifeq ($(FINAL),1)
COMPILE_CFLAGS += -DPS1_FINAL
ISO_NOME ?= game_final
endif
ISO_NOME ?= game
LIBS       =

# os dados do jogo (gerados pelo Studio) e a engine (engines/ps1/src), na mesma ordem de antes
GAME_SRCS  = src/world_rooms_data.c src/title_menu_data.c src/credits_data.c src/save_mc_data.c src/characters_data.c src/controls_data.c src/hud_data.c src/game_flow_data.c src/cutscene_data.c src/video_data.c src/scripts_data.c src/ai_data.c src/font_data.c src/music_data.c src/sprites_data.c $(wildcard src/lang_data.c) $(wildcard src/sound_bank_data.c) $(wildcard src/arsenal_data.c) $(wildcard src/fisica_mundo_data.c) $(wildcard src/motor2d_data.c)
ENGINE_C   = main assets world_rooms scene_manager cd_stream spu_audio cd_audio memcard ps1_libgte atmosphere fog_layer room_render character game_combat sound_bank sound_bank_default lipsync input_map health_hud interaction inventory enigma fantasma pedacos cutscene fmv collision nav script_vm ai_vm hotreload options stack_guard tape font music sprite3d discos filme_q12 camera_follow room_state screen_fx weather diario crash lang lang_vazio vibra impact caderno captura voz npc sea decal fundo_pre arsenal combate_extra fisica_mundo coop2p rpg_loja motor2d anim_q15 obb_ps1 fx_vram
ENGINE_SRCS = $(ENGINE_C:%=$(ENGINE_DIR)/src/%.c)
SRCS       = $(ENGINE_SRCS) $(GAME_SRCS)
# a ordem do link de antes do P07 (o EXE sai igual, byte a byte)
OBJ_ORDEM  = main assets world_rooms scene_manager cd_stream spu_audio cd_audio memcard world_rooms_data title_menu_data credits_data save_mc_data ps1_libgte atmosphere fog_layer room_render character characters_data game_combat sound_bank sound_bank_default lipsync input_map controls_data health_hud hud_data game_flow_data interaction inventory enigma fantasma pedacos cutscene_data cutscene video_data fmv collision nav script_vm scripts_data ai_vm ai_data hotreload options stack_guard tape font font_data music music_data sprite3d sprites_data discos filme_q12 camera_follow room_state screen_fx weather diario crash lang lang_vazio $(if $(wildcard src/lang_data.c),lang_data) vibra impact caderno captura voz npc sea decal fundo_pre arsenal combate_extra fisica_mundo coop2p rpg_loja motor2d anim_q15 obb_ps1 fx_vram $(if $(wildcard src/sound_bank_data.c),sound_bank_data) $(if $(wildcard src/arsenal_data.c),arsenal_data) $(if $(wildcard src/fisica_mundo_data.c),fisica_mundo_data) $(if $(wildcard src/motor2d_data.c),motor2d_data)
OBJS       = $(OBJ_ORDEM:%=build/%.o)
# ES5 (29/11/2026): make TELEMETRIA=1 põe as linhas PRDS:POS e PRDS:EVT no TTY (o tools/prds/telemetria.py lê); sem a
# opção o EXE fica como era
ifeq ($(TELEMETRIA),1)
COMPILE_CFLAGS += -DPS1_TELEMETRIA
ENGINE_C += telemetria
OBJ_ORDEM += telemetria
endif
# CP5 (04/12/2026): o código do jogo (codigo/*.c, os ganchos do codigo/ganchos.h) entra no link; o gancho que o jogo não
# define fica com o fraco da engine (ganchos_jogo.c, dentro do main.c: o Makefile antigo segue compilando)
OBJ_ORDEM += $(patsubst codigo/%.c,jogo_%,$(wildcard codigo/*.c))

build/jogo_%.o: codigo/%.c
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) $(INCLUDES) -c $< -o $@

SDK_CSRCS  = psxcd_common.c psxcd_cdread.c psxcd_misc.c psxcd_isofs.c psxgpu_drawing.c psxgpu_env.c psxgpu_image.c psxgpu_font.c psxgpu_common.c psxgte_isin.c psxspu_common.c psxetc_interrupts.c libc_string.c libc_vsprintf.c psxgpu_font_data.c psxgte_matrix.c ps1_libc.c psxpress_mdec.c psxpress_vlc.c psxpress_vlc2.c
SDK_ASRCS  = crt0.s psxgte_initgeom.s psxgte_squareroot.s psxgte_vector.s psxgte_matrix_ops.s psxapi_syscalls.s psxapi_sys.s libc_memset.s psxapi_stdio.s psxapi_drivers.s ps1_kernel_context.s ps1_setjmp.s ps1_math_fast.s ps1_gte_ops.s psxpress_vlc_gte.s
SDK_OBJS   = $(SDK_CSRCS:%.c=build/sdk_%.o) $(SDK_ASRCS:%.s=build/sdk_%.o)

# Build sem fontes da engine (distribuição Vektor Lite). O usuário fornece LITE_HOME
# apontando para a pasta PS1 do pacote; o jogo continua compilando seus próprios dados.
ifeq ($(LITE_ENGINE),1)
LITE_HOME ?= ../../VektorEngineLite/PS1
LITE_ENGINE_LIB ?= $(LITE_HOME)/lib/libvektor_ps1$(if $(filter 1,$(FINAL) $(DIARIO)),_final,).a
ELF2EXE = $(LITE_HOME)/bin/elf2exe.exe
CDROM_MASTER = $(LITE_HOME)/bin/cdrom_master.py
INCLUDES = -I./include -I$(LITE_HOME)/include/engine -I$(LITE_HOME)/include/sdk
LITE_GAME_OBJS = $(notdir $(GAME_SRCS:.c=.o)) $(patsubst codigo/%.c,jogo_%.o,$(wildcard codigo/*.c))
LITE_GAME_OBJS := $(LITE_GAME_OBJS:%=build/%)
LDFLAGS += -Wl,--undefined=_start
endif

all: $(TARGET) cd/SYSTEM.CNF

# a fita da demonstração que chega (ou muda) refaz o tape.o com o buffer dela
build/tape.o: $(wildcard cd/DEMO.BIN)

build/%.o: src/%.c
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) $(INCLUDES) -c $< -o $@

# (o -fmacro-prefix-map deixa o __FILE__ das mensagens de erro como era, "src/main.c": o EXE fica igual ao de antes)
HOT_ENGINE_C = room_render character ps1_libgte
COLD_OBJS = $(patsubst %,build/%.o,$(filter-out $(HOT_ENGINE_C),$(ENGINE_C)))
$(COLD_OBJS): COMPILE_CFLAGS += -Os

build/%.o: $(ENGINE_DIR)/src/%.c
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) -fmacro-prefix-map=$(ENGINE_DIR)/= $(INCLUDES) -c $< -o $@

build/sdk_%.o: $(SDK_DIR)/src/%.c
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) $(INCLUDES) -c $< -o $@

build/sdk_%.o: $(SDK_DIR)/src/%.s
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) $(INCLUDES) -c $< -o $@

ifeq ($(LITE_ENGINE),1)
$(TARGET_ELF): $(LITE_GAME_OBJS) $(LITE_ENGINE_LIB)
	@mkdir -p build
	$(CC) $(LITE_GAME_OBJS) $(LITE_ENGINE_LIB) -o $@ $(LDFLAGS) $(LIBS)
else
$(TARGET_ELF): $(OBJS) $(SDK_OBJS)
	@mkdir -p build
	$(CC) $(OBJS) $(SDK_OBJS) -o $@ $(LDFLAGS) $(LIBS)
endif

$(TARGET): $(TARGET_ELF)
	@mkdir -p build
	@mkdir -p cd
	$(ELF2EXE) $(TARGET_ELF) $(TARGET)
	cp $(TARGET) cd/MAIN.EXE

cd/SYSTEM.CNF:
	@mkdir -p cd
	@printf "BOOT = cdrom:\\\MAIN.EXE;1\r\nTCB = 4\r\nEVENT = 16\r\nSTACK = 801FFFF0\r\n" > cd/SYSTEM.CNF

# Músicas CD-DA: WAV PCM 16 bits 44,1 kHz em music/, em ordem alfabética -> faixas 2, 3, ... (a 1 é a de dados).
# O campo "cdda_track" de cada sala aponta para esse número (ex.: music/01_TEMA.wav = faixa 2).
MUSIC_TRACKS ?= $(sort $(wildcard music/*.wav))

# Licença (opcional): o LICENSEx.DAT do PRÓPRIO desenvolvedor licenciado, em license/ (pasta ignorada pelo git;
# nenhum dado da Sony acompanha a engine). Sem ele a área de sistema do disco fica zerada.
LICENSE_FILE ?= $(firstword $(wildcard license/LICENSE*.DAT license/license*.dat))

# Imagem de CD (ISO9660 Mode 2 Form 1) com TODO o conteúdo de cd/. Falha se SYSTEM.CNF ou o EXE do BOOT faltarem.
iso: $(TARGET) cd/SYSTEM.CNF $(MUSIC_TRACKS)
	@mkdir -p output
	$(PYTHON) $(CDROM_MASTER) --cd-dir cd --out-bin output/$(ISO_NOME).bin --out-cue output/$(ISO_NOME).cue $(if $(wildcard build/cd_order.txt),--ordem build/cd_order.txt) $(foreach t,$(MUSIC_TRACKS),--audio-track $(t)) $(if $(LICENSE_FILE),--system-area $(LICENSE_FILE))

# Dependências de headers geradas por -MMD -MP (recompila quando um .h muda)
-include $(OBJS:.o=.d) $(SDK_OBJS:.o=.d)

clean:
	rm -rf build/*.o build/*.d build/*.map build/*.ELF $(TARGET_ELF) $(TARGET) cd/MAIN.EXE cd/SYSTEM.CNF output/game.bin output/game.cue

.PHONY: all iso clean
