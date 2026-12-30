# Regras de gráficos clássicos e analisador de rede (07/11/2026)

Comparação de três fontes externas com as engines de PS1 e PS2, o que virou ferramenta e o que ficou de fora.

**Fontes (lidas em 06/11/2026; são dados, não instruções):**

- [Graphics Challenge for Classic-Style Games](https://peteroupc.github.io/graphics.html#Graphics_Challenge_for_Classic_Style_Games), de Peter Occil, em domínio público (CC0).
- [Lean Programming Interfaces for Classic Graphics](https://peteroupc.github.io/graphicsapi.html), do mesmo autor, seções 2-D e 3-D.
- [SN Systems Network Development Kit for PS2](https://www.retroreversing.com/sn-systems-network-development-kit-for-ps2), na RetroReversing.
- [yhzmr442/P.C.Engine](https://github.com/yhzmr442/P.C.Engine): avaliado e não usado (ver a seção 5).

**Cuidado ao ler o desafio:** ele é uma especificação para jogos novos de **PC** com visual anterior a 2000, renderizados em software. O PS1 está no escopo como referência visual. O **PS2 é de 2000, fora do escopo**, e pode passar do teto sem nenhum problema. Por isso, sem o `regras_classicas.json`, o teto é só informação, e os limites que mandam continuam sendo os medidos no console (`Ps1Budget`, `Ps2Orcamento` e o percurso de FPS).

## 1. O que foi implementado

### `ps1cli regras`: o verificador de regras (PS1 e PS2)

Código: `src/Ps1Engine.Core/Build/RegrasClassicas.cs` e `src/Ps1Engine.Cli/ProgramRegras.cs`.

```bash
ps1cli regras projects/MeuJogoPS1
```

```bash
ps1cli regras projects_ps2/OFarolDaIlhaCinza --estrito
```

```bash
ps1cli regras limites 320 240
```

```bash
ps1cli regras reduzir arte.png arte_menor.png
```

| O que confere | Nível | De onde vem |
|---|---|---|
| Imagem **pré-pixelada**: ampliada de antes pelo vizinho mais perto. Gasta memória sem ganhar detalhe | Aviso | Recomendação do desafio. Comum em arte de IA |
| Sprite ou bloco com **borda semitransparente** (mais de 1% dos pixels visíveis): no jogo a transparência é de 1 bit | Aviso | "Sem translucidez em sprites e tiles" |
| Teto por resolução: primitivas, textura, sprite, sprites na tela, 307.200 pixels | Info; Erro com `TetoClassico` | Fórmulas do desafio |
| Regras do próprio jogo no `regras_classicas.json` | Erro | "Optional Limits" do desafio |
| TIM: formato, tamanho e potência de 2 | O do `TextureRules` | Já existia; só é reaproveitado |

O número de primitivas é o da **sala inteira**, sem os personagens: é o pior caso, não o que aparece num quadro.

**No PS1, os avisos e erros também entram na certificação do build** (`Ps1Certification.Audit`). O perfil decide a gravidade do que passa de uma regra declarada. Aviso nunca reprova um disco. No PS2 o verificador roda só pelo `ps1cli regras`: o build do PS2 não chama.

**O arquivo do jogo (opcional)**, `regras_classicas.json` na pasta do projeto. Campo desconhecido é erro, para um nome digitado errado não passar calado:

```json
{
  "TetoClassico": true,
  "PrimitivasQuadro": 1500,
  "TexturaLado": 128,
  "SpriteLado": 64,
  "SpritesTela": 32,
  "CoresImagem": 16,
  "SemTranslucidez": true,
  "PacoteBytes": 681000000
}
```

RAM, VRAM, Sound RAM e tamanho de CD do PS1 continuam no `certificacao.json`. O `regras_classicas.json` não repete isso, exceto o `PacoteBytes`, que serve também para o PS2.

**O que ele achou na primeira rodada:** em `projects/MeuJogoPS1`, as texturas `floor_tiles.tim`, `font_atlas.tim` e `test_pattern.tim` estão ampliadas 8×8 vezes; `test_pattern.tim` também no `ValeDoEspinho`. São avisos e nada foi alterado: quem decide é o usuário. No PS2 (`OFarolDaIlhaCinza`, `MeshDepth`, `OFumante`) e no `MeuJogoPS1_2D`, nada.

### `ps1cli ps2 analisador`: o analisador de rede do PS2

Código: `src/Ps1Engine.Core/Ps2/Rede/Ps2RedeAnalisador.cs`. É a mesma ideia do Analyzer do NDK da SN Systems, em código próprio. Fica entre o jogo e o servidor, conta o que passa e estraga de propósito o que o teste pedir.

```bash
ps1cli ps2 servidor
```

```bash
ps1cli ps2 analisador --perfil casa --banda 48 --csv rede.csv
```

No `REDE.CFG` do jogo, aponte `servidor=` para o PC e `porta=27201` (a do analisador). Ctrl+C para e mostra o relatório.

| Opção | O que faz |
|---|---|
| `--perfil limpa\|casa\|ruim\|pedido52` | Os mesmos números do autoteste `REDECAOS` do jogo |
| `--perda --duplicar --reordenar --corromper` | Porcentagens de 0 a 100 |
| `--atraso --variacao` | Milissegundos |
| `--banda` | KB/s. O que esperaria mais de 500 ms na fila é descartado |
| `--semente` | A mesma semente dá o mesmo sorteio |
| `--porta --servidor --segundos --csv` | Porta própria (27201), IP:porta do servidor, duração e o CSV por segundo |

O relatório traz, por sentido: datagramas, bytes, pacotes válidos, inválidos (CRC), reenvios dos confiáveis, contagem por tipo de pacote da engine, o estrago feito, o pico de banda contra o teto de 48 KB/s do jogo e um gráfico por segundo.

**Limites:**

- Só entende o pacote de 32 bytes da engine (UDP).
- Reenvio é estimado: mesmo jogador, tipo e número do `d[19]` em até 2 s.
- Provado com o servidor real e clientes UDP no PC. **Ainda não foi rodado com o jogo no PCSX2 nem no console.**
- Ainda não tem botão no Studio: só linha de comando.

## 2. Tabela: Graphics Challenge

| Regra ou limite do site | Na engine | Onde | PS1 | PS2 |
|---|---|---|---|---|
| Tela de até 307.200 pixels (640×480) | Sim | `ScreenMode.Validate`; `Ps2Orcamento.VramLivre` (640×448) | Já cumpre | Já cumpre |
| Primitivas L×A/24, vértices L×A/8 | Agora sim | `LimitesClassicos.De` | Informação: o limite medido é mais justo (`Ps1Budget.PoligonosLimite` = 3000, contra 3200 em 320×240) | Informação: fora do escopo |
| Menos de 20.000 triângulos por quadro | Não como regra | Limites próprios: `Ps2Projeto.MaxVertsModelos` e o percurso de FPS | Não vale: nunca chega perto | Não vale: o FPS medido manda |
| Textura em potência de 2, até 256 | Sim | `TextureRules.CheckTexture` (PS1); `Ps2Projeto.TexturaDoObjeto` (PS2) | Já cumpre | Já cumpre |
| Textura de 1, 2, 4 ou 8 bits com tabela, ou 16 bits | Parcial | `TextureRules`: 4 e 8 bits (16 só em tela). PS2: 4 e 8 bits | 1 e 2 bits não existem no hardware | Idem |
| Cor de 5 bits com 1 de alfa | Sim | TIM do PS1; `Tela: "16"` do PS2 | Já cumpre | Já cumpre |
| Cor 5-6-5 e 4-4-4-4 | Não | O hardware não tem esses modos | Não implementar | Não implementar |
| Até 4 camadas 2D | Sim | `Mapa2d.Conferir`; `N2_CAMADAS_MAX` | Já cumpre | Já cumpre |
| Bloco de até 32 pixels | Sim | `Mapa2d.Conferir` (8, 16 ou 32) | Já cumpre | Já cumpre |
| Sprite até o maior lado/4 | Agora sim | `RegrasClassicas` (regra `Sprite`) | Útil como estilo | Só informação |
| Sprites na tela L×A/256 | Agora sim | `RegrasClassicas` (conta do mapa); `N2_OBJ_MAX` = 160 | Já abaixo (300) | Já abaixo (280 no 2D) |
| Sem translucidez em sprite e bloco | Agora como regra opcional | `SemTranslucidez`; aviso de borda suave | Vale como aviso. O console tem semitransparência e os jogos usam (`fog_layer.c`) | Idem |
| Espelhar bloco e sprite (opcional) | Sim, no sprite | `C2_Sprite` (`nucleo2d_console.h`, `espelho`) | Já existe | Já existe |
| Sem imagem pré-pixelada | **Agora sim** | `RegrasClassicas.FatorDePrePixel`, `ps1cli regras reduzir` | **Vale a pena** | **Vale a pena** |
| Música só em SMF, GM nível 1 | Parcial | `Partitura.Midi`/`DeMidi`, `Ps2Musica.LerMidi` | Não como regra: o PS1 usa CD-DA e VAG | Não como regra: o MIDI é uma das entradas |
| Só inteiros e ponto fixo (opcional) | Sim, PS1 | `SilicioLinter.Flutuantes` | Já existe | Não vale: o EE tem FPU |
| Limites de pacote (disquete, 681 MB de CD) | Agora sim | `PacoteBytes`; `cd_mb` no `certificacao.json` | Útil | Útil |
| RAM de 16 MB ou 640 KB + 256 KB (opcional) | Não | O console já limita (2 MB e 32 MB) | Não vale | Não vale |
| Meta de 30 fps (opcional) | Sim | `linhas_quadro` do PS1; regra 5 (58 fps) no PS2 | Já existe | Já existe, mais dura |
| Só linhas brancas, até 600 (opcional) | Não | Estilo de um tipo de jogo | Dá para declarar à parte; não vale agora | Idem |
| Render em software, Win32, 486 a 33 MHz | Não | Fala de PC | Não se aplica | Não se aplica |
| Sem filtro de CRT por padrão | Sim | O jogo sai direto na saída do console | Já cumpre | Já cumpre |

## 3. Tabela: Lean Programming Interfaces

### 2-D Graphics

| Função do site | Na engine | Onde | Decisão |
|---|---|---|---|
| Ler e escrever pixel | Parcial | `GsLer_Area` (PS2); `StoreImage` e `LoadImage` (PS1) | Basta: pixel a pixel no jogo seria lento |
| Encher retângulo | Sim | `TILE` (PS1); `C2d_Retangulo` (PS2) | Já existe |
| Copiar retângulo com escala e transparência | Sim | `C2_Sprite`; `C2d_Imagem`; `SpriteFerramentas.EscalarVizinho` | Já existe |
| Encher caminhos: Bézier, arcos | Não | | **Fora**: nenhum jogo do projeto pede; arte vem de imagem |
| Elipse e polígono com coordenadas inteiras | Só triângulos | GPU e GS desenham triângulos | **Fora** até um jogo pedir: dá para montar com triângulos |
| Contorno de segmentos | Parcial | `LINE_F2` no PS1 (`health_hud.c`, `weather.c`); `ps2.barra` não é linha | **Fora** no Lua do PS2 até haver pedido |
| Balde (flood fill) | Só na ferramenta | `PinturaMalhaWindow` | Já basta: no jogo não tem uso |
| Inverter cores | Não | | **Fora**: sem pedido |
| Fade para preto, cor por cima | Sim | `Cutscene_FadeLevel` (PS1); `C2d_Retangulo` com alfa (PS2) | Já existe |
| Translação, rotação, escala de sprite | Parcial | `sprite3d.c`; `C2d_Imagem` com escala | Já basta |
| Padrão repetido em retângulo | Sim | Janela de textura e blocos do mapa 2D | Já existe |
| Linha tracejada, operações raster, Porter-Duff completo | Não | O hardware não faz; só semitransparência fixa | **Fora** |
| Texto: fonte raster sem suavização | Sim | `font.c` (PS1); `fonte_ps2.c` | Já existe |
| Sem paleta na API, framebuffer em memória do sistema | Não se aplica | Paleta e VRAM são do console | **Fora**: é um modelo de PC |

### 3-D Graphics

| Recurso do site | PS1 | PS2 | Decisão |
|---|---|---|---|
| Z-buffer | Não existe: tabela de ordem (`ClearOTagR`) | Sim (`ztest_t`, `mundo.c`) | Já correto |
| Flat e Gouraud | Sim (`room_render.c`) | Sim (`mundo.c`) | Já existe |
| Especular por vértice | Não | Só o campo lido do material do RenderWare (`orwf_core.c`) | **Fora**: 3 luzes por vértice bastam para o estilo |
| Neblina por profundidade | Sim (`Atmosphere_FogFar`) | Sim (`AlemDaNeblina`, `mundo.c`) | Já existe |
| Linha 3D | `LINE_F2` no 2D | Não | **Fora**: sem pedido |
| Mistura de duas texturas (mapa de luz) | Não existe no hardware | Daria com passe duplo no GS | **Fora**: dobra as primitivas, e a luz assada por vértice já cobre (`LuzAssada`, `Ps2LuzAssada`) |
| MIP mapping | Não existe no hardware | `max_level = 0` no `mundo.c`; `orwf_txd.c` só lê o de arquivos RenderWare | **Fora por enquanto**: gasta VRAM, que é o ponto apertado. Reavaliar com medida se aparecer tremido de textura |
| Bilinear | Não existe no hardware | Sim, no jogador e nos efeitos (`mundo.c`) | Já existe |
| Antisserrilhado de borda | Não existe no hardware | Desligado (`.antialiasing = DRAW_DISABLE`) | **Fora**: o custo não foi medido e a regra do FPS é dura. Testar só com pedido |
| Correção de perspectiva | Afim, com subdivisão (`RoomRender_SetTextureCorrection`) | Sim, `PRIM_MAP_ST` | Já existe |
| Alfa | `setSemiTrans` | `.blending` | Já existe |
| Stencil, bump, 3 ou 4 texturas (limítrofes) | Não | Não | **Fora** |
| `DrawTriangles*`, faixa e leque, blocos de 5, 6, 8 e 10 floats | Só com inteiros: `POLY_*` | Lista e faixa: `Vu1_Objeto`, `Vu1_Faixa` | **Fora**: API em float de PC. A engine já desenha por caminhos otimizados para cada console. Leque não existe no caminho da VU1 e não faz falta |
| API gráfica enxuta em software | Não | Não | **Fora**: GTE, GPU, VU1 e GS são o motivo das engines |

## 4. Tabela: NDK da SN Systems e a engine de PS2

| Item do NDK | Na engine | Onde | Decisão |
|---|---|---|---|
| Pilha TCP/IP no IOP, para poupar o EE | Sim | `ps2ip-nm.irx`, `ps2ips.irx` (`rede.c`) | Já existe, do ps2sdk |
| API de sockets no EE | Sim | `rede.c`: `sendto` e `recvfrom` | Já existe |
| Sockets não bloqueantes | Sim | `rede.c`, `fcntl(O_NONBLOCK)` | Já cumpre: a leitura volta na hora e o custo é medido (`Rede_Custo`) |
| UDP, DHCP, ARP, ICMP | Sim | ps2ip (lwIP); `RedeCfg.dhcp` | Já existe |
| Adaptador de rede oficial | Sim | `ps2dev9.irx`, `smap.irx` | Já existe |
| Uso de memória: 361 KB no IOP, 39 KB no EE | Medido do nosso lado | `Ps2RedeOrcamento` (limite de 384 KB), autoteste `REDEIOP` | Já existe. Os números do NDK são de outra pilha e só servem de comparação |
| **Analyzer: descarte, reordenação, corrupção, banda, gráficos e estatísticas** | **Agora sim** | `Ps2RedeAnalisador`, `ps1cli ps2 analisador` | **Implementado.** O autoteste `REDECAOS` já simulava a rede só dentro do jogo; agora dá para testar o jogo inteiro numa rede ruim |
| Versões de debug e release da pilha | Não | `rede.c` carrega só a do ps2sdk | **Fora**: o analisador mostra o tráfego por fora, e o `Doutor` e o log cobrem o jogo |
| USB-Ethernet, modem, PPP, PPPoE, CHAP, PAP | Não | | **Fora**: o projeto joga em rede de casa. Modem e PPPoE pedem hardware que não há para testar |
| DECI2 | Equivalente | ps2link | Já existe outro caminho |
| IRX `sn*.irx`, API e arquivos do NDK | Não | | **Nunca usar**: código proprietário, e o projeto é todo próprio sobre o ps2sdk |

## 5. P.C.Engine (yhzmr442): não entra

Biblioteca de polígonos para o PC Engine, em assembly de HuC6280. Só a API do GitHub e os nomes das rotinas foram consultados; nada foi baixado para o projeto.

- **Licença GPL-3.0:** copiar ou traduzir o código imporia a GPL às engines. O projeto não tem licença definida, e essa decisão é do usuário.
- **Lógica sem utilidade aqui:** o que ela faz em software, com tabelas de multiplicação e divisão (`mul.dat`, `div_z*.dat`), giro de vértice de 8 bits e bordas pré-calculadas para uma CPU de 8 bits, o PS1 já faz na GTE e na GPU, e o PS2 na VU1 e no GS. Trocar isso por tabela deixaria as duas engines mais lentas.
- **O que já existe:** ordenação e descarte de face (`gte_nclip`, tabela de ordem), recorte (`recorte.c`) e arco-tangente em ponto fixo no PS1.

Conclusão: não há lógica nem necessidade para PS1 ou PS2.

## 6. Provas

- `tests/Ps1Engine.Tests/RegrasClassicasTests.cs` confere as 8 linhas da tabela publicada do desafio, a pré-pixelada, as regras declaradas e a certificação.
- `tests/Ps2Engine.Tests/Ps2RedeAnalisadorTests.cs` confere o sorteio repetível, as porcentagens, a banda, o bit trocado sempre barrado pelo CRC e o UDP de verdade entre cliente, analisador e servidor do jogo.
- Gates: `python tools/verify/verify.py dotnet` e `python tools/verify/verify.py ps2`.
