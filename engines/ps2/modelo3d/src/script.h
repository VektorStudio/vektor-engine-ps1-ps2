/*
 * Scripts em Lua 5.4 (o port do ps2sdk-ports, licença MIT) no jogo de PS2: a lógica do jogo sem recompilar o C.
 * O script do projeto (scripts/jogo.lua) vai embutido no ELF (src/script_jogo.c, gerado pelo Studio/ps1cli) e pode
 * definir:
 *   function iniciar()    -- uma vez, depois de o mundo estar pronto
 *   function quadro(n)    -- a cada quadro (n = 1, 2, 3...), antes de desenhar
 * A API fica na tabela "ps2":
 *   ps2.log(texto)                         -- uma linha "PS2ENGINE:LUA texto" no registro
 *   ps2.texto(linha, x, y, texto [, r, g, b]) -- linha 1 a 6 do HUD (texto vazio apaga); cor 128 = a da fonte
 *   ps2.jogador() -> x, y, z, no_chao      -- a posição dos pés do jogador, em metros
 *   ps2.teleportar(x, y, z)                -- põe o jogador num lugar (e zera a queda)
 *   ps2.botao(nome) -> true/false          -- "cima" "baixo" "esquerda" "direita" "x" "quadrado" "circulo"
 *                                             "triangulo" "l1" "r1" "l2" "r2" "start" "select"
 *   ps2.som(i [, volume]) -> canal         -- toca o som i (0, 1...) da Produção IA; -1 se não tocou
 *   ps2.quadro() -> n                      -- o quadro atual
 *   ps2.tecla(hid) -> true/false           -- tecla do teclado USB pelo código HID (ex.: 0x04 = A, 0x2C = espaço)
 *   ps2.mouse() -> dx, dy, botoes          -- o mouse USB neste quadro (botoes: 1 esquerdo, 2 direito, 4 meio)
 *   ps2.luz(i, dx, dy, dz, r, g, b)        -- a luz i (1 a 3): de onde vem e a cor (1 = normal; 0, 0, 0 desliga)
 *   ps2.luz_ambiente(r, g, b)              -- a luz ambiente (1, 1, 1 = as cores como são)
 *   ps2.luz_padrao() / ps2.luz_neutra()    -- as 3 luzes prontas / a de fábrica (sem luz)
 *   ps2.particulas(x, y, z, n, r, g, b [, vel, vida, tam]) -> quantas  -- uma explosão de partículas
 *   ps2.vibrar(s_pequeno, forca_grande, s_grande)  -- os 2 motores do DualShock 2 (força 0..255)
 *   ps2.pressao("x") -> 0..255              -- o quanto o botão está apertado
 *   ps2.analogico() -> lx, ly, rx, ry      -- os direcionais analógicos de -1 a 1
 *   ps2.tela_larga(true/false)             -- a imagem em 16:9 ou 4:3
 *   ps2.agua(x, z, larg, prof, nivel [, amp, r, g, b]) / ps2.agua_desligar()  -- um lago com ondas
 *   ps2.olhar(x, y, z) / ps2.olhar_parar()  -- a cabeça do personagem vira para o ponto
 *   ps2.bloom(forca)                       -- o brilho que vaza dos claros (0 = desligado, até 128)
 *   ps2.neblina(comeco, fim [, r, g, b]) / ps2.neblina_desligar()  -- a neblina pela distância
 *   ps2.reflexo(objeto, forca)             -- o reflexo do objeto da IA (1 = o 1º; 0 a 128; só na VU1)
 *   ps2.inspetor_vram(liga)                -- a grade da memória de vídeo na tela (SELECT + R3 também)
 *   ps2.mira()                             -- a distância (m) do que está no centro da tela, ou nil
 *   ps2.rw_modelo(caminho, x, y, z) / ps2.rw_mover(n, x, y, z) / ps2.rw_apagar(n)  -- .dff/.bsp do RenderWare
 *   ps2.rw_texturas(caminho)               -- as texturas de um .txd (antes dos modelos); devolve subiram, ignoradas
 *   ps2.rw_instancias(n, {x, y, z, yaw, ...}) -- o modelo n em muitos lugares (as árvores: os mesmos vértices)
 *   ps2.salvar(texto) / ps2.carregar()     -- o jogo salvo no cartão (o texto que o script quiser)
 *   ps2.opcoes()                           -- as opções do menu (musica, efeitos, vibracao, tela)
 *   ps2.marca(n [, valor]) / ps2.marcas_salvar() / ps2.marcas_zerar()  -- as 32.768 marcas do mundo
 *   ps2.ir_para(sala [, x, y, z, yaw]) / ps2.porta(x1, y1, z1, x2, y2, z2, destino, x, y, z [, yaw]) / ps2.sala_atual()
 *   function entrar_sala(nome)             -- chamada na troca de sala (carregue o conteúdo dela aqui)
 *   ps2.camera_fixa(x1, y1, z1, x2, y2, z2, cx, cy, cz) / ps2.camera_trilho(x1..z2, {x, y, z, ...}) / ps2.camera_limpar()
 *   ps2.fundo("FUNDOS/X.FND", x1, y1, z1, x2, y2, z2): o fundo pré-renderizado com a câmera dele na zona (HE17)
 *   ps2.camera_modo("primeira" [, altura] | "terceira"): a câmera nos olhos do jogador, com a mira (HE18)
 *   ps2.ceu("CEU/NOME.CEU") | ps2.ceu(): o céu da sala em 6 faces, ou desliga (HE8, ceu.h)
 *   ps2.entidade("npc"/"mob"/"chefe", x, y, z [, modelo]) / entidade_config / patrulha / hitbox / dano / acertar /
 *   entidade_info / entidade_apagar / ps2.campo(x0, z0, lado); function entidade_evento(n, evento, valor)
 *   ps2.dialogo(nome, texto [, velocidade]) / ps2.dialogo_aberto() / ps2.legenda(texto, segundos); function dialogo_fim(n)
 *   function novo_jogo() / function continuar(dados) -- chamadas pelo menu (MENU=sim) ao começar ou continuar
 * Só as bibliotecas seguras do Lua são abertas (base, table, string, math, utf8, coroutine): sem io e sem os.
 * Um erro no script (de sintaxe ou ao rodar) vai para o registro (PS2ENGINE:LUAJOGO FAIL ...) e o script para; o jogo
 * continua.
 */
