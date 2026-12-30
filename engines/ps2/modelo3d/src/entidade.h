/*
 * As entidades do jogo (item 27 da fila do documento mestre, o grupo C do blueprint): NPCs, inimigos (mobs) e chefes,
 * cada um com a máquina de estados dele, e as hitboxes.
 *   - NPC: parado; com o jogador perto (a visão), vira para ele (olhar); X perto dele = o evento "falar".
 *   - Mob: patrulha (vai e volta pelos pontos dados); vendo o jogador, persegue (pelo campo de direções, campo.c, que
 *     desvia das paredes); perto, ataca (o evento "ataque" a cada recarga); tomando dano, fica atordoado um instante;
 *     sem vida, morre (o evento "morte").
 *   - Chefe: o mob com estágios pela vida (3 estágios: 100-67%, 66-34%, 33-0%; o evento "estagio" na troca).
 * As hitboxes são esferas presas à entidade (o deslocamento gira com ela), cada uma com um nome e um multiplicador de
 * dano (o ponto fraco do chefe vale mais). O ataque do jogador (Ent_Acertar) acha a esfera atingida. Com o modelo
 * RenderWare dado, ele anda e gira junto. As entidades são da sala: somem na troca de sala.
 * (As hitboxes presas aos ossos de um esqueleto animado de cada inimigo ficam para quando os inimigos tiverem esqueleto
 * próprio: hoje só o personagem do jogador anima.)
 */
#ifndef PS2_ENTIDADE_H
#define PS2_ENTIDADE_H

#define ENT_MAX 64
#define ENT_HITBOXES 8
#define ENT_PATRULHA 8
#define ENT_EVENTOS 32

/* ENT_REMOTO (item 50): outro jogador do jogo online; sem a máquina de estados: a posição, o giro e o estado (o clipe)
 * vêm da rede (online.c); não leva dano nem conta para a música de combate */
/* ENT_LUTADOR (item 55, E3): o corpo de um lutador (lutador.h); sem a máquina de estados: a posição, o giro e o clipe
 * (num quadro exato) vêm do lutador; não leva o dano da engine nem conta para a música de combate */
/* ENT_COMPANHEIRO (09/11, o I5 do porte do PS1): o NPC que anda com o jogador pelo campo de direções (o mesmo dos
 * inimigos, que já aponta para o jogador), corre quando fica longe e para perto; sólido (o jogador e as outras
 * entidades não entram nele, Ent_Empurrar); fala com o X como o NPC; não leva dano nem conta para o combate */
/* ENT_MULTIDAO (U2): um dos 32 lugares de desenho da multidão (multidao.h): sem IA, sem dano; a multidão põe a posição,
 * o giro e o estado (o clipe) a cada quadro e esconde o lugar sem ninguém (longe = 1) */
enum { ENT_NPC, ENT_MOB, ENT_CHEFE, ENT_REMOTO, ENT_LUTADOR, ENT_COMPANHEIRO, ENT_MULTIDAO };
enum { EST_PARADO, EST_OLHAR, EST_PATRULHA, EST_PERSEGUIR, EST_ATACAR, EST_DANO, EST_MORTO, EST_FUGIR, EST_PROCURAR };
#define ENT_ROTA 8 /* MV6: os cantos do caminho até o ponto que ele procura */
enum { EV_FALAR, EV_ATAQUE, EV_MORTE, EV_ESTAGIO };

typedef struct {
    char nome[16];
    float d[3], raio, mult;
    int osso; /* presa ao osso do ator (item 49f; o d fica no espaço dele); -1 = presa ao corpo */
} Hitbox;

