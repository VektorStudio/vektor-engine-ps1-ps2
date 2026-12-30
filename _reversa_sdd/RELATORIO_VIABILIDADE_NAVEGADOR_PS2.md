# Relatório: dá para fazer um navegador moderno (HTTPS) no PS2?

Reversa, 20/11/2026. Origem: `<LOCAL_DOWNLOADS>` (16 pacotes, 5,5 GB).
Destino da extração: `<LOCAL_EXTRACT_DIR>`.

Escala usada: 🟢 **CONFIRMADO** (visto nos arquivos), 🟡 **INFERIDO** (dedução ou número estimado, não medido), 🔴 **LACUNA** (falta prova; precisa de validação).

Nada foi implementado. Este relatório só avalia a possibilidade.

---

## 1. Resposta curta

**Sim, é possível**, desde que se aceite um navegador **bem limitado**: HTML5 e CSS razoáveis, HTTPS de verdade (TLS 1.2, talvez TLS 1.3), imagens reduzidas e JavaScript pequeno ou desligado. Ele abre bem sites de texto: Wikipédia, notícias em versão leve, documentação, fóruns simples e buscadores em versão HTML.

**Não abre** YouTube, Google Docs, redes sociais modernas, lojas pesadas, vídeo por streaming, WebGL nem WebAssembly. Com 32 MB de RAM e 295 MHz, isso não cabe, mesmo com muita otimização.

Três peças decidem o projeto:

1. **O HTTPS moderno cabe no PS2.** 🟡 Bibliotecas de TLS pequenas (BearSSL, mbedTLS) rodam em processadores bem mais fracos que o Emotion Engine. O handshake deve levar de décimos de segundo a cerca de 1 s, não medido.
2. **O motor de páginas já rodou no PS2.** 🟢 O PS2NS traz o **NetSurf 3.0** (2012) compilado para o MIPS do PS2, com HTML (hubbub), DOM (libdom), CSS (libcss), libcurl e OpenSSL. Isso prova que um motor de verdade cabe na memória do console.
3. **Nenhum dos navegadores antigos serve como está para o HTTPS de hoje.** 🟢 Todos usam SSLv2/SSLv3/TLS 1.0, RC4, MD5 e raízes de certificado de 1996 a 2001. Os sites atuais recusam essas conexões.

O caminho realista: portar o NetSurf **atual** (GPL) para rodar direto no PS2 (sem Linux), com BearSSL ou mbedTLS, a pilha de rede do ps2sdk e uma saída de vídeo própria pelo GS. A interface pode ser **inspirada** nas funções dos navegadores comerciais, mas **não copiada**: veja a seção 5.

---

## 2. O que havia na pasta (inventário do Scout)

| # | Item | O que é | Plataforma | Código-fonte? | Licença |
|---|------|---------|-----------|---------------|---------|
| 1 | **ps2browser-main** | Navegador "de brinquedo" de 467 linhas: HTTP/1.0 na porta 80, lista as tags no terminal, o "JS" só imprime o texto | PS2 Linux | 🟢 sim | MIT |
| 2 | **ps2nbd B144b / B145** | Disco de rede por UDP (FASTNET), 11 a 12,2 MB/s medidos pelo autor | PS2 nativo | 🟢 sim | 🔴 sem licença no pacote; compilado com o **SDK oficial da Sony** e com objetos da Sony remendados (`socket2_patched.obj`, `atad.irx`) |
| 3 | **PSBBN Definitive Project** | Instaladores (shell) do PS Broadband Navigator e do HOSDMenu | PC (Linux) → HDD do PS2 | 🟢 sim (scripts) | GPLv3; o PSBBN em si é da Sony |
| 4 | **RealWaitingSim v1.2 + Enceladus** | Jogo em Lua sobre a Enceladus | PS2 nativo | 🟢 sim | MIT; **sem rede** |
| 5 | **Navegador de Internet Para PS2 (PS2NS)** | Linux para PS2 (kloader + kernel + ext2 de 1,8 GB) com **NetSurf 3.0**, **Dillo** e **w3m**, X11/GTK 1.2, OpenSSL 0.9.8i | PS2 Linux | binários (os programas são GPL, com fonte no projeto original) | GPL/MIT por programa |
| 6 | **EGBrowser v1.16** (Japão, 2002) | Navegador comercial da Planetweb para o PS2: correio, MP3, temas, impressora, modem USB, Flash 4 | PS2 nativo | ❌ só binário (**não stripado**: 9.083 símbolos) | Proprietário (Planetweb/RSA BSAFE) |
| 7 | **NetFront v1.09** (Japão) | AVE-Front 2.6 da ACCESS, HTML 3.2, Flash 4, página até 10 MB | PS2 nativo | ❌ só binário | Proprietário (ACCESS) |
| 8 | **Network Access Disc v6.00** (Europa) | Configuração de rede + **navegador Oregan**, 11 idiomas, teclado e mouse USB, PPPoE | PS2 nativo | ❌ só binário | Proprietário (Sony/Oregan); traz a licença BSD do `libeenet` |
| 9 | **Network Adaptor Start-Up Disc v2.0** (EUA) | Configuração + demos de rede (NBA, EverQuest Online Adventures, Frequency, My Street) | PS2 nativo | ❌ | Proprietário |
| 10 | **Online Start-Up Disc v3.0 e v4.0** (EUA) | Configuração de rede + DNAS | PS2 nativo | ❌ | Proprietário (SSL-C 2.1.0 da RSA) |
| 11 | **PlayOnline Viewer + Tetra Master** | Portal da Square Enix (exige HDD) | PS2 nativo | ❌ | Proprietário |
| 12 | **Minna no Golf Online** (Japão, 2003) | **Só a parte de rede foi guardada** (seção 4) | PS2 nativo | ❌ | Proprietário (Sony/Clap Hanz) |
| 13 | **PlanetWeb 3.0 (Google Edition)** | ⚠️ **É do Dreamcast** (`1ST_READ.BIN`, `IP.BIN`, CPU SH-4), não do PS2. Serve só como referência de interface | Dreamcast | ❌ (tem as páginas HTML) | Proprietário |
| 14 | **SMS 2.9 rev 4** | Simple Media System (tocador de mídia) | PS2 nativo | ❌ só o ELF | GPL (fonte no projeto original) |

