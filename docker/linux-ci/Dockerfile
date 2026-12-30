# O container da engine (Vektor Engine) para o servidor Linux: compilar e testar pelo ps1cli, com o Claude Code dentro.
# Escopo escolhido pelo usuário em 18/10/2026: os builds do PS1 e do PS2, os testes .NET, os gates sem emulador (docs,
# auditoria, pytools) e o servidor do jogo online. Ficam de fora: os emuladores (Play!, PCSX2, DuckStation), as IAs e o
# Studio (a janela). Ver docker/linux-ci/LEIAME.md.
#
# Versões fixas (as mesmas do PC Windows do usuário):
#   - .NET 8 SDK em Ubuntu 24.04 (Microsoft)
#   - ps2dev v2.0.0, o pacote para Ubuntu (GitHub ps2dev; AFL-2.0/GPL nas ferramentas), SHA-256 publicado pelo GitHub
#   - gcc-mipsel-none-elf 12.3.0 para Linux e o elf2x do PSn00bSDK v0.24 (GitHub Lameguy64/PSn00bSDK; MPL-2.0)
#   - Lua 5.4.6 de 32 bits (lua.org, MIT), a mesma receita de tools/ps2_setup/lua_pc.sh
FROM mcr.microsoft.com/dotnet/sdk:8.0-noble

ARG PS2DEV_URL=https://github.com/ps2dev/ps2dev/releases/download/v2.0.0/ps2dev-ubuntu-latest.tar.gz
ARG PS2DEV_SHA256=c8e5dedccf62084d476894e88cd0451b57f1ed288e741eb3c1263010aaffc028
ARG PS2DEV_TAMANHO=266096645
ARG MIPSEL_URL=https://github.com/Lameguy64/PSn00bSDK/releases/download/v0.24/gcc-mipsel-none-elf-12.3.0-linux.zip
ARG MIPSEL_TAMANHO=70339679
ARG MIPSEL_SHA256=228f031a25cf2687d8845fd1421f625bafc211fa27da428e458e80d030a726f8
ARG PSN00B_URL=https://github.com/Lameguy64/PSn00bSDK/releases/download/v0.24/PSn00bSDK-0.24-Linux.zip
ARG PSN00B_TAMANHO=79398076
ARG PSN00B_SHA256=5ada7c9478d795b22bde96ee23d6869290c14a740bcde3d57c01c342a26ded35
ARG LUA_VER=5.4.6
ARG LUA_SHA256=7d5ea1b9cb6aa0b59ca3dde1c6adcb57ef83a1ba8e5432c0ecd06bf439b3ad88

ENV DEBIAN_FRONTEND=noninteractive \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    PS2DEV=/usr/local/ps2dev \
    PS2SDK=/usr/local/ps2dev/ps2sdk \
    GSKIT=/usr/local/ps2dev/gsKit \
    ELF2EXE=/usr/local/bin/elf2x \
    PS1_GCC_BIN=/opt/mipsel/bin
ENV PATH=/opt/mipsel/bin:$PS2DEV/bin:$PS2DEV/ee/bin:$PS2DEV/iop/bin:$PS2DEV/dvp/bin:$PS2SDK/bin:$PATH

