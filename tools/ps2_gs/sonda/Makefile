EE_BIN = build/jogo.elf
EE_OBJS = build/main.o
EE_LIBS = -ldraw -lgraph -lpacket -ldma -ldebug
EE_CFLAGS += -Wall -Werror

all: build $(EE_BIN)

build:
	mkdir -p build

build/%.o: src/%.c
	$(EE_CC) $(EE_CFLAGS) $(EE_INCS) -c $< -o $@

include $(PS2SDK)/samples/Makefile.pref
include $(PS2SDK)/samples/Makefile.eeglobal