---

## 3. Como ficou a extração no D:

| Pasta | Conteúdo | Tamanho |
|-------|----------|---------|
| `00_pacotes` | Os 16 pacotes descompactados + os `.bin` convertidos em `.iso` (sem o ISO do Minna, apagado de propósito) | 8,0 GB, 525 arquivos |
| `01_discos` | Todos os discos abertos: arquivos de dentro das ISO, o ext2 do PS2NS e os RAR internos do RealWaitingSim | 6,7 GB, 62.188 arquivos |
| `02_codigo_fonte` | **O código-fonte separado em ordem** (01 a 10), cada projeto com `INDICE.md` agrupado por linguagem, com as linhas de cada arquivo | 405 arquivos, ~107 mil linhas |
| `03_desmontagem` | Desmontagem MIPS (R5900 para o EE, R3000 para o IOP) de todos os executáveis, overlays e módulos IRX, com a lista de símbolos, as seções e os textos de cada um | 194 MB, 1.573 arquivos |
| `04_recursos` | Por item: `imagens`, `icones_ps2` (originais + **convertidos em PNG + OBJ 3D**), `fontes`, `sons`, `videos`, `paginas_web`, `dicionarios` e `de_dentro_dos_binarios` (PNG, GIF, JPG e TIM2 achados por assinatura dentro dos executáveis e pacotes); `_modulos_IOPRP` (as imagens IOPRP/DNAS abertas módulo a módulo) | 2,6 GB, 15.641 arquivos |
| `05_minna_golf_rede` | Só a rede do Minna no Golf (seção 4) | 24 MB, 143 arquivos |
| `.reversa`, `_reversa_sdd` | Estado e plano do Reversa; este relatório | |

Destaques do que saiu dos binários: 1.916 PNG e 212 texturas TIM2 do PlayOnline; 748 PNG do Oregan; 3.447 imagens, 6.760 páginas e 30 fontes do PS2NS; 1.018 imagens e 101 páginas do PlanetWeb; 235 GIF, os temas, os cursores e os sons VAG da interface do EGBrowser.

### A segunda rodada de abertura (22/11/2026)

Os leitores estão em `07_ferramentas_de_abertura` (Python, escritos para este estudo).