# o básico: make e gcc do PC (o Lua, o elf2x), Python (os gates e as ferramentas), git, unzip, curl, tmux (deixar o
# Claude Code rodando), as fontes do Avalonia (os testes de janela sem tela) e o fontconfig
RUN apt-get update \
 && apt-get install -y --no-install-recommends \
      make gcc g++ libc6-dev python3 python3-pip python3-numpy python3-scipy python3-pil ffmpeg python-is-python3 git unzip curl ca-certificates xz-utils \
      tmux less nano fontconfig fonts-dejavu-core libfontconfig1 libice6 libsm6 \
 && rm -rf /var/lib/apt/lists/*

# ps2dev v2.0.0 (confere o tamanho e o SHA-256 publicados)
RUN set -eu; cd /tmp; curl -fL --retry 3 -o ps2dev.tar.gz "$PS2DEV_URL"; \
    test "$(stat -c %s ps2dev.tar.gz)" = "$PS2DEV_TAMANHO"; \
    echo "$PS2DEV_SHA256  ps2dev.tar.gz" | sha256sum -c -; \
    mkdir -p "$PS2DEV"; tar -xzf ps2dev.tar.gz -C "$PS2DEV" --strip-components=1; rm ps2dev.tar.gz; \
    test -x "$PS2DEV/ee/bin/mips64r5900el-ps2-elf-gcc"; "$PS2DEV/ee/bin/mips64r5900el-ps2-elf-gcc" --version | head -1

# o compilador do PS1 e o elf2x (o GitHub não publica o SHA-256 destes: os hashes foram medidos no 1º build, 18/10/2026)
RUN set -eu; cd /tmp; \
    curl -fL --retry 3 -o mipsel.zip "$MIPSEL_URL"; test "$(stat -c %s mipsel.zip)" = "$MIPSEL_TAMANHO"; echo "$MIPSEL_SHA256  mipsel.zip" | sha256sum -c -; \
    mkdir -p /tmp/mipsel && unzip -q mipsel.zip -d /tmp/mipsel; \
    gcc_bin=$(dirname "$(find /tmp/mipsel -type f -name mipsel-none-elf-gcc | head -1)"); \
    mv "$(dirname "$gcc_bin")" /opt/mipsel; rm -rf mipsel.zip /tmp/mipsel; \
    /opt/mipsel/bin/mipsel-none-elf-gcc --version | head -1; \
    curl -fL --retry 3 -o psn00b.zip "$PSN00B_URL"; test "$(stat -c %s psn00b.zip)" = "$PSN00B_TAMANHO"; echo "$PSN00B_SHA256  psn00b.zip" | sha256sum -c -; \
    mkdir -p /tmp/psn00b && unzip -q psn00b.zip -d /tmp/psn00b; \
    install -m 755 "$(find /tmp/psn00b -type f -name elf2x | head -1)" /usr/local/bin/elf2x; rm -rf psn00b.zip /tmp/psn00b; \
    elf2x 2>&1 | head -2 || true

# o Lua do PC de 32 bits (o validador dos scripts do jogo de PS2: tools/ps2_lua/validar.lua)
RUN set -eu; cd /tmp; curl -fL --retry 3 -o lua.tar.gz "https://www.lua.org/ftp/lua-$LUA_VER.tar.gz"; \
    echo "$LUA_SHA256  lua.tar.gz" | sha256sum -c -; tar xzf lua.tar.gz; cd "lua-$LUA_VER/src"; \
    sed -i 's/^#define LUA_32BITS	0$/#define LUA_32BITS	1/' luaconf.h; grep -q '^#define LUA_32BITS.1$' luaconf.h; \
    mkdir -p /opt/lua_pc; gcc -O2 -std=gnu99 -o /opt/lua_pc/lua $(ls *.c | grep -v '^luac\.c$') -lm; \
    cd /tmp; rm -rf lua.tar.gz "lua-$LUA_VER"; echo 'print(math.maxinteger)' | /opt/lua_pc/lua -

# o usuário da engine (não root); a pasta do projeto é um volume
# o mesmo uid e grupo do dono do repositório no servidor Linux (SamuelLucas: uid 999, grupo samba 1000), para o container poder
# fazer git push no /repo.git montado
ARG ENGINE_UID=999
ARG ENGINE_GID=1000
RUN (getent group "$ENGINE_GID" >/dev/null || groupadd -g "$ENGINE_GID" engine)  && useradd -m -u "$ENGINE_UID" -g "$ENGINE_GID" -s /bin/bash engine  && mkdir -p /engine /home/engine/.claude && chown "$ENGINE_UID:$ENGINE_GID" /engine /home/engine/.claude
COPY entrada.sh /usr/local/bin/entrada.sh
RUN chmod 755 /usr/local/bin/entrada.sh
USER engine
ENV HOME=/home/engine     CLAUDE_CONFIG_DIR=/home/engine/.claude     PATH=/home/engine/.local/bin:$PATH
# o Claude Code pelo instalador nativo oficial (docs: code.claude.com/docs/en/setup), como o usuário engine (o CLI não
# deve rodar como root). O login é do usuário, pelo /login, e fica no volume de /home/engine/.claude (CLAUDE_CONFIG_DIR
# põe o .claude.json lá dentro também). Ver o LEIAME.md.
RUN curl -fsSL https://claude.ai/install.sh | bash && claude --version
# o repositório montado de fora pertence a outro usuário do servidor Linux: o git aceita mesmo assim
RUN git config --global --add safe.directory '*' && git config --global user.name "Engine no servidor Linux"  && git config --global user.email "engine@linux-server.local"
WORKDIR /engine
ENTRYPOINT ["/usr/local/bin/entrada.sh"]
CMD ["sleep", "infinity"]