typedef struct {
    int usado, tipo, estado, rw;
    int ator; /* o tipo de ator animado (ator.h, item 49f); -1 = sem (o modelo rw ou nada) */
    float pos[3], yaw;
    float visao, alcance, velocidade;
    int hp, hp_max, recarga, estagio;
    int quadros;            /* no estado atual */
    int espera;             /* a recarga do ataque */
    float pat[ENT_PATRULHA][2];
    int n_pat, pat_i;
    Hitbox hb[ENT_HITBOXES];
    int n_hb;
    /* a troca suave de clipe do ator (item 52d): o estado de antes (-1 = nenhum, troca na hora) e quantos quadros ele
     * tinha quando trocou (o clipe dele continua andando enquanto some) */
    int estado_antes, quadros_antes;
    /* a paleta do ator (item 53f, as variações de NPC): 0 = a base; 1 em diante, as variações do editor de personagem (a
     * mesma malha e a mesma textura, só a CLUT muda) */
    int paleta;
    /* o clipe dado pelo lutador (item 55, E4): o clipe do ator e o quadro dele (30 por segundo); -1 = o clipe do estado */
    int clipe_fixo;
    float quadro_fixo;
    /* DT-330: o filme da aba Filme 3D tocando nesta entidade (ps2.entidade_filme): o clipe f3d_nome do ator, os VSyncs
     * desde o começo, os VSyncs por quadro do filme e quantos quadros; filme_clipe = -1: nenhum */
    int filme_clipe, filme_vs, filme_passo, filme_quadros;
    /* o IK dos pés do ator (DT-164): o pé que ficaria dentro do chão sobe; ligado no ENT_REMOTO (o outro jogador do
     * online), desligado nos outros (o jogo liga: ps2.entidade_ik) */
    int ik;
    /* a percepção (07/11, o porte do AISENSE do PS1): o alerta de um som ouvido (quadros que faltam) e o ponto dele */
    int alerta;
    float alerta_ponto[2];
    /* MV6 (28/11): o cone da visão (cone_ligado e o cosseno da metade dele), a fração da vida em que ele foge (0 = nunca) e
     * o caminho pela grade do campo até o ponto que ele procura (o som ou onde viu o jogador pela última vez) */
    int cone_ligado;
    float cone_cos, fuga;
    float rota[ENT_ROTA][2];
    int n_rota, rota_i;
    /* o companheiro (09/11): para a 'perto' metros do jogador e volta a andar passando de perto + 0,6 m */
    float perto;
    /* P28 (14/11): 1 = longe do jogador (Ent_Longe): sem a IA, sem a animação e sem o desenho até voltar */
    int longe;
    /* E3 (28/11): a vaga de ataque que a entidade segura (0 nenhuma, 1 de perto, 2 à distância; Ent_VagasAtaque) */
    int vaga;
    /* F61: o corpo mole (ragdoll.c): 0 = o clipe; 1 = pedido (o mundo.c começa no próximo desenho, da pose de agora, com a
     * velocidade ragdoll_v); 2 = solto (os ossos seguem os pontos e a IA para) */
    int ragdoll;
    float ragdoll_v[3];
} Entidade;

/*
 * E3 (28/11/2026): as vagas de ataque (o diretor de combate). Com as vagas ligadas, no máximo "perto" inimigos atacam de
 * perto (alcance abaixo de 2,5 m) e "longe" à distância ao mesmo tempo; quem chega a 4 m (ou ao alcance, se maior) sem
 * vaga rodeia o jogador entre 2,5 m e 4 m e pede de novo. A vaga volta depois de cada golpe (quem bateu espera a recarga
 * fora da disputa), na morte, no dano e quando o jogador sai da visão. 0, 0 = desligado (o padrão: todos atacam).
 */
/*
 * U1 (28/11/2026): a IA por faixas de distância (o I6). Ligada, a entidade (menos o companheiro, o roteiro, o online e
 * o lutador) roda a IA todo quadro até ENT_FAIXA1 m do jogador, a cada 4 quadros até ENT_FAIXA2, a cada 16 até
 * ENT_FAIXA3 e a cada 64 além disso (a distância ao quadrado no plano, sem raiz); quando roda, anda e gira o passo
 * inteiro e as esperas descontam o passo, então a velocidade é a mesma. O relógio do clipe segue todo quadro. Desligada
 * por padrão (o ps2.ia_faixas liga). O P28 (Ent_Longe) segue parando quem passa do limite.
 */
#define ENT_FAIXA1 15.0f
#define ENT_FAIXA2 40.0f
#define ENT_FAIXA3 100.0f
void Ent_IaFaixas(int ligar);
int Ent_IaFaixasLigadas(void);
/* quantas vezes a IA de uma entidade rodou desde o começo (a medida do ganho) */
unsigned Ent_IaRodadas(void);
/* IAFAIXASTEST: 4 inimigos patrulhando a 5, 30, 80 e 150 m: com as faixas, as posições depois de 256 quadros iguais às
 * de sem (até um passo) e a IA rodando menos. 1 = OK. */
int Ent_TesteFaixas(char *msg, int max);

#define ENT_VAGA_LONGE_ALCANCE 2.5f
#define ENT_RODEIO_MIN 2.5f
#define ENT_RODEIO_MAX 4.0f
void Ent_VagasAtaque(int perto, int longe);
/* VAGASTEST: 4 inimigos em volta do jogador com 1 vaga de perto: nunca 2 atacando juntos, os sem vaga rodeando entre
 * 2,5 e 4 m, e a vaga passando a outro quando o que bate morre. 1 = OK. */