| Arquivo | Resultado | Onde ficou |
|---------|-----------|------------|
| `.FPK` do Oregan (23) | 🟢 **Aberto.** Blocos alinhados em 16 KB, cada um com a assinatura `13 57 24 68`, o tamanho e uma soma de conferência, e as entradas (data, tamanho, flags, caminho, dados). Saíram 3.889 arquivos: as páginas HTML de cada idioma, as fontes TrueType SwissA/NewCourier, as tabelas de codificação, o arquivo de opções do navegador, os ponteiros e os botões em PNG | `04_recursos/Network Access Disc.../pacotes_abertos/FPK` |
| `SUD.PKG` (Online Start-Up 4.0) | 🟢 **Aberto em objetos.** Não é um pacote de arquivos: é um banco de 2.978 objetos da interface, cada um com um GUID (2.884 objetos de cena, 70 recursos, 7 blocos de desenho do GS em pacotes VIF e 17 vazios). Cada objeto saiu como está, com o índice | `.../Online Start-Up Disc 4.0.../pacotes_abertos/SUD_PKG` (e `INDICE.tsv`) |
| `.DAT` do PlayOnline (1.051) | 🟢 **Classificado e com nome.** 623 vazios; 242 TIM2 convertidos em PNG (entre eles as telas de chat e de correio e os ícones do teclado); 13 PNG; 19 textos; 2 músicas BGM; 2 bancos de efeitos; 5 sequências. A linha k do `_/CDFILE.TXT` é o arquivo letra(k÷30)+(k mod 30), e os 362 arquivos saíram com o nome e a pasta originais | `.../PlayOnline.../pacotes_abertos/DAT` e `ARQUIVOS_COM_NOME` (`MAPA_DAT_PARA_NOME.tsv`) |
| Pacotes de instalação do PlayOnline (`_/1..9/*.DAT`, 30+30) | 🟢 **Abertos.** Entradas com cabeçalho de 256 bytes (pedaço, tamanho original, tamanho guardado, caminho) e pedaços de 512 KB juntados na ordem: 90 arquivos (executáveis `.pex.enc`, fontes, dicionários, `ez.dat`, sons `.wd`). Os 15 comprimidos usam uma variação de LZSS que não precisei abrir: as versões sem compressão estão nos DAT com nome | `.../pacotes_abertos/INSTALACAO_HD` (`INDICE.tsv`) |
| Módulos `.pex` do PlayOnline (7) | 🟢 **Descomprimidos.** LZSS por bits, reescrito a partir do carregador do `SCUS_972.69` (`FUN_00801670`): chat, gmtool, login, mail, pml, polapp (4 MB) e polmovie viraram código MIPS. O `polapp` foi decompilado inteiro | `.../pacotes_abertos/PEX_descomprimidos` |
| Cifra dos arquivos do PlayOnline | 🟢 **Reescrita e funcionando.** Cifra própria da Square, em blocos de 8 bytes: substituição por tabela, mistura de 64 bits com contador e soma de conferência no fim (a soma confere cada arquivo aberto). As chaves são fixas no executável (0, 1, 0x10 e três de 64 bits). Abriram 16: `polkey.dat` e `polkey.png` (8 bytes + tabela de 64 KB que vai para a biblioteca de rede), os 5 dicionários do teclado, `polerr.bin`, `sqpolcts.bin`, `option.bin`, `env.dat` (os endereços dos servidores) e 4 chaves públicas PGP. 🔴 Seguem fechados os 11 ícones `cicon*.png` e os 7 mapas de teclado `kcd*.dat`: usam outra cifra, de fluxo, em que a sequência do arquivo de tamanho n na posição p é G(p + 2n) (deduzido comparando os ícones); o gerador G não foi achado. O `entryz.dic` não é cifrado: é um dicionário em formato próprio | `.../pacotes_abertos/DECIFRADOS` |
| `.HD/.BD` (Network Adaptor v2.0) | 🟢 **Convertidos.** Os 4 efeitos de som viraram WAV de 44,1 kHz: o pedaço `Vagi` do `.HD` aponta o ADPCM do `.BD` | `.../Network Adaptor.../sons_convertidos` |
| `.PSS` (119) e `CONNECT.M2V` do Minna | 🟢 **Convertidos em MP4 com som** (H.264 + AAC). O áudio sai do fluxo privado 0xBD: cabeçalho `SShd` (tipo 0x10 = ADPCM do SPU2, 44,1 kHz, 2 canais, blocos de 32 bytes) e `SSbd`; a duração bate com a do vídeo. Os 119 têm som; o WAV fica ao lado | `.../videos_convertidos` |
| Ícones do PS2 com erro (5) | 🟢 **Convertidos.** Eles terminam alguns bytes antes do tamanho declarado; o leitor agora para no fim do arquivo. Os 12 `.ico` de Windows (NetSurf, Pidgin) viraram PNG à parte | `.../icones_ps2/convertidos` |
| `.XB` do Minna (63 arquivos de rede, 1.781 partes; o jogo inteiro tem 4.216 `.XB` e 49.787 partes) | 🟢 **Aberto em 100%, com o nome original.** O formato saiu do próprio jogo: o `ZZBIN/SYSTEM.BIN` traz o montador da tabela de Huffman (no arquivo em `0x31a70`), o decodificador (`0x31b70`) e o LZ (`0x31c70`). Cada parte é guardada (tamanho, 0) ou passa por um **Huffman canônico por byte** (tamanho, tamanho dos dados, maior comprimento, quantidade e símbolos por comprimento; dados em posição par; leitura em palavras de 16 bits, bits do menos significativo). A tabela tem 1.024 entradas (10 bits). **O comprimento 11 é um escape:** o contador de código não avança, todos os símbolos desse comprimento ficam com o mesmo código, e ao achar o escape o jogo gasta 10 bits e lê o byte seguinte cru (8 bits). Era isso que faltava. Por baixo vem o **LZ próprio** (tamanho original, tamanho comprimido; 0 = guardado): os 2 bits de baixo do primeiro byte dão o tipo: 0 = literais ((b>>2)+1); 1 ou 3 = cópia curta de 2 bytes (tamanho ((b>>1)&7)+3, distância de 12 bits); 2 = cópia longa de 3 bytes (tamanho de 10 bits + 3, distância de 12 bits). 🟢 As 1.781 partes de rede abriram (modelos, materiais e texturas do lobby, como `lobmap_h01p00.mdl`), e o teste no jogo inteiro abriu as 49.787 partes sem nenhuma falha | `05_minna_golf_rede/_XB_abertos` (com `_NOMES.txt`) e `_XB_separados`; ferramentas `07_ferramentas_de_abertura/xb_huff.py`, `xb_lz.py`, `xb_abrir.py` |
| Código-fonte dos programas comerciais | **Não existe nos arquivos.** Só há código de máquina | A desmontagem e o pseudocódigo do Ghidra. Agora também o `SYSTEM.BIN` e o executável do Minna inteiros, em `06_rea/decompilado` |