#ifndef PS2_SCRIPT_H
#define PS2_SCRIPT_H

#include <tamtypes.h>
#include "mundo.h"

/* o script do projeto (src/script_jogo.c): vazio = o projeto não tem script */
extern const char g_ScriptJogo[];
extern const int g_ScriptJogoTamanho;

typedef void (*ScriptLog)(const char *fmt, ...);

/* Abre o Lua, registra a API e roda o script do projeto (e o iniciar()). 1 = há script rodando. */
int Script_Iniciar(Mundo *m, ScriptLog log);
/* Chama quadro(n) do script, com os botões do controle deste quadro (1 = apertado). */
void Script_Quadro(int quadro, u32 botoes);
/* LUATEST: um script próprio da engine testa o Lua (contas, tabelas, texto, erros capturados) e a API. 1 = OK. */
int Script_Teste(char *msg, int max);
/* RV5: o script por ato (ps2.ato): 10 trocas de ato sem vazar memória do Lua */
int Script_TesteAto(char *msg, int max);
/* LUAMUNDO (MV9): o ps2.veiculo e o ps2.transito chamados por um trecho de Lua (script_mundo.c). */
int Script_TesteMundo(char *msg, int max);
/* A recarga pelo PC (item 16, 4.3): lê o script de arq (por exemplo "host:jogo.lua", a pasta do ELF no PC), compila no
 * Lua de agora (com erro, nada muda: o jogo segue com o de antes) e então troca o Lua inteiro e chama iniciar().
 * 1 = recarregado; msg diz o que houve. */
int Script_Recarregar(const char *arq, char *msg, int max);
/* O valor de uma variável global inteira do script (para os testes). 1 = existe e é inteira. */
int Script_GlobalInteiro(const char *nome, int *valor);
/* Fecha o Lua (o script para). */
void Script_Parar(void);
/* O começo do jogo pelo menu (fluxo.c): chama novo_jogo() ou continuar(dados) do script, se existirem. 1 = chamou, 0 = o
 * script não tem, -1 = deu erro. */