int Ent_TesteVagas(char *msg, int max);

/* P28 (14/11/2026, o pedido do usuário): o limite de distância no chão (metros) além do qual a entidade não é processada
 * (a IA, o relógio do clipe, o ator e o desenho ficam parados, e ela não conta como perseguindo). Volta a 2 m para dentro
 * do limite (a folga não deixa a entidade piscar na borda). O PS2 usa o dobro do PS1 (24 m no COMBAT_LONGE do PS1). Ficam
 * de fora: o roteiro (a cinemática), o outro jogador do online, o lutador e o companheiro. 0 = desligado. */
#define ENT_LONGE_PADRAO 48.0f
#define ENT_LONGE_VOLTA 2.0f
void Ent_Longe(float metros);
float Ent_LongeAtual(void);
/* ENTLONGETEST: além do limite a entidade para (nem o relógio do estado anda); dentro, volta; a folga na borda. */
int Ent_TesteLonge(char *msg, int max);

typedef struct {
    int id, tipo, valor;
} EntEvento;

/* Cria (tipo ENT_*) em (x, y, z), com o modelo RenderWare rw (ou -1). Devolve o número (0..63) ou -1. */
int Ent_Criar(int tipo, float x, float y, float z, int rw);
Entidade *Ent_Pegar(int id);
void Ent_Apagar(int id);
void Ent_Limpar(void);
int Ent_Patrulha(int id, const float *xz, int n);
int Ent_Hitbox(int id, const char *nome, float dx, float dy, float dz, float raio, float mult);
/* O ator animado da entidade (item 49f): o tipo do atores_ia.c (ator.h); o clipe sai do estado. 1 = certo. */
int Ent_Ator(int id, int tipo);
/* O IK dos pés do ator da entidade (DT-164). 1 = certo. */
int Ent_IK(int id, int ligado);
/* F61: solta o corpo mole do ator da entidade com a velocidade (m/s, no mundo) ou, ligar = 0, volta ao clipe. 1 = certo. */
int Ent_Ragdoll(int id, int ligar, float vx, float vy, float vz);
/* A paleta do ator da entidade (item 53f: 0 = a base, 1.. = as variações por faixa). 1 = certo. */
int Ent_Paleta(int id, int k);
/* DT-330: toca na entidade (com um ator) o filme da aba Filme 3D pelo nome: o clipe f3d_nome do ator (o atores.json com
 * "filmes": true), no tempo do filme (os mesmos VSyncs por quadro). 1 = começou; 0 = sem ator, sem o filme ou o ator sem
 * o clipe dele (ou com outro número de quadros). */
int Ent_Filme(int id, const char *nome);
/* 1 = a entidade ainda toca um filme. */
int Ent_FilmeTocando(int id);
/* ENTFILMETEST: um filme de mentira num ator de mentira: o quadro anda pelo passo e o filme acaba no último quadro. */
int Ent_TesteFilme(char *msg, int max);
/* A hitbox presa a um osso do ator (pelo nome do osso; d no espaço do osso): ela segue a animação. 1 = certo. */
int Ent_HitboxOsso(int id, const char *nome, const char *osso, float dx, float dy, float dz, float raio, float mult);
/* Onde a junta do osso o do ator da entidade está agora no mundo (a pose do quadro; DT-350: o item na mão). 1 = tem. */
int Ent_PosOsso(int id, int osso, float *p);
/* Onde a hitbox k da entidade está agora no mundo (com o osso, na pose do quadro). 1 = existe. */
int Ent_PosHitbox(int id, int k, float *p);
/* A mesma conta para um estado dado, sem mexer na entidade (DT-224: o combate pergunta onde a esfera estaria no estado
 * dele, também ao refazer quadros no rollback): a posição dos pés (pos), o giro, o clipe e o quadro do clipe (o do
 * Ator_Ossos, a 30 por segundo). 1 = existe. */
int Ent_PosHitboxEm(int id, int k, const float *pos, float yaw, int clipe, float quadro, float *p);
/* O dano (fora das hitboxes): atordoa ou mata. */
void Ent_Dano(int id, int dano);
/* O ataque do jogador: a esfera (x, y, z, raio) contra as hitboxes; o dano x o multiplicador na que acertou (a mais
 * perto). Devolve a entidade (e o nome da hitbox em *hitbox) ou -1. */