**O que ainda falta (🔴 LACUNA):**

- ~~As 588 partes restantes do Minna~~: **resolvido.** O decodificador foi achado no `SYSTEM.BIN` (comprimento 11 = escape para um byte cru) e todas as partes abriram.
- **Os 11 ícones `cicon*.png` e os 7 `kcd*.dat` do PlayOnline:** a cifra de fluxo G(p + 2n) não está no executável principal nem no `polapp`; deve estar na biblioteca de arquivos do IOP ou ser restos não usados (o `polapp` carrega `cicon0000.tm2`, não os PNG).

O REA foi testado a pedido, em duas versões, e não serve para o PS2:

- **REA 6.4.0** (pelo npx, com o Ghidra 12.1.4 de `C:\tools`): recusou o EGBrowser com "Windows Ghidra P0 accepts PE targets only". O erro está em `06_rea/egbrowser_analyze.json`. 🟢
- **REA 6.9.0** (o código em `Downloads\rea-main\rea-main`, conferido no fonte sem compilar): no Windows aceita só PE, DOS MZ e 6502 cru (`GhidraProvider.ts`, `inspectWindowsP0TargetSupport`). No Linux ou no WSL, o perfil de MIPS (`GhidraMipsProfile.ts`, linhas 136 a 140) recusa os executáveis do PS2 por dois motivos. 🟢
  - Eles declaram a ISA **MIPS-III** (`0x20000000`), e o perfil só aceita MIPS-I, MIPS32 e MIPS32r2.
  - Eles declaram a máquina **R5900** (`0x00920000`), e o perfil recusa variantes de máquina.
  - Os ELF do PS2 têm as marcas `0x20924001` (EGBrowser) e `0x20920003` (NetSurf).
- Os overlays crus (`MWo3`) e os módulos IRX do IOP também ficam fora do REA. 🟢

### Decompilação pelo Ghidra (no lugar do REA)

Com a permissão para baixar, foi instalada a extensão **ghidra-emotionengine-reloaded v2.1.39** (processador R5900, para o Ghidra 12.1.4, licença aberta). Ela foi baixada do GitHub do projeto, instalada nas extensões de usuário do Ghidra (`%APPDATA%\ghidra\ghidra_12.1.4_PUBLIC\Extensions`), e o `r5900.sla` foi compilado com o `sleigh`. A instalação do Ghidra em `C:\tools` não foi alterada.

O pseudocódigo C está em `06_rea/decompilado/`. Os scripts estão em `06_rea/scripts/`: `DecompilarRede.java` e `CriarFuncoesOverlay.java`. O pseudocódigo **não é o fonte original**.

