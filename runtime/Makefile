# Makefile - demo do runtime PS1 (cubo 3D com HAL, áudio, câmera e física)
# SDK único em ../sdk (PSn00bSDK clean-room, DT-27): fontes compartilhadas, objetos compilados aqui com as flags do runtime.
MIPS_PATH ?=
CC = $(if $(MIPS_PATH),$(MIPS_PATH)/,)mipsel-none-elf-gcc
ELF2EXE ?= ../tools/elf2exe.exe
SDK_DIR ?= ../sdk

CFLAGS = -O2 -march=r3000 -mabi=32 -EL -msoft-float -mno-hard-float -mgpopt -G16 -nostdlib -mno-fpu -mdivide-breaks -fdelayed-branch -fno-builtin -Wall -Wextra -Werror -fno-strict-aliasing -Iinclude -I$(SDK_DIR)/include -I../engines/ps1/include
# LP7 (28/11): o ps1_kernel.h e o ps1_libc.h vêm da engine (engines/ps1/include, por último: a engine tem headers com o
# nome dos do SDK); as cópias iguais daqui saíram. Os outros headers desta pasta são da HAL da demo
# 16/11 (AU, PS1-A01-OPT-002, aval do usuário): uma seção por função e por variável, para o --gc-sections tirar o que
# ninguém chama (sem as duas opções cada .c era uma seção só)
COMPILE_CFLAGS = $(filter-out -mno-fpu -mno-hard-float,$(CFLAGS)) -std=c99 -ffreestanding -MMD -MP -ffunction-sections -fdata-sections
COMPILE_CFLAGS_G0 = $(subst -mgpopt -G16,-mno-gpopt -G0,$(COMPILE_CFLAGS))

LDFLAGS = -T ps1_custom.ld -nostdlib -Wl,--gc-sections -Wl,-Map=build/output.map -lgcc

ENGINE_SRCS = src/main.c src/backend_ps1.c src/physics.c src/camera.c src/audio_spu.c

SDK_CSRCS = psxcd_common.c psxcd_cdread.c psxcd_misc.c psxcd_isofs.c libc_string.c libc_vsprintf.c \
            psxetc_interrupts.c psxgpu_common.c psxgpu_drawing.c psxgpu_env.c psxgpu_font.c psxgpu_image.c \
            psxgpu_font_data.c psxgte_isin.c psxgte_matrix.c psxspu_common.c ps1_libc.c
SDK_ASRCS = crt0.s libc_memset.s psxapi_sys.s psxapi_syscalls.s psxapi_stdio.s psxapi_drivers.s \
            psxgte_initgeom.s psxgte_squareroot.s psxgte_vector.s psxgte_matrix_ops.s \
            ps1_kernel_context.s ps1_setjmp.s ps1_math_fast.s ps1_gte_ops.s

ENGINE_OBJS = $(ENGINE_SRCS:src/%.c=build/%.o)
SDK_OBJS = $(SDK_CSRCS:%.c=build/sdk_%.o) $(SDK_ASRCS:%.s=build/sdk_%.o)
OBJS = $(ENGINE_OBJS) $(SDK_OBJS)

all: build/MAIN.EXE

.PHONY: all iso clean

build/GAME.ELF: $(OBJS)
	@mkdir -p build
	$(CC) $(OBJS) $(LDFLAGS) -o $@

build/MAIN.EXE: build/GAME.ELF
	$(ELF2EXE) $< $@
	mkdir -p ../cd ../build
	cp -f $@ ../cd/MAIN.EXE
	cp -f build/output.map ../build/output.map

# Imagem de CD do demo do runtime, com o conteúdo de ../cd (SYSTEM.CNF, MAIN.EXE, ASSETS/)
PYTHON ?= python
iso: build/MAIN.EXE
	$(PYTHON) ../tools/cdrom_master.py --cd-dir ../cd --out-bin build/runtime.bin --out-cue build/runtime.cue --volume PS1RUNTIME

build/%.o: src/%.c
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) -c $< -o $@

# o tratador de interrupções roda fora do contexto do $gp do programa: sem acesso relativo ao $gp
build/sdk_psxetc_interrupts.o: $(SDK_DIR)/src/psxetc_interrupts.c
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS_G0) -c $< -o $@

build/sdk_%.o: $(SDK_DIR)/src/%.c
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) -c $< -o $@

build/sdk_%.o: $(SDK_DIR)/src/%.s
	@mkdir -p build
	$(CC) $(COMPILE_CFLAGS) -c $< -o $@

# Dependências de headers geradas por -MMD -MP (recompila quando um .h muda)
-include $(OBJS:.o=.d)

clean:
	rm -f build/*.o build/*.d build/GAME.ELF build/GAME.EXE build/MAIN.EXE build/output.map
