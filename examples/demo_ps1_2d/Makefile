# ==============================================================================
# Makefile do jogo 2D do PS1 (item 51d), o mesmo do jogo 3D com só os fontes da engine 2D (PSn00bSDK, MIPS R3000A)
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
CFLAGS     = -O2 -march=r3000 -mabi=32 -EL -msoft-float -mno-hard-float -mno-gpopt -nostdlib -mno-fpu -mdivide-breaks -fdelayed-branch -fno-builtin -Wall -Wextra -Werror -fno-strict-aliasing -Wdouble-promotion -D__NO_FLOAT__
# -fstack-usage/-fcallgraph-info=su: o GCC grava build/*.su e build/*.ci (pilha de cada função e o grafo de chamadas),
# lidos pela checagem de pilha (gate "pilha" e a regra de peso do Studio). Não mudam o código gerado.
COMPILE_CFLAGS = $(filter-out -mno-fpu -mno-hard-float,$(CFLAGS)) -std=c99 -ffreestanding -MMD -MP -fstack-usage -fcallgraph-info=su $(EXTRA_CFLAGS)
# DT-451 (03/12/2026): o vídeo da marca da engine na abertura, pelo fmv.c do jogo 3D (o include/ do projeto vem antes,
# com o scene_manager.h pequeno do 2D)
ENGINE_DIR ?= ../../engines/ps1
INCLUDES   = -I./include -I$(SDK_DIR)/include -I$(ENGINE_DIR)/include
LDFLAGS    = -Tps1_custom.ld -nostdlib -Wl,--gc-sections -Wl,-Map=build/output.map -lgcc
LIBS       =

SRCS       = src/main2d.c src/tela2d_ps1.c src/nucleo2d.c src/nucleo2d_teste.c src/jogo2d_dados.c src/video2d.c src/video_data.c
OBJS       = $(SRCS:src/%.c=build/%.o) build/eng_fmv.o

SDK_CSRCS  = psxgpu_drawing.c psxgpu_env.c psxgpu_image.c psxgpu_font.c psxgpu_common.c psxgte_isin.c psxspu_common.c psxetc_interrupts.c libc_string.c libc_vsprintf.c psxgpu_font_data.c psxgte_matrix.c ps1_libc.c psxcd_common.c psxcd_cdread.c psxcd_misc.c psxcd_isofs.c psxpress_mdec.c psxpress_vlc.c psxpress_vlc2.c
SDK_ASRCS  = crt0.s psxgte_initgeom.s psxgte_squareroot.s psxgte_vector.s psxgte_matrix_ops.s psxapi_syscalls.s psxapi_sys.s libc_memset.s psxapi_stdio.s psxapi_drivers.s ps1_kernel_context.s ps1_setjmp.s ps1_math_fast.s ps1_gte_ops.s psxpress_vlc_gte.s
SDK_OBJS   = $(SDK_CSRCS:%.c=build/sdk_%.o) $(SDK_ASRCS:%.s=build/sdk_%.o)

all: $(TARGET) cd/SYSTEM.CNF

build/%.o: src/%.c
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) $(INCLUDES) -c $< -o $@

build/eng_%.o: $(ENGINE_DIR)/src/%.c
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) $(INCLUDES) -c $< -o $@

build/sdk_%.o: $(SDK_DIR)/src/%.c
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) $(INCLUDES) -c $< -o $@

build/sdk_%.o: $(SDK_DIR)/src/%.s
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) $(INCLUDES) -c $< -o $@

$(TARGET_ELF): $(OBJS) $(SDK_OBJS)
	@mkdir -p build
	$(CC) $(OBJS) $(SDK_OBJS) -o $@ $(LDFLAGS) $(LIBS)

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
	$(PYTHON) $(CDROM_MASTER) --cd-dir cd --out-bin output/game.bin --out-cue output/game.cue $(foreach t,$(MUSIC_TRACKS),--audio-track $(t)) $(if $(LICENSE_FILE),--system-area $(LICENSE_FILE))

# Dependências de headers geradas por -MMD -MP (recompila quando um .h muda)
-include $(OBJS:.o=.d) $(SDK_OBJS:.o=.d)

clean:
	rm -rf build/*.o build/*.d build/*.map build/*.ELF $(TARGET_ELF) $(TARGET) cd/MAIN.EXE cd/SYSTEM.CNF output/game.bin output/game.cue

.PHONY: all iso clean