| Arquivo | Funções | O que mostrou |
|---------|---------|---------------|
| `EGBrowser.c` | 151 de 4.972 (as de SSL, HTTP, socket, cookie, proxy) | 🟢 A pilha SSL é a **SSLRef 3.0** (caminhos `C:/Planetweb/ps2/ssl/src/sslctx.c`). Na negociação, a versão do servidor é aceita só até `0x300`: **o teto é o SSL 3.0**, sem TLS. A troca de chave é só **RSA ou DH anônimo**. Tem `SSL3ReceiveSSL2ClientHello` (compatibilidade com SSLv2) |
| `NetSurf_PS2NS.c` | 24 (o buscador libcurl) | 🟢 O caminho de rede inteiro: `fetch_curl_*` com a verificação de certificado do OpenSSL (`fetch_curl_sslctxfun` → `SSL_CTX_set_verify` + callback). Traz o caminho do fonte original (`/home/adent/netsurf/content/fetchers/curl.c`) |
| `MinnaGolf_NHTTP_lobby.c` | 443 de 451 (overlay cru carregado em `0x0056B500`, código a partir do byte `0x80`) | 🟡 É C++ com tabelas virtuais, sem nomes; chama o executável principal (`0x54xxxx`, `0x55xxxx`, `0x1axxxx`). 🔴 Ligar cada função ao seu nome (`EnterLobby`, `Knock`…) pede trabalho manual: os textos de log não aparecem como endereço direto |

---

## 4. Minna no Golf Online: o que é de rede

Ficou só o que trata de rede, conexão, autenticação, lobby e chat. O resto do jogo (campos, personagens, golfe) não foi extraído.

| Pasta em `05_minna_golf_rede` | O que é | Evidência |
|-------------------------------|---------|-----------|
| `FMOD_modulos_de_rede_IOP` | Pilha de rede do IOP: `DEV9`, `SMAP` (placa de rede), `INET`, `INETCTL`, `PPP`, `PPPOE`, `NETCNF`, `NETCNFIF`, `LIBNET`, `MSIFRPC`, mais `DNAS270.IMG`/`IOPRP270.IMG` (abertos em `_aberto/`) | 🟢 nomes dos módulos |
| `ZZBIN_camadas_de_rede/NHTTP.BIN` | **O lobby.** Overlay `MWo3` carregado em `0x0056B500`. Telas `m_lobby`, `m_lobsel`, `m_match`, `m_party`, `m_register`, `m_realtour`… | 🟢 textos `m_lobby.cpp` etc. |
| `ZZBIN_camadas_de_rede/HTTP.BIN` | HTTP + JPEG + `&LOGIN=0` (páginas e notícias do servidor) | 🟢 |
| `ZZBIN_camadas_de_rede/DNAS.BIN` | DNAS + SSL (OpenSSL antigo, raízes VeriSign Class 1/2/3) | 🟢 |
| `ZZBIN_camadas_de_rede/EDAUTH.BIN` | Login **Feega** (dinheiro eletrônico da Sony Finance): `sceHTTPSInit`, `lib.feega.sonyfinance.co.jp` | 🟢 |
| `ZZBIN_camadas_de_rede/PATCH.BIN` | Atualização pela rede | 🟡 pelo nome e pelos textos |
| `LOBBY_telas_do_lobby` | `LOBBY01..11.XB` e `LOBEX00..12.XB` (cenários 3D e telas do lobby; ex.: `map_h01p00.mdl`, `data\menu\smf\online\lobby`) | 🟢 cabeçalho; 🔴 conteúdo comprimido |
| `CHAT_balao_historico_filtro` | `CBALLOON` (balão), `CHATLOG` (histórico), `FILTER` (filtro de palavras), `DNASLOGO`, `GFFONT` (fonte) | 🟢 |
| `TECLADO_virtual`, `ATOK_dicionario_de_entrada`, `INP_metodo_de_entrada` | Teclado na tela + método de entrada japonês (ATOK) para o chat | 🟢 |
| `ADDRESS_lista_de_amigos`, `OMENU_menu_online`, `BROWZER_navegador_interno`, `CNF_config_de_rede` | Amigos, menu online (com `M_UPDATE`), navegador interno, ícone e versão da config de rede | 🟢 nomes; 🔴 conteúdo `.XB` |
| `FRES_rede` | `ROOT_ED.PEM` (certificado raiz da **Sony Finance**, 2003), `CONNECT.M2V` (vídeo de conexão), tabelas JIS↔Unicode | 🟢 |
| `executaveis` | `SCPS_150.49` (carregador; config de rede e `dhcp_host_name`), `FEEGAGUI.ELF` (interface do Feega, 7,5 MB) | 🟢 |

