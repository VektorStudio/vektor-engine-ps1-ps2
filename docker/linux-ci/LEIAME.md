# A engine num container do servidor Linux, com o Claude Code dentro

Pedido do usuário em 18/10/2026. O container compila e testa a engine pelo `ps1cli` (os builds do PS1 e do PS2, a ISO,
os testes .NET, os gates `docs`, `auditoria` e `pytools` e o servidor do jogo online), com o Claude Code dentro para ser
usado de outro computador ou do celular pelo modo remoto.

**Fica no PC Windows:** o Blender (o teste de oclusão assada do `pytools` fica SKIP no container), os emuladores (`run`, `ps2 run`, `fita` e os gates de emulador), as IAs da Produção IA e o Studio
(a janela, com os editores visuais).

## O que vai na imagem (versões fixas)

| Peça | Versão | De onde |
|---|---|---|
| .NET 8 SDK sobre Ubuntu 24.04 | `mcr.microsoft.com/dotnet/sdk:8.0-noble` | Microsoft |
| ps2dev (EE, IOP, ps2sdk, gsKit) | v2.0.0, `ps2dev-ubuntu-latest.tar.gz`, SHA-256 `c8e5dedc…ffc028` conferido | GitHub ps2dev |
| GCC do PS1 (`mipsel-none-elf`) | 12.3.0 para Linux (o tamanho é conferido; o hash sai no log do build) | GitHub PSn00bSDK v0.24 |
| `elf2x` (o `tools/elf2exe.exe` do Windows) | PSn00bSDK v0.24 para Linux | GitHub PSn00bSDK |
| FFmpeg (músicas e vídeos do build do PS2) | o pacote do Ubuntu 24.04, ligado em `tools/ffmpeg/linux/bin` pela entrada | apt |
| Pillow, numpy, scipy (os testes `pytools`) | os pacotes do Ubuntu 24.04 | apt |
| Lua do PC de 32 bits (o validador dos scripts do PS2) | 5.4.6, SHA-256 conferido, a receita de `tools/ps2_setup/lua_pc.sh` | lua.org |
| Claude Code | o instalador nativo oficial | claude.ai |

O código da engine **não** vai dentro da imagem: fica no volume `engine-codigo` (`/engine`), clonado na 1ª vez do repositório git do servidor Linux
(`/srv/app-data/engine-ps1ps2/repo.git`, montado em `/repo.git`). Os ajustes
para o Linux estão no próprio código: o ps2dev pela variável `PS2DEV`, o `elf2x` pela `ELF2EXE` (o Makefile do PS1 aceita a
mesma variável) e os nomes dos programas com `.exe` só no Windows (`Ps2Ferramentas.Exe`).

## Subir no servidor Linux (como foi montado em 18/10/2026)

O PC Windows entra no servidor Linux pelo SSH (`ssh linux-server`, usuário `SamuelLucas`, a chave do PC). No servidor Linux ficam:

- `/srv/app-data/engine-ps1ps2/repo.git`: o repositório git "pelado"; no PC ele é o remoto `linux-server`
  (`git push origin main`);
- `/srv/app-data/engine-ps1ps2/fonte`: um clone dele, só para o `docker compose` achar esta pasta `docker/linux-ci`.

Construir ou reconstruir a imagem (no servidor Linux):

```bash
cd /srv/app-data/engine-ps1ps2/fonte && git pull
DOCKER_CONFIG=/srv/app-data/engine-ps1ps2/.docker docker compose -f docker/linux-ci/docker-compose.yml up -d --build --force-recreate
```

Sem o `--force-recreate` o Docker pode manter o container velho. A rede é a padrão do Docker (`network_mode: bridge`):
o servidor Linux não tem mais faixas livres para uma rede nova.

Trazer código novo para dentro do container (o volume `/engine` não é apagado ao recriar):

```bash
docker exec -w /engine engine-ps1ps2 git pull
```

## Usar a engine lá dentro

```bash
docker exec -it engine-ps1ps2 bash
cd /engine
dotnet build src/Ps1Engine.Cli
dotnet src/Ps1Engine.Cli/bin/Debug/net8.0/ps1cli.dll status
python tools/verify/verify.py dotnet docs auditoria pytools runtime game
# o gate iso confere a imagem já gerada: antes, gere-a
make -C projects/MeuJogoPS1 all iso && python tools/verify/verify.py iso
# o PS2 compila sem o emulador Play! (os testes de emulador ficam no PC)
dotnet src/Ps1Engine.Cli/bin/Debug/net8.0/ps1cli.dll ps2 build projects_ps2/OFarolDaIlhaCinza
```

## Entrar na sua conta do Claude Code (uma vez)

O login é seu: nenhum Claude digita a sua conta. Precisa de um plano Pro, Max, Team ou Enterprise para o modo remoto (a
chave de API e o `claude setup-token` não servem para ele).

1. `docker exec -it engine-ps1ps2 claude` (abre o Claude Code dentro do container, na pasta `/engine`).
2. Digite `/login` e escolha a conta do claude.ai. Ele mostra um endereço: aperte `c` para copiar, abra no navegador do PC
   ou do celular e entre na sua conta. Se o navegador mostrar um código, cole-o no Claude Code ("Paste code here").
3. Responda "sim" quando ele perguntar se confia na pasta `/engine`.
4. Saia com `/exit`. O login fica no volume `engine-claude` e sobrevive a recriar o container. Três dias antes de vencer, ele
   avisa ("Your login expires in 3 days"): é só repetir o `/login`.

## O modo remoto (usar pelo app do Claude, no PC ou no celular)

```bash
docker exec -it engine-ps1ps2 tmux new -s claude "claude remote-control --name 'Engine no servidor Linux'"
```

- Na primeira vez ele pergunta "Enable Remote Control?": responda `y`.
- Ele mostra um endereço e um QR code (tecla espaço): abra em claude.ai/code, ou no app do Claude no celular (Code), e a
  sessão "Engine no servidor Linux" aparece na lista.
- Para deixar rodando e sair do terminal sem fechar: `Ctrl+B` e depois `D`. Para voltar a ver:
  `docker exec -it engine-ps1ps2 tmux attach -t claude`.
- A ligação é só de saída (HTTPS); não precisa abrir porta no roteador.
- Fontes: code.claude.com/docs/en/setup, /authentication, /remote-control, /devcontainer.