int Ent_Acertar(float x, float y, float z, float raio, int dano, const char **hitbox);
/* RV2 (08/12/2026): o tiro. O raio (de + dir * t, t de 0 a max; dir unitária) contra as hitboxes dos vivos: a 1ª
 * atingida. Devolve a entidade (-1 = nenhuma), a distância em *dist e o nome da hitbox em *hitbox (os dois podem ser
 * 0); com dano > 0, dá o dano x o multiplicador dela. */
int Ent_Raio(const float *de, const float *dir, float max, int dano, float *dist, const char **hitbox);
int Ent_TesteRaio(char *msg, int max);
/* Um quadro: o jogador em j (x, y, z), x_novo = 1 no quadro em que o X foi apertado (para falar). */
void Ent_Quadro(const float *j, int x_novo);
/* O estado dado na hora (o clipe do ator recomeça), como a cena cinematográfica pede. */
void Ent_MudarEstado(int id, int est);
/* 1 = as entidades presas ao roteiro (a cinemática, item 49h): sem a máquina de estados nem os eventos, só o tempo do
 * clipe andando (o ator continua animado); 0 = de volta ao normal. */
void Ent_Roteiro(int ligado);
int Ent_NoRoteiro(void);
/* Quantos inimigos (mob ou chefe) perseguem o jogador agora: perseguindo, atacando ou atordoados (a música de combate,
 * item 50g). Com as entidades presas ao roteiro, 0. */
int Ent_Perseguindo(void);
/* A percepção (07/11): a linha de visão (de, ate em metros; 1 = livre) que a visão dos inimigos confere (NULL = vê
 * através das paredes, o de antes); e um som no ponto (x, z) ouvido por quem está a menos de raio metros: ele vai até lá
 * (o alerta dura 3 s depois de chegar). */
void Ent_LinhaDeVisao(int (*livre)(const float *de, const float *ate));
int Ent_Ouvir(float x, float z, float raio);
/* AISENSETEST: a parede tapa a visão (o inimigo segue patrulhando), sem ela ele persegue; o som atrai quem ouve e não
 * quem está longe. 1 = certo. */
int Ent_TestePercepcao(char *msg, int max);
/* MV6 (28/11): os estados de quem se mexe.
 *  - o cone: só vê o jogador dentro de 'graus' (o cone todo) para a frente; perto (o alcance mais 0,5 m) sente em volta;
 *    perseguindo, não perde de vista por virar (o cone só vale para achar). 0 ou 360 = em volta toda (o de antes).
 *  - fugir: com a vida em 'fracao' do máximo ou menos e o jogador à vista, ele corre para longe (EST_FUGIR) até 1,5 vez a
 *    visão. 0 = nunca (o de antes).
 *  - procurar (EST_PROCURAR): o som (Ent_Ouvir) ou o jogador que sumiu da vista: ele vai pelo caminho do A* da grade do
 *    campo (Campo_Caminho) até o ponto e olha em volta; vendo o jogador, persegue. */
void Ent_Cone(int id, float graus);
void Ent_Fuga(int id, float fracao);
/* ENTIA: o cone (de costas não vê, de frente vê), fugir com pouca vida, procurar onde o jogador sumiu e o caminho pela
 * passagem de uma parede até o som (sem entrar na parede). */
int Ent_TesteIa(char *msg, int max);
/* A distância no chão do jogador (j) até o inimigo vivo mais perto (mob ou chefe); 1e9 = nenhum (07/11, a tensão musical). */
float Ent_DistanciaInimigo(const float *j);
/* Os eventos deste quadro (falar, ataque, morte, estagio), para o script; zera a fila. */
int Ent_Eventos(EntEvento *ev, int max);
const char *Ent_NomeEvento(int ev);
const char *Ent_NomeEstado(int est);
/* O jogador em (x, z), de raio r, sai de dentro dos corpos sólidos (o companheiro): empurrado para fora, a não ser que
 * caia numa parede do campo. Devolve 1 se empurrou. */
int Ent_Empurrar(float *x, float *z, float r);
/* COMPANHEIROTEST: o companheiro atrás da parede com a passagem chega perto do jogador sem entrar na parede e para;
 * o jogador que se afasta é seguido (correndo); o jogador dentro dele é empurrado para fora; o golpe não o acerta e
 * ele não conta para a música de combate. 1 = certo. */
int Ent_TesteCompanheiro(char *msg, int max);
/* ENTIDADETEST: um NPC que vira para o jogador e fala com o X; um mob que patrulha, persegue pela passagem da parede,
 * ataca na recarga, fica atordoado e morre; um chefe com os 3 estágios e o ponto fraco (dano x 3). 1 = certo. */
int Ent_Teste(char *msg, int max);

#endif