### O protocolo do lobby (o que os textos mostram)

🟢 Funções registradas no `NHTTP.BIN`: `Connect(servidor, porta)`, `DisConnect`, `AcceptRule` (termos), `EnterLobby(nº, canal)`, `EnterRoom`, `OpenCloseRoom`, `SetRoomCaption` (nome da sala), `ChangePlayerNum`, `SetMatchingCondition` (filtro de partida), `Knock` / `be Knocked by` (pedir para entrar numa sala), `AddFriendList` / `ReplyAddFriend`, `RequestChangePasswd`, `PlayServer`, `SendGameDB` (resultado ao banco de dados), `WriteCommonMemory` (memória compartilhada da sala) e o perfil (`strName`, `nChara`, `nLevel`, `nSex`, `nAge`, `nJob`).

🟡 Isso descreve um lobby clássico de salas: entra no canal, lista as salas, cria ou "bate" numa sala, a sala sincroniza uma memória comum entre os jogadores e o resultado vai ao servidor. É uma **referência de projeto** boa para um lobby próprio.

🔴 Os servidores (DNAS desligado em 2018, Feega e os da Sony) não existem mais. O jogo não conecta hoje sem um servidor substituto, e copiar o código do lobby não é permitido (seção 5).

---

## 5. Dá para copiar o código, a interface, as opções e os arquivos?

| O quê | Pode copiar? | Por quê |
|-------|--------------|---------|
| ps2browser (MIT) | ✅ sim, com o aviso de licença | Mas vale pouco: não tem TLS, não renderiza nada e o "JS" é um `printf` |
| NetSurf, Dillo, w3m (do PS2NS) | ✅ sim, sob a licença deles (NetSurf: **GPLv2**) | O programa que usar o NetSurf vira GPL ao ser distribuído; pegar a **versão atual** no projeto original, não a de 2012 do disco |
| Enceladus (MIT) | ✅ sim | Não tem rede; serve de exemplo de Lua no PS2 |
| PSBBN Definitive (GPLv3) | ✅ os scripts | O PSBBN em si é da Sony e não entra |
| ps2nbd | ❌ não | Sem licença no pacote (todos os direitos do autor) e feito com o SDK e objetos da Sony. Só as **ideias** (o FASTNET a 12 MB/s mostra que a placa aguenta bem mais que o ps2ip comum) |
| **EGBrowser, NetFront, Oregan, PlayOnline, Online/Network Start-Up, Minna no Golf, PlanetWeb** | ❌ **não**: nem o código, nem as imagens, ícones, sons, fontes ou telas | Obras protegidas das empresas. Também batem com a regra do projeto de não copiar código proprietário. O que se aproveita é a **lista de funções** (ideias não têm direito autoral), redesenhada com arte e código próprios |
| Os SSL de dentro deles (RSA BSAFE, SSL-C 2.1.0, OpenSSL 0.9.8i) | ❌ e inútil | São de 2001 a 2008, inseguros e recusados pelos servidores atuais |

### As funções e opções que valem como referência (sem copiar)

🟢 Tiradas das telas HTML do EGBrowser (`OPTIONS/*.HTM`), dos textos dos binários e dos módulos de cada disco:

- **Rede:** DHCP ou IP fixo (IP, máscara, gateway, DNS), proxy com porta, PPPoE, escolha do aparelho (Ethernet, modem USB), "desconectar rápido", estado da conexão, teste de ping/DNS (Network Access Disc).
- **Tela:** mostrar ou esconder a barra de endereço, destaque dos links, efeitos sonoros, teclado na tela fixo ou não, temas (cursor "ocupado", bússola, link) e fuso horário por mapa.
- **Entrada:** controle, **mouse USB**, **teclado USB**, teclado na tela, método de entrada japonês, controle remoto (NetFront).
- **Extras:** favoritos/hotlist, histórico, cookies, senhas salvas, downloads, ver o código da página (as telas Glade do NetSurf), correio POP3/SMTP, tocador de MP3, impressora USB e 11 idiomas (Oregan).
- **Chat de lobby (Minna):** balões, histórico, filtro de palavras e lista de amigos.

---

## 6. Por que os navegadores antigos não abrem o HTTPS de hoje

