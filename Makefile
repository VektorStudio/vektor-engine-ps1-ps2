# ==============================================================================
# Makefile Canônico PSn00bSDK para MIPS R3000A (PlayStation 1 Target)
# Regras Estritas de Silício: Zero FPU, Branch Delay Slot & Hardened CFLAGS
# ==============================================================================

CC       ?= mipsel-none-elf-gcc
CFLAGS   ?= -O2 -march=r3000 -mabi=32 -EL -msoft-float -mno-hard-float -mno-gpopt -nostdlib -mno-fpu -mdivide-breaks -fdelayed-branch -fno-builtin -Wall -Wextra -Werror -fno-strict-aliasing -Wdouble-promotion -D__NO_FLOAT__
PROJECT  ?= $(if $(wildcard projects/MeuJogoPS1/Makefile),projects/MeuJogoPS1,examples/demo_ps1)

all:
	@$(MAKE) -C $(PROJECT) all CFLAGS="$(CFLAGS)" CC="$(CC)"

clean:
	@$(MAKE) -C $(PROJECT) clean

.PHONY: all clean