int Script_Comecar(int continuar, const char *dados, int n);
/* A sala nova (sala.c): chama entrar_sala(nome) do script. 1 = chamou, 0 = não tem, -1 = erro. */
int Script_EntrarSala(const char *nome);
/* Os spawns do spawns.json do projeto (o Studio gera function spawns_sala(nome) no fim do script; item 41). 1 = rodou,
 * 0 = o script não tem, -1 = deu erro. */
int Script_SpawnsSala(const char *nome);
/* As salas do cena.json (o Studio gera function cena_sala(nome) no fim do script; item 49b): os objetos e as portas da
 * sala, antes do entrar_sala do jogo. 1 = rodou, 0 = o script não tem, -1 = deu erro. */
int Script_CenaSala(const char *nome);
/* Um evento de entidade (entidade.c): chama entidade_evento(n, evento, valor) do script. */
int Script_EventoEntidade(int id, const char *evento, int valor);
/* O jogo online (item 50): a partida começou (online_comecar), um evento de outro jogador (online_evento), a frase da
 * roda (online_frase), o líder novo (online_lider). 1 = rodou, 0 = o script não tem, -1 = erro. */
int Script_OnlineComecar(unsigned int semente, int id, int lider);
int Script_OnlineEvento(int quem, int tipo, const int *v);
int Script_OnlineFrase(int quem, int n, const char *texto);
int Script_OnlineLider(int id);
/* o item do cartão de quem entrou na sala de espera (DT-163): online_item(quem, n, qtd) */
int Script_OnlineItem(int quem, int n, int qtd);
/* 1 uma vez depois do ps2.online_lobby() do script. */
int Script_PediuLobby(void);
/* A fala n fechou (dialogo.c): chama dialogo_fim(n, escolha) do script (EF59: a escolha de 1 a 4, 0 sem opções). */
int Script_DialogoFim(int n, int escolha);
/* A cena cinematográfica acabou (item 49h): chama o cinematica_fim(nome) do script, se existe. */
int Script_CinematicaFim(const char *nome);
/* A foto pedida pelo ps2.foto(nome) neste quadro ("host:<nome>.ppm") ou 0; zera ao ler. */
const char *Script_FotoPedida(void);
/* Os créditos acabaram (item 29d): chama o creditos_fim() do script, se existe. */
int Script_CreditosFim(void);
/* o vídeo que o ps2.video pediu (nome sem extensão), uma vez só; 0 = nenhum */
const char *Script_VideoPedido(void);
/* As opções do menu para o ps2.opcoes() do script. */
#include "fluxo.h"
void Script_Opcoes(const FluxoOpcoes *op);
/* A memória que o Lua está usando (KB) e se o script do projeto ainda está rodando. */
int Script_MemoriaKb(void);
/* Uma coleta completa do GC e a memória do Lua depois dela, em bytes (-1 = sem Lua). Para o LUAQUADRO (item 48f). */
int Script_ColetarBytes(void);
int Script_Rodando(void);
/* O robô de QA (item 52a): os botões que o ps2.robo_botoes apertou neste quadro (e zera). */
u32 Script_RoboBotoes(void);

/* o dano do veneno e das zonas de perigo deste quadro (07/11; o main.c soma, o Lua lê pelo ps2.dano_pendente) */
void Script_DanoPendente(float dano, int tipo);
/* M13: o menu de depuração. A função depurar(acao) do jogo, se existir (1 = rodou); o relato do testador no diário e no
 * cartão (0 = gravou). */
int Script_Depurar(const char *acao);
int Script_Relato(float x, float z);
/* O math.random a partir desta semente (o modo demonstração: a mesma dos builds de fita, FITA_SEMENTE). 1 = feito. */
int Script_Semente(unsigned int semente);
/* a distância da tensão musical (07/11, ps2.tensao; 0 = desligada) */
float Script_Tensao(void);

#endif