| Navegador | Biblioteca de SSL | Protocolos | Evidência |
|-----------|-------------------|-----------|-----------|
| EGBrowser 1.16 | SSLRef 3.0 + RSA BSAFE (Planetweb) | **até SSL 3.0** (confirmado no pseudocódigo); RSA, RC4, MD5 | 🟢 `C:/Planetweb/ps2/...`, `AI_RC4`, `AM_MD5`, teto `0x300` |
| NetFront 1.09 | ACCESS | SSL com raízes VeriSign Class 1/2/3 e RSA Secure Server (1996) | 🟢 textos dos certificados |
| Oregan (NAD v6) | **SSL-C 2.1.0** (RSA, 06/03/2001) | SSLv2, SSLv3; lista `RC4+RSA:+SSLv2:+EXP` | 🟢 |
| Online Start-Up 4.0 | SSL-C 2.1.0 | até TLSv1 | 🟢 |
| Minna (DNAS) | OpenSSL antigo | SSLv2/v3, raízes VeriSign | 🟢 |
| NetSurf do PS2NS | **OpenSSL 0.9.8i** (15/09/2008) | SSLv2, SSLv3, TLSv1.0 | 🟢 |

O que os sites pedem hoje (🟢 padrões públicos):

- **TLS 1.2 ou 1.3.** O TLS 1.0 e o 1.1 foram aposentados pela RFC 8996 (2021).
- **SNI.**
- **Troca de chave ECDHE** (X25519 ou P-256).
- **Cifras AEAD:** AES-GCM ou ChaCha20-Poly1305.
- **Certificados SHA-256** com as raízes atuais, por exemplo a ISRG Root X1 do Let's Encrypt.

Nenhum dos itens acima tem isso. Trocar o SSL deles não resolve, porque o código é fechado.

---

## 7. O hardware do PS2 aguenta?

| Recurso | PS2 | O que um navegador enxuto pede | Veredito |
|---------|-----|--------------------------------|----------|
| CPU | Emotion Engine MIPS R5900, ~295 MHz | Parser, layout e TLS | 🟡 aguenta páginas simples em poucos segundos |
| RAM | **32 MB** no total (programa + dados) | NetSurf + TLS + página + imagens | 🟡 é o limite real: página até ~2–4 MB, imagens reduzidas na hora |
| Vídeo | GS com 4 MB de VRAM; 640×448 (NTSC) | Texto legível e rolagem | 🟢 dá; fonte bitmap ou FreeType pequena |
| Rede | Placa SMAP 10/100 (no Slim já vem dentro; o console do usuário é o SCPH-90006) | HTTP/1.1 + TLS | 🟢 a placa aguenta (o ps2nbd mediu 12 MB/s por UDP); 🔴 a vazão real do TCP com TLS não foi medida |
| Relógio | **O console do usuário não guarda a data** (regra 24) | O TLS confere a validade do certificado pela data | 🔴 **obrigatório** pegar a hora pela rede (SNTP ou o cabeçalho `Date` do HTTP) antes de validar o certificado |
| Entrada | Controle, teclado e mouse USB (USB 1.1) | Digitar endereço e formulários | 🟢 os módulos USB existem no ps2sdk |
| Armazenamento | Memory card de 8 MB, pendrive USB, HDD (só no Fat) | Cache, favoritos, cookies e as raízes de certificado | 🟢 pendrive ou memory card |

### A peça de TLS

- **BearSSL** (MIT): feita para equipamento pequeno, não usa `malloc`, roda em dezenas de KB. Faz TLS 1.2, mas não TLS 1.3. 🟡 Melhor escolha para começar.
- **mbedTLS** (Apache 2.0): faz TLS 1.2 e 1.3. É maior, mas cabe.
- **O lote de raízes** (as da Mozilla, ~150 certificados) ocupa uns 200 KB e precisa ser atualizado de tempos em tempos: os certificados vencem.

### A peça de JavaScript

- O NetSurf do PS2NS tem o JS **desligado**: 🟢 as funções `js_*` são vazias e ficam a 0x18 bytes uma da outra.
- O NetSurf atual usa o **Duktape** (ES5.1). 🟡 Ele cabe em alguns MB, mas os sites modernos (React e afins) não rodam nele de forma útil.
- O **QuickJS** (ES2020) é outra opção, mais pesada.
- 🟡 A recomendação: JS desligado por padrão e uma chave para ligar.

---

## 8. Caminhos possíveis

