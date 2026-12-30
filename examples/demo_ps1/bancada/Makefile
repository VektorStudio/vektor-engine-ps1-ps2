# A BANCADA DE DIAGNÓSTICO DO PS1/PSone (P76): build/BANCADA.EXE e o disco (output/bancada.cue), à parte do jogo.
# Usa do jogo (sem cópia): o motor de laudo e a base do P75 (../src/bancada_laudo.c, ../src/bancada_base_dados.c) e a
# vibração (a engine única do PS1, P07: engines/ps1/src/vibra.c); o SDK do repositório (o fork do PSn00bSDK) e o linker do jogo (../ps1_custom.ld).
#   make             o EXE e o disco (com o PADRAO.BIN: o disco de teste, cada setor com o LBA e o CRC32)
#   make BANCADA_TESTE=1   o roteiro do gate (aperta os botões sozinho)
CC        = mipsel-none-elf-gcc
ELF2EXE  ?= ../../../tools/elf2exe.exe
PYTHON   ?= python
CDROM_MASTER ?= ../../../tools/cdrom_master.py
SDK_DIR  ?= ../../../sdk
ENGINE_DIR ?= ../../../engines/ps1
CFLAGS    = -O2 -march=r3000 -mabi=32 -EL -msoft-float -mno-gpopt -nostdlib -mdivide-breaks -fdelayed-branch -fno-builtin -Wall -Wextra -Werror \
            -fno-strict-aliasing -Wdouble-promotion -D__NO_FLOAT__ -std=c99 -ffreestanding
# 16/11 (AU, PS1-A01-OPT-002, aval do usuário): uma seção por função e por variável, para o --gc-sections tirar o que
# ninguém chama (sem as duas opções cada .c era uma seção só)
CFLAGS   += -ffunction-sections -fdata-sections
ifeq ($(BANCADA_TESTE),1)
CFLAGS   += -DBANCADA_TESTE
endif
INCLUDES  = -I. -I../src -I../include -I$(ENGINE_DIR)/include -I$(SDK_DIR)/include
LDFLAGS   = -T../ps1_custom.ld -nostdlib -Wl,--gc-sections -Wl,-Map=build/bancada.map -lgcc

SRCS      = bancada_ps1.c fonte_bancada_ps1.c sondas_ps1.c relatorio_ps1.c ../src/bancada_laudo.c ../src/bancada_base_dados.c $(ENGINE_DIR)/src/vibra.c
OBJS      = $(patsubst %.c,build/%.o,$(notdir $(SRCS)))
SDK_CSRCS = psxcd_common.c psxcd_cdread.c psxcd_misc.c psxcd_isofs.c psxgpu_drawing.c psxgpu_env.c psxgpu_image.c psxgpu_font.c psxgpu_common.c \
            psxspu_common.c psxetc_interrupts.c libc_string.c libc_vsprintf.c psxgpu_font_data.c ps1_libc.c
SDK_ASRCS = crt0.s psxapi_syscalls.s psxapi_sys.s libc_memset.s psxapi_stdio.s psxapi_drivers.s ps1_kernel_context.s ps1_setjmp.s
SDK_OBJS  = $(SDK_CSRCS:%.c=build/sdk_%.o) $(SDK_ASRCS:%.s=build/sdk_%.o)

all: build/BANCADA.EXE

build/%.o: %.c
	@mkdir -p build
	$(CC) $(CFLAGS) $(INCLUDES) -c $< -o $@

build/%.o: ../src/%.c
	@mkdir -p build
	$(CC) $(CFLAGS) $(INCLUDES) -c $< -o $@

build/%.o: $(ENGINE_DIR)/src/%.c
	@mkdir -p build
	$(CC) $(CFLAGS) $(INCLUDES) -c $< -o $@

build/sdk_%.o: $(SDK_DIR)/src/%.c
	@mkdir -p build
	$(CC) $(CFLAGS) $(INCLUDES) -c $< -o $@

build/sdk_%.o: $(SDK_DIR)/src/%.s
	@mkdir -p build
	$(CC) $(CFLAGS) $(INCLUDES) -c $< -o $@

build/BANCADA.ELF: $(OBJS) $(SDK_OBJS)
	$(CC) $(OBJS) $(SDK_OBJS) -o $@ $(LDFLAGS)

build/BANCADA.EXE: build/BANCADA.ELF
	$(ELF2EXE) build/BANCADA.ELF build/BANCADA.EXE

# BC25: o programa de prova do menu Ferramentas (só no disco do gate)
build/PROVA.ELF: build/prova_ferramenta.o build/sdk_crt0.o build/sdk_psxapi_stdio.o build/sdk_psxapi_sys.o
	$(CC) $^ -o $@ -T../ps1_custom.ld -nostdlib -Wl,--gc-sections -lgcc

build/PROVA.EXE: build/PROVA.ELF
	$(ELF2EXE) build/PROVA.ELF build/PROVA.EXE

# BC25: as ferramentas do usuário (a pasta local, fora do git: tools/bancada/ferramentas_ps1.py), com o FERRAM.TXT que
# o menu Ferramentas lê; sem a pasta, o FERRAM.TXT sai vazio (o menu diz que não há ferramentas no disco)
FERR_LOCAL ?= ferramentas_locais
ifeq ($(BANCADA_TESTE),1)
ISO_PROVA = build/PROVA.EXE
endif

# o disco: o EXE, o SYSTEM.CNF e o PADRAO.BIN (tools/bancada/padrao.py: cada setor = "PADR", o LBA, dados e o CRC32)
iso: build/BANCADA.EXE $(ISO_PROVA)
	@mkdir -p build/cd output
	cp build/BANCADA.EXE build/cd/BANCADA.EXE
	@printf "BOOT = cdrom:\\\BANCADA.EXE;1\r\nTCB = 4\r\nEVENT = 16\r\nSTACK = 801FFFF0\r\n" > build/cd/SYSTEM.CNF
	@rm -f build/cd/FERRAM.TXT; touch build/cd/FERRAM.TXT
	if [ -d "$(FERR_LOCAL)" ]; then find "$(FERR_LOCAL)" -maxdepth 1 -type f -exec cp {} build/cd/ \; ; fi
ifeq ($(BANCADA_TESTE),1)
	cp build/PROVA.EXE build/cd/PROVA.EXE
	@printf "PROVA.EXE|Prova do menu (gate)|o programa de prova do gate\n" >> build/cd/FERRAM.TXT
endif
	$(PYTHON) ../../../tools/bancada/padrao.py --setores $(or $(PADRAO_SETORES),20000) --saida build/cd/PADRAO.BIN
	$(PYTHON) $(CDROM_MASTER) --cd-dir build/cd --out-bin output/bancada.bin --out-cue output/bancada.cue \
	    $(foreach w,$(sort $(wildcard $(FERR_LOCAL)/audio/*.wav)),--audio-track $(w)) \
	    $(if $(wildcard $(FERR_LOCAL)/licenca/LICENSEE.DAT),--system-area $(FERR_LOCAL)/licenca/LICENSEE.DAT)

clean:
	rm -rf build output

.PHONY: all iso clean