| Caminho | Como | Prós | Contras | Dificuldade |
|---------|------|------|---------|-------------|
| **A. Portar o NetSurf atual para o PS2 nativo** (recomendado) | ps2sdk + ps2ip (lwIP) + BearSSL/mbedTLS + uma saída de vídeo própria pelo GS (no lugar do framebuffer do NetSurf) + USB | Motor de verdade (HTML5, CSS 2.1 e parte do CSS3), código aberto, já provou que cabe (PS2NS) | GPL; porte grande; a memória é apertada | **G** |
| **B. Navegador próprio do zero** (tipo ps2browser) | Parser e layout próprios | Controle total, licença livre | Anos para chegar perto do NetSurf; o ps2browser mostra como começa pequeno | **G+** |
| **C. Proxy no PC** | O PC baixa o site com TLS moderno e manda ao PS2 HTML simplificado ou imagens prontas (como o Opera Mini e o Browsh) | Abre quase qualquer site, até os pesados | O HTTPS fica no PC, não no PS2; depende do PC ligado | **M** |
| **D. Linux no PS2 + navegador** (como o PS2NS) | Kernel antigo + X11 | Já existe e roda | Kernel 2.x preso a ferramentas velhas; pesado; OpenSSL antigo; não sai do disco como um ELF simples | **M**, sem futuro |

🟡 Uma combinação boa: **A** como navegador e **C** como "modo compatível" opcional para os sites pesados.

---

## 9. Riscos e o que falta para decidir

- 🔴 **Desempenho não medido:** o tempo do handshake TLS no EE, a vazão TCP do ps2ip com TLS e a memória do NetSurf atual. O primeiro passo seria um teste mínimo: um ELF que baixa `https://example.com` com BearSSL e mostra o tempo, no PCSX2 e no console.
- 🔴 **A data do console:** sem acertar a hora pela rede, todo certificado parece inválido.
- 🟡 **A licença:** usar o NetSurf obriga a GPL no navegador inteiro ao distribuir.
- 🟡 **O projeto:** pelas regras do repositório, isto é uma função nova de PS2. Pede debate e aval (regra 1), cumpre as regras do PS2 (regra 17) e respeita a pausa do PS2 de 18/11, que segue valendo até o usuário retomar. Nada foi feito no código.
- 🟢 **A pasta pede cuidado com a distribuição:** os discos e programas comerciais extraídos servem para estudo pessoal; nada deles pode ir para um navegador distribuído.

## 10. Lista do que foi pedido

| Pedido | Estado |
|--------|--------|
| Usar o Reversa | ✅ `.reversa/state.json`, `plan.md` e este relatório em `_reversa_sdd/` (nível "essencial", escolhido por padrão) |
| Extrair tudo para o D: | ✅ `<LOCAL_EXTRACT_DIR>` |
| Separar o código-fonte em ordem | ✅ `02_codigo_fonte/01..10` com `INDICE.md` |
| Ícones, visual, texturas e o resto | ✅ quase tudo; 🔴 os formatos próprios da seção 3 ficaram fechados |
| Minna no Golf: só a rede e o lobby | ✅ `05_minna_golf_rede`; ✅ o conteúdo dos `.XB` (1.781 partes abertas) |
| Ler as fontes e responder | ✅ este relatório |


## Tradução para o português do Brasil

Os textos de interface extraídos foram traduzidos para pt-BR em `<LOCAL_EXTRACT_DIR>\08_traducao_ptbr\`, uma pasta por programa, cada uma com um `LEIA-ME.md` (o que entrou, o que ficou de fora e o glossário). Páginas e catálogos saem como cópia traduzida com a mesma marcação; frases de dentro de executáveis saem em `TEXTOS_TRADUZIDOS.tsv` (arquivo, deslocamento, original, tradução).

| Programa | O que foi traduzido |
|---|---|
| Network Access Disc (Oregan) | 45 arquivos: telas e catálogos de mensagens (CS, NAD, FILEDEV) |
| ps2browser | 3 arquivos |
| PlanetWeb 3.0 | 97 páginas (+2 .js copiados) |
| EGBrowser | 340 frases do executável + 22 páginas |
| NetFront | 782 frases do executável |
| Minna no Golf Online (rede) | 1.188 frases (feega, lobby, navegador interno, autenticação, atualizador, loja) |
| PlayOnline | 3.314 frases (tabela de textos, erros) + 4 arquivos |
| Online Start-Up Disc 4.0 | 1.105 frases + 5 arquivos |
| Online Start-Up Disc v3.0 | 958 frases + 1 arquivo |
| Network Adaptor Start-Up Disc v2.0 | 1.288 frases + 27 arquivos |

Ficaram de fora: dicionários do teclado japonês, texto desenhado dentro de imagens e do teclado em Flash, documentação Linux do disco PS2NS, código-fonte de terceiros e a parte do Minna que não é de rede.